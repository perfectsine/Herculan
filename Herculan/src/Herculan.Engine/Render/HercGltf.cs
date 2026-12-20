using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Herculan.Engine.Gl;

namespace Herculan.Engine.Render;

/// <summary>
/// The glTF contract a remeshed HERC is authored and loaded against: one mesh per posed node and
/// damage cell, vertices in that node's own space, metres, Y-up, after
/// <see cref="WorldScale.DtsToRender"/>.
///
/// <para>Node extras carry <c>transformId</c>, and when the piece is damage-gated,
/// <c>cellSequence</c> and <c>cellFrame</c>. Empty nodes named <c>camera_part_N</c> and
/// <c>hardpoint_N</c> mark the retail camera bone and each visible <c>.GL</c> mount. This is
/// HERCULAN's own format, not a retail file.</para>
/// </summary>
public static class HercGltf {
	/// <summary>The extras key of the node a mesh rides.</summary>
	public const string TransformIdKey = "transformId";

	/// <summary>Painted armor plate.</summary>
	public const int MaterialArmor = 0;

	/// <summary>Cockpit glass and sensor faces.</summary>
	public const int MaterialGlass = 1;

	/// <summary>Bare metal: joints, vents, weapon bodies.</summary>
	public const int MaterialMetal = 2;

	/// <summary>Dark rubber and recesses.</summary>
	public const int MaterialRubber = 3;

	/// <summary>The material class a glTF material name stands for.</summary>
	/// <param name="name">The material name, or null.</param>
	public static int ClassOf(string? name) => name switch {
		"glass" => MaterialGlass,
		"metal" => MaterialMetal,
		"rubber" => MaterialRubber,
		_ => MaterialArmor
	};

	/// <summary>The glTF material name of a class.</summary>
	/// <param name="materialClass">One of the <c>Material*</c> values.</param>
	public static string ClassName(int materialClass) => materialClass switch {
		MaterialGlass => "glass",
		MaterialMetal => "metal",
		MaterialRubber => "rubber",
		_ => "armor"
	};

	/// <summary>The extras key of a damage sequence, matching <see cref="CellGate.Sequence"/>.</summary>
	public const string CellSequenceKey = "cellSequence";

	/// <summary>The extras key of a damage cell, matching <see cref="CellGate.Frame"/>.</summary>
	public const string CellFrameKey = "cellFrame";

	/// <summary>The name prefix of the cockpit-eye marker.</summary>
	public const string CameraPrefix = "camera_part_";

	/// <summary>The name prefix of a visible hardpoint marker.</summary>
	public const string HardpointPrefix = "hardpoint_";

