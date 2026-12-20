using System.Text.Json;
using HercWorks.Help.Html;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Checks a remesh glTF against the retail reference it was authored from: the same posed nodes
/// and damage cells, the same camera and hardpoint markers, a readable albedo, and no leftover
/// fallback-grey armor. This is HERCULAN's own path, not a retail feature.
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

		return failures;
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
