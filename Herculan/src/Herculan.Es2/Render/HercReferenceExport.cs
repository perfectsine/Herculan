using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Data.File.Dts;
using HercWorks.Core.Data.File.Dyn;
using HercWorks.Core.Io.Transform.Common;
using HercWorks.Core.Io.Transform.Dbsim;
using HercWorks.Help.Html;
using Herculan.Engine.Content;
using Herculan.Engine.Render;
using Herculan.Es2.World;

namespace Herculan.Es2.Render;

/// <summary>
/// Writes one chassis root as a rigged reference glTF, using that chassis' own <c>.DAT</c>,
/// <c>.DTS</c>, <c>.GL</c>, <c>.DMG</c> and texture bank. The remesh is authored against this
/// file. This is HERCULAN's own path, not a retail feature.
/// </summary>
public static class HercReferenceExport {
	/// <summary>
	/// The files a chassis remesh is authored from.
	/// </summary>
	/// <param name="Name">The <c>MECHS.NAM</c> name.</param>
	/// <param name="Root">Root 0 of the chassis <c>.DTS</c>.</param>
	/// <param name="Data">The chassis type record.</param>
	/// <param name="Hardpoints">The chassis <c>.GL</c>, or null.</param>
	/// <param name="Damage">The chassis <c>.DMG</c>, or null.</param>
	/// <param name="Atlas">The chassis texture bank, or null.</param>
	/// <param name="Shading">Theater 0 shading, or null.</param>
	public sealed record Files(
		string Name, TSObject Root, HercSimDat Data, GunLayout? Hardpoints, HercSimDamage? Damage,
		TextureAtlas? Atlas, SurfaceShading? Shading);

	/// <summary>
	/// Loads the retail files for <paramref name="mechName"/>, or null when the chassis shape or
	/// type record is missing.
	/// </summary>
	/// <param name="content">The mounted simulator content.</param>
	/// <param name="mechName">The <c>MECHS.NAM</c> name.</param>
	public static Files? Load(GameContent content, string mechName) {
		if (content.Read("dat", mechName + ".DAT") is not { } datBytes
				|| new HercSimDataTransformer().Parse(datBytes) is not HercSimDat data
				|| content.Read("dts", mechName + ".DTS") is not { } dtsBytes
				|| new DTSModelTransformer().Parse(dtsBytes) is not DynamixThreeSpaceModel { Roots: { Count: > 0 } roots }) {
			return null;
		}

		var hardpoints = content.Read("gl", mechName + ".GL") is { } glBytes
			? new GunLayoutTransformer().Parse(glBytes) as GunLayout
			: null;
		var damage = content.Read("dmg", mechName + ".DMG") is { } dmgBytes
			? new HercDamageFileTransformer().Parse(dmgBytes) as HercSimDamage
			: null;
		TextureAtlas? atlas = null;
		SurfaceShading? shading = null;
		if (TheaterDescriptor.LoadByWorldIndex(content, 0) is { } theater) {
			var palette = CockpitPalette.Load(content, theater.PaletteName, 0);
			if (HercSimDat.TextureGroupDbaBaseName(data.TextureGroup) is { } bankName
					&& content.Read("dba", bankName + ".DBA") is { } bankBytes
					&& new DynamixBitmapArrayTransformer().Parse(bankBytes) is DynamixBitmapArray bank) {
				atlas = TextureAtlas.Build(bank, palette);
			}

			if (ShadeRamp.Load(content, theater.PaletteName) is { } ramp) {
				shading = new SurfaceShading(ramp, palette);
			}
		}

		return new Files(mechName, roots[0], data, hardpoints, damage, atlas, shading);
	}

	/// <summary>
	/// Writes <c>{mechName}.gltf</c> and, when the bank loaded, <c>{mechName}.png</c> into
	/// <paramref name="outputFolder"/>.
	/// </summary>
	/// <param name="content">The mounted simulator content.</param>
	/// <param name="mechName">The <c>MECHS.NAM</c> name.</param>
	/// <param name="outputFolder">The folder to write the reference into.</param>
	/// <returns>The glTF path, or null when the chassis files are missing.</returns>
	public static string? Write(GameContent content, string mechName, string outputFolder) {
		if (Load(content, mechName) is not { } files) {
			return null;
		}

		Directory.CreateDirectory(outputFolder);
		string gltf = Path.Combine(outputFolder, mechName + ".gltf");
		DtsReferenceExport.Write(gltf, files.Root, files.Hardpoints, files.Damage, files.Data.CameraPartId,
			files.Atlas, files.Shading);
		if (files.Atlas != null) {
			WriteAtlasPng(Path.Combine(outputFolder, mechName + ".png"), files.Atlas);
		}

		return File.Exists(gltf) ? gltf : null;
	}

	/// <summary>
	/// Writes every <c>MECHS.NAM</c> chassis reference under <paramref name="outputRoot"/>, one
	/// folder per name.
	/// </summary>
	/// <param name="content">The mounted simulator content.</param>
	/// <param name="outputRoot">The folder that will hold one reference folder per chassis.</param>
	/// <returns>The names that wrote a glTF.</returns>
	public static IReadOnlyList<string> WriteFleet(GameContent content, string outputRoot) {
		var written = new List<string>();
		foreach (string name in UnitTypeNames.LoadMechs(content).Names) {
			if (Write(content, name, Path.Combine(outputRoot, name)) != null) {
				written.Add(name);
			}
		}

		return written;
	}

	internal static void WriteAtlasPng(string path, TextureAtlas atlas) {
		var rgb = new byte[atlas.Width * atlas.Height * 3];
		for (int i = 0, j = 0; i < atlas.Pixels.Length; i += 4, j += 3) {
			rgb[j] = atlas.Pixels[i];
			rgb[j + 1] = atlas.Pixels[i + 1];
			rgb[j + 2] = atlas.Pixels[i + 2];
		}

		File.WriteAllBytes(path, PngEncoder.Encode(atlas.Width, atlas.Height, rgb));
	}
}