	/// <summary>
	/// Writes a glTF 2.0 document and its <c>.bin</c> beside <paramref name="gltfPath"/>.
	/// </summary>
	/// <param name="gltfPath">The <c>.gltf</c> path to write.</param>
	/// <param name="document">The meshes, nodes and markers to write.</param>
	public static void Write(string gltfPath, HercGltfDocument document) {
		string folder = Path.GetDirectoryName(Path.GetFullPath(gltfPath)) ?? ".";
		Directory.CreateDirectory(folder);
		string binName = Path.GetFileNameWithoutExtension(gltfPath) + ".bin";
		string binPath = Path.Combine(folder, binName);

		var buffer = new GltfBuffer();
		var meshes = new List<object>();
		var accessors = new List<object>();
		var views = new List<object>();
		var nodes = new List<Dictionary<string, object?>>();
		var materials = new List<object>();

		foreach (var material in document.Materials) {
			var entry = new Dictionary<string, object?> {
				["name"] = material.Name,
				["pbrMetallicRoughness"] = new Dictionary<string, object?> {
					["baseColorFactor"] = new[] { material.Color.X, material.Color.Y, material.Color.Z, 1f },
					["metallicFactor"] = material.Metallic,
					["roughnessFactor"] = material.Roughness
				}
			};
			if (material.AlbedoImage >= 0) {
				((Dictionary<string, object?>)entry["pbrMetallicRoughness"]!)["baseColorTexture"] =
					new Dictionary<string, object?> { ["index"] = material.AlbedoImage };
			}

			materials.Add(entry);
		}

		foreach (var mesh in document.Meshes) {
			int position = buffer.AddVec3(mesh.Positions, views, accessors, "VEC3", true);
			int normal = mesh.Normals.Length == mesh.Positions.Length
				? buffer.AddVec3(mesh.Normals, views, accessors, "VEC3", false)
				: -1;
			int uv = mesh.UVs.Length == mesh.Positions.Length
				? buffer.AddVec2(mesh.UVs, views, accessors)
				: -1;
			int color = mesh.Colors.Length == mesh.Positions.Length
				? buffer.AddVec3(mesh.Colors, views, accessors, "VEC3", false)
				: -1;
			int indices = buffer.AddIndices(mesh.Indices, views, accessors);

			var attributes = new Dictionary<string, int> { ["POSITION"] = position };
			if (normal >= 0) {
				attributes["NORMAL"] = normal;
			}

			if (uv >= 0) {
				attributes["TEXCOORD_0"] = uv;
			}

			if (color >= 0) {
				attributes["COLOR_0"] = color;
			}

			var primitive = new Dictionary<string, object?> {
				["attributes"] = attributes,
				["indices"] = indices,
				["mode"] = 4
			};
			if (mesh.Material >= 0) {
				primitive["material"] = mesh.Material;
			}

			meshes.Add(new Dictionary<string, object?> {
				["name"] = mesh.Name,
				["primitives"] = new[] { primitive }
			});
		}

		foreach (var node in document.Nodes) {
			var entry = new Dictionary<string, object?> { ["name"] = node.Name };
			if (node.Mesh >= 0) {
				entry["mesh"] = node.Mesh;
			}

			if (node.Children.Count > 0) {
				entry["children"] = node.Children;
			}

			if (node.Translation != Vector3.Zero) {
				entry["translation"] = new[] { node.Translation.X, node.Translation.Y, node.Translation.Z };
			}

			if (node.Extras.Count > 0) {
				entry["extras"] = node.Extras;
			}

			nodes.Add(entry);
		}

		File.WriteAllBytes(binPath, buffer.ToArray());

		var root = new Dictionary<string, object?> {
			["asset"] = new Dictionary<string, object?> { ["version"] = "2.0", ["generator"] = "HercWorks HercGltf" },
			["scene"] = 0,
			["scenes"] = new[] { new Dictionary<string, object?> { ["nodes"] = document.SceneRoots } },
			["nodes"] = nodes,
			["meshes"] = meshes,
			["accessors"] = accessors,
			["bufferViews"] = views,
			["buffers"] = new[] { new Dictionary<string, object?> { ["uri"] = binName, ["byteLength"] = buffer.Length } }
		};
		if (materials.Count > 0) {
			root["materials"] = materials;
		}

		if (document.Images.Count > 0) {
			root["images"] = document.Images.Select(uri => new Dictionary<string, object?> { ["uri"] = uri }).ToArray();
			root["textures"] = document.Images.Select((_, i) => new Dictionary<string, object?> { ["source"] = i }).ToArray();
		}

		var json = JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
		File.WriteAllText(gltfPath, json);
	}

