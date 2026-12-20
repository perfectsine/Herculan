using System.Numerics;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Data.File.Dts;
using HercWorks.Core.Data.File.Dts.Anim;
using Herculan.Engine.Anim;
using Herculan.Engine.Gl;

namespace Herculan.Engine.Render;

/// <summary>
/// Writes a chassis root as a node-segmented glTF blockout: the same
/// <see cref="DtsMeshBuilder.BuildSegments"/> split the engine draws, plus camera, hardpoint and
/// damage markers. The remesh is authored against this file.
///
/// <para>Vertices are in each node's own space, metres, Y-up, matching
/// <see cref="WorldScale.DtsToRender"/>. Rest translations come from the <c>ANAnimList</c> and are
/// translation-only, as retail rest poses are. Hardpoint attachment slots are left out, as
/// <see cref="DtsMeshBuilder.AttachmentPartIds"/> leaves them out of the drawn mesh.</para>
/// </summary>
public static class DtsReferenceExport {
	/// <summary>
	/// Writes <paramref name="root"/> to <paramref name="gltfPath"/> as a rigged reference.
	/// </summary>
	/// <param name="gltfPath">The <c>.gltf</c> path to write.</param>
	/// <param name="root">The chassis root, usually root 0.</param>
	/// <param name="hardpoints">The chassis <c>.GL</c>, or null.</param>
	/// <param name="damage">The chassis <c>.DMG</c>, or null. Used only to name damage sequences.</param>
	/// <param name="cameraPartId">The type record's camera part id.</param>
	/// <param name="atlas">The texture bank. When it is given, each textured face keeps the UV
	/// rect of its <c>.DBA</c> frame, which is the art the remesh has to carry forward.</param>
	/// <param name="shading">The theater shading, when vertex colours should follow it.</param>
	public static void Write(string gltfPath, TSObject root, GunLayout? hardpoints, HercSimDamage? damage,
			short cameraPartId, TextureAtlas? atlas = null, SurfaceShading? shading = null) {
		var hidden = DtsMeshBuilder.AttachmentPartIds(hardpoints);
		var poseList = ShapeAnimation.FirstAnimList(root);
		var segments = DtsMeshBuilder.BuildSegments(root, atlas, shading, hidden, poseList);
		var animation = ShapeAnimation.FromRoot(root);

		int nodeCount = poseList?.DefaultTransforms?.Length ?? 0;
		var nodes = new List<HercGltfNode>();
		var meshes = new List<HercGltfMesh>();
		var childrenOf = new Dictionary<int, List<int>>();
		for (int i = 0; i < nodeCount; i++) {
			childrenOf[i] = new List<int>();
		}

		var transformNodes = new int[nodeCount];
		for (int id = 0; id < nodeCount; id++) {
			transformNodes[id] = nodes.Count;
			nodes.Add(new HercGltfNode($"node_{id}", -1, childrenOf[id], LocalRest(poseList, id),
				new Dictionary<string, int> { [HercGltf.TransformIdKey] = id }));
		}

		if (poseList?.Relations != null) {
			foreach (var relation in poseList.Relations) {
				int parent = relation.X;
				int child = relation.Y;
				if (child < 0 || child >= nodeCount) {
					continue;
				}

				if (parent >= 0 && parent < nodeCount) {
					childrenOf[parent].Add(transformNodes[child]);
				}
			}
		}

		var roots = new List<int>();
		var parented = new HashSet<int>();
		if (poseList?.Relations != null) {
			foreach (var relation in poseList.Relations) {
				if (relation.X >= 0) {
					parented.Add(relation.Y);
				}
			}
		}

		for (int id = 0; id < nodeCount; id++) {
			if (!parented.Contains(id)) {
				roots.Add(transformNodes[id]);
			}
		}

		foreach (var segment in segments) {
			if (segment.TriangleVertexCount < 3) {
				continue;
			}

			var mesh = MeshFromSegment(segment);
			int meshIndex = meshes.Count;
			meshes.Add(mesh);
			int nodeIndex = nodes.Count;
			var extras = new Dictionary<string, int> { [HercGltf.TransformIdKey] = segment.TransformId };
			if (segment.Gate.IsGated) {
				extras[HercGltf.CellSequenceKey] = segment.Gate.Sequence;
				extras[HercGltf.CellFrameKey] = segment.Gate.Frame;
			}

			nodes.Add(new HercGltfNode(mesh.Name, meshIndex, Array.Empty<int>(), Vector3.Zero, extras));
			if (segment.TransformId >= 0 && segment.TransformId < nodeCount) {
				childrenOf[segment.TransformId].Add(nodeIndex);
			} else {
				roots.Add(nodeIndex);
			}
		}

		if (animation?.TransformIdOfPart(cameraPartId) is int cameraNode && cameraNode >= 0
				&& cameraNode < nodeCount) {
			int marker = nodes.Count;
			nodes.Add(new HercGltfNode($"{HercGltf.CameraPrefix}{cameraPartId}", -1, Array.Empty<int>(),
				Vector3.Zero, new Dictionary<string, int> { [HercGltf.TransformIdKey] = cameraNode }));
			childrenOf[cameraNode].Add(marker);
		}

		int hardpointIndex = 0;
		foreach (var hardpoint in hardpoints?.Hardpoints ?? Array.Empty<GunLayout.HardpointEntry>()) {
			if (hardpoint.MountingCode >= GunLayout.HardpointEntry.InvisibleMounting || hardpoint.BoneId == 0) {
				continue;
			}

			int bone = animation?.TransformIdOfPart(hardpoint.BoneId) ?? -1;
			var offset = WorldScale.DtsToRender(hardpoint.Offset[0], hardpoint.Offset[1], hardpoint.Offset[2]);
			int marker = nodes.Count;
			nodes.Add(new HercGltfNode($"{HercGltf.HardpointPrefix}{hardpointIndex}", -1, Array.Empty<int>(),
				offset, new Dictionary<string, int> {
					[HercGltf.TransformIdKey] = bone,
					["boneId"] = hardpoint.BoneId
				}));
			if (bone >= 0 && bone < nodeCount) {
				childrenOf[bone].Add(marker);
			} else {
				roots.Add(marker);
			}

			hardpointIndex++;
		}

		if (damage?.ComponentData != null) {
			var named = new HashSet<int>();
			foreach (var piece in damage.ComponentData) {
				int sequence = (sbyte)((piece.DebrisFlags >> 8) & 0xff);
				if (sequence < 0 || !named.Add(sequence)) {
					continue;
				}

				int marker = nodes.Count;
				nodes.Add(new HercGltfNode($"damage_seq_{sequence}", -1, Array.Empty<int>(), Vector3.Zero,
					new Dictionary<string, int> { [HercGltf.CellSequenceKey] = sequence }));
				roots.Add(marker);
			}
		}

		// Children lists were filled after the transform nodes were constructed, so rewrite those
		// nodes with the finished child arrays.
		for (int id = 0; id < nodeCount; id++) {
			var existing = nodes[transformNodes[id]];
			nodes[transformNodes[id]] = existing with { Children = childrenOf[id].ToArray() };
		}

		HercGltf.Write(gltfPath, new HercGltfDocument(nodes, meshes, roots,
			[new HercGltfMaterial("reference", new Vector3(0.55f, 0.52f, 0.42f), -1)],
			Array.Empty<string>()));
	}

