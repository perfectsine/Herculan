using Herculan.Engine.Numerics;
using Herculan.Es2.Install;
using Herculan.Es2.Render;
using Herculan.Es2.Settings;
using Herculan.Es2.Terrain;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Flora scatter is deterministic, skips pads and the Moon, gathers into patches, and stays off
/// unless the tweak is on.
/// </summary>
public sealed class TerrainFloraTests {
	[Fact]
	public void TheTweakDefaultsOff() {
		Assert.False(Es2TweakSettingDefinitions.TerrainFlora.DefaultValue);
	}

	[Fact]
	public void TheSameZoneScattersTheSamePlants() {
		var grid = FlatGrid(widthShift: 6);
		var first = TerrainFlora.Scatter(grid, 0, "urban", 15, NoKeepOut, null);
		var second = TerrainFlora.Scatter(grid, 0, "urban", 15, NoKeepOut, null);
		Assert.NotEmpty(first.Plants);
		Assert.Equal(first.Plants, second.Plants);
	}

	[Fact]
	public void TheMoonGrowsNothing() {
		var field = TerrainFlora.Scatter(FlatGrid(), 4, "moon", 1, NoKeepOut, null);
		Assert.Empty(field.Plants);
		Assert.Empty(field.Batches);
	}

	[Fact]
	public void PadsAndRoadsStayClear() {
		var flags = new byte[1 << 12];
		flags[0] = 2 << 2;
		var grid = FlatGrid(flags, widthShift: 6);
		var field = TerrainFlora.Scatter(grid, 0, "urban", 15, NoKeepOut, null);
		Assert.DoesNotContain(field.Plants, plant => plant.CellX == 0 && plant.CellY == 0);
		Assert.Contains(field.Plants, plant => plant.CellX != 0 || plant.CellY != 0);
	}

	[Fact]
	public void PlantsGatherIntoPatches() {
		var grid = FlatGrid(widthShift: 6);
		var field = TerrainFlora.Scatter(grid, 0, "urban", 15, NoKeepOut, null);
		var occupied = field.Plants.Select(plant => (plant.CellX, plant.CellY)).ToHashSet();
		int openCells = grid.Width * grid.Height;
		Assert.NotEmpty(occupied);
		Assert.True(occupied.Count < openCells);

		int clustered = 0;
		foreach (var cell in occupied) {
			if (occupied.Contains((cell.CellX + 1, cell.CellY)) || occupied.Contains((cell.CellX, cell.CellY + 1))) {
				clustered++;
			}
		}

		Assert.True(clustered * 2 >= occupied.Count);
	}

	[Fact]
	public void AnUrbanZoneDoesNotCarpetEveryCell() {
		var grid = FlatGrid(widthShift: 8);
		var field = TerrainFlora.Scatter(grid, 0, "urban", 123, NoKeepOut, null);
		int openCells = grid.Width * grid.Height;
		Assert.NotEmpty(field.Plants);
		Assert.True(field.Batches.Count * 4 < openCells);
		Assert.True(field.Plants.Count < openCells);
		Assert.All(field.Batches, batch => Assert.True(batch.Mesh.Length <= 3 * 12));
	}

	[Fact]
	public void CampaignUrbanZoneStaysSparse() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		var content = GameInstall.MountSimulator(install);
		var grid = TerrainZoneLoader.Load(content, 123, TerrainMaterialTable.Load(content), new SimRandom());
		var field = TerrainFlora.Scatter(grid, 0, "urban", 123, NoKeepOut, install);
		Assert.NotEmpty(field.Plants);
		Assert.True(field.Batches.Count * 4 < grid.Width * grid.Height);
		Assert.True(field.Plants.Count < grid.Width * grid.Height);
	}

	[Fact]
	public void AStructureKeepsItsFootprintClear() {
		var grid = FlatGrid(widthShift: 6);
		var open = TerrainFlora.Scatter(grid, 0, "urban", 15, NoKeepOut, null);
		Assert.NotEmpty(open.Plants);
		var plant = open.Plants[0];
		var kept = TerrainFlora.Scatter(grid, 0, "urban", 15, [(plant.X, plant.Y, 2000)], null);
		Assert.True(kept.Plants.Count < open.Plants.Count);
		Assert.DoesNotContain(kept.Plants, other => {
			long dx = other.X - plant.X;
			long dy = other.Y - plant.Y;
			return dx * dx + dy * dy <= 2000L * 2000L;
		});
	}

	private static readonly (int X, int Y, int Radius)[] NoKeepOut = [];

	private static HeightGrid FlatGrid(byte[]? cellFlags = null, int widthShift = 2) {
		int cellCount = 1 << (widthShift * 2);
		var heights = new byte[cellCount];
		Array.Fill(heights, (byte)40);
		return new HeightGrid(widthShift, widthShift, 12, 16, 10, heights, cellFlags ?? new byte[cellCount]);
	}
}