	/// <summary>
	/// Reads a remesh glTF into posed <see cref="MeshSegment"/>s. Markers and empty nodes are
	/// skipped. Returns null when the file is missing or holds no triangles.
	/// </summary>
	/// <param name="gltfPath">The <c>.gltf</c> path.</param>
	/// <param name="loadImage">
	/// Loads a PNG named by a glTF image URI, relative to the glTF folder. Null skips textures and
	/// draws vertex colours.
	/// </param>
	public static HercGltfLoad? Load(string gltfPath,
			Func<string, (byte[] Rgba, int Width, int Height)?>? loadImage = null) {
		if (!File.Exists(gltfPath)) {
			return null;
		}

		using var json = JsonDocument.Parse(File.ReadAllBytes(gltfPath));
		var root = json.RootElement;
		string folder = Path.GetDirectoryName(Path.GetFullPath(gltfPath)) ?? ".";
		var buffers = ReadBuffers(root, folder);
		if (buffers.Count == 0) {
			return null;
		}

		var views = root.GetProperty("bufferViews");
		var accessors = root.GetProperty("accessors");
		var meshes = root.TryGetProperty("meshes", out var meshArray) ? meshArray : default;
		var nodes = root.TryGetProperty("nodes", out var nodeArray) ? nodeArray : default;
		if (nodes.ValueKind != JsonValueKind.Array) {
			return null;
		}

		TextureAtlas? atlas = null;
		if (loadImage != null && root.TryGetProperty("images", out var images) && images.GetArrayLength() > 0) {
			string? uri = images[0].TryGetProperty("uri", out var uriElement) ? uriElement.GetString() : null;
			if (uri != null && loadImage(Path.Combine(folder, uri)) is { } image) {
				atlas = TextureAtlas.FromRgba(image.Rgba, image.Width, image.Height);
			}
		}

		var materials = ReadMaterials(root);
		var segments = new List<MeshSegment>();
		var restVertices = new List<MeshVertex>();
		var parents = ParentMap(nodes);

		for (int i = 0; i < nodes.GetArrayLength(); i++) {
			var node = nodes[i];
			if (!node.TryGetProperty("mesh", out var meshIndexElement)) {
				continue;
			}

			int meshIndex = meshIndexElement.GetInt32();
			if (meshes.ValueKind != JsonValueKind.Array || meshIndex < 0 || meshIndex >= meshes.GetArrayLength()) {
				continue;
			}

			int transformId = ExtraInt(node, TransformIdKey) ?? TransformIdFromName(node);
			var gate = GateOf(node);
			var built = BuildMesh(meshes[meshIndex], accessors, views, buffers, materials, atlas != null);
			if (built.Vertices.Length == 0) {
				continue;
			}

			segments.Add(new MeshSegment(transformId, gate, built.Vertices, built.TriangleVertexCount));
			var rest = RestMatrix(nodes, parents, i);
			foreach (var vertex in built.Vertices.AsSpan(0, built.TriangleVertexCount)) {
				restVertices.Add(vertex with { Position = Vector3.Transform(vertex.Position, rest) });
			}
		}

		if (segments.Count == 0) {
			return null;
		}

		var flat = restVertices.ToArray();
		return new HercGltfLoad(segments.ToArray(), atlas, flat, flat.Length);
	}

	/// <summary>The mesh name a segment is written under.</summary>
	/// <param name="transformId">The node.</param>
	/// <param name="gate">The damage cell.</param>
	public static string MeshName(int transformId, CellGate gate) =>
		gate.IsGated
			? string.Create(CultureInfo.InvariantCulture, $"t{transformId}_s{gate.Sequence}_f{gate.Frame}")
			: string.Create(CultureInfo.InvariantCulture, $"t{transformId}");

	private static MeshBuild BuildMesh(JsonElement mesh, JsonElement accessors, JsonElement views,
			IReadOnlyList<byte[]> buffers, IReadOnlyList<GltfMaterial> materials, bool texturedAtlas) {
		if (!mesh.TryGetProperty("primitives", out var primitives) || primitives.GetArrayLength() == 0) {
			return MeshBuild.Empty;
		}

		var vertices = new List<MeshVertex>();
		foreach (var primitive in primitives.EnumerateArray()) {
			if (primitive.TryGetProperty("mode", out var mode) && mode.GetInt32() != 4) {
				continue;
			}

			var attributes = primitive.GetProperty("attributes");
			var positions = ReadVec3(accessors, views, buffers, attributes.GetProperty("POSITION").GetInt32());
			var normals = attributes.TryGetProperty("NORMAL", out var normalIndex)
				? ReadVec3(accessors, views, buffers, normalIndex.GetInt32())
				: Array.Empty<Vector3>();
			var uvs = attributes.TryGetProperty("TEXCOORD_0", out var uvIndex)
				? ReadVec2(accessors, views, buffers, uvIndex.GetInt32())
				: Array.Empty<Vector2>();
			var colors = attributes.TryGetProperty("COLOR_0", out var colorIndex)
				? ReadVec3(accessors, views, buffers, colorIndex.GetInt32())
				: Array.Empty<Vector3>();
			int[] indices = primitive.TryGetProperty("indices", out var indexAccessor)
				? ReadIndices(accessors, views, buffers, indexAccessor.GetInt32())
				: Enumerable.Range(0, positions.Length).ToArray();

			var material = primitive.TryGetProperty("material", out var materialIndex)
					&& materialIndex.GetInt32() >= 0 && materialIndex.GetInt32() < materials.Count
				? materials[materialIndex.GetInt32()]
				: GltfMaterial.Default;
			bool atlasBound = texturedAtlas && material.HasAlbedo && uvs.Length == positions.Length;
			float materialClass = material.Class;

			for (int i = 0; i + 2 < indices.Length; i += 3) {
				int ia = indices[i], ib = indices[i + 1], ic = indices[i + 2];
				if ((uint)ia >= (uint)positions.Length || (uint)ib >= (uint)positions.Length
						|| (uint)ic >= (uint)positions.Length) {
					continue;
				}

				Vector3 a = positions[ia], b = positions[ib], c = positions[ic];
				Vector3 face = Vector3.Cross(b - a, c - a);
				face = face.LengthSquared() > 1e-12f ? Vector3.Normalize(face) : Vector3.UnitY;
				Vector3 na = ia < normals.Length ? normals[ia] : face;
				Vector3 nb = ib < normals.Length ? normals[ib] : face;
				Vector3 nc = ic < normals.Length ? normals[ic] : face;
				Vector3 color = material.Color;
				if (ia < colors.Length) {
					color = colors[ia];
				}

				Vector2 ua = ia < uvs.Length ? uvs[ia] : default;
				Vector2 ub = ib < uvs.Length ? uvs[ib] : default;
				Vector2 uc = ic < uvs.Length ? uvs[ic] : default;
				bool textured = atlasBound && (ua != Vector2.Zero || ub != Vector2.Zero || uc != Vector2.Zero);
				vertices.Add(Corner(a, na, face, color, ua, textured, materialClass));
				vertices.Add(Corner(b, nb, face, ib < colors.Length ? colors[ib] : color, ub, textured,
					materialClass));
				vertices.Add(Corner(c, nc, face, ic < colors.Length ? colors[ic] : color, uc, textured,
					materialClass));
			}
		}

		return new MeshBuild(vertices.ToArray(), vertices.Count);
	}

