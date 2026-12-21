using System.Numerics;
using System.Text.Json;
using HercWorks.Help.Html;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Checks a remesh glTF against the retail reference it was authored from: the same posed nodes
/// and damage cells, the same camera and hardpoint markers, a readable albedo, no leftover
/// fallback-grey armor, and no joint collar whose node origin sits off that node's mesh. This
/// is HERCULAN's own path, not a retail feature.
/// </summary>
public static class HercRemeshContract {
	/// <summary>
	/// The failures that keep <paramref name="remeshGltf"/> from being installed, or an empty list
	/// when the remesh matches <paramref name="referenceGltf"/>.
	/// </summary>
	/// <param name="referenceGltf">The exported chassis reference.</param>
	/// <param name="remeshGltf">The authored remesh.</param>
	public static IReadOnlyList<string> Check(string referenceGltf, string remeshGltf) {
		var failures = new List<string>();
		var reference = HercGltf.Load(referenceGltf, DecodePng);
		var remesh = HercGltf.Load(remeshGltf, DecodePng);
		if (reference == null) {
			failures.Add($"Could not read the reference {referenceGltf}.");
			return failures;
		}

		if (remesh == null) {
			failures.Add($"Could not read the remesh {remeshGltf}.");
			return failures;
		}

		if (remesh.Atlas == null) {
			failures.Add("The remesh has no albedo atlas.");
		}

		var referenceKeys = Keys(reference.Segments);
		var remeshKeys = Keys(remesh.Segments);
		foreach (var key in referenceKeys) {
			if (!remeshKeys.Contains(key)) {
				failures.Add($"The remesh is missing node {key.TransformId} cell {key.Sequence}/{key.Frame}.");
			}
		}

		var referenceNames = MarkerNames(referenceGltf);
		var remeshNames = MarkerNames(remeshGltf);
		foreach (string name in referenceNames) {
			if (!remeshNames.Contains(name)) {
				failures.Add($"The remesh is missing marker {name}.");
			}
		}

		if (remesh.Segments.SelectMany(segment => segment.Vertices).Any(vertex =>
				vertex.Textured < 0.5f && vertex.ShadeRamp == HercGltf.MaterialArmor
					&& vertex.Color.X > 0.7f && vertex.Color.Y > 0.7f)) {
			failures.Add("The remesh still carries fallback-grey untextured armor.");
		}

		var (_, referenceMax) = DtsMeshBuilder.Bounds(reference.RestMesh);
		var (_, remeshMax) = DtsMeshBuilder.Bounds(remesh.RestMesh);
		if (referenceMax.Y > 0.2f
				&& (remeshMax.Y < referenceMax.Y * 0.7f || remeshMax.Y > referenceMax.Y * 1.4f)) {
			failures.Add($"The remesh height {remeshMax.Y:0.###} is outside the reference band.");
		}

		foreach (var group in remesh.Segments.GroupBy(segment => segment.TransformId)) {
			var collars = group.Where(IsJointCollar).ToArray();
			if (collars.Length == 0) {
				continue;
			}

			var body = group.Where(segment => !IsJointCollar(segment)
					&& segment.TriangleVertexCount >= 3
					&& (!segment.Gate.IsGated || segment.Gate.Frame == 0))
				.ToArray();
			if (body.Length > 0 && !CollarOriginMeetsMesh(body)) {
				failures.Add($"Node {group.Key} carries a joint collar whose origin sits off that node's mesh.");
			}
		}

		return failures;
	}

	/// <summary>
	/// How far a node origin may sit outside that node's intact mesh and still take a collar.
	/// A limb pivot can lie a few centimetres past the armor; a pelvis or torso origin stored
	/// at the shape root sits metres away, and a collar there floats in empty space.
	/// </summary>
	public const float CollarOriginSlack = 0.5f;

	/// <summary>
	/// True when the local origin of <paramref name="intactBody"/> lies inside that mesh, or
	/// within <see cref="CollarOriginSlack"/> of it.
	/// </summary>
	/// <param name="intactBody">The intact segments of one node, in that node's own space.</param>
	public static bool CollarOriginMeetsMesh(IReadOnlyList<MeshSegment> intactBody) {
		var min = new Vector3(float.MaxValue);
		var max = new Vector3(float.MinValue);
		bool any = false;
		foreach (var segment in intactBody) {
			int count = Math.Min(segment.TriangleVertexCount, segment.Vertices.Length);
			for (int i = 0; i < count; i++) {
				min = Vector3.Min(min, segment.Vertices[i].Position);
				max = Vector3.Max(max, segment.Vertices[i].Position);
				any = true;
			}
		}

		if (!any) {
			return false;
		}

		float dx = min.X > 0f ? min.X : max.X < 0f ? -max.X : 0f;
		float dy = min.Y > 0f ? min.Y : max.Y < 0f ? -max.Y : 0f;
		float dz = min.Z > 0f ? min.Z : max.Z < 0f ? -max.Z : 0f;
		return MathF.Sqrt(dx * dx + dy * dy + dz * dz) <= CollarOriginSlack;
	}

	private static bool IsJointCollar(MeshSegment segment) {
		if (segment.TriangleVertexCount < 36) {
			return false;
		}

		int count = Math.Min(segment.TriangleVertexCount, segment.Vertices.Length);
		for (int i = 0; i < count; i++) {
			var vertex = segment.Vertices[i];
			if (vertex.ShadeRamp != HercGltf.MaterialMetal || vertex.Textured > 0.5f
					|| vertex.Position.Length() > 0.45f) {
				return false;
			}
		}

		return count > 0;
	}

	private static HashSet<(int TransformId, short Sequence, short Frame)> Keys(MeshSegment[] segments) =>
		segments.Where(segment => segment.TriangleVertexCount >= 3)
			.Select(segment => (segment.TransformId, segment.Gate.Sequence, segment.Gate.Frame))
			.ToHashSet();

	private static HashSet<string> MarkerNames(string gltfPath) {
		using var json = JsonDocument.Parse(File.ReadAllBytes(gltfPath));
		return json.RootElement.GetProperty("nodes").EnumerateArray()
			.Select(node => node.TryGetProperty("name", out var name) ? name.GetString() : null)
			.Where(name => name != null && (name.StartsWith(HercGltf.CameraPrefix, StringComparison.Ordinal)
				|| name.StartsWith(HercGltf.HardpointPrefix, StringComparison.Ordinal)
				|| name.StartsWith("node_", StringComparison.Ordinal)))
			.Cast<string>()
			.ToHashSet(StringComparer.Ordinal);
	}

	private static (byte[] Rgba, int Width, int Height)? DecodePng(string path) {
		if (!File.Exists(path)) {
			return null;
		}

		return PngDecoder.Decode(File.ReadAllBytes(path), EnhancedHercs.MaxAlbedoSide, out _) is { } image
			? (image.Rgba, image.Width, image.Height)
			: null;
	}
}
