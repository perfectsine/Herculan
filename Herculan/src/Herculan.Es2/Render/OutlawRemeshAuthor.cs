using System.Numerics;
using System.Text.Json;
using HercWorks.Help.Html;
using Herculan.Engine.Gl;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Builds the OUTLAW remesh from a reference glTF: the retail <c>LIGHT</c> stamps stay on the
/// faces, plates thicken and bevel, joint housings close the gaps when the node origin sits on
/// that mesh, and each face is classed as armor, glass, metal or rubber. Node origins, camera
/// and hardpoint markers stay where the reference put them. This mesh is HERCULAN's own art,
/// not a retail asset.
/// </summary>
public static class OutlawRemeshAuthor {
	private const int Upscale = 4;
	private const int HousingSlices = 12;

	/// <summary>
	/// Writes the remesh glTF, its buffer and its albedo into <paramref name="outputFolder"/>.
	/// </summary>
	/// <param name="referenceGltf">The exported OUTLAW reference.</param>
	/// <param name="outputFolder">The folder to write <c>OUTLAW.gltf</c> into.</param>
	/// <param name="atlas">The chassis bank the reference UVs address, or null to read a PNG
	/// already beside the reference.</param>
	public static void Write(string referenceGltf, string outputFolder, TextureAtlas? atlas = null) {
		var loaded = HercGltf.Load(referenceGltf, path => DecodePng(path))
			?? throw new InvalidOperationException($"Could not read the reference mesh {referenceGltf}.");
		Directory.CreateDirectory(outputFolder);

		atlas ??= loaded.Atlas;
		byte[]? albedo = null;
		int albedoWidth = 0, albedoHeight = 0;
		if (atlas != null) {
			(albedo, albedoWidth, albedoHeight) = UpscaleAtlas(atlas, Upscale);
			WritePng(Path.Combine(outputFolder, "OUTLAW.png"), albedoWidth, albedoHeight, albedo);
		}

		var armor = ArmorPaint(atlas);
		var remeshed = new List<(MeshSegment Segment, int Material)>();
		foreach (var segment in loaded.Segments) {
			foreach (var piece in RemeshSegment(RestoreAtlasUvs(segment, atlas != null), atlas)) {
				remeshed.Add(PaintUntexturedArmor(piece, armor));
			}
		}

		AddJointHousings(remeshed, loaded.Segments);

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
		HercGltf.Write(Path.Combine(outputFolder, "OUTLAW.gltf"), new HercGltfDocument(
			nodes, meshes, roots,
			[
				new HercGltfMaterial("armor", new Vector3(0.42f, 0.40f, 0.32f), textured ? 0 : -1, 0.08f, 0.72f,
					HercGltf.MaterialArmor),
				new HercGltfMaterial("glass", new Vector3(0.08f, 0.10f, 0.12f), textured ? 0 : -1, 0.05f, 0.12f,
					HercGltf.MaterialGlass),
				new HercGltfMaterial("metal", new Vector3(0.38f, 0.38f, 0.36f), textured ? 0 : -1, 0.65f, 0.38f,
					HercGltf.MaterialMetal),
				new HercGltfMaterial("rubber", new Vector3(0.12f, 0.11f, 0.10f), textured ? 0 : -1, 0.02f, 0.88f,
					HercGltf.MaterialRubber)
			],
			textured ? ["OUTLAW.png"] : Array.Empty<string>()));
	}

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
			TextureAtlas? atlas) {
		var byMaterial = new Dictionary<int, List<MeshVertex>>();
		for (int i = 0; i + 2 < segment.TriangleVertexCount; i += 3) {
			var a = segment.Vertices[i];
			var b = segment.Vertices[i + 1];
			var c = segment.Vertices[i + 2];
			int material = Classify(segment.TransformId, a, b, c, atlas);
			Vector3 n = FaceNormal(a.Position, b.Position, c.Position);
			a = Thicken(a, n);
			b = Thicken(b, n);
			c = Thicken(c, n);
			var ab = Bevel(Mid(a, b, n), n);
			var bc = Bevel(Mid(b, c, n), n);
			var ca = Bevel(Mid(c, a, n), n);
			if (!byMaterial.TryGetValue(material, out var vertices)) {
				byMaterial[material] = vertices = [];
			}

			Emit(vertices, a, ab, ca, n);
			Emit(vertices, ab, b, bc, n);
			Emit(vertices, ca, bc, c, n);
			Emit(vertices, ab, bc, ca, n);
		}

		foreach (var (material, vertices) in byMaterial) {
			yield return (new MeshSegment(segment.TransformId, segment.Gate, vertices.ToArray(), vertices.Count),
				material);
		}
	}

	private static void AddJointHousings(List<(MeshSegment Segment, int Material)> segments,
			MeshSegment[] source) {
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

			float radius = HousingRadius(intact);
			var housing = Cylinder(radius, radius * 0.85f);
			var gate = intact.Gate.IsGated ? new CellGate(intact.Gate.Sequence, 0) : CellGate.Ungated;
			segments.Add((new MeshSegment(group.Key, gate, housing, housing.Length), HercGltf.MaterialMetal));
		}
	}

	/// <summary>
	/// Untextured DTS faces arrive as <c>DtsMeshBuilder</c>'s fallback grey when the reference
	/// was built without theater shading, and even a resolved ramp colour is a palette entry the
	/// remesh shader lights as RGB. Paint those plates with the <c>LIGHT</c> armor so they match
	/// the stamped faces.
	/// </summary>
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
			if (pr < 36 || pr + 8 < pg || pg + 8 < pb || pr + pg + pb > 480) {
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

	private static int Classify(int transformId, MeshVertex a, MeshVertex b, MeshVertex c, TextureAtlas? atlas) {
		Vector3 color = (a.Color + b.Color + c.Color) / 3f;
		if (atlas != null && a.Textured > 0.5f) {
			color = Sample(atlas, (a.UV + b.UV + c.UV) / 3f);
		}

		float lum = color.X * 0.30f + color.Y * 0.59f + color.Z * 0.11f;
		float max = MathF.Max(color.X, MathF.Max(color.Y, color.Z));
		float min = MathF.Min(color.X, MathF.Min(color.Y, color.Z));
		float sat = max - min;
		bool head = transformId is 5 or 11;
		if (head && lum < 0.32f) {
			return HercGltf.MaterialGlass;
		}

		if (sat < 0.08f && lum > 0.35f && lum < 0.7f) {
			return HercGltf.MaterialMetal;
		}

		return HercGltf.MaterialArmor;
	}

	private static Vector3 Sample(TextureAtlas atlas, Vector2 uv) {
		int x = Math.Clamp((int)(uv.X * atlas.Width), 0, atlas.Width - 1);
		int y = Math.Clamp((int)(uv.Y * atlas.Height), 0, atlas.Height - 1);
		int at = (y * atlas.Width + x) * 4;
		return new Vector3(atlas.Pixels[at] / 255f, atlas.Pixels[at + 1] / 255f, atlas.Pixels[at + 2] / 255f);
	}

	private static float HousingRadius(MeshSegment segment) {
		float max = 0.08f;
		int count = Math.Min(segment.TriangleVertexCount, segment.Vertices.Length);
		for (int i = 0; i < count; i++) {
			max = Math.Max(max, segment.Vertices[i].Position.Length() * 0.16f);
		}

		return Math.Clamp(max, 0.07f, 0.24f);
	}

	private static MeshVertex[] Cylinder(float radius, float halfHeight) {
		var vertices = new List<MeshVertex>();
		var color = new Vector3(0.34f, 0.34f, 0.32f);
		for (int slice = 0; slice < HousingSlices; slice++) {
			float th0 = slice / (float)HousingSlices * MathF.Tau;
			float th1 = (slice + 1) / (float)HousingSlices * MathF.Tau;
			var n0 = new Vector3(MathF.Cos(th0), 0f, MathF.Sin(th0));
			var n1 = new Vector3(MathF.Cos(th1), 0f, MathF.Sin(th1));
			var b0 = n0 * radius + new Vector3(0f, -halfHeight, 0f);
			var b1 = n1 * radius + new Vector3(0f, -halfHeight, 0f);
			var t0 = n0 * radius + new Vector3(0f, halfHeight, 0f);
			var t1 = n1 * radius + new Vector3(0f, halfHeight, 0f);
			EmitHousing(vertices, b0, t0, t1, color);
			EmitHousing(vertices, b0, t1, b1, color);
			EmitHousing(vertices, Vector3.Zero with { Y = halfHeight }, t0, t1, color);
			EmitHousing(vertices, Vector3.Zero with { Y = -halfHeight }, b1, b0, color);
		}

		return vertices.ToArray();
	}

	private static void EmitHousing(List<MeshVertex> vertices, Vector3 a, Vector3 b, Vector3 c, Vector3 color) {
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

	private static MeshVertex Thicken(MeshVertex vertex, Vector3 normal) {
		var position = vertex.Position + normal * 0.016f;
		return vertex with { Position = position, FaceCenter = position };
	}

	private static MeshVertex Mid(MeshVertex a, MeshVertex b, Vector3 normal) {
		var position = (a.Position + b.Position) * 0.5f;
		var uv = (a.UV + b.UV) * 0.5f;
		return new MeshVertex(position, normal, (a.Color + b.Color) * 0.5f, uv, a.Textured > 0.5f && b.Textured > 0.5f,
			faceNormal: normal, faceCenter: position);
	}

	private static MeshVertex Bevel(MeshVertex vertex, Vector3 normal) {
		var position = vertex.Position + normal * 0.006f;
		return vertex with { Position = position, FaceCenter = position };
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