	private static MeshVertex Corner(Vector3 position, Vector3 normal, Vector3 face, Vector3 color,
			Vector2 uv, bool textured, float materialClass) =>
		new(position, normal.LengthSquared() > 1e-12f ? Vector3.Normalize(normal) : face, color, uv, textured,
			faceNormal: face, faceCenter: position, shadeRamp: (int)materialClass);

	private static CellGate GateOf(JsonElement node) {
		int sequence = ExtraInt(node, CellSequenceKey) ?? -1;
		int frame = ExtraInt(node, CellFrameKey) ?? -1;
		if (sequence < 0 || frame < 0) {
			ParseGateFromName(node, ref sequence, ref frame);
		}

		return sequence >= 0 && frame >= 0 ? new CellGate((short)sequence, (short)frame) : CellGate.Ungated;
	}

	private static int TransformIdFromName(JsonElement node) {
		string? name = node.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
		if (name == null) {
			return -1;
		}

		if (name.StartsWith('t') && name.Length > 1) {
			int end = 1;
			while (end < name.Length && char.IsDigit(name[end])) {
				end++;
			}

			if (end > 1 && int.TryParse(name.AsSpan(1, end - 1), out int id)) {
				return id;
			}
		}

		return -1;
	}

	private static void ParseGateFromName(JsonElement node, ref int sequence, ref int frame) {
		string? name = node.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
		if (name == null) {
			return;
		}

		int s = name.IndexOf("_s", StringComparison.Ordinal);
		int f = name.IndexOf("_f", StringComparison.Ordinal);
		if (s < 0 || f < s) {
			return;
		}

		if (int.TryParse(name.AsSpan(s + 2, f - (s + 2)), out int parsedSequence)
				&& int.TryParse(name.AsSpan(f + 2), out int parsedFrame)) {
			sequence = parsedSequence;
			frame = parsedFrame;
		}
	}

	private static int? ExtraInt(JsonElement node, string key) {
		if (!node.TryGetProperty("extras", out var extras) || extras.ValueKind != JsonValueKind.Object
				|| !extras.TryGetProperty(key, out var value)) {
			return null;
		}

		return value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
	}

	private static Dictionary<int, int> ParentMap(JsonElement nodes) {
		var parents = new Dictionary<int, int>();
		for (int i = 0; i < nodes.GetArrayLength(); i++) {
			if (!nodes[i].TryGetProperty("children", out var children)) {
				continue;
			}

			foreach (var child in children.EnumerateArray()) {
				parents[child.GetInt32()] = i;
			}
		}

		return parents;
	}

