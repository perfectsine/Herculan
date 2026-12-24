using Herculan.Engine.Settings;
using Herculan.Es2.Settings;
using Herculan.Es2.Sim;
using Herculan.Es2.Sim.Ai;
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

	[Theory]
	[InlineData(50000, false, 50000)]
	[InlineData(80000, false, 80000)]
	[InlineData(100000, false, 100000)]
	[InlineData(50000, true, 75000)]
	[InlineData(80000, true, 120000)]
	[InlineData(100000, true, 150000)]
	[InlineData(200000, true, 300000)]
	public void ExtendedRangesAreHalfAgain(int retail, bool extended, int expected) {
		Assert.Equal(expected, TerrainDetail.ScaleRange(retail, extended));
	}

	[Fact]
	public void MissingTweaksKeepRetailRanges() {
		Assert.False(TerrainDetail.Extended(null));
		Assert.Equal(80000, Detection.Scale((TweakSettings?)null, 80000));
	}

	[Fact]
	public void TheTweakRaisesSensorRanges() {
		var tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		Assert.Equal(80000, Detection.Scale(tweaks, Detection.EngagementRange + 30000));

		tweaks.SetSettingValue(Es2TweakSettingDefinitions.ExtendedTerrainDistance, true);
		Assert.True(TerrainDetail.Extended(tweaks));
		Assert.Equal(75000, Detection.Scale(tweaks, Detection.EngagementRange));
		Assert.Equal(120000, Detection.Scale(tweaks, 80000));
		Assert.Equal(150000, Detection.Scale(tweaks, AiTargeting.OrdinaryRange));
	}

	[Fact]
	public void OverrideWinsOverTheLocalTweak() {
		var tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		tweaks.SetSettingValue(Es2TweakSettingDefinitions.ExtendedTerrainDistance, true);
		try {
			TerrainDetail.ExtendedOverride = false;
			Assert.False(TerrainDetail.Extended(tweaks));
			Assert.Equal(80000, Detection.Scale(tweaks, 80000));

			TerrainDetail.ExtendedOverride = true;
			tweaks.SetSettingValue(Es2TweakSettingDefinitions.ExtendedTerrainDistance, false);
			Assert.True(TerrainDetail.Extended(tweaks));
			Assert.Equal(120000, Detection.Scale(tweaks, 80000));
		} finally {
			TerrainDetail.ExtendedOverride = null;
		}
	}
}
