using HercWorks.Help.Html;
using Herculan.Engine.Render;

namespace Herculan.Es2.Render;

/// <summary>
/// Loads an optional remeshed HERC from <c>ENHANCED\hercs\{name}\{name}.gltf</c> beside the
/// executable, or under the install. Missing files fall back to the retail DTS mesh. Nothing is
/// written into the install.
///
/// <para>This is HERCULAN's own path, not a retail feature. The remesh keeps the retail skeleton,
/// hardpoints and damage cells; only the drawn triangles change. See
/// <see cref="HercGltf"/>.</para>
/// </summary>
public static class EnhancedHercs {
	/// <summary>The largest albedo side this path will read.</summary>
	public const int MaxAlbedoSide = 2048;

	/// <summary>
	/// The folder a chassis remesh is read from: <c>ENHANCED\hercs\{name}</c> beside the executable,
	/// or under the install. See <see cref="EnhancedAssets"/>.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="mechName">The chassis name, such as <c>OUTLAW</c>.</param>
	public static string Folder(string installRoot, string mechName) =>
		EnhancedAssets.FindDirectory(installRoot, "hercs", mechName)
			?? Path.Combine(installRoot, EnhancedAssets.FolderName, "hercs", mechName);

	/// <summary>
	/// The remesh glTF path: <c>ENHANCED\hercs\{name}\{name}.gltf</c> beside the executable, or
	/// under the install.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="mechName">The chassis name.</param>
	public static string GltfPath(string installRoot, string mechName) =>
		EnhancedAssets.FindFile(installRoot, "hercs", mechName, mechName + ".gltf")
			?? Path.Combine(Folder(installRoot, mechName), mechName + ".gltf");

	/// <summary>
	/// Loads the remesh when the file is present, or null when it is missing or unreadable.
	/// </summary>
	/// <param name="installRoot">The install folder.</param>
	/// <param name="mechName">The chassis name.</param>
	public static HercGltfLoad? Load(string installRoot, string mechName) {
		string path = GltfPath(installRoot, mechName);
		if (!File.Exists(path)) {
			return null;
		}

		try {
			return HercGltf.Load(path, LoadImage);
		} catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException
				or ArgumentException or System.Text.Json.JsonException) {
			Console.Error.WriteLine($"Could not read enhanced HERC {path} ({ex.Message}); drawing the retail mesh.");
			return null;
		}
	}

	private static (byte[] Rgba, int Width, int Height)? LoadImage(string path) {
		if (!File.Exists(path)) {
			return null;
		}

		byte[] bytes;
		try {
			bytes = File.ReadAllBytes(path);
		} catch (IOException) {
			return null;
		}

		return PngDecoder.Decode(bytes, MaxAlbedoSide, out _) is { } image
			? (image.Rgba, image.Width, image.Height)
			: null;
	}
}
