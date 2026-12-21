using System.Numerics;
using System.Text.Json;
using HercWorks.Help.Html;
using Herculan.Engine.Gl;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Builds one chassis remesh from that chassis' reference glTF. Each machine keeps its own
/// silhouette, stamps and node origins; plates gain a panel inset, joints gain a collar sized
/// from that node's mesh when the node origin sits on that mesh, and faces are classed as armor,
/// glass, metal or rubber. This mesh is HERCULAN's own art, not a retail asset.
/// </summary>
public static class HercRemeshAuthor {
	private const int Upscale = 4;

	/// <summary>
	/// Writes <c>{mechName}.gltf</c>, its buffer and its albedo into <paramref name="outputFolder"/>.
	/// </summary>
	/// <param name="mechName">The <c>MECHS.NAM</c> name, which also selects the chassis style.</param>
	/// <param name="referenceGltf">The exported reference for that chassis.</param>
	/// <param name="outputFolder">The folder to write the remesh into.</param>
	/// <param name="atlas">The chassis bank the reference UVs address, or null to read a PNG
	/// already beside the reference.</param>
	public static void Write(string mechName, string referenceGltf, string outputFolder,
			TextureAtlas? atlas = null) {
		var loaded = HercGltf.Load(referenceGltf, DecodePng)
			?? throw new InvalidOperationException($"Could not read the reference mesh {referenceGltf}.");
		Directory.CreateDirectory(outputFolder);

		atlas ??= loaded.Atlas;
		byte[]? albedo = null;
		int albedoWidth = 0, albedoHeight = 0;
		if (atlas != null) {
			(albedo, albedoWidth, albedoHeight) = UpscaleAtlas(atlas, Upscale);
			WritePng(Path.Combine(outputFolder, mechName + ".png"), albedoWidth, albedoHeight, albedo);
		}

		var style = StyleFor(mechName);
		int cameraNode = CameraTransform(referenceGltf);
		var armor = ArmorPaint(atlas);
		var remeshed = new List<(MeshSegment Segment, int Material)>();
		foreach (var segment in loaded.Segments) {
			foreach (var piece in RemeshSegment(RestoreAtlasUvs(segment, atlas != null), atlas, style,
					cameraNode)) {
				remeshed.Add(PaintUntexturedArmor(piece, armor));
			}
		}

		AddJointCollars(remeshed, loaded.Segments, style);

		var nodes = new List<HercGltfNode>();
		var meshes = new List<HercGltfMesh>();
		var children = new List<List<int>>();
		CopyMarkers(referenceGltf, nodes, children);

		var nodeIndex = new Dictionary<int, int>();
		for (int i = 0; i < nodes.Count; i++) {
			if (nodes[i].Name.StartsWith("node_", StringComparison.Ordinal)
					&& int.TryParse(nodes[i].Name.AsSpan(5), out int id)) {
				nodeIndex[id] = i;
			}
		}

		foreach (var (segment, material) in remeshed) {
			var mesh = MeshFromSegment(segment, material);
			int meshIndex = meshes.Count;
			meshes.Add(mesh);
			var extras = new Dictionary<string, int> { [HercGltf.TransformIdKey] = segment.TransformId };
			if (segment.Gate.IsGated) {
				extras[HercGltf.CellSequenceKey] = segment.Gate.Sequence;
				extras[HercGltf.CellFrameKey] = segment.Gate.Frame;
			}

			int meshNode = nodes.Count;
			nodes.Add(new HercGltfNode(mesh.Name, meshIndex, Array.Empty<int>(), Vector3.Zero, extras));
			children.Add([]);
			if (nodeIndex.TryGetValue(segment.TransformId, out int parent)) {
				children[parent].Add(meshNode);
			}
		}

		for (int i = 0; i < nodes.Count; i++) {
			nodes[i] = nodes[i] with { Children = children[i] };
		}

		var parented = children.SelectMany(list => list).ToHashSet();
		var roots = Enumerable.Range(0, nodes.Count).Where(i => !parented.Contains(i)).ToList();
		bool textured = albedo != null;
		HercGltf.Write(Path.Combine(outputFolder, mechName + ".gltf"), new HercGltfDocument(
			nodes, meshes, roots,
			[
				new HercGltfMaterial("armor", armor, textured ? 0 : -1, 0.08f, 0.72f, HercGltf.MaterialArmor),
				new HercGltfMaterial("glass", new Vector3(0.08f, 0.10f, 0.12f), textured ? 0 : -1, 0.05f, 0.12f,
					HercGltf.MaterialGlass),
				new HercGltfMaterial("metal", new Vector3(0.38f, 0.38f, 0.36f), textured ? 0 : -1, 0.65f, 0.38f,
					HercGltf.MaterialMetal),
				new HercGltfMaterial("rubber", new Vector3(0.12f, 0.11f, 0.10f), textured ? 0 : -1, 0.02f, 0.88f,
					HercGltf.MaterialRubber)
			],
			textured ? [mechName + ".png"] : Array.Empty<string>()));
	}