	private static Matrix4x4 RestMatrix(JsonElement nodes, Dictionary<int, int> parents, int index) {
		var chain = new List<int>();
		for (int at = index, step = 0; step < 64; step++) {
			chain.Add(at);
			if (!parents.TryGetValue(at, out at)) {
				break;
			}
		}

		var matrix = Matrix4x4.Identity;
		for (int i = chain.Count - 1; i >= 0; i--) {
			matrix = NodeLocal(nodes[chain[i]]) * matrix;
		}

		return matrix;
	}

	private static Matrix4x4 NodeLocal(JsonElement node) {
		var translation = Vector3.Zero;
		if (node.TryGetProperty("translation", out var t) && t.GetArrayLength() >= 3) {
			translation = new Vector3(t[0].GetSingle(), t[1].GetSingle(), t[2].GetSingle());
		}

		var rotation = Quaternion.Identity;
		if (node.TryGetProperty("rotation", out var r) && r.GetArrayLength() >= 4) {
			rotation = new Quaternion(r[0].GetSingle(), r[1].GetSingle(), r[2].GetSingle(), r[3].GetSingle());
		}

		var scale = Vector3.One;
		if (node.TryGetProperty("scale", out var s) && s.GetArrayLength() >= 3) {
			scale = new Vector3(s[0].GetSingle(), s[1].GetSingle(), s[2].GetSingle());
		}

		return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation)
			* Matrix4x4.CreateTranslation(translation);
	}

	private static List<byte[]> ReadBuffers(JsonElement root, string folder) {
		var buffers = new List<byte[]>();
		if (!root.TryGetProperty("buffers", out var array)) {
			return buffers;
		}

		foreach (var buffer in array.EnumerateArray()) {
			if (buffer.TryGetProperty("uri", out var uriElement) && uriElement.GetString() is { } uri) {
				if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) {
					int comma = uri.IndexOf(',');
					buffers.Add(comma >= 0 ? Convert.FromBase64String(uri[(comma + 1)..]) : Array.Empty<byte>());
				} else {
					string path = Path.Combine(folder, uri);
					buffers.Add(File.Exists(path) ? File.ReadAllBytes(path) : Array.Empty<byte>());
				}
			} else {
				buffers.Add(Array.Empty<byte>());
			}
		}

		return buffers;
	}

	private static List<GltfMaterial> ReadMaterials(JsonElement root) {
		var materials = new List<GltfMaterial>();
		if (!root.TryGetProperty("materials", out var array)) {
			return materials;
		}

		foreach (var material in array.EnumerateArray()) {
			var color = new Vector3(0.55f, 0.52f, 0.42f);
			bool albedo = false;
			if (material.TryGetProperty("pbrMetallicRoughness", out var pbr)) {
				if (pbr.TryGetProperty("baseColorFactor", out var factor) && factor.GetArrayLength() >= 3) {
					color = new Vector3(factor[0].GetSingle(), factor[1].GetSingle(), factor[2].GetSingle());
				}

				albedo = pbr.TryGetProperty("baseColorTexture", out _);
			}

			string? name = material.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
			materials.Add(new GltfMaterial(color, albedo, ClassOf(name)));
		}

		return materials;
	}

	private static Vector3[] ReadVec3(JsonElement accessors, JsonElement views, IReadOnlyList<byte[]> buffers,
			int accessorIndex) {
		var values = ReadFloats(accessors, views, buffers, accessorIndex, 3);
		var result = new Vector3[values.Length / 3];
		for (int i = 0; i < result.Length; i++) {
			result[i] = new Vector3(values[i * 3], values[i * 3 + 1], values[i * 3 + 2]);
		}

		return result;
	}

	private static Vector2[] ReadVec2(JsonElement accessors, JsonElement views, IReadOnlyList<byte[]> buffers,
			int accessorIndex) {
		var values = ReadFloats(accessors, views, buffers, accessorIndex, 2);
		var result = new Vector2[values.Length / 2];
		for (int i = 0; i < result.Length; i++) {
			result[i] = new Vector2(values[i * 2], values[i * 2 + 1]);
		}

		return result;
	}

	private static float[] ReadFloats(JsonElement accessors, JsonElement views, IReadOnlyList<byte[]> buffers,
			int accessorIndex, int components) {
		var accessor = accessors[accessorIndex];
		int count = accessor.GetProperty("count").GetInt32();
		int viewIndex = accessor.GetProperty("bufferView").GetInt32();
		var view = views[viewIndex];
		int bufferIndex = view.GetProperty("buffer").GetInt32();
		int viewOffset = view.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0;
		int accessorOffset = accessor.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0;
		int stride = view.TryGetProperty("byteStride", out var st) ? st.GetInt32() : components * 4;
		var data = buffers[bufferIndex];
		var result = new float[count * components];
		int start = viewOffset + accessorOffset;
		for (int i = 0; i < count; i++) {
			int at = start + i * stride;
			for (int c = 0; c < components; c++) {
				result[i * components + c] = BitConverter.ToSingle(data, at + c * 4);
			}
		}

		return result;
	}

	private static int[] ReadIndices(JsonElement accessors, JsonElement views, IReadOnlyList<byte[]> buffers,
			int accessorIndex) {
		var accessor = accessors[accessorIndex];
		int count = accessor.GetProperty("count").GetInt32();
		int component = accessor.GetProperty("componentType").GetInt32();
		int viewIndex = accessor.GetProperty("bufferView").GetInt32();
		var view = views[viewIndex];
		int bufferIndex = view.GetProperty("buffer").GetInt32();
		int viewOffset = view.TryGetProperty("byteOffset", out var vo) ? vo.GetInt32() : 0;
		int accessorOffset = accessor.TryGetProperty("byteOffset", out var ao) ? ao.GetInt32() : 0;
		var data = buffers[bufferIndex];
		int start = viewOffset + accessorOffset;
		var result = new int[count];
		for (int i = 0; i < count; i++) {
			result[i] = component switch {
				5121 => data[start + i],
				5123 => BitConverter.ToUInt16(data, start + i * 2),
				5125 => (int)BitConverter.ToUInt32(data, start + i * 4),
				_ => 0
			};
		}

		return result;
	}

	private readonly record struct GltfMaterial(Vector3 Color, bool HasAlbedo, int Class) {
		public static GltfMaterial Default { get; } = new(new Vector3(0.55f, 0.52f, 0.42f), false, MaterialArmor);
	}

	private sealed class GltfBuffer {
		private readonly MemoryStream _stream = new();

		public int Length => (int)_stream.Length;

		public byte[] ToArray() => _stream.ToArray();

		public int AddVec3(Vector3[] values, List<object> views, List<object> accessors, string type, bool minMax) {
			Align();
			int offset = Length;
			float minX = float.PositiveInfinity, minY = float.PositiveInfinity, minZ = float.PositiveInfinity;
			float maxX = float.NegativeInfinity, maxY = float.NegativeInfinity, maxZ = float.NegativeInfinity;
			foreach (var value in values) {
				Write(value.X);
				Write(value.Y);
				Write(value.Z);
				minX = Math.Min(minX, value.X);
				minY = Math.Min(minY, value.Y);
				minZ = Math.Min(minZ, value.Z);
				maxX = Math.Max(maxX, value.X);
				maxY = Math.Max(maxY, value.Y);
				maxZ = Math.Max(maxZ, value.Z);
			}

			int view = views.Count;
			views.Add(new Dictionary<string, object?> {
				["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = values.Length * 12, ["target"] = 34962
			});
			var accessor = new Dictionary<string, object?> {
				["bufferView"] = view, ["componentType"] = 5126, ["count"] = values.Length, ["type"] = type
			};
			if (minMax && values.Length > 0) {
				accessor["min"] = new[] { minX, minY, minZ };
				accessor["max"] = new[] { maxX, maxY, maxZ };
			}

			accessors.Add(accessor);
			return accessors.Count - 1;
		}

		public int AddVec2(Vector2[] values, List<object> views, List<object> accessors) {
			Align();
			int offset = Length;
			foreach (var value in values) {
				Write(value.X);
				Write(value.Y);
			}

			int view = views.Count;
			views.Add(new Dictionary<string, object?> {
				["buffer"] = 0, ["byteOffset"] = offset, ["byteLength"] = values.Length * 8, ["target"] = 34962
			});
			accessors.Add(new Dictionary<string, object?> {
				["bufferView"] = view, ["componentType"] = 5126, ["count"] = values.Length, ["type"] = "VEC2"
			});
			return accessors.Count - 1;
		}

		public int AddIndices(int[] indices, List<object> views, List<object> accessors) {
			Align();
			int offset = Length;
			bool wide = indices.Any(i => i > ushort.MaxValue);
			foreach (int index in indices) {
				if (wide) {
					_stream.Write(BitConverter.GetBytes(index));
				} else {
					_stream.Write(BitConverter.GetBytes((ushort)index));
				}
			}

			int view = views.Count;
			views.Add(new Dictionary<string, object?> {
				["buffer"] = 0,
				["byteOffset"] = offset,
				["byteLength"] = indices.Length * (wide ? 4 : 2),
				["target"] = 34963
			});
			accessors.Add(new Dictionary<string, object?> {
				["bufferView"] = view,
				["componentType"] = wide ? 5125 : 5123,
				["count"] = indices.Length,
				["type"] = "SCALAR"
			});
			return accessors.Count - 1;
		}

		private void Align() {
			while (_stream.Length % 4 != 0) {
				_stream.WriteByte(0);
			}
		}

		private void Write(float value) => _stream.Write(BitConverter.GetBytes(value));
	}
}

