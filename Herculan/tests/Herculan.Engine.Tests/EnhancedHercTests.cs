using System.Text.Json;
using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Data.File.Dyn;
using HercWorks.Core.Io.Transform.Common;
using HercWorks.Core.Io.Transform.Dbsim;
using Herculan.Engine.Anim;
using Herculan.Engine.Content;
using Herculan.Engine.Render;
using Herculan.Engine.Settings;
using Herculan.Es2.Install;
using Herculan.Es2.Render;
using Herculan.Es2.Scene;
using Herculan.Es2.Settings;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The enhanced-HERC remesh path: the tweak defaults on, a missing file falls back to the retail
/// DTS, and a reference glTF keeps each chassis' retail nodes, damage cells, camera part and
/// hardpoint markers.
/// </summary>
public sealed class EnhancedHercTests : IDisposable {
	private readonly string _folder = Directory.CreateTempSubdirectory("herculan-enhanced-herc-").FullName;
	private readonly TweakSettings _previous = TweakSettings.Current;

	public EnhancedHercTests() {
		TweakSettings.Current = new TweakSettings(Es2TweakSettingDefinitions.All, "tweak-settings.json");
	}

	public void Dispose() {
		TweakSettings.Current = _previous;
		Directory.Delete(_folder, recursive: true);
	}

	[Fact]
	public void TheTweakDefaultsOn() {
		Assert.True(Es2TweakSettingDefinitions.EnhancedHercs.DefaultValue);
	}

	[Theory]
	[InlineData("OUTLAW")]
	[InlineData("RAPTOR2")]
	public void MissingFileFallsBackToTheRetailMesh(string mechName) {
		if (!TryChassis(mechName, out var content, out _, out _) || GameInstall.Locate(null) is not { } install) {
			return;
		}

		var hidden = HideRemeshes(install, mechName);
		try {
			TweakSettings.Current.SetSettingValue(Es2TweakSettingDefinitions.EnhancedHercs, true);
			var theater = TheaterDescriptor.LoadByWorldIndex(content, 0);
			var library = new SceneModelLibrary(content, theater, 0);
			var model = library.Mech(mechName);
			Assert.NotNull(model);
			Assert.False(model.EnhancedMesh);
			Assert.StartsWith("dts\\", model.Key, StringComparison.OrdinalIgnoreCase);
			Assert.NotEmpty(model.Segments);
		} finally {
			RestoreRemeshes(hidden);
		}
	}

	[Theory]
	[InlineData("OUTLAW")]
	[InlineData("RAPTOR2")]
	public void TweakOffKeepsTheRetailMeshEvenWhenAFileIsPresent(string mechName) {
		if (!TryExportReference(mechName, out string reference, out _, out _)) {
			return;
		}

		Place(reference, _folder, mechName);
		Assert.NotNull(EnhancedHercs.Load(_folder, mechName));

		if (!TryChassis(mechName, out _, out var library, out _)) {
			return;
		}

		TweakSettings.Current.SetSettingValue(Es2TweakSettingDefinitions.EnhancedHercs, false);
		var model = library.Mech(mechName);
		Assert.NotNull(model);
		Assert.False(model.EnhancedMesh);
	}