	private readonly record struct Style(float Thicken, float PanelInset, int CollarSlices, float CollarScale,
		float CollarHeight, bool HexCollar);

	private static Style StyleFor(string mechName) => mechName switch {
		"RAPTOR2" => new(0.012f, 0.20f, 10, 0.13f, 0.70f, false),
		"TOMAHAWK" => new(0.014f, 0.17f, 12, 0.15f, 0.78f, false),
		"SAMSON" => new(0.019f, 0.14f, 14, 0.18f, 0.88f, false),
		"COLOSSUS" => new(0.022f, 0.13f, 16, 0.20f, 0.95f, false),
		"APOCA" => new(0.020f, 0.15f, 14, 0.19f, 0.92f, false),
		"OGRE" => new(0.018f, 0.16f, 12, 0.17f, 0.84f, false),
		"MAVERICK" => new(0.015f, 0.19f, 10, 0.15f, 0.74f, false),
		"RAZOR" => new(0.010f, 0.12f, 20, 0.22f, 0.42f, false),
		"PITBULL" => new(0.016f, 0.14f, 8, 0.15f, 0.80f, true),
		"SPIDER" => new(0.011f, 0.21f, 8, 0.11f, 0.58f, true),
		"HEADHUNT" => new(0.013f, 0.18f, 6, 0.14f, 0.72f, true),
		"MONGOOSE" => new(0.012f, 0.19f, 6, 0.13f, 0.68f, true),
		"DIABLO" => new(0.015f, 0.16f, 6, 0.15f, 0.76f, true),
		"MIRIMAC" => new(0.014f, 0.17f, 6, 0.14f, 0.74f, true),
		"ACHILLES" => new(0.017f, 0.15f, 6, 0.16f, 0.82f, true),
		"HYPERION" => new(0.018f, 0.14f, 6, 0.17f, 0.86f, true),
		"RAMSES" => new(0.016f, 0.16f, 6, 0.16f, 0.80f, true),
		"STINGRAY" => new(0.013f, 0.18f, 6, 0.14f, 0.70f, true),
		"SCARAB" => new(0.014f, 0.17f, 6, 0.15f, 0.73f, true),
		"CERBERUS" => new(0.017f, 0.15f, 6, 0.16f, 0.81f, true),
		_ => new(0.016f, 0.16f, 12, 0.16f, 0.80f, false)
	};

	private static MeshSegment RestoreAtlasUvs(MeshSegment segment, bool atlasPresent) {
		if (!atlasPresent) {
			return segment;
		}

		var vertices = segment.Vertices.ToArray();
		for (int i = 0; i < segment.TriangleVertexCount; i++) {
			var uv = vertices[i].UvWeight > 0f ? vertices[i].UV / vertices[i].UvWeight : vertices[i].UV;
			if (uv != Vector2.Zero) {
				vertices[i] = vertices[i] with { UV = uv, UvWeight = 0f, Textured = 1f };
			}
		}

		return segment with { Vertices = vertices };
	}

	private static IEnumerable<(MeshSegment Segment, int Material)> RemeshSegment(MeshSegment segment,
			TextureAtlas? atlas, Style style, int cameraNode) {
		var byMaterial = new Dictionary<int, List<MeshVertex>>();
		for (int i = 0; i + 2 < segment.TriangleVertexCount; i += 3) {
			var a = segment.Vertices[i];
			var b = segment.Vertices[i + 1];
			var c = segment.Vertices[i + 2];
			int material = Classify(segment.TransformId, a, b, c, atlas, cameraNode);
			Vector3 n = FaceNormal(a.Position, b.Position, c.Position);
			a = Offset(a, n, style.Thicken);
			b = Offset(b, n, style.Thicken);
			c = Offset(c, n, style.Thicken);
			var ia = Inset(a, b, c, style.PanelInset);
			var ib = Inset(b, c, a, style.PanelInset);
			var ic = Inset(c, a, b, style.PanelInset);
			if (!byMaterial.TryGetValue(material, out var vertices)) {
				byMaterial[material] = vertices = [];
			}

			Emit(vertices, ia, ib, ic, n);
			Emit(vertices, a, b, ib, n);
			Emit(vertices, a, ib, ia, n);
			Emit(vertices, b, c, ic, n);
			Emit(vertices, b, ic, ib, n);
			Emit(vertices, c, a, ia, n);
			Emit(vertices, c, ia, ic, n);
		}

		foreach (var (material, vertices) in byMaterial) {
			yield return (new MeshSegment(segment.TransformId, segment.Gate, vertices.ToArray(), vertices.Count),
				material);
		}
	}

