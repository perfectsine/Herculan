using HercWorks.Core.Data.File.Dyn;
using HercWorks.Core.Io.Transform.Common;
using Herculan.Engine.Content;
using Herculan.Engine.Render;
using Herculan.Es2.Install;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Enhanced RGB surfaces light with <see cref="PaletteRampTable.RgbShadeScale"/>, which has to
/// follow the theater ramp's brightness rather than <c>shade / 255</c>.
/// </summary>
public sealed class PaletteRampRgbShadeScaleTests {
	[Fact]
	public void World0RowBrightnessMatchesTheMeasuredRamp() {
		if (Content() is not { } content
			|| ShadeRamp.Load(content, "WORLD0") is not { } ramp
			|| Palette(content, "WORLD0") is not { } palette
			|| PaletteRampTable.Build(new SurfaceShading(ramp, palette)) is not { } table) {
			return;
		}

		Assert.Equal(table.ShadeRows, table.RgbShadeScale.Length);
		Assert.InRange(table.RgbShadeScale[0], 0.30f, 0.42f);
		Assert.InRange(table.RgbShadeScale[15], 0.72f, 0.86f);
		Assert.InRange(table.RgbShadeScale[30], 1.08f, 1.22f);
		Assert.True(table.RgbShadeScale[0] > 0.2f,
			"Row 0 must stay well above black; shade/255 would light a turned-away face at 0.");
	}

	private static DynamixPalette? Palette(GameContent content, string name) =>
		content.Read("dpl", name + ".DPL") is { } bytes
			? new DynamixPaletteTransformer().Parse(bytes) as DynamixPalette
			: null;

	private static GameContent? Content() {
		string? root = GameInstall.Locate(null);
		return root != null ? GameInstall.MountSimulator(root) : null;
	}
}
