using System.Numerics;
using Herculan.Engine.Gl;
using Herculan.Engine.Render;
using Herculan.Es2.Scene;

namespace Herculan.Es2.Render;

/// <summary>
/// Draws a fitted <c>MECHWPNS</c> gun with the remesh lighting: the retail <c>WPNTEX</c> stamps
/// stay, each plate subdivides once, and the surface is classed as metal. This is HERCULAN's own
/// path, used only while the enhanced-HERCs tweak is on.
/// </summary>
public static class EnhancedWeapons {
	/// <summary>
	/// The remesh of <paramref name="model"/>, or <paramref name="model"/> when it has no triangles.
	/// </summary>
	/// <param name="model">The retail weapon cell.</param>
	public static SceneModel Enhance(SceneModel model) {
		var mesh = Subdivide(model.Mesh, model.TriangleVertexCount);
		var cells = model.Cells.Select(cell => cell with {
			Vertices = Subdivide(cell.Vertices, cell.TriangleVertexCount),
			TriangleVertexCount = SubdividedCount(cell.TriangleVertexCount),
			PointVertexCount = 0,
			StandaloneLineVertexCount = 0
		}).ToArray();
		return model with {
			Key = model.Key + "+enhanced",
			Mesh = mesh,
			TriangleVertexCount = SubdividedCount(model.TriangleVertexCount),
			PointVertexCount = 0,
			Cells = cells,
			EnhancedMesh = true
		};
	}

	private static int SubdividedCount(int triangleVertexCount) =>
		triangleVertexCount < 3 ? 0 : triangleVertexCount / 3 * 12;

	private static MeshVertex[] Subdivide(MeshVertex[] vertices, int triangleVertexCount) {
		if (triangleVertexCount < 3) {
			return [];
		}

		var built = new List<MeshVertex>(SubdividedCount(triangleVertexCount));
		for (int i = 0; i + 2 < triangleVertexCount; i += 3) {
			var a = PlainUv(vertices[i]);
			var b = PlainUv(vertices[i + 1]);
			var c = PlainUv(vertices[i + 2]);
			Vector3 n = FaceNormal(a.Position, b.Position, c.Position);
			var ab = Mid(a, b, n);
			var bc = Mid(b, c, n);
			var ca = Mid(c, a, n);
			Emit(built, a, ab, ca, n);
			Emit(built, ab, b, bc, n);
			Emit(built, ca, bc, c, n);
			Emit(built, ab, bc, ca, n);
		}

		return built.ToArray();
	}

	private static MeshVertex PlainUv(MeshVertex vertex) =>
		vertex.UvWeight > 0f
			? vertex with { UV = vertex.UV / vertex.UvWeight, UvWeight = 0f }
			: vertex;

	private static MeshVertex Mid(MeshVertex a, MeshVertex b, Vector3 normal) {
		var position = (a.Position + b.Position) * 0.5f;
		return new MeshVertex(position, normal, (a.Color + b.Color) * 0.5f, (a.UV + b.UV) * 0.5f,
			a.Textured > 0.5f && b.Textured > 0.5f, faceNormal: normal, faceCenter: position,
			shadeRamp: HercGltf.MaterialMetal);
	}

	private static void Emit(List<MeshVertex> vertices, MeshVertex a, MeshVertex b, MeshVertex c, Vector3 normal) {
		var center = (a.Position + b.Position + c.Position) / 3f;
		vertices.Add(Metal(a, normal, center));
		vertices.Add(Metal(b, normal, center));
		vertices.Add(Metal(c, normal, center));
	}

	private static MeshVertex Metal(MeshVertex vertex, Vector3 normal, Vector3 center) =>
		vertex with {
			Normal = normal,
			FaceNormal = normal,
			FaceCenter = center,
			ShadeRamp = HercGltf.MaterialMetal,
			Unlit = 0f,
			SolidPaletteIndex = -1,
			OutlineFillRamp = -1
		};

	private static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c) {
		var n = Vector3.Cross(b - a, c - a);
		return n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
	}
}