	private static void AddJointCollars(List<(MeshSegment Segment, int Material)> segments,
			MeshSegment[] source, Style style) {
		foreach (var group in source.GroupBy(s => s.TransformId)) {
			if (group.Key < 0) {
				continue;
			}

			var intact = group.FirstOrDefault(s => s.Vertices is { Length: > 0 } && (!s.Gate.IsGated || s.Gate.Frame == 0));
			if (intact.Vertices is not { Length: > 0 }) {
				intact = group.First();
			}

			var intactBody = group.Where(s => s.Vertices is { Length: > 0 } && (!s.Gate.IsGated || s.Gate.Frame == 0))
				.ToArray();
			if (intactBody.Length == 0) {
				intactBody = [intact];
			}

			if (!HercRemeshContract.CollarOriginMeetsMesh(intactBody)) {
				continue;
			}

			float radius = CollarRadius(intact, style.CollarScale);
			var collar = Collar(radius, radius * style.CollarHeight, style.CollarSlices, style.HexCollar);
			var gate = intact.Gate.IsGated ? new CellGate(intact.Gate.Sequence, 0) : CellGate.Ungated;
			segments.Add((new MeshSegment(group.Key, gate, collar, collar.Length), HercGltf.MaterialMetal));
		}
	}

	private static (MeshSegment Segment, int Material) PaintUntexturedArmor(
			(MeshSegment Segment, int Material) piece, Vector3 armor) {
		if (piece.Material != HercGltf.MaterialArmor) {
			return piece;
		}

		var vertices = piece.Segment.Vertices.ToArray();
		bool painted = false;
		for (int i = 0; i < piece.Segment.TriangleVertexCount; i++) {
			if (vertices[i].Textured < 0.5f) {
				vertices[i] = vertices[i] with { Color = armor };
				painted = true;
			}
		}

		return painted ? (piece.Segment with { Vertices = vertices }, piece.Material) : piece;
	}

	private static Vector3 ArmorPaint(TextureAtlas? atlas) {
		if (atlas == null) {
			return new Vector3(0.42f, 0.40f, 0.32f);
		}

		long r = 0, g = 0, b = 0;
		int count = 0;
		int pixels = atlas.Width * atlas.Height;
		for (int i = 0; i < pixels; i++) {
			int at = i * 4;
			byte pr = atlas.Pixels[at], pg = atlas.Pixels[at + 1], pb = atlas.Pixels[at + 2];
			if (pr + pg + pb < 48 || pr + pg + pb > 700) {
				continue;
			}

			r += pr;
			g += pg;
			b += pb;
			count++;
		}

		return count == 0
			? new Vector3(0.42f, 0.40f, 0.32f)
			: new Vector3(r / (count * 255f), g / (count * 255f), b / (count * 255f));
	}

	private static int Classify(int transformId, MeshVertex a, MeshVertex b, MeshVertex c, TextureAtlas? atlas,
			int cameraNode) {
		Vector3 color = (a.Color + b.Color + c.Color) / 3f;
		if (atlas != null && a.Textured > 0.5f) {
			color = Sample(atlas, (a.UV + b.UV + c.UV) / 3f);
		}

		float lum = color.X * 0.30f + color.Y * 0.59f + color.Z * 0.11f;
		float max = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
		float min = MathF.Min(color.X, MathF.Min(color.Y, color.Z));
		float sat = max - min;
		if (transformId == cameraNode && lum < 0.34f) {
			return HercGltf.MaterialGlass;
		}

		if (a.Textured < 0.5f && lum < 0.18f) {
			return HercGltf.MaterialRubber;
		}

		if (sat < 0.08f && lum > 0.35f && lum < 0.7f) {
			return HercGltf.MaterialMetal;
		}

		return HercGltf.MaterialArmor;
	}

	private static int CameraTransform(string referenceGltf) {
		using var json = JsonDocument.Parse(File.ReadAllBytes(referenceGltf));
		if (!json.RootElement.TryGetProperty("nodes", out var array)) {
			return -1;
		}

		foreach (var node in array.EnumerateArray()) {
			string? name = node.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
			if (name == null || !name.StartsWith(HercGltf.CameraPrefix, StringComparison.Ordinal)) {
				continue;
			}

			if (node.TryGetProperty("extras", out var extras)
					&& extras.TryGetProperty(HercGltf.TransformIdKey, out var id)) {
				return id.GetInt32();
			}
		}

		return -1;
	}

