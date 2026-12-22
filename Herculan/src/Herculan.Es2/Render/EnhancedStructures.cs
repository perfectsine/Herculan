using HercWorks.Help.Html;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Builds the optional higher-resolution RGB structure atlases the enhanced-structures tweak draws.
///
/// <para>The vanilla banks stay the original's indexed frames. Each atlas follows that bank's
/// packing, scaled up, so a mesh built against the vanilla UVs can sample either texture.
/// Frames come from <c>ENHANCED\structures\{bank}\{nn}.png</c> beside the executable, or under the
/// install when the build has no pack; any missing frame is the original RGB, enlarged in memory.
/// Lattice cutouts keep the vanilla frame's holes. Nothing is written into the install.</para>
///
/// <para>This is HERCULAN's own path, not a retail feature. The simulation is unchanged.</para>
/// </summary>
public static class EnhancedStructures {
	/// <summary>How many enhanced texels stand for one original texel when no replacement sets the size.</summary>
	public const int DefaultScale = 4;

	/// <summary>The largest atlas side this path will build.</summary>
	public const int MaxAtlasSide = 8192;

	/// <summary>The largest replacement PNG side that is read.</summary>
	public const int MaxReplacementSide = 2048;

	/// <summary>The structure banks this path replaces: buildings, ground vehicles, and the Razor.</summary>
	public static readonly string[] BankNames = ["BASETEX", "VEHTEX", "RAZORTEX"];