	[Theory]
	[InlineData("OUTLAW", 5)]
	[InlineData("MONGOOSE", 10)]
	[InlineData("RAZOR", 12)]
	public void ReferenceExportKeepsNodesDamageCameraAndHardpoints(string mechName, int cameraPartId) {
		if (!TryExportReference(mechName, out string reference, out var root, out var hardpoints, out _,
				out var data)) {
			return;
		}

		Assert.Equal(cameraPartId, data.CameraPartId);
		using var json = JsonDocument.Parse(File.ReadAllBytes(reference));
		var names = json.RootElement.GetProperty("nodes").EnumerateArray()
			.Select(node => node.GetProperty("name").GetString())
			.Where(name => name != null)
			.ToHashSet(StringComparer.Ordinal);
		Assert.Contains($"camera_part_{cameraPartId}", names);
		Assert.Contains("hardpoint_0", names);
		Assert.Contains($"node_{ShapeAnimation.FromRoot(root)?.TransformIdOfPart(cameraPartId)}", names);

		var loaded = HercGltf.Load(reference);
		Assert.NotNull(loaded);
		Assert.NotEmpty(loaded.Segments);
		Assert.Contains(loaded.Segments, segment => segment.Gate.IsGated);

		var hidden = DtsMeshBuilder.AttachmentPartIds(hardpoints);
		var retail = DtsMeshBuilder.BuildSegments(root, hiddenPartIds: hidden);
		Assert.Equal(
			retail.Where(segment => segment.TriangleVertexCount >= 3)
				.Select(segment => (segment.TransformId, segment.Gate.Sequence, segment.Gate.Frame))
				.OrderBy(key => key),
			loaded.Segments
				.Select(segment => (segment.TransformId, segment.Gate.Sequence, segment.Gate.Frame))
				.OrderBy(key => key));

		var animation = ShapeAnimation.FromRoot(root);
		Assert.True(animation?.TransformIdOfPart(cameraPartId) >= 0);
	}