	private static Vector3 Sample(TextureAtlas atlas, Vector2 uv) {
		int x = Math.Clamp((int)(uv.X * atlas.Width), 0, atlas.Width - 1);
		int y = Math.Clamp((int)(uv.Y * atlas.Height), 0, atlas.Height - 1);
		int at = (y * atlas.Width + x) * 4;
		return new Vector3(atlas.Pixels[at] / 255f, atlas.Pixels[at + 1] / 255f, atlas.Pixels[at + 2] / 255f);
	}

	private static float CollarRadius(MeshSegment segment, float scale) {
		float max = 0.06f;
		int count = Math.Min(segment.TriangleVertexCount, segment.Vertices.Length);
		for (int i = 0; i < count; i++) {
			max = Math.Max(max, segment.Vertices[i].Position.Length() * scale);
		}

		return Math.Clamp(max, 0.05f, 0.28f);
	}

	private static MeshVertex[] Collar(float radius, float halfHeight, int slices, bool hex) {
		int sides = hex ? 6 : Math.Max(6, slices);
		var vertices = new List<MeshVertex>();
		var color = new Vector3(0.34f, 0.34f, 0.32f);
		for (int slice = 0; slice < sides; slice++) {
			float th0 = slice / (float)sides * MathF.Tau;
			float th1 = (slice + 1) / (float)sides * MathF.Tau;
			var n0 = new Vector3(MathF.Cos(th0), 0f, MathF.Sin(th0));
			var n1 = new Vector3(MathF.Cos(th1), 0f, MathF.Sin(th1));
			var b0 = n0 * radius + new Vector3(0f, -halfHeight, 0f);
			var b1 = n1 * radius + new Vector3(0f, -halfHeight, 0f);
			var t0 = n0 * radius + new Vector3(0f, halfHeight, 0f);
			var t1 = n1 * radius + new Vector3(0f, halfHeight, 0f);
			EmitCollar(vertices, b0, t0, t1, color);
			EmitCollar(vertices, b0, t1, b1, color);
			EmitCollar(vertices, Vector3.Zero with { Y = halfHeight }, t0, t1, color);
			EmitCollar(vertices, Vector3.Zero with { Y = -halfHeight }, b1, b0, color);
		}

		return vertices.ToArray();
	}

	private static void EmitCollar(List<MeshVertex> vertices, Vector3 a, Vector3 b, Vector3 c, Vector3 color) {
		Vector3 n = FaceNormal(a, b, c);
		var center = (a + b + c) / 3f;
		vertices.Add(new MeshVertex(a, n, color, faceNormal: n, faceCenter: center, shadeRamp: HercGltf.MaterialMetal));
		vertices.Add(new MeshVertex(b, n, color, faceNormal: n, faceCenter: center, shadeRamp: HercGltf.MaterialMetal));
		vertices.Add(new MeshVertex(c, n, color, faceNormal: n, faceCenter: center, shadeRamp: HercGltf.MaterialMetal));
	}

	private static HercGltfMesh MeshFromSegment(MeshSegment segment, int material) {
		int count = segment.TriangleVertexCount;
		var positions = new Vector3[count];
		var normals = new Vector3[count];
		bool textured = false;
		for (int i = 0; i < count; i++) {
			textured |= segment.Vertices[i].Textured > 0.5f;
		}

		var uvs = textured ? new Vector2[count] : Array.Empty<Vector2>();
		var colors = new Vector3[count];
		var indices = new int[count];
		for (int i = 0; i < count; i++) {
			positions[i] = segment.Vertices[i].Position;
			normals[i] = segment.Vertices[i].Normal;
			if (textured) {
				uvs[i] = segment.Vertices[i].UV;
			}

			colors[i] = segment.Vertices[i].Color;
			indices[i] = i;
		}

		return new HercGltfMesh(HercGltf.MeshName(segment.TransformId, segment.Gate) + "_"
				+ HercGltf.ClassName(material),
			positions, normals, uvs, colors, indices, material);
	}

