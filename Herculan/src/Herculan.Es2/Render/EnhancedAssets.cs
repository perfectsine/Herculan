namespace Herculan.Es2.Render;

/// <summary>
/// Finds the optional enhanced-graphics pack. A build ships <c>ENHANCED</c> beside the executable;
/// a folder of the same name under the Earthsiege 2 install is the fallback, so a player can still
/// drop in replacements. Nothing is written to either place.
/// </summary>
public static class EnhancedAssets {
	/// <summary>The pack folder name beside the executable and under the install.</summary>
	public const string FolderName = "ENHANCED";

	/// <summary>
	/// The first existing directory at <c>ENHANCED\{relative}</c>, beside the executable and then
	/// under <paramref name="installRoot"/>. Null when neither place has it.
	/// </summary>
	/// <param name="installRoot">The Earthsiege 2 install, or null.</param>
	/// <param name="relative">Path parts under <c>ENHANCED</c>, such as <c>terrain</c> and <c>ICE</c>.</param>
	public static string? FindDirectory(string? installRoot, params string[] relative) {
		foreach (string root in Roots(installRoot)) {
			string path = Combine(root, relative);
			if (Directory.Exists(path)) {
				return path;
			}
		}

		return null;
	}

	/// <summary>
	/// The first existing file at <c>ENHANCED\{relative}</c>, beside the executable and then under
	/// <paramref name="installRoot"/>. Null when neither place has it.
	/// </summary>
	/// <param name="installRoot">The Earthsiege 2 install, or null.</param>
	/// <param name="relative">Path parts under <c>ENHANCED</c>, such as <c>hercs</c>, <c>SAMSON</c> and <c>SAMSON.gltf</c>.</param>
	public static string? FindFile(string? installRoot, params string[] relative) {
		foreach (string root in Roots(installRoot)) {
			string path = Combine(root, relative);
			if (File.Exists(path)) {
				return path;
			}
		}

		return null;
	}

	private static IEnumerable<string> Roots(string? installRoot) {
		yield return AppContext.BaseDirectory;
		if (!string.IsNullOrEmpty(installRoot)
			&& !string.Equals(Path.GetFullPath(installRoot), Path.GetFullPath(AppContext.BaseDirectory),
				StringComparison.OrdinalIgnoreCase)) {
			yield return installRoot;
		}
	}

	private static string Combine(string root, string[] relative) {
		var parts = new string[relative.Length + 2];
		parts[0] = root;
		parts[1] = FolderName;
		Array.Copy(relative, 0, parts, 2, relative.Length);
		return Path.Combine(parts);
	}
}