	[Fact]
	public void AuthoredRemeshKeepsTheSameNodesAndCells() {
		if (!TryExportReference(out string reference, out _, out _, out var atlas)) {
			return;
		}

		string output = Path.Combine(_folder, "authored");
		OutlawRemeshAuthor.Write(reference, output, atlas);
		var loaded = HercGltf.Load(Path.Combine(output, "OUTLAW.gltf"), path => {
			if (!File.Exists(path)) {
				return null;
			}

			var image = HercWorks.Help.Html.PngDecoder.Decode(File.ReadAllBytes(path), 2048, out _);
			return image == null ? null : (image.Rgba, image.Width, image.Height);
		});
		Assert.NotNull(loaded);
		Assert.NotNull(loaded.Atlas);
		Assert.True(loaded.Segments.Sum(segment => segment.TriangleVertexCount)
			> HercGltf.Load(reference)!.Segments.Sum(segment => segment.TriangleVertexCount));
		Assert.Contains(loaded.Segments, segment => segment.TransformId == 5);
		Assert.Contains(loaded.Segments, segment => segment.Gate.IsGated);
		Assert.Contains(loaded.Segments, segment => segment.Vertices.Any(vertex => vertex.Textured > 0.5f));
		Assert.Contains(loaded.Segments, segment => segment.Vertices.Any(vertex =>
			vertex.ShadeRamp is HercGltf.MaterialGlass or HercGltf.MaterialMetal or HercGltf.MaterialArmor));
		Assert.Empty(HercRemeshContract.Check(reference, Path.Combine(output, "OUTLAW.gltf")));
		Assert.DoesNotContain(loaded.Segments.SelectMany(segment => segment.Vertices), vertex =>
			vertex.Textured < 0.5f && vertex.ShadeRamp == HercGltf.MaterialArmor
				&& vertex.Color.X > 0.7f && vertex.Color.Y > 0.7f);
		var referenceLoad = HercGltf.Load(reference)!;
		var (_, referenceMax) = DtsMeshBuilder.Bounds(referenceLoad.RestMesh);
		var (_, remeshMax) = DtsMeshBuilder.Bounds(loaded.RestMesh);
		Assert.True(referenceMax.Y > 1f);
		Assert.InRange(remeshMax.Y, referenceMax.Y * 0.7f, referenceMax.Y * 1.4f);

		using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(output, "OUTLAW.gltf")));
		var names = json.RootElement.GetProperty("nodes").EnumerateArray()
			.Select(node => node.GetProperty("name").GetString())
			.ToHashSet(StringComparer.Ordinal);
		Assert.Contains("camera_part_5", names);
		Assert.Contains("hardpoint_0", names);
	}

	[Theory]
	[InlineData("RAPTOR2")]
	[InlineData("PITBULL")]
	public void FleetRemeshKeepsTheSameNodesAndCells(string mechName) {
		if (!TryExportReference(mechName, out string reference, out _, out _, out var atlas, out var data)) {
			return;
		}

		string output = Path.Combine(_folder, "authored", mechName);
		HercRemeshAuthor.Write(mechName, reference, output, atlas);
		Assert.Empty(HercRemeshContract.Check(reference, Path.Combine(output, mechName + ".gltf")));
		var loaded = HercGltf.Load(Path.Combine(output, mechName + ".gltf"), DecodePng);
		Assert.NotNull(loaded);
		Assert.NotNull(loaded.Atlas);
		Assert.True(loaded.Segments.Sum(segment => segment.TriangleVertexCount)
			> HercGltf.Load(reference)!.Segments.Sum(segment => segment.TriangleVertexCount));
		Assert.Contains(loaded.Segments, segment => segment.Gate.IsGated);
		Assert.Contains(loaded.Segments, segment => segment.Vertices.Any(vertex => vertex.Textured > 0.5f));

		using var json = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(output, mechName + ".gltf")));
		var names = json.RootElement.GetProperty("nodes").EnumerateArray()
			.Select(node => node.GetProperty("name").GetString())
			.ToHashSet(StringComparer.Ordinal);
		Assert.Contains($"camera_part_{data.CameraPartId}", names);
		Assert.Contains("hardpoint_0", names);
	}

	[Fact]
	public void FittedWeaponsKeepTheRetailPalettePath() {
		if (!TryOutlaw(out _, out var library, out _)) {
			return;
		}

		TweakSettings.Current.SetSettingValue(Es2TweakSettingDefinitions.EnhancedHercs, true);
		var cells = library.MechWeapon(0);
		Assert.NotEmpty(cells);
		Assert.All(cells, cell => {
			Assert.False(cell.EnhancedMesh);
			Assert.DoesNotContain("+enhanced", cell.Key);
			Assert.Contains(library.Models, model => model.Key == cell.Key);
		});
	}

	[Theory]
	[InlineData("OUTLAW")]
	[InlineData("RAPTOR2")]
	public void LibraryLoadsTheRemeshWhenTheTweakIsOnAndTheFileIsPresent(string mechName) {
		if (!TryExportReference(mechName, out string reference, out _, out _, out _, out var data)
				|| GameInstall.Locate(null) is not { } install) {
			return;
		}

		string placed = Path.Combine(install, EnhancedAssets.FolderName, "hercs", mechName);
		string backup = Path.Combine(_folder, "install-backup");
		bool existed = Directory.Exists(placed);
		if (existed) {
			CopyFolder(placed, backup);
		}

		string besideExe = Path.Combine(AppContext.BaseDirectory, EnhancedAssets.FolderName, "hercs", mechName);
		string besideBackup = Path.Combine(_folder, "beside-exe-backup");
		bool besideExisted = Directory.Exists(besideExe);
		if (besideExisted) {
			CopyFolder(besideExe, besideBackup);
			Directory.Delete(besideExe, recursive: true);
		}

		try {
			Place(reference, install, mechName);
			TweakSettings.Current.SetSettingValue(Es2TweakSettingDefinitions.EnhancedHercs, true);
			var content = GameInstall.MountSimulator(install);
			var theater = TheaterDescriptor.LoadByWorldIndex(content, 0);
			Assert.NotNull(theater);
			var library = new SceneModelLibrary(content, theater, 0);
			var model = library.Mech(mechName);
			Assert.NotNull(model);
			Assert.True(model.EnhancedMesh);
			int cameraNode = ShapeAnimation.FromRoot(
				HercReferenceExport.Load(content, mechName)!.Root)!.TransformIdOfPart(data.CameraPartId);
			Assert.Contains(model.Segments, segment => segment.TransformId == cameraNode);
			Assert.Single(library.MechDetailRoots(mechName));
		} finally {
			if (Directory.Exists(placed)) {
				Directory.Delete(placed, recursive: true);
			}

			if (existed) {
				CopyFolder(backup, placed);
			}

			if (besideExisted) {
				CopyFolder(besideBackup, besideExe);
			}
		}
	}

	private static void CopyFolder(string from, string to) {
		Directory.CreateDirectory(to);
		foreach (string file in Directory.GetFiles(from)) {
			File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
		}
	}

	private List<(string Original, string Hidden)> HideRemeshes(string install, string mechName) {
		var hidden = new List<(string Original, string Hidden)>();
		foreach (string root in new[] { AppContext.BaseDirectory, install }) {
			string folder = Path.Combine(root, EnhancedAssets.FolderName, "hercs", mechName);
			if (!Directory.Exists(folder)) {
				continue;
			}

			string backup = Path.Combine(_folder, "hidden-remesh", hidden.Count.ToString(), mechName);
			CopyFolder(folder, backup);
			Directory.Delete(folder, recursive: true);
			hidden.Add((folder, backup));
		}

		return hidden;
	}

	private static void RestoreRemeshes(List<(string Original, string Hidden)> hidden) {
		foreach (var (original, backup) in hidden) {
			CopyFolder(backup, original);
		}
	}

	private void Place(string referenceGltf, string installRoot, string mechName) {
		string folder = Path.Combine(installRoot, EnhancedAssets.FolderName, "hercs", mechName);
		Directory.CreateDirectory(folder);
		foreach (string file in Directory.GetFiles(Path.GetDirectoryName(referenceGltf)!)) {
			File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), overwrite: true);
		}
	}

	private bool TryExportReference(out string reference, out HercWorks.Core.Data.File.Dts.TSObject root,
			out GunLayout? hardpoints) =>
		TryExportReference("OUTLAW", out reference, out root, out hardpoints, out _, out _);

	private bool TryExportReference(out string reference, out HercWorks.Core.Data.File.Dts.TSObject root,
			out GunLayout? hardpoints, out TextureAtlas? atlas) =>
		TryExportReference("OUTLAW", out reference, out root, out hardpoints, out atlas, out _);

	private bool TryExportReference(string mechName, out string reference,
			out HercWorks.Core.Data.File.Dts.TSObject root, out GunLayout? hardpoints) =>
		TryExportReference(mechName, out reference, out root, out hardpoints, out _, out _);

	private bool TryExportReference(string mechName, out string reference,
			out HercWorks.Core.Data.File.Dts.TSObject root, out GunLayout? hardpoints, out TextureAtlas? atlas,
			out HercSimDat data) {
		reference = Path.Combine(_folder, "reference", mechName, mechName + ".gltf");
		root = null!;
		hardpoints = null;
		atlas = null;
		data = null!;
		if (!TryChassis(mechName, out var content, out _, out data)
				|| HercReferenceExport.Load(content, mechName) is not { } files) {
			return false;
		}

		root = files.Root;
		hardpoints = files.Hardpoints;
		atlas = files.Atlas;
		if (HercReferenceExport.Write(content, mechName, Path.GetDirectoryName(reference)!) == null) {
			return false;
		}

		return File.Exists(reference);
	}

	private static (byte[] Rgba, int Width, int Height)? DecodePng(string path) {
		if (!File.Exists(path)) {
			return null;
		}

		var image = HercWorks.Help.Html.PngDecoder.Decode(File.ReadAllBytes(path), 2048, out _);
		return image == null ? null : (image.Rgba, image.Width, image.Height);
	}

	private static bool TryOutlaw(out GameContent content, out SceneModelLibrary library, out HercSimDat data) =>
		TryChassis("OUTLAW", out content, out library, out data);

	private static bool TryChassis(string mechName, out GameContent content, out SceneModelLibrary library,
			out HercSimDat data) {
		content = null!;
		library = null!;
		data = null!;
		if (GameInstall.Locate(null) is not { } install) {
			return false;
		}

		content = GameInstall.MountSimulator(install);
		if (content.Read("dat", mechName + ".DAT") is not { } datBytes
				|| new HercSimDataTransformer().Parse(datBytes) is not HercSimDat parsed
				|| TheaterDescriptor.LoadByWorldIndex(content, 0) is not { } theater) {
			return false;
		}

		data = parsed;
		library = new SceneModelLibrary(content, theater, 0);
		return true;
	}
}
