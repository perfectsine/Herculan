using Herculan.Engine.Gl;
using Herculan.Es2.Terrain;

namespace Herculan.Es2.Render;

/// <summary>
/// Submits only the terrain cells inside a view's visible-region bounds. The mesh stays the whole
/// zone; the index list is rebuilt when those bounds change. This engine's own cull: retail paints
/// the walk's cells one at a time.
/// </summary>
static class TerrainClip {
	private static uint[] _indices = Array.Empty<uint>();
	private static HeightGrid? _grid;
	private static int _minX, _minY, _maxX, _maxY;
	private static GpuMesh? _mesh;

	/// <summary>Uploads the index list for <paramref name="region"/> onto <paramref name="mesh"/>.</summary>
	public static void Apply(GpuMesh mesh, HeightGrid grid, TerrainVisibleRegion region) {
		int quadsX = grid.Width - 1;
		int quadsY = grid.Height - 1;
		if (quadsX <= 0 || quadsY <= 0) {
			mesh.ClearTriangleIndices();
			return;
		}

		int minX = Math.Clamp(region.MinCellX, 0, quadsX - 1);
		int minY = Math.Clamp(region.MinCellY, 0, quadsY - 1);
		int maxX = Math.Clamp(region.MaxCellX, 0, quadsX - 1);
		int maxY = Math.Clamp(region.MaxCellY, 0, quadsY - 1);
		if (region.MinCellX > region.MaxCellX || region.MinCellY > region.MaxCellY || minX > maxX || minY > maxY) {
			mesh.SetTriangleIndices(ReadOnlySpan<uint>.Empty);
			_mesh = mesh;
			_grid = grid;
			_minX = minX;
			_minY = minY;
			_maxX = maxX;
			_maxY = maxY;
			return;
		}

		if (ReferenceEquals(mesh, _mesh) && ReferenceEquals(grid, _grid)
				&& minX == _minX && minY == _minY && maxX == _maxX && maxY == _maxY) {
			return;
		}

		int cells = (maxX - minX + 1) * (maxY - minY + 1);
		int count = cells * TerrainMeshBuilder.VerticesPerCell;
		if (_indices.Length < count) {
			_indices = new uint[count];
		}

		int at = 0;
		for (int cellY = minY; cellY <= maxY; cellY++) {
			for (int cellX = minX; cellX <= maxX; cellX++) {
				uint first = (uint)((cellY * quadsX + cellX) * TerrainMeshBuilder.VerticesPerCell);
				_indices[at++] = first;
				_indices[at++] = first + 1;
				_indices[at++] = first + 2;
				_indices[at++] = first + 3;
				_indices[at++] = first + 4;
				_indices[at++] = first + 5;
			}
		}

		mesh.SetTriangleIndices(_indices.AsSpan(0, count));
		_mesh = mesh;
		_grid = grid;
		_minX = minX;
		_minY = minY;
		_maxX = maxX;
		_maxY = maxY;
	}
}
