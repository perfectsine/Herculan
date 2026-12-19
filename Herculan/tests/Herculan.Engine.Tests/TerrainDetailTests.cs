using Herculan.Es2.Settings;
using Herculan.Es2.Terrain;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Terrain distance keeps retail's 6/10/14 cell radii by default, and the extended tweak raises
/// each of them by half.
/// </summary>
public sealed class TerrainDetailTests {
	[Fact]
	public void TheTweakDefaultsOff() {
		Assert.False(Es2TweakSettingDefinitions.ExtendedTerrainDistance.DefaultValue);
	}

	[Theory]
	[InlineData(0, 14, 6)]
	[InlineData(1, 14, 10)]
	[InlineData(2, 14, 14)]
	[InlineData(2, 15, 7)]
	public void RetailRadiiStayVanilla(int level, int cellSizeShift, int expected) {
		Assert.Equal(expected, TerrainDetail.RadiusFor(level, cellSizeShift));
	}

	[Theory]
	[InlineData(0, 14, 9)]
	[InlineData(1, 14, 15)]
	[InlineData(2, 14, 21)]
	[InlineData(2, 15, 10)]
	public void ExtendedRadiiAreHalfAgain(int level, int cellSizeShift, int expected) {
		Assert.Equal(expected, TerrainDetail.RadiusFor(level, cellSizeShift, extended: true));
	}
}
