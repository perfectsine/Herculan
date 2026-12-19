using HercWorks.Core.Data.File.Dyn;
using HercWorks.Core.Data.Struct;
using HercWorks.Help.Html;
using Herculan.Engine.Render;
using Herculan.Es2.Render;
using Herculan.Es2.Settings;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Enhanced terrain keeps the vanilla atlas UVs, enlarges a frame without changing a flat colour,
/// and reads a replacement PNG when one is present. The tweak itself defaults off.
/// </summary>
public sealed class EnhancedTerrainTests : IDisposable {
	private readonly string _folder = Directory.CreateTempSubdirectory("herculan-enhanced-terrain-").FullName;

	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Fact]
	public void TheTweakDefaultsOff() {
		Assert.False(Es2TweakSettingDefinitions.EnhancedTerrain.DefaultValue);
	}

	[Fact]
	public void MatchingLayoutKeepsTheVanillaUvs() {
		var vanilla = SolidAtlas(8, 8, 40, 80, 120);
		var frames = new byte[]?[vanilla.FrameCount];
		for (int i = 0; i < vanilla.FrameCount; i++) {
			var size = vanilla.FrameSize(i);
			if (size.Width <= 0 || size.Height <= 0) {
				continue;
			}

			frames[i] = Solid(size.Width * 4, size.Height * 4, 40, 80, 120);
		}

		var enhanced = TextureAtlas.BuildMatchingLayout(vanilla, frames, 4);
		Assert.NotNull(enhanced);
		Assert.Equal(vanilla.Width * 4, enhanced.Width);
		Assert.Equal(vanilla.Height * 4, enhanced.Height);
		Assert.Equal(vanilla.Frame(0), enhanced.Frame(0));
	}

	[Fact]
	public void UpscaleWrapKeepsAFlatColour() {
		var source = Solid(8, 8, 12, 34, 56);
		var enlarged = EnhancedTerrain.UpscaleWrap(source, 8, 8, 32, 32);
		for (int i = 0; i < 32 * 32; i++) {
			Assert.Equal(12, enlarged[i * 4]);
			Assert.Equal(34, enlarged[i * 4 + 1]);
			Assert.Equal(56, enlarged[i * 4 + 2]);
			Assert.Equal(255, enlarged[i * 4 + 3]);
		}
	}

	[Fact]
	public void AReplacementPngIsUsedWhenPresent() {
		var vanilla = SolidAtlas(8, 8, 10, 20, 30);
		string bank = Path.Combine(_folder, "ENHANCED", "terrain", "TEST");
		Directory.CreateDirectory(bank);

		var rgb = new byte[16 * 16 * 3];
		for (int i = 0; i < 16 * 16; i++) {
			rgb[i * 3] = 200;
			rgb[i * 3 + 1] = 10;
			rgb[i * 3 + 2] = 10;
		}

		File.WriteAllBytes(Path.Combine(bank, "00.png"), PngEncoder.Encode(16, 16, rgb));

		var enhanced = EnhancedTerrain.Build(_folder, "TEST", vanilla);
		Assert.NotNull(enhanced);
		Assert.Equal(vanilla.Frame(0), enhanced.Frame(0));

		var slot = enhanced.FramePlacement(0);
		Assert.NotNull(slot);
		int at = (slot.Value.Y * enhanced.Width + slot.Value.X) * 4;
		Assert.Equal(200, enhanced.Pixels[at]);
		Assert.Equal(10, enhanced.Pixels[at + 1]);
		Assert.Equal(10, enhanced.Pixels[at + 2]);
	}

	[Fact]
	public void WithoutAReplacementTheOriginalIsEnlarged() {
		var vanilla = SolidAtlas(8, 8, 10, 20, 30);
		var enhanced = EnhancedTerrain.Build(_folder, "TEST", vanilla);
		Assert.NotNull(enhanced);
		Assert.Equal(vanilla.Width * EnhancedTerrain.DefaultScale, enhanced.Width);

		var slot = enhanced.FramePlacement(0);
		Assert.NotNull(slot);
		int at = (slot.Value.Y * enhanced.Width + slot.Value.X) * 4;
		Assert.Equal(10, enhanced.Pixels[at]);
		Assert.Equal(20, enhanced.Pixels[at + 1]);
		Assert.Equal(30, enhanced.Pixels[at + 2]);
	}

	private static TextureAtlas SolidAtlas(int width, int height, byte r, byte g, byte b) {
		var palette = new DynamixPalette();
		var entry = new ColorBytes(r, g, b, 255);
		entry.SetColor(RgbaColor.FromArgb(r, g, b));
		palette.Colors[1] = entry;

		var indices = new byte[width * height];
		Array.Fill(indices, (byte)1);

		var bank = new DynamixBitmapArray {
			FrameCount = 1,
			Images = [
				new DynamixBitmap {
					Rows = (short)height,
					Cols = (short)width,
					ImageData = indices,
				},
			],
		};

		return TextureAtlas.Build(bank, palette)
			?? throw new InvalidOperationException("The synthetic atlas did not pack.");
	}

	private static byte[] Solid(int width, int height, byte r, byte g, byte b) {
		var pixels = new byte[width * height * 4];
		for (int i = 0; i < width * height; i++) {
			pixels[i * 4] = r;
			pixels[i * 4 + 1] = g;
			pixels[i * 4 + 2] = b;
			pixels[i * 4 + 3] = 255;
		}

		return pixels;
	}
}
