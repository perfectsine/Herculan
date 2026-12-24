using HercWorks.Core.Data.File.Sav;
using Herculan.Engine.Content;
using Herculan.Es2.Content;
using Herculan.Es2.Install;
using Herculan.Es2.Net;
using Herculan.Es2.Shell;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Campaign co-op prep: the host owns the career, joiners adopt it without writing <c>sav\</c>,
/// and hangar commands change the shared hangar. Skips silently when no Earthsiege 2 install
/// can be found.
/// </summary>
public sealed class CoopCareerPrepTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), "herculan-tests", "coop-career-" + Guid.NewGuid().ToString("N"));

	public CoopCareerPrepTests() {
		Directory.CreateDirectory(ShellWorkingFiles.DataDirectory(_root));
		Directory.CreateDirectory(ShellSaveSlots.Directory(_root));
	}

	public void Dispose() {
		try {
			Directory.Delete(_root, recursive: true);
		} catch (IOException) {
		}
	}

	[Fact]
	public void CrewSeatLabelMarksTheHostAndEachJoiner() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		var session = new CoopSession(CoopRole.Host, install, "Host");
		session.OccupySlotForTest(1);
		CoopRuntime.Session = session;
		try {
			Assert.Equal("YOU", CoopRuntime.CrewSeatLabel(0));
			Assert.Equal("P2", CoopRuntime.CrewSeatLabel(1));
			Assert.Null(CoopRuntime.CrewSeatLabel(2));
		} finally {
			CoopRuntime.Stop();
		}
	}

	[Fact]
	public void JoinerAdoptWritesDataAndNotSav() {
		if (HostCareer() is not { } career) {
			return;
		}

		string joinerRoot = Path.Combine(_root, "joiner");
		string joinerData = Path.Combine(_root, "joiner-coop");
		Directory.CreateDirectory(ShellWorkingFiles.DataDirectory(joinerRoot));
		Directory.CreateDirectory(ShellSaveSlots.Directory(joinerRoot));
		Directory.CreateDirectory(joinerData);
		var game = NewGame(joinerRoot);
		Assert.NotNull(CoopCareer.Apply(joinerData, game, career.State));
		Assert.True(game.InProgress);
		Assert.True(File.Exists(Path.Combine(joinerData, "script.dat")));
		Assert.False(File.Exists(Path.Combine(ShellWorkingFiles.DataDirectory(joinerRoot), "script.dat")));
		Assert.Empty(Directory.GetFiles(ShellSaveSlots.Directory(joinerRoot), "GAME_*.SAV"));
	}

	[Fact]
	public void JoinerAdoptSucceedsWhileTheInstallScriptIsHeld() {
		if (HostCareer() is not { } career) {
			return;
		}

		string joinerRoot = Path.Combine(_root, "held-joiner");
		string joinerData = Path.Combine(_root, "held-coop");
		string installData = ShellWorkingFiles.DataDirectory(joinerRoot);
		Directory.CreateDirectory(installData);
		Directory.CreateDirectory(ShellSaveSlots.Directory(joinerRoot));
		Directory.CreateDirectory(joinerData);
		string heldScript = Path.Combine(installData, "script.dat");
		File.WriteAllBytes(heldScript, [1, 2, 3, 4]);
		var game = NewGame(joinerRoot);
		using (new FileStream(heldScript, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
			Assert.NotNull(CoopCareer.Apply(joinerData, game, career.State));
		}

		Assert.True(File.Exists(Path.Combine(joinerData, "script.dat")));
		Assert.Equal([1, 2, 3, 4], File.ReadAllBytes(heldScript));
	}

	[Fact]
	public void HostAppliesJoinerRepairFitQueueAndAssign() {
		if (HostCareer() is not { } career) {
			return;
		}

		var hangar = career.Game.Hangar;
		int salvage = hangar.SalvageKilograms;
		int bay = hangar.FirstBuiltBay();
		Assert.True(bay >= 0);
		var apply = new CoopHangarApply(career.Content);

		Assert.True(apply.Apply(hangar, manualBuild: true, new CoopHangarCommand(CoopHangarKind.Repair, bay, Column: 0, Row: 0)));
		Assert.True(hangar.SalvageKilograms <= salvage);

		int weapon = FirstOwnedWeapon(hangar);
		if (weapon > 0 && hangar.Bay(bay) is { MountCapacity: > 0 }) {
			apply.Apply(hangar, true, new CoopHangarCommand(CoopHangarKind.FitMount, bay, Hardpoint: 0, Weapon: weapon));
		}

		if (weapon > 0) {
			int queued = hangar.QueuedCount(weapon);
			apply.Apply(hangar, true, new CoopHangarCommand(CoopHangarKind.QueueWeapon, Weapon: weapon));
			Assert.True(hangar.QueuedCount(weapon) >= queued);
		}

		if (hangar.SquadMembers.Count > 0) {
			apply.Apply(hangar, true, new CoopHangarCommand(CoopHangarKind.AssignCrew, bay, Row: 1, Member: 0));
		}

		career.Game.Hangar.Store(career.Game.LoadedGame!);
		var snapshot = CoopCareer.Capture(career.Game);
		Assert.True(snapshot.Save.Length > 0);
		Assert.Equal(hangar.SalvageKilograms, ShellHangar.From(new HercWorks.Core.Io.Transform.Common.PlayerSaveTransform().Parse(snapshot.Save)).SalvageKilograms);
	}

	[Fact]
	public void WeaponsRefreshKeepsTheSelectedBayAndHardpointAfterAFit() {
		if (HostCareer() is not { } career) {
			return;
		}

		var hangar = career.Game.Hangar;
		int first = hangar.FirstBuiltBay();
		int bay = SecondBuiltBay(hangar, first);
		Assert.True(bay >= 0, "the starting hangar needs a second built machine");
		Assert.True(hangar.Bay(bay) is { MountCapacity: > 0 });

		var screen = new ShellWeaponsScreen(hangar, bay);
		Assert.True(screen.ClickRoster(bay) || screen.SelectedBay == bay);
		Assert.True(screen.SelectHardpoint(0));
		int weapon = FirstOwnedWeapon(hangar);
		int row = ShellWeaponsScreen.RowOfWeapon(weapon);
		if (row >= 0 && hangar.WeaponsOwned(weapon) > 0) {
			Assert.True(screen.SelectRow(row, fit: true));
		}

		career.Game.Hangar.Store(career.Game.LoadedGame!);
		var restored = ShellHangar.From(career.Game.LoadedGame!);
		screen.Refresh(restored);

		Assert.Equal(bay, screen.SelectedBay);
		Assert.Equal(0, screen.SelectedHardpoint);
		Assert.Equal(ShellWeaponsScreen.RowOfWeapon(restored.Bay(bay)!.WeaponAt(0)), screen.SelectedRow);
	}

	[Fact]
	public void RepairRefreshKeepsTheSelectedBayAndComponent() {
		if (HostCareer() is not { } career) {
			return;
		}

		var hangar = career.Game.Hangar;
		int first = hangar.FirstBuiltBay();
		int bay = SecondBuiltBay(hangar, first);
		Assert.True(bay >= 0);

		var screen = new ShellRepairScreen(hangar, bay: bay);
		Assert.True(screen.SelectBay(bay) || screen.SelectedBay == bay);
		screen.Select(0, 0);
		career.Game.Hangar.Store(career.Game.LoadedGame!);
		screen.Refresh(ShellHangar.From(career.Game.LoadedGame!), queuedKilograms: 0);

		Assert.Equal(bay, screen.SelectedBay);
		Assert.Equal(0, screen.SelectedColumn);
		Assert.Equal(0, screen.SelectedRow);
	}

	[Fact]
	public void CaptureExportsPlayerMecFromTheHangarAfterPrep() {
		if (HostCareer() is not { } career) {
			return;
		}

		string? playerPath = career.Game.WorkingFiles.Player;
		Assert.False(string.IsNullOrEmpty(playerPath));
		byte[] loadFile = File.ReadAllBytes(playerPath);
		File.WriteAllBytes(playerPath, [0, 1, 2, 3]);

		int bay = career.Game.Hangar.FirstBuiltBay();
		Assert.True(bay >= 0);
		if (career.Game.Hangar.Bay(bay) is { MountCapacity: > 0 } machine && machine.WeaponAt(0) != 0) {
			career.Game.Hangar.FitMount(machine, 0, 0);
		}

		byte[] exported = ShellMissionLaunch.ExportPlayerMec(career.Game.Hangar);
		var snapshot = CoopCareer.Capture(career.Game);
		Assert.Equal(exported, snapshot.Player);
		Assert.NotEqual(loadFile, snapshot.Player);
		Assert.Equal([0, 1, 2, 3], File.ReadAllBytes(playerPath));
	}

	[Fact]
	public void CampaignC104FieldsAJoinerMachineApartFromTheHost() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		var content = GameInstall.MountShell(install);
		var game = NewGame(_root, ShellCampaignMode.Campaign);
		var loop = new ShellCampaignLoop(_root, content, game, new ShellSaveScreen([], canSave: false));
		Assert.True(loop.StartCampaign("TESTER", 1));

		CoopRuntime.Session = new CoopSession(CoopRole.Host, install, "test");
		CoopRuntime.Session.OccupySlotForTest(1);
		try {
			Assert.True(loop.LoadCareerMission(@"msn\c1_04.msn"));
			Assert.True(game.Hangar.MachinesOnStrength >= 2,
				$"C1_04 fielded {game.Hangar.MachinesOnStrength} machine(s); co-op needs a joiner HERC.");

			var scene = Herculan.Es2.Scene.MissionScene.Load(GameInstall.MountSimulator(install), game.WorkingFiles.Script!);
			Assert.NotNull(scene.PlayerMech);
			var mate = CoopRuntime.SquadMachine(scene, 1);
			Assert.NotNull(mate);
			Assert.False(mate.IsPlayer);
			Assert.NotEqual(scene.PlayerMech!.Position, mate.Position);
		} finally {
			CoopRuntime.Stop();
		}
	}

	private (GameInProgress Game, GameContent Content, CoopCareerState State)? HostCareer() {
		if (GameInstall.Locate(null) is not { } install) {
			return null;
		}

		var content = GameInstall.MountShell(install);
		var game = NewGame(_root, ShellCampaignMode.Campaign);
		var loop = new ShellCampaignLoop(_root, content, game, new ShellSaveScreen([], canSave: false));
		if (!loop.StartCampaign("TESTER", 1) || !loop.LoadCareerMission()) {
			return null;
		}

		return (game, content, CoopCareer.Capture(game));
	}

	private static GameInProgress NewGame(string root, ShellCampaignMode mode = ShellCampaignMode.Campaign) {
		var slots = new List<ShellSaveSlot>();
		for (int i = 0; i < SaveSlotDirectory.PlayerSlotCount; i++) {
			slots.Add(new ShellSaveSlot($"GAME_{i}.SAV", $"{i + 1,2}. EMPTY", false, null));
		}

		slots.Add(new ShellSaveSlot("GAME_R.SAV", "RESUME", false, null));
		slots.Add(new ShellSaveSlot("GAME_T.SAV", "TRAINING", false, null));
		return new GameInProgress(root, new ShellSaveScreen(slots, canSave: false), new ShellMainMenu(false),
			SimulatorPreferences.Defaults(), mode, null, ShellHangar.From(null), ShellWorkingFiles.ForSlot(root, -1));
	}

	private static int FirstOwnedWeapon(ShellHangar hangar) {
		for (int weapon = 1; weapon < 0x1d; weapon++) {
			if (hangar.WeaponsOwned(weapon) > 0) {
				return weapon;
			}
		}

		return 0;
	}

	private static int SecondBuiltBay(ShellHangar hangar, int first) {
		for (int bay = 0; bay < ShellHangar.BayCount; bay++) {
			if (bay != first && hangar.Bay(bay) is { IsBuilt: true }) {
				return bay;
			}
		}

		return -1;
	}
}