/// <summary>One remesh glTF ready to write.</summary>
/// <param name="Nodes">Every node, meshes and markers.</param>
/// <param name="Meshes">The triangle meshes the nodes name.</param>
/// <param name="SceneRoots">The scene's root node indices.</param>
/// <param name="Materials">The materials the meshes name.</param>
/// <param name="Images">Albedo image URIs, relative to the glTF.</param>
public sealed record HercGltfDocument(
	IReadOnlyList<HercGltfNode> Nodes,
	IReadOnlyList<HercGltfMesh> Meshes,
	IReadOnlyList<int> SceneRoots,
	IReadOnlyList<HercGltfMaterial> Materials,
	IReadOnlyList<string> Images);

/// <summary>One glTF node: a posed transform, a mesh, a marker, or a parent of those.</summary>
/// <param name="Name">The node name.</param>
/// <param name="Mesh">The mesh index, or -1.</param>
/// <param name="Children">Child node indices.</param>
/// <param name="Translation">Local rest translation, metres, Y-up.</param>
/// <param name="Extras">Integer extras the loader reads.</param>
public sealed record HercGltfNode(
	string Name, int Mesh, IReadOnlyList<int> Children, Vector3 Translation,
	IReadOnlyDictionary<string, int> Extras);

/// <summary>One triangle mesh in a node's own space.</summary>
/// <param name="Name">The mesh name.</param>
/// <param name="Positions">Corner positions.</param>
/// <param name="Normals">Corner normals, or empty.</param>
/// <param name="UVs">Corner UVs, or empty.</param>
/// <param name="Colors">Corner colours, or empty.</param>
/// <param name="Indices">Triangle indices.</param>
/// <param name="Material">The material index, or -1.</param>
public sealed record HercGltfMesh(
	string Name, Vector3[] Positions, Vector3[] Normals, Vector2[] UVs, Vector3[] Colors, int[] Indices,
	int Material);

/// <summary>One glTF material.</summary>
/// <param name="Name">The material name.</param>
/// <param name="Color">The base colour, used when no albedo is bound.</param>
/// <param name="AlbedoImage">The albedo image index, or -1.</param>
/// <param name="Metallic">The metallic factor written into the glTF.</param>
/// <param name="Roughness">The roughness factor written into the glTF.</param>
/// <param name="Class">The <see cref="HercGltf"/> material class.</param>
public sealed record HercGltfMaterial(string Name, Vector3 Color, int AlbedoImage,
	float Metallic = 0.15f, float Roughness = 0.7f, int Class = 0);

/// <summary>A loaded remesh: posed segments, an optional RGB atlas, and the rest-pose triangles.</summary>
/// <param name="Segments">The segments, in node space.</param>
/// <param name="Atlas">The albedo atlas, or null.</param>
/// <param name="RestMesh">The rest-pose triangles, for bounds.</param>
/// <param name="TriangleVertexCount">How many of <paramref name="RestMesh"/> are triangles.</param>
public sealed record HercGltfLoad(MeshSegment[] Segments, TextureAtlas? Atlas, MeshVertex[] RestMesh,
	int TriangleVertexCount);