	/// <summary>Whether <paramref name="bankName"/> is one of <see cref="BankNames"/>.</summary>
	/// <param name="bankName">A texture bank's base name, or null.</param>
	public static bool IsStructureBank(string? bankName) {
		if (string.IsNullOrEmpty(bankName)) {
			return false;
		}

		foreach (string name in BankNames) {
			if (string.Equals(name, bankName, StringComparison.OrdinalIgnoreCase)) {
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Builds the enhanced atlas for a loaded vanilla bank, or null when the bank has no frames
	/// or the scaled atlas would exceed <see cref="MaxAtlasSide"/>.
	/// </summary>
	/// <param name="installRoot">The install folder replacements are looked for under.</param>
	/// <param name="bankName">The structure bank's base name, such as <c>BASETEX</c>.</param>
	/// <param name="vanilla">The packed vanilla atlas the mesh UVs were built from.</param>
	public static TextureAtlas? Build(string installRoot, string bankName, TextureAtlas vanilla) {
		int scale = ChooseScale(installRoot, bankName, vanilla);
		if (scale < 1) {
			return null;
		}

		var frames = new byte[]?[vanilla.FrameCount];
		int placed = 0;
		for (int i = 0; i < vanilla.FrameCount; i++) {
			if (vanilla.FramePlacement(i) is not { } slot) {
				continue;
			}

			int targetWidth = slot.Width * scale;
			int targetHeight = slot.Height * scale;
			byte[] vanillaFrame = CopyFrame(vanilla, slot);
			frames[i] = LoadReplacement(installRoot, bankName, i, targetWidth, targetHeight)
				?? UpscaleFrame(vanillaFrame, slot.Width, slot.Height, targetWidth, targetHeight);
			ApplyCutout(frames[i]!, vanillaFrame, slot.Width, slot.Height, targetWidth, targetHeight);
			placed++;
		}

		return placed > 0 ? TextureAtlas.BuildMatchingLayout(vanilla, frames, scale) : null;
	}

	/// <summary>
	/// The folder a bank's replacement frames are read from: <c>ENHANCED\structures\{bank}</c> beside
	/// the executable, or under the install. See <see cref="EnhancedAssets"/>.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="bankName">The structure bank's base name.</param>
	public static string ReplacementFolder(string installRoot, string bankName) =>
		EnhancedAssets.FindDirectory(installRoot, "structures", bankName)
			?? Path.Combine(installRoot, EnhancedAssets.FolderName, "structures", bankName);

	/// <summary>
	/// Enlarges an RGBA8 image with a clamp-aware Catmull-Rom filter, so a structure frame's rim
	/// stays the rim rather than wrapping to the opposite edge.
	/// </summary>
	/// <param name="source">The source pixels, tightly packed RGBA8.</param>
	/// <param name="sourceWidth">The source width.</param>
	/// <param name="sourceHeight">The source height.</param>
	/// <param name="targetWidth">The enlarged width.</param>
	/// <param name="targetHeight">The enlarged height.</param>
	public static byte[] UpscaleClamp(byte[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight) {
		var dest = new byte[targetWidth * targetHeight * 4];
		if (sourceWidth <= 0 || sourceHeight <= 0 || targetWidth <= 0 || targetHeight <= 0) {
			return dest;
		}

		if (sourceWidth == targetWidth && sourceHeight == targetHeight) {
			Array.Copy(source, dest, Math.Min(source.Length, dest.Length));
			return dest;
		}

		for (int y = 0; y < targetHeight; y++) {
			float srcY = (y + 0.5f) * sourceHeight / targetHeight - 0.5f;
			for (int x = 0; x < targetWidth; x++) {
				float srcX = (x + 0.5f) * sourceWidth / targetWidth - 0.5f;
				SampleCatmullRom(source, sourceWidth, sourceHeight, srcX, srcY, dest, (y * targetWidth + x) * 4);
			}
		}

		return dest;
	}

	private static int ChooseScale(string installRoot, string bankName, TextureAtlas vanilla) {
		int maxSide = Math.Max(vanilla.Width, vanilla.Height);
		if (maxSide <= 0) {
			return 0;
		}

		int maxScale = Math.Max(1, MaxAtlasSide / maxSide);
		int scale = Math.Min(DefaultScale, maxScale);

		string folder = ReplacementFolder(installRoot, bankName);
		if (!Directory.Exists(folder)) {
			return scale;
		}

		int replacementScale = 0;
		for (int i = 0; i < vanilla.FrameCount; i++) {
			var size = vanilla.FrameSize(i);
			if (size.Width <= 0 || size.Height <= 0) {
				continue;
			}

			string path = Path.Combine(folder, $"{i:00}.png");
			if (!File.Exists(path)) {
				continue;
			}

			byte[] bytes;
			try {
				bytes = File.ReadAllBytes(path);
			} catch (IOException) {
				continue;
			}

			if (PngDecoder.Decode(bytes, MaxReplacementSide, out _) is not { } image) {
				continue;
			}

			int frameScale = Math.Max(
				Math.Max(1, (image.Width + size.Width - 1) / size.Width),
				Math.Max(1, (image.Height + size.Height - 1) / size.Height));
			replacementScale = Math.Max(replacementScale, frameScale);
		}

		return replacementScale > 0 ? Math.Min(replacementScale, maxScale) : scale;
	}

	private static byte[]? LoadReplacement(string installRoot, string bankName, int index,
			int targetWidth, int targetHeight) {
		string path = Path.Combine(ReplacementFolder(installRoot, bankName), $"{index:00}.png");
		if (!File.Exists(path)) {
			return null;
		}

		byte[] bytes;
		try {
			bytes = File.ReadAllBytes(path);
		} catch (IOException) {
			return null;
		}

		if (PngDecoder.Decode(bytes, MaxReplacementSide, out _) is not { } image) {
			return null;
		}

		return UpscaleClamp(image.Rgba, image.Width, image.Height, targetWidth, targetHeight);
	}

	private static byte[] UpscaleFrame(byte[] vanillaFrame, int vanillaWidth, int vanillaHeight,
			int targetWidth, int targetHeight) =>
		HasCutout(vanillaFrame)
			? UpscaleNearest(vanillaFrame, vanillaWidth, vanillaHeight, targetWidth, targetHeight)
			: UpscaleClamp(vanillaFrame, vanillaWidth, vanillaHeight, targetWidth, targetHeight);

	private static byte[] CopyFrame(TextureAtlas atlas, (int X, int Y, int Width, int Height) slot) {
		var rgba = new byte[slot.Width * slot.Height * 4];
		for (int row = 0; row < slot.Height; row++) {
			Array.Copy(
				atlas.Pixels, ((slot.Y + row) * atlas.Width + slot.X) * 4,
				rgba, row * slot.Width * 4,
				slot.Width * 4);
		}

		return rgba;
	}

	private static bool HasCutout(byte[] rgba) {
		for (int at = 3; at < rgba.Length; at += 4) {
			if (rgba[at] < 128) {
				return true;
			}
		}

		return false;
	}

	// Lattice holes are the vanilla frame's transparent texels. A replacement may be RGB, so the
	// holes are punched from a bilinear upsample of the original rather than trusted to the PNG.
	// Alpha stays 1-bit after the threshold, but the hole edges follow the smooth upsample.
	private static void ApplyCutout(byte[] dest, byte[] vanilla, int vanillaWidth, int vanillaHeight,
			int targetWidth, int targetHeight) {
		for (int y = 0; y < targetHeight; y++) {
			float srcY = (y + 0.5f) * vanillaHeight / targetHeight - 0.5f;
			for (int x = 0; x < targetWidth; x++) {
				float srcX = (x + 0.5f) * vanillaWidth / targetWidth - 0.5f;
				int destAt = (y * targetWidth + x) * 4;
				float vanillaAlpha = SampleBilinearAlpha(vanilla, vanillaWidth, vanillaHeight, srcX, srcY);
				dest[destAt + 3] = vanillaAlpha < 128f || dest[destAt + 3] < 128 ? (byte)0 : (byte)255;
			}
		}
	}

	private static float SampleBilinearAlpha(byte[] source, int width, int height, float x, float y) {
		int x0 = (int)MathF.Floor(x);
		int y0 = (int)MathF.Floor(y);
		float tx = x - x0;
		float ty = y - y0;
		float a00 = Channel(source, width, height, x0, y0, 3);
		float a10 = Channel(source, width, height, x0 + 1, y0, 3);
		float a01 = Channel(source, width, height, x0, y0 + 1, 3);
		float a11 = Channel(source, width, height, x0 + 1, y0 + 1, 3);
		float a0 = a00 + (a10 - a00) * tx;
		float a1 = a01 + (a11 - a01) * tx;
		return a0 + (a1 - a0) * ty;
	}

	private static byte[] UpscaleNearest(byte[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight) {
		var dest = new byte[targetWidth * targetHeight * 4];
		if (sourceWidth <= 0 || sourceHeight <= 0 || targetWidth <= 0 || targetHeight <= 0) {
			return dest;
		}

		for (int y = 0; y < targetHeight; y++) {
			int srcY = Math.Clamp(y * sourceHeight / targetHeight, 0, sourceHeight - 1);
			for (int x = 0; x < targetWidth; x++) {
				int srcX = Math.Clamp(x * sourceWidth / targetWidth, 0, sourceWidth - 1);
				Array.Copy(source, (srcY * sourceWidth + srcX) * 4, dest, (y * targetWidth + x) * 4, 4);
			}
		}

		return dest;
	}

	private static void SampleCatmullRom(byte[] source, int width, int height, float x, float y, byte[] dest, int at) {
		int x1 = (int)MathF.Floor(x);
		int y1 = (int)MathF.Floor(y);
		float tx = x - x1;
		float ty = y - y1;

		Span<float> col = stackalloc float[4];
		for (int c = 0; c < 4; c++) {
			float p0 = Channel(source, width, height, x1 - 1, y1 - 1, c);
			float p1 = Channel(source, width, height, x1, y1 - 1, c);
			float p2 = Channel(source, width, height, x1 + 1, y1 - 1, c);
			float p3 = Channel(source, width, height, x1 + 2, y1 - 1, c);
			float r0 = CatmullRom(p0, p1, p2, p3, tx);

			p0 = Channel(source, width, height, x1 - 1, y1, c);
			p1 = Channel(source, width, height, x1, y1, c);
			p2 = Channel(source, width, height, x1 + 1, y1, c);
			p3 = Channel(source, width, height, x1 + 2, y1, c);
			float r1 = CatmullRom(p0, p1, p2, p3, tx);

			p0 = Channel(source, width, height, x1 - 1, y1 + 1, c);
			p1 = Channel(source, width, height, x1, y1 + 1, c);
			p2 = Channel(source, width, height, x1 + 1, y1 + 1, c);
			p3 = Channel(source, width, height, x1 + 2, y1 + 1, c);
			float r2 = CatmullRom(p0, p1, p2, p3, tx);

			p0 = Channel(source, width, height, x1 - 1, y1 + 2, c);
			p1 = Channel(source, width, height, x1, y1 + 2, c);
			p2 = Channel(source, width, height, x1 + 1, y1 + 2, c);
			p3 = Channel(source, width, height, x1 + 2, y1 + 2, c);
			float r3 = CatmullRom(p0, p1, p2, p3, tx);

			col[c] = CatmullRom(r0, r1, r2, r3, ty);
		}

		dest[at] = ToByte(col[0]);
		dest[at + 1] = ToByte(col[1]);
		dest[at + 2] = ToByte(col[2]);
		dest[at + 3] = ToByte(col[3]);
	}

	private static float Channel(byte[] source, int width, int height, int x, int y, int channel) {
		x = Math.Clamp(x, 0, width - 1);
		y = Math.Clamp(y, 0, height - 1);
		return source[(y * width + x) * 4 + channel];
	}

	private static float CatmullRom(float p0, float p1, float p2, float p3, float t) {
		return 0.5f * ((2f * p1)
			+ (-p0 + p2) * t
			+ (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
			+ (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
	}

	private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
}
