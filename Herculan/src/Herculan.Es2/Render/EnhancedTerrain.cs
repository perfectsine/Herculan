using HercWorks.Help.Html;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Builds the optional higher-resolution RGB terrain atlas the enhanced-terrain tweak draws.
///
/// <para>The vanilla bank stays the original's 256-texel indexed frames. This atlas follows that
/// bank's packing, scaled up, so a mesh built against the vanilla UVs can sample either texture.
/// Frames come from <c>ENHANCED\terrain\{bank}\{nn}.png</c> beside the executable, or under the
/// install when the build has no pack; any missing frame is the original RGB, enlarged in memory
/// with a wrap-aware filter so the tiles still meet. Nothing is written into the install.</para>
///
/// <para>This is HERCULAN's own path, not a retail feature. Heightmaps and the simulation are
/// unchanged.</para>
/// </summary>
public static class EnhancedTerrain {
	/// <summary>How many enhanced texels stand for one original texel when no replacement sets the size.</summary>
	public const int DefaultScale = 4;

	/// <summary>The largest atlas side this path will build.</summary>
	public const int MaxAtlasSide = 8192;

	/// <summary>The largest replacement PNG side that is read.</summary>
	public const int MaxReplacementSide = 2048;

	/// <summary>
	/// Builds the enhanced atlas for a loaded vanilla bank, or null when the bank has no frames
	/// or the scaled atlas would exceed <see cref="MaxAtlasSide"/>.
	/// </summary>
	/// <param name="installRoot">The install folder replacements are looked for under.</param>
	/// <param name="bankName">The theater bank's base name, such as <c>ICE</c>.</param>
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
			frames[i] = LoadReplacement(installRoot, bankName, i, targetWidth, targetHeight)
				?? UpscaleFrame(vanilla, slot, targetWidth, targetHeight);
			placed++;
		}

		return placed > 0 ? TextureAtlas.BuildMatchingLayout(vanilla, frames, scale) : null;
	}

	/// <summary>
	/// The folder a bank's replacement frames are read from: <c>ENHANCED\terrain\{bank}</c> beside
	/// the executable, or under the install. See <see cref="EnhancedAssets"/>.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="bankName">The theater bank's base name.</param>
	public static string ReplacementFolder(string installRoot, string bankName) =>
		EnhancedAssets.FindDirectory(installRoot, "terrain", bankName)
			?? Path.Combine(installRoot, EnhancedAssets.FolderName, "terrain", bankName);

	/// <summary>
	/// Enlarges an RGBA8 image with a wrap-aware Catmull-Rom filter, so a tileable terrain frame
	/// stays tileable.
	/// </summary>
	/// <param name="source">The source pixels, tightly packed RGBA8.</param>
	/// <param name="sourceWidth">The source width.</param>
	/// <param name="sourceHeight">The source height.</param>
	/// <param name="targetWidth">The enlarged width.</param>
	/// <param name="targetHeight">The enlarged height.</param>
	public static byte[] UpscaleWrap(byte[] source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight) {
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

	/// <summary>
	/// Writes each vanilla frame as a PNG under <paramref name="outputRoot"/>, named
	/// <c>{bank}\{nn}.png</c>, for use as a replacement template. Existing files are left alone.
	/// </summary>
	/// <param name="outputRoot">The folder that will hold one directory per bank.</param>
	/// <param name="bankName">The theater bank's base name.</param>
	/// <param name="vanilla">The packed vanilla atlas.</param>
	public static int WriteReferenceFrames(string outputRoot, string bankName, TextureAtlas vanilla) {
		string folder = Path.Combine(outputRoot, bankName);
		Directory.CreateDirectory(folder);
		int written = 0;

		for (int i = 0; i < vanilla.FrameCount; i++) {
			if (vanilla.FramePlacement(i) is not { } slot) {
				continue;
			}

			string path = Path.Combine(folder, $"{i:00}.png");
			if (File.Exists(path)) {
				continue;
			}

			byte[] rgba = CopyFrame(vanilla, slot);
			var rgb = new byte[slot.Width * slot.Height * 3];
			for (int p = 0; p < slot.Width * slot.Height; p++) {
				rgb[p * 3] = rgba[p * 4];
				rgb[p * 3 + 1] = rgba[p * 4 + 1];
				rgb[p * 3 + 2] = rgba[p * 4 + 2];
			}

			File.WriteAllBytes(path, PngEncoder.Encode(slot.Width, slot.Height, rgb));
			written++;
		}

		return written;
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

		int largest = 0;
		foreach (string path in Directory.EnumerateFiles(folder, "*.png")) {
			byte[] bytes;
			try {
				bytes = File.ReadAllBytes(path);
			} catch (IOException) {
				continue;
			}

			if (PngDecoder.Decode(bytes, MaxReplacementSide, out _) is { } image) {
				largest = Math.Max(largest, Math.Max(image.Width, image.Height));
			}
		}

		if (largest <= 0) {
			return scale;
		}

		int replacementScale = Math.Max(1, (largest + 255) / 256);
		return Math.Min(replacementScale, maxScale);
	}

	private static byte[]? LoadReplacement(string installRoot, string bankName, int index, int targetWidth, int targetHeight) {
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

		return UpscaleWrap(image.Rgba, image.Width, image.Height, targetWidth, targetHeight);
	}

	private static byte[] UpscaleFrame(TextureAtlas vanilla, (int X, int Y, int Width, int Height) slot,
			int targetWidth, int targetHeight) =>
		UpscaleWrap(CopyFrame(vanilla, slot), slot.Width, slot.Height, targetWidth, targetHeight);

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
		x = Wrap(x, width);
		y = Wrap(y, height);
		return source[(y * width + x) * 4 + channel];
	}

	private static int Wrap(int value, int size) {
		int wrapped = value % size;
		return wrapped < 0 ? wrapped + size : wrapped;
	}

	private static float CatmullRom(float p0, float p1, float p2, float p3, float t) {
		return 0.5f * ((2f * p1)
			+ (-p0 + p2) * t
			+ (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t
			+ (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t);
	}

	private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value), 0, 255);
}
