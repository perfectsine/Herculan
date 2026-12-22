using HercWorks.Core.Data.File.Dyn;
using HercWorks.Core.Data.Struct;
using HercWorks.Help.Html;
using Herculan.Engine.Render;
using Herculan.Es2.Render;
using Herculan.Es2.Settings;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Enhanced structures keep the vanilla atlas UVs, enlarge a frame without changing a flat colour,
/// keep lattice cutouts as holes, and read a replacement PNG when one is present. The tweak itself
/// defaults on.
/// </summary>
public sealed class EnhancedStructureTests : IDisposable {
	private readonly string _folder = Directory.CreateTempSubdirectory("herculan-enhanced-structures-").FullName;

	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Fact]
	public void TheTweakDefaultsOn() {
		Assert.True(Es2TweakSettingDefinitions.EnhancedStructures.DefaultValue);
	}

	[Fact]
	public void UpscaleClampKeepsAFlatColour() {
		var source = Solid(8, 8, 12, 34, 56);
		var enlarged = EnhancedStructures.UpscaleClamp(source, 8, 8, 32, 32);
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
		string bank = Path.Combine(_folder, "ENHANCED", "structures", "TEST");
		Directory.CreateDirectory(bank);

		var rgb = new byte[16 * 16 * 3];
		for (int i = 0; i < 16 * 16; i++) {
			rgb[i * 3] = 200;
			rgb[i * 3 + 1] = 10;
			rgb[i * 3 + 2] = 10;
		}

		File.WriteAllBytes(Path.Combine(bank, "00.png"), PngEncoder.Encode(16, 16, rgb));

		var enhanced = EnhancedStructures.Build(_folder, "TEST", vanilla);
		Assert.NotNull(enhanced);
		Assert.Equal(vanilla.Frame(0), enhanced.Frame(0));

		var slot = enhanced.FramePlacement(0);
		Assert.NotNull(slot);
		int at = (slot.Value.Y * enhanced.Width + slot.Value.X) * 4;
		Assert.Equal(200, enhanced.Pixels[at]);
		Assert.Equal(10, enhanced.Pixels[at + 1]);
		Assert.Equal(10, enhanced.Pixels[at + 2]);
		Assert.Equal(255, enhanced.Pixels[at + 3]);
	}

	[Fact]
	public void WithoutAReplacementTheOriginalIsEnlarged() {
		var vanilla = SolidAtlas(8, 8, 10, 20, 30);
		var enhanced = EnhancedStructures.Build(_folder, "TEST", vanilla);
		Assert.NotNull(enhanced);
		Assert.Equal(vanilla.Width * EnhancedStructures.DefaultScale, enhanced.Width);

		var slot = enhanced.FramePlacement(0);
		Assert.NotNull(slot);
		int at = (slot.Value.Y * enhanced.Width + slot.Value.X) * 4;
		Assert.Equal(10, enhanced.Pixels[at]);
		Assert.Equal(20, enhanced.Pixels[at + 1]);
		Assert.Equal(30, enhanced.Pixels[at + 2]);
	}

	[Fact]
	public void LatticeCutoutsStayHoles() {
		var vanilla = CutoutAtlas();
		var enhanced = EnhancedStructures.Build(_folder, "TEST", vanilla);
		Assert.NotNull(enhanced);

		var slot = enhanced.FramePlacement(0);
		Assert.NotNull(slot);
		int hole = (slot.Value.Y * enhanced.Width + slot.Value.X) * 4;
		int paint = ((slot.Value.Y + slot.Value.Height - 1) * enhanced.Width + slot.Value.X + slot.Value.Width - 1) * 4;
		Assert.Equal(0, enhanced.Pixels[hole + 3]);
		Assert.Equal(255, enhanced.Pixels[paint + 3]);
		Assert.Equal(40, enhanced.Pixels[paint]);
		Assert.Equal(80, enhanced.Pixels[paint + 1]);
		Assert.Equal(120, enhanced.Pixels[paint + 2]);
	}

	private static TextureAtlas SolidAtlas(int width, int height, byte r, byte g, byte b) {
		var palette = Palette(r, g, b);
		var indices = new byte[width * height];
		Array.Fill(indices, (byte)1);
		return Pack(width, height, indices, palette, transparentIndex0: false);
	}

	private static TextureAtlas CutoutAtlas() {
		var palette = Palette(40, 80, 120);
		var indices = new byte[8 * 8];
		Array.Fill(indices, (byte)1);
		indices[0] = 0;
		return Pack(8, 8, indices, palette, transparentIndex0: true);
	}

	private static DynamixPalette Palette(byte r, byte g, byte b) {
		var palette = new DynamixPalette();
		var clear = new ColorBytes(0, 0, 0, 255);
		clear.SetColor(RgbaColor.FromArgb(0, 0, 0));
		palette.Colors[0] = clear;
		var entry = new ColorBytes(r, g, b, 255);
		entry.SetColor(RgbaColor.FromArgb(r, g, b));
		palette.Colors[1] = entry;
		return palette;
	}

	private static TextureAtlas Pack(int width, int height, byte[] indices, DynamixPalette palette, bool transparentIndex0) {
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

		return TextureAtlas.Build(bank, palette, transparentIndex0)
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