	private static HercGltfMesh MeshFromSegment(MeshSegment segment) {
		int count = segment.TriangleVertexCount;
		var positions = new Vector3[count];
		var normals = new Vector3[count];
		var uvs = new Vector2[count];
		var colors = new Vector3[count];
		var indices = new int[count];
		for (int i = 0; i < count; i++) {
			var vertex = segment.Vertices[i];
			positions[i] = vertex.Position;
			normals[i] = vertex.Normal;
			// Retail quads store premultiplied UVs and a weight. The remesh samples plain
			// coordinates, so the weight is divided out here.
			uvs[i] = vertex.UvWeight > 0f ? vertex.UV / vertex.UvWeight : vertex.UV;
			colors[i] = vertex.Color;
			indices[i] = i;
		}

		return new HercGltfMesh(HercGltf.MeshName(segment.TransformId, segment.Gate),
			positions, normals, uvs, colors, indices, 0);
	}

	private static Vector3 LocalRest(ANAnimList? list, int transformId) {
		if (list?.DefaultTransforms == null || list.Transforms == null
				|| transformId < 0 || transformId >= list.DefaultTransforms.Length) {
			return Vector3.Zero;
		}

		int index = list.DefaultTransforms[transformId];
		if (index < 0 || index >= list.Transforms.Length
				|| list.Transforms[index].Translation is not { } translation) {
			return Vector3.Zero;
		}

		return WorldScale.DtsToRender(translation.X, translation.Y, translation.Z);
	}
}