	private static void CopyMarkers(string referenceGltf, List<HercGltfNode> nodes, List<List<int>> children) {
		using var json = JsonDocument.Parse(File.ReadAllBytes(referenceGltf));
		if (!json.RootElement.TryGetProperty("nodes", out var array)) {
			return;
		}

		var kept = new Dictionary<int, int>();
		for (int i = 0; i < array.GetArrayLength(); i++) {
			var node = array[i];
			if (node.TryGetProperty("mesh", out _)) {
				continue;
			}

			string? name = node.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
			if (name == null || !(name.StartsWith(HercGltf.CameraPrefix, StringComparison.Ordinal)
					|| name.StartsWith(HercGltf.HardpointPrefix, StringComparison.Ordinal)
					|| name.StartsWith("damage_seq_", StringComparison.Ordinal)
					|| name.StartsWith("node_", StringComparison.Ordinal))) {
				continue;
			}

			kept[i] = nodes.Count;
			var translation = Vector3.Zero;
			if (node.TryGetProperty("translation", out var t) && t.GetArrayLength() >= 3) {
				translation = new Vector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
			}

			var extras = new Dictionary<string, int>();
			if (node.TryGetProperty("extras", out var extrasElement) && extrasElement.ValueKind == JsonValueKind.Object) {
				foreach (var property in extrasElement.EnumerateObject()) {
					if (property.Value.ValueKind == JsonValueKind.Number) {
						extras[property.Name] = property.Value.GetInt32();
					}
				}
			}

			nodes.Add(new HercGltfNode(name, -1, Array.Empty<int>(), translation, extras));
			children.Add([]);
		}

		for (int i = 0; i < array.GetArrayLength(); i++) {
			if (!kept.TryGetValue(i, out int parent) || !array[i].TryGetProperty("children", out var childArray)) {
				continue;
			}

			foreach (var child in childArray.EnumerateArray()) {
				if (kept.TryGetValue(child.GetInt32(), out int mapped)) {
					children[parent].Add(mapped);
				}
			}
		}
	}

	private static MeshVertex Offset(MeshVertex vertex, Vector3 normal, float distance) {
		var position = vertex.Position + normal * distance;
		return vertex with { Position = position, FaceCenter = position };
	}

	private static MeshVertex Inset(MeshVertex vertex, MeshVertex towardA, MeshVertex towardB, float amount) {
		var target = (towardA.Position + towardB.Position) * 0.5f;
		var position = Vector3.Lerp(vertex.Position, target, amount);
		var uv = Vector2.Lerp(vertex.UV, (towardA.UV + towardB.UV) * 0.5f, amount);
		return vertex with { Position = position, UV = uv, FaceCenter = position };
	}

	private static void Emit(List<MeshVertex> vertices, MeshVertex a, MeshVertex b, MeshVertex c, Vector3 normal) {
		var center = (a.Position + b.Position + c.Position) / 3f;
		vertices.Add(a with { Normal = normal, FaceNormal = normal, FaceCenter = center });
		vertices.Add(b with { Normal = normal, FaceNormal = normal, FaceCenter = center });
		vertices.Add(c with { Normal = normal, FaceNormal = normal, FaceCenter = center });
	}

	private static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c) {
		var n = Vector3.Cross(b - a, c - a);
		return n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
	}

	private static (byte[] Rgba, int Width, int Height) UpscaleAtlas(TextureAtlas atlas, int scale) {
		int width = atlas.Width * scale;
		int height = atlas.Height * scale;
		while ((width > EnhancedHercs.MaxAlbedoSide || height > EnhancedHercs.MaxAlbedoSide) && scale > 1) {
			scale--;
			width = atlas.Width * scale;
			height = atlas.Height * scale;
		}

		var rgba = new byte[width * height * 4];
		for (int y = 0; y < height; y++) {
			int srcY = y / scale;
			for (int x = 0; x < width; x++) {
				int src = (srcY * atlas.Width + x / scale) * 4;
				int dst = (y * width + x) * 4;
				rgba[dst] = atlas.Pixels[src];
				rgba[dst + 1] = atlas.Pixels[src + 1];
				rgba[dst + 2] = atlas.Pixels[src + 2];
				rgba[dst + 3] = atlas.Pixels[src + 3];
			}
		}

		return (rgba, width, height);
	}

	private static (byte[] Rgba, int Width, int Height)? DecodePng(string path) {
		if (!File.Exists(path)) {
			return null;
		}

		return PngDecoder.Decode(File.ReadAllBytes(path), EnhancedHercs.MaxAlbedoSide, out _) is { } image
			? (image.Rgba, image.Width, image.Height)
			: null;
	}

	private static void WritePng(string path, int width, int height, byte[] rgba) {
		var rgb = new byte[width * height * 3];
		for (int i = 0, j = 0; i < rgba.Length; i += 4, j += 3) {
			rgb[j] = rgba[i];
			rgb[j + 1] = rgba[i + 1];
			rgb[j + 2] = rgba[i + 2];
		}

		File.WriteAllBytes(path, PngEncoder.Encode(width, height, rgb));
	}
}
