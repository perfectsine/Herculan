using HercWorks.Core.Data.Struct;
using HercWorks.Core.Io.Transform.Common;
using Herculan.Engine.Content;
using Herculan.Engine.Numerics;
using Herculan.Es2.Cockpit;
using Herculan.Es2.Content;
using Herculan.Es2.Install;
using Herculan.Es2.Net;
using Herculan.Es2.Scene;
using Herculan.Es2.Shell;
using Herculan.Es2.Sim;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// A joiner's cockpit reads the squadmate they fly: that chassis' art and weapon rows, the
/// selected row lit, the torso and guns turning, and the other player-squad machines as
/// squadmates. Skips silently when no Earthsiege 2 install can be found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class CoopJoinerCockpitTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), "herculan-tests", "joiner-cockpit-" + Guid.NewGuid().ToString("N"));

	public void Dispose() {
		CoopRuntime.Stop();
		try {
			Directory.Delete(_root, recursive: true);
		} catch (IOException) {
		}
	}

	[Fact]
	public void JoinerCockpitUsesTheAssignedHercWeaponRowsAndSquad() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, host, mate, _) = loaded;
		CoopRuntime.Session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.BindMission(scene);

		Assert.Same(mate, CoopRuntime.PilotOf(scene));
		Assert.Same(mate, scene.LocalPilot);
		Assert.Equal(mate.Name, CoopRuntime.PilotTypeName(scene), StringComparer.OrdinalIgnoreCase);
		Assert.NotEqual(WeaponMounts.NoSelection, mate.Weapons.Selected);

		var content = GameInstall.MountSimulator(install);
		var art = CockpitArt.Load(content, CoopRuntime.PilotTypeName(scene)!, scene.Theater.PaletteName);
		Assert.NotNull(art);
		Assert.True(art!.Gau.WeaponListTotal > 0, "assigned herc GAU has no weapon rows");

		var rows = WeaponRowState.Build(mate.Weapons, art.Gau.WeaponListTotal, art.Strings);
		Assert.Contains(rows, row => row.Kind != WeaponMountKind.None);
		Assert.Contains(rows, row => row.Selected);

		var mates = CoopRuntime.SquadMatesOf(scene, mate);
		Assert.Contains(mates, seated => ReferenceEquals(seated.Object, host));
		Assert.DoesNotContain(mates, seated => ReferenceEquals(seated.Object, mate));
		Assert.Equal(host.Name, mates[0].Placement.TypeName, StringComparer.OrdinalIgnoreCase);
		Assert.NotNull(art.PaperDollFor(host.Name));
		Assert.NotNull(art.PaperDollFor(mate.Name));
		Assert.Equal(host.Name, mates[0].Object is MechObject hostMech ? hostMech.Name : null,
			StringComparer.OrdinalIgnoreCase);
		Assert.Equal(mate.Name, CoopRuntime.PilotTypeName(scene), StringComparer.OrdinalIgnoreCase);
		Assert.Equal(CockpitPalette.ReadSchemeIndex(content, mate.Name), art.ColorSchemeIndex);
		foreach (var seated in mates) {
			Assert.NotNull(art.PaperDollFor(seated.Object is MechObject seatedMech ? seatedMech.Name : seated.Placement.TypeName));
			Assert.Equal(seated.Placement.TypeName,
				seated.Object is MechObject dollMech ? dollMech.Name : seated.Placement.TypeName,
				StringComparer.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public void JoinerPresentKeepsTheLocalWeaponRowAndTurnsTheGuns() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, _, mate, scriptPath) = loaded;
		var session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = session;
		CoopRuntime.BindMission(scene);

		int other = mate.Weapons.Mounts.Select(mount => mount.MountIndex)
			.First(index => index != mate.Weapons.Selected);
		Assert.True(mate.Weapons.Select(other));
		mate.Controls = new MechControls(0, 0, TorsoTwist: MechControls.AxisFull);
		SimClock.TickDelta = 0;
		for (int i = 0; i < 20; i++) {
			mate.PresentLocalTorso(scene.World);
		}

		Assert.Equal(other, mate.Weapons.Selected);
		Assert.NotEqual((short)0, mate.TorsoTwistAngle);
		short twist = mate.TorsoTwistAngle;
		var spawn = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var spawnGun = spawn.World.Objects.OfType<MechObject>()
			.First(mech => mech.ListIndex == mate.ListIndex).Weapons.Mounts.First()
			.ModelFrame(spawn.World.Objects.OfType<MechObject>().First(mech => mech.ListIndex == mate.ListIndex));

		session.SetSnapshotForTest(WorldSnapshot.Write(spawn.World));
		CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);

		Assert.Equal(other, mate.Weapons.Selected);
		Assert.NotEqual((short)0, mate.TorsoTwistAngle);
		Assert.True(Math.Abs(mate.TorsoTwistAngle) >= Math.Abs(twist));
		var after = mate.Weapons.Mounts.First().ModelFrame(mate);
		Assert.False(after.X == spawnGun.X && after.Y == spawnGun.Y && after.Z == spawnGun.Z);

		var content = GameInstall.MountSimulator(install);
		var art = CockpitArt.Load(content, mate.Name, scene.Theater.PaletteName);
		Assert.NotNull(art);
		var rows = WeaponRowState.Build(mate.Weapons, art!.Gau.WeaponListTotal, art.Strings);
		Assert.Contains(rows, row => row.Selected && row.MountIndex == other);

		session.SetSnapshotForTest(WorldSnapshot.Write(spawn.World));
		CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
		Assert.Equal(other, mate.Weapons.Selected);
	}

	[Fact]
	public void JoinerAutoTrackTurnsTheTurretOnALivePresent() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, host, mate, scriptPath) = loaded;
		var session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = session;
		CoopRuntime.BindMission(scene);

		mate.Weapons.AutoTrack = true;
		mate.Target = host;
		short startTwist = mate.TorsoTwistAngle;
		short startPitch = mate.TorsoPitchAngle;
		var spawn = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		for (int i = 0; i < 30; i++) {
			session.SetSnapshotForTest(WorldSnapshot.Write(spawn.World));
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 0.4f);
		}

		Assert.True(mate.Weapons.AutoTrack);
		Assert.Same(host, mate.Target);
		Assert.True(mate.TorsoTwistAngle != startTwist || mate.TorsoPitchAngle != startPitch,
			"Auto-track never moved the joiner turret on a live present.");
	}

	[Fact]
	public void JoinerAutoTrackTurnsTheTurretWhenTheSnapshotAlreadyAims() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, host, mate, scriptPath) = loaded;
		var session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = session;
		CoopRuntime.BindMission(scene);

		var aimed = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var aimedMate = CoopRuntime.SquadMachine(aimed, 1);
		Assert.NotNull(aimedMate);
		aimedMate!.HumanPiloted = true;
		aimedMate.Weapons.AutoTrack = true;
		aimedMate.Target = aimed.World.PlayerMech;
		aimedMate.Face(aimedMate.Heading + 0x4000);
		aimedMate.ApplyNetworkAnimation(aimedMate.Thread?.Capture());
		// A world tick's AI reassess drops a human-piloted machine's target before the torso poll,
		// so the donor is aimed on the cockpit path the joiner itself uses.
		int aimTicks = 40 * SimWorld.TicksPerSecond / SimWorld.LegacyTicksPerSecond;
		for (int i = 0; i < aimTicks; i++) {
			aimedMate.PresentLocalTorso(aimed.World);
		}

		Assert.True(aimedMate.TorsoTwistAngle != 0 || aimedMate.TorsoPitchAngle != 0,
			"The donor turret never aimed, so the snapshot cannot pose the camera.");

		mate.Weapons.AutoTrack = true;
		mate.Target = host;
		mate.Controls = MechControls.Neutral;
		short startTwist = mate.TorsoTwistAngle;
		short startPitch = mate.TorsoPitchAngle;
		var startEye = mate.EyeTransform.ToEuler();
		session.SetSnapshotForTest(WorldSnapshot.Write(aimed.World));

		for (int i = 0; i < 30; i++) {
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 0.4f);
		}

		Assert.True(Math.Abs((int)mate.TorsoTwistAngle) > 1000 || Math.Abs((int)mate.TorsoPitchAngle) > 1000,
			"Auto-track never moved the joiner turret after a snapshot posed the camera on the host aim.");
		Assert.NotEqual(startEye, mate.EyeTransform.ToEuler());
	}

	[Fact]
	public void JoinerTurretKeepsTurningWhenTheSameSnapshotIsPresentedAgain() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, _, mate, scriptPath) = loaded;
		var session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = session;
		CoopRuntime.BindMission(scene);

		mate.Controls = new MechControls(0, 0, TorsoTwist: MechControls.AxisFull);
		var spawn = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		session.SetSnapshotForTest(WorldSnapshot.Write(spawn.World));
		short afterFirstTick = 0;
		for (int i = 0; i < 8 && afterFirstTick == 0; i++) {
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
			afterFirstTick = mate.TorsoTwistAngle;
		}

		var eyeAfterFirstTick = mate.EyeTransform.ToEuler();

		for (int i = 0; i < 20; i++) {
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
			CoopRuntime.JoinerPresent(scene.World, scene, mate, 0.4f);
		}

		Assert.NotEqual((short)0, afterFirstTick);
		Assert.NotEqual(afterFirstTick, mate.TorsoTwistAngle);
		Assert.NotEqual(eyeAfterFirstTick, mate.EyeTransform.ToEuler());
	}

	[Fact]
	public void BindMissionDropsThePreviousMatchSnapshot() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, _, mate, _) = loaded;
		var session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = session;
		scene.World.Mission.NoteMatchEnd(quitGame: true, MissionStatus.InProgress);
		session.SetSnapshotForTest(WorldSnapshot.Write(scene.World));
		scene.World.Mission.MatchOver = false;
		CoopRuntime.BindMission(scene);

		Assert.Null(session.LatestSnapshot);
		Assert.False(session.MatchPaused);
		CoopRuntime.JoinerPresent(scene.World, scene, mate, 1f);
		Assert.False(scene.World.Mission.MatchOver);
	}

	[Fact]
	public void JoinerTurretFollowsALiveHostLoop() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, hostScene, host, hostMate, scriptPath) = loaded;
		var joinerScene = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var joinerMate = CoopRuntime.SquadMachine(joinerScene, 1);
		Assert.NotNull(joinerMate);

		var hostSession = new CoopSession(CoopRole.Host, install, "test");
		hostSession.OccupySlotForTest(1);
		var joinerSession = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = hostSession;
		CoopRuntime.BindMission(hostScene);
		CoopRuntime.Session = joinerSession;
		CoopRuntime.BindMission(joinerScene);

		joinerMate!.Controls = new MechControls(0, 0, TorsoTwist: MechControls.AxisFull);
		short startTwist = joinerMate.TorsoTwistAngle;
		var startEye = joinerMate.EyeTransform;

		for (int i = 0; i < 20; i++) {
			CoopRuntime.Session = joinerSession;
			joinerScene.Targeting?.PushToPilot();
			CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);
			CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 0.4f);

			hostSession.LatestInputs[1] = new CoopInput((int)hostScene.World.TickCount,
				joinerMate.Controls, joinerMate.Target?.ListIndex ?? -1, default, false,
				new CoopCockpit(joinerMate.Weapons.Selected, joinerMate.Weapons.Group, joinerMate.Weapons.AutoTrack,
					joinerMate.Weapons.SingleFire, joinerMate.Shields.Balance,
					joinerMate.Weapons.Slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.Linked ?? false).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.PodButton ?? false).ToArray(),
					joinerMate.Weapons.CaptureNetworkChain()));

			CoopRuntime.Session = hostSession;
			CoopRuntime.ApplyJoinerInputs(hostScene.World, hostScene);
			hostScene.World.Tick();
			CoopRuntime.HostTick(hostScene.World, hostScene);

			joinerSession.SetSnapshotForTest(WorldSnapshot.Write(hostScene.World));
		}

		CoopRuntime.Session = joinerSession;
		CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);
		CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 0.4f);

		Assert.NotEqual(startTwist, joinerMate.TorsoTwistAngle);
		Assert.NotEqual(startEye.ToEuler(), joinerMate.EyeTransform.ToEuler());

		joinerMate.Controls = MechControls.Neutral;
		joinerMate.Weapons.AutoTrack = true;
		joinerMate.Target = joinerScene.World.PlayerMech;
		short trackTwist = joinerMate.TorsoTwistAngle;
		short trackPitch = joinerMate.TorsoPitchAngle;
		var trackEye = joinerMate.EyeTransform;

		for (int i = 0; i < 30; i++) {
			CoopRuntime.Session = joinerSession;
			joinerScene.Targeting?.PushToPilot();
			if (joinerScene.World.PlayerMech is { } liveHost) {
				joinerMate.Target = liveHost;
			}

			CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);
			CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 0.4f);

			hostSession.LatestInputs[1] = new CoopInput((int)hostScene.World.TickCount,
				joinerMate.Controls, joinerMate.Target?.ListIndex ?? -1, default, false,
				new CoopCockpit(joinerMate.Weapons.Selected, joinerMate.Weapons.Group, joinerMate.Weapons.AutoTrack,
					joinerMate.Weapons.SingleFire, joinerMate.Shields.Balance,
					joinerMate.Weapons.Slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.Linked ?? false).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.PodButton ?? false).ToArray(),
					joinerMate.Weapons.CaptureNetworkChain()));

			CoopRuntime.Session = hostSession;
			CoopRuntime.ApplyJoinerInputs(hostScene.World, hostScene);
			hostScene.World.Tick();
			CoopRuntime.HostTick(hostScene.World, hostScene);
			joinerSession.SetSnapshotForTest(WorldSnapshot.Write(hostScene.World));
		}

		CoopRuntime.Session = joinerSession;
		CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 0.4f);

		Assert.True(joinerMate.Weapons.AutoTrack, "Auto-track dropped on the joiner.");
		Assert.NotNull(joinerMate.Target);
		Assert.True(joinerMate.TorsoTwistAngle != trackTwist || joinerMate.TorsoPitchAngle != trackPitch
			|| trackEye.ToEuler() != joinerMate.EyeTransform.ToEuler(),
			"Auto-track never moved the joiner turret in a live host loop.");
		Assert.NotEqual((short)0, hostMate.TorsoTwistAngle);
	}

	[Fact]
	public void JoinerHoldFireAdvancesTheChainAndKeepsFiring() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, hostScene, _, hostMate, scriptPath) = loaded;
		var joinerScene = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var joinerMate = CoopRuntime.SquadMachine(joinerScene, 1);
		Assert.NotNull(joinerMate);

		var hostSession = new CoopSession(CoopRole.Host, install, "test");
		hostSession.OccupySlotForTest(1);
		var joinerSession = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = hostSession;
		CoopRuntime.BindMission(hostScene);
		Assert.True(hostMate.HumanPiloted);

		CoopRuntime.Session = joinerSession;
		CoopRuntime.BindMission(joinerScene);
		int start = joinerMate!.Weapons.Selected;
		Assert.NotEqual(WeaponMounts.NoSelection, start);
		Assert.True(joinerMate.Weapons.Select(start));
		Assert.True(joinerMate.Weapons.Mounts.Count(mount => mount.Selectable) >= 2,
			"Need at least two selectable weapons to see the chain advance.");

		var fired = new HashSet<int>();
		bool advanced = false;
		for (int i = 0; i < 80; i++) {
			CoopRuntime.Session = joinerSession;
			joinerMate.Controls = new MechControls(0, 0, Fire: true);
			joinerMate.Weapons.PerFrameUpdate();
			hostSession.LatestInputs[1] = new CoopInput((int)hostScene.World.TickCount,
				joinerMate.Controls, joinerMate.Target?.ListIndex ?? -1, default, false,
				new CoopCockpit(joinerMate.Weapons.Selected, joinerMate.Weapons.Group, joinerMate.Weapons.AutoTrack,
					joinerMate.Weapons.SingleFire, joinerMate.Shields.Balance,
					joinerMate.Weapons.Slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.Linked ?? false).ToArray(),
					joinerMate.Weapons.Slots.Select(mount => mount?.PodButton ?? false).ToArray(),
					joinerMate.Weapons.CaptureNetworkChain()));

			CoopRuntime.Session = hostSession;
			CoopRuntime.ApplyJoinerInputs(hostScene.World, hostScene);
			hostScene.World.Tick();
			CoopRuntime.HostTick(hostScene.World, hostScene);
			foreach (var mount in hostMate.Weapons.Mounts) {
				if (mount.FlashCell != 0 || mount.RefireTimer != 0) {
					fired.Add(mount.MountIndex);
				}
			}

			advanced |= hostMate.Weapons.Selected != start;

			CoopRuntime.Session = joinerSession;
			joinerSession.SetSnapshotForTest(WorldSnapshot.Write(hostScene.World));
			CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);
			joinerMate.Weapons.PerFrameUpdate();
			Assert.Equal(hostMate.Weapons.Selected, joinerMate.Weapons.Selected);
			Assert.Equal(
				hostMate.Weapons.Mounts.Select(mount => mount.RefireTimer),
				joinerMate.Weapons.Mounts.Select(mount => mount.RefireTimer));

			if (advanced && fired.Count >= 2) {
				break;
			}
		}

		Assert.True(advanced, "Holding fire never advanced the joiner mate off the first weapon.");
		Assert.True(fired.Count >= 2, "Holding fire never fired a second chain weapon.");
		Assert.False(hostMate.Weapons.SingleFire);
	}

	[Fact]
	public void HostAppliesJoinerTorsoAndWeaponSelection() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, _, mate, scriptPath) = loaded;
		var session = new CoopSession(CoopRole.Host, install, "test");
		session.OccupySlotForTest(1);
		CoopRuntime.Session = session;
		CoopRuntime.BindMission(scene);
		Assert.True(mate.HumanPiloted);

		int other = mate.Weapons.Mounts.Select(mount => mount.MountIndex)
			.First(index => index != mate.Weapons.Selected);
		session.LatestInputs[1] = new CoopInput((int)scene.World.TickCount,
			new MechControls(0, 0, TorsoTwist: MechControls.AxisFull), mate.Target?.ListIndex ?? -1,
			default, false, new CoopCockpit(other, mate.Weapons.Group, false, true, mate.Shields.Balance,
				mate.Weapons.Slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
				mate.Weapons.Slots.Select(mount => mount?.Linked ?? false).ToArray(),
				mate.Weapons.Slots.Select(mount => mount?.PodButton ?? false).ToArray(),
				mate.Weapons.CaptureNetworkChain()));

		for (int i = 0; i < 40; i++) {
			CoopRuntime.ApplyJoinerInputs(scene.World, scene);
			scene.World.Tick();
		}

		Assert.Equal(other, mate.Weapons.Selected);
		Assert.NotEqual((short)0, mate.TorsoTwistAngle);

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		var copy = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);
		var copyMate = copy.World.Objects.OfType<MechObject>().First(mech => mech.ListIndex == mate.ListIndex);
		Assert.Equal(other, copyMate.Weapons.Selected);
		Assert.Equal(mate.TorsoTwistAngle, copyMate.TorsoTwistAngle);

		var content = GameInstall.MountSimulator(install);
		var art = CockpitArt.Load(content, copyMate.Name, copy.Theater.PaletteName);
		Assert.NotNull(art);
		var rows = WeaponRowState.Build(copyMate.Weapons, art!.Gau.WeaponListTotal, art.Strings);
		Assert.Contains(rows, row => row.Selected);
	}

	[Fact]
	public void JoinerFireKeepsSpentAmmoMissilesAndEnergy() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, hostScene, _, hostMate, scriptPath) = loaded;
		var joinerScene = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var joinerMate = CoopRuntime.SquadMachine(joinerScene, 1);
		Assert.NotNull(joinerMate);

		var hostSession = new CoopSession(CoopRole.Host, install, "test");
		hostSession.OccupySlotForTest(1);
		var joinerSession = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		CoopRuntime.Session = hostSession;
		CoopRuntime.BindMission(hostScene);
		CoopRuntime.Session = joinerSession;
		CoopRuntime.BindMission(joinerScene);

		var ammoMounts = hostMate.Weapons.Mounts
			.Where(mount => mount.Kind == WeaponMountKind.Ammunition && mount.ChargeTarget > 0)
			.ToList();
		Assert.NotEmpty(ammoMounts);

		var startRounds = ammoMounts.ToDictionary(mount => mount.MountIndex, mount => mount.ChargeTarget);
		short startEnergy = hostMate.EnergyPool;
		var startCapacitors = hostMate.Weapons.Mounts
			.Where(mount => mount.Kind is WeaponMountKind.Energy or WeaponMountKind.Elf)
			.ToDictionary(mount => mount.MountIndex, mount => mount.Charge);

		foreach (var ammo in ammoMounts) {
			Assert.True(hostMate.Weapons.Select(ammo.MountIndex));
			Assert.True(joinerMate!.Weapons.Select(ammo.MountIndex));
			short before = hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget;
			for (int i = 0; i < 40; i++) {
				StepJoinerHost(hostSession, joinerSession, hostScene, joinerScene, joinerMate, fire: true);
			}

			short after = hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget;
			Assert.True(after < before,
				$"{ammo.Name} still holds {after} rounds after the joiner fired it.");
			Assert.Equal(after, joinerMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget);
			Assert.Equal(hostMate.Weapons.Slots[ammo.MountIndex]!.Rounds,
				joinerMate.Weapons.Slots[ammo.MountIndex]!.Rounds);
		}

		foreach (var ammo in ammoMounts) {
			Assert.True(hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget < startRounds[ammo.MountIndex],
				$"{ammo.Name} rounds reset after later shots.");
		}

		var energy = joinerMate!.Weapons.Mounts
			.FirstOrDefault(mount => mount.Kind is WeaponMountKind.Energy or WeaponMountKind.Elf);
		if (energy != null) {
			Assert.True(joinerMate.Weapons.Select(energy.MountIndex));
			short beforePower = energy.ChargeTarget;
			energy.AdjustPower(raise: false);
			short lowered = energy.ChargeTarget;
			Assert.True(lowered < beforePower);
			for (int i = 0; i < 20; i++) {
				StepJoinerHost(hostSession, joinerSession, hostScene, joinerScene, joinerMate, fire: true);
			}

			short hostPower = hostMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
			short joinerPower = joinerMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
			Assert.True(hostPower < beforePower, "The joiner's lowered energy power never reached the host.");
			Assert.InRange(hostPower, lowered - 2, lowered);
			Assert.InRange(joinerPower, lowered - 2, lowered);
			Assert.Equal(hostMate.Weapons.Slots[energy.MountIndex]!.Charge,
				joinerMate.Weapons.Slots[energy.MountIndex]!.Charge);
			Assert.True(hostMate.Weapons.Slots[energy.MountIndex]!.Charge < startCapacitors[energy.MountIndex]
				|| hostMate.EnergyPool < startEnergy,
				"Firing the energy weapon never spent capacitor or pool energy.");
		}

		hostMate.DrainEnergyPoolForTest();
		CoopRuntime.Session = hostSession;
		CoopRuntime.HostTick(hostScene.World, hostScene);
		joinerSession.SetSnapshotForTest(WorldSnapshot.Write(hostScene.World));
		CoopRuntime.Session = joinerSession;
		CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);

		Assert.Equal(hostMate.EnergyPool, joinerMate.EnergyPool);
		Assert.Equal(hostMate.Shields.Front, joinerMate.Shields.Front);
		Assert.Equal(hostMate.Shields.Rear, joinerMate.Shields.Rear);
		foreach (var mount in hostMate.Weapons.Mounts) {
			var joinerMount = joinerMate.Weapons.Slots[mount.MountIndex];
			Assert.NotNull(joinerMount);
			Assert.Equal(mount.ChargeTarget, joinerMount!.ChargeTarget);
			Assert.Equal(mount.Charge, joinerMount.Charge);
			Assert.Equal(mount.Selectable, joinerMount.Selectable);
		}
	}

	[Fact]
	public void TwoJoinersKeepSpentAmmoMissilesAndEnergy() {
		short previousDelta = SimClock.TickDelta;
		SimClock.TickDelta = SimClock.VanillaTickDelta;
		try {
			TwoJoinersKeepSpentAmmoMissilesAndEnergyCore();
		} finally {
			SimClock.TickDelta = previousDelta;
		}
	}

	private void TwoJoinersKeepSpentAmmoMissilesAndEnergyCore() {
		if (Load(minimumSquad: 3) is not { } loaded) {
			return;
		}

		var (install, hostScene, _, _, scriptPath) = loaded;
		var hostMate1 = CoopRuntime.SquadMachine(hostScene, 1);
		var hostMate2 = CoopRuntime.SquadMachine(hostScene, 2);
		Assert.NotNull(hostMate1);
		Assert.NotNull(hostMate2);

		var joiner1Scene = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var joiner2Scene = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		var joiner1Mate = CoopRuntime.SquadMachine(joiner1Scene, 1);
		var joiner2Mate = CoopRuntime.SquadMachine(joiner2Scene, 2);
		Assert.NotNull(joiner1Mate);
		Assert.NotNull(joiner2Mate);

		var hostSession = new CoopSession(CoopRole.Host, install, "test");
		hostSession.OccupySlotForTest(1);
		hostSession.OccupySlotForTest(2);
		var joiner1Session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 1 };
		var joiner2Session = new CoopSession(CoopRole.Joiner, install, "test") { AssignedSlot = 2 };
		CoopRuntime.Session = hostSession;
		CoopRuntime.BindMission(hostScene);
		CoopRuntime.Session = joiner1Session;
		CoopRuntime.BindMission(joiner1Scene);
		CoopRuntime.Session = joiner2Session;
		CoopRuntime.BindMission(joiner2Scene);
		Assert.True(hostMate1!.HumanPiloted);
		Assert.True(hostMate2!.HumanPiloted);

		FireJoinerAmmo(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate1, joiner1Mate!, hostMate2, slot: 1);
		FireJoinerAmmo(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate2, joiner2Mate!, hostMate1, slot: 2);
		FireJoinerEnergy(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate1, joiner1Mate, slot: 1);
		FireJoinerEnergy(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate2, joiner2Mate, slot: 2);
		CheckJoinerSnapshot(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate1, joiner1Mate);
		CheckJoinerSnapshot(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene, joiner2Scene,
			hostMate2, joiner2Mate);
	}

	[Fact]
	public void HumanSquadmateTorsoTurnsAndSnapshotKeepsTheGunPose() {
		if (Load() is not { } loaded) {
			return;
		}

		var (install, scene, host, mate, scriptPath) = loaded;
		mate.HumanPiloted = true;
		mate.Controls = new MechControls(0, 0, TorsoTwist: MechControls.AxisFull);
		host.Controls = new MechControls(0, 0, TorsoTwist: MechControls.AxisFull);
		for (int i = 0; i < 40; i++) {
			scene.World.Tick();
		}

		Assert.NotEqual((short)0, host.TorsoTwistAngle);
		Assert.NotEqual((short)0, mate.TorsoTwistAngle);
		host.ApplyNetworkAnimation(host.Thread?.Capture());
		mate.ApplyNetworkAnimation(mate.Thread?.Capture());

		var gun = mate.Weapons.Mounts.First();
		var hostGun = host.Weapons.Mounts.First();
		var mateFrame = gun.ModelFrame(mate);
		var hostFrame = hostGun.ModelFrame(host);

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		var copy = MissionScene.Load(GameInstall.MountSimulator(install), scriptPath);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);

		var copyHost = copy.World.PlayerMech!;
		var copyMate = copy.World.Objects.OfType<MechObject>().First(mech => mech.ListIndex == mate.ListIndex);
		Assert.Equal(host.TorsoTwistAngle, copyHost.TorsoTwistAngle);
		Assert.Equal(mate.TorsoTwistAngle, copyMate.TorsoTwistAngle);
		Assert.Equal(mate.Weapons.Selected, copyMate.Weapons.Selected);

		var copyMateFrame = copyMate.Weapons.Mounts.First().ModelFrame(copyMate);
		var copyHostFrame = copyHost.Weapons.Mounts.First().ModelFrame(copyHost);
		Assert.Equal(mateFrame.X, copyMateFrame.X);
		Assert.Equal(mateFrame.Y, copyMateFrame.Y);
		Assert.Equal(mateFrame.Z, copyMateFrame.Z);
		Assert.Equal(hostFrame.X, copyHostFrame.X);
		Assert.Equal(hostFrame.Y, copyHostFrame.Y);
		Assert.Equal(hostFrame.Z, copyHostFrame.Z);
	}

	private static void FireJoinerAmmo(CoopSession hostSession, CoopSession joiner1Session,
			CoopSession joiner2Session, MissionScene hostScene, MissionScene joiner1Scene,
			MissionScene joiner2Scene, MechObject hostMate, MechObject joinerMate, MechObject otherHostMate,
			byte slot) {
		var ammoMounts = hostMate.Weapons.Mounts
			.Where(mount => mount.Kind == WeaponMountKind.Ammunition && mount.ChargeTarget > 0)
			.ToList();
		Assert.NotEmpty(ammoMounts);

		var startRounds = ammoMounts.ToDictionary(mount => mount.MountIndex, mount => mount.ChargeTarget);
		var otherStart = otherHostMate.Weapons.Mounts
			.Where(mount => mount.Kind == WeaponMountKind.Ammunition)
			.ToDictionary(mount => mount.MountIndex, mount => mount.ChargeTarget);

		foreach (var ammo in ammoMounts) {
			Assert.True(hostMate.Weapons.Select(ammo.MountIndex));
			Assert.True(joinerMate.Weapons.Select(ammo.MountIndex));
			short before = hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget;
			for (int i = 0; i < 40; i++) {
				Assert.True(joinerMate.Weapons.Select(ammo.MountIndex));
				StepTwoJoiners(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene,
					joiner2Scene, fireSlot: slot);
			}

			short after = hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget;
			Assert.True(after < before,
				$"{hostMate.Name} {ammo.Name} still holds {after} rounds after joiner slot {slot} fired it.");
			Assert.Equal(after, joinerMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget);
			Assert.Equal(hostMate.Weapons.Slots[ammo.MountIndex]!.Rounds,
				joinerMate.Weapons.Slots[ammo.MountIndex]!.Rounds);
		}

		foreach (var ammo in ammoMounts) {
			Assert.True(hostMate.Weapons.Slots[ammo.MountIndex]!.ChargeTarget < startRounds[ammo.MountIndex],
				$"{hostMate.Name} {ammo.Name} rounds reset after later shots.");
		}

		foreach (var (index, rounds) in otherStart) {
			Assert.Equal(rounds, otherHostMate.Weapons.Slots[index]!.ChargeTarget);
		}
	}

	private static void FireJoinerEnergy(CoopSession hostSession, CoopSession joiner1Session,
			CoopSession joiner2Session, MissionScene hostScene, MissionScene joiner1Scene,
			MissionScene joiner2Scene, MechObject hostMate, MechObject joinerMate, byte slot) {
		var energy = joinerMate.Weapons.Mounts
			.FirstOrDefault(mount => mount.Kind is WeaponMountKind.Energy or WeaponMountKind.Elf);
		if (energy == null) {
			return;
		}

		short startEnergy = hostMate.EnergyPool;
		int startCharge = hostMate.Weapons.Slots[energy.MountIndex]!.Charge;
		Assert.True(joinerMate.Weapons.Select(energy.MountIndex));
		bool spent = false;
		for (int i = 0; i < 200; i++) {
			Assert.True(joinerMate.Weapons.Select(energy.MountIndex));
			StepTwoJoiners(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene,
				joiner2Scene, fireSlot: slot);
			if (hostMate.Weapons.Slots[energy.MountIndex]!.Charge < startCharge
					|| hostMate.EnergyPool < startEnergy) {
				spent = true;
				break;
			}
		}

		Assert.True(spent,
			$"Joiner slot {slot} {hostMate.Name} {energy.Name} never spent capacitor or pool energy.");
		Assert.Equal(hostMate.Weapons.Slots[energy.MountIndex]!.Charge,
			joinerMate.Weapons.Slots[energy.MountIndex]!.Charge);

		short beforePower = joinerMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
		joinerMate.Weapons.Slots[energy.MountIndex]!.AdjustPower(raise: false);
		short lowered = joinerMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
		Assert.True(lowered < beforePower);
		for (int i = 0; i < 20; i++) {
			Assert.True(joinerMate.Weapons.Select(energy.MountIndex));
			StepTwoJoiners(hostSession, joiner1Session, joiner2Session, hostScene, joiner1Scene,
				joiner2Scene, fireSlot: slot);
		}

		short hostPower = hostMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
		short joinerPower = joinerMate.Weapons.Slots[energy.MountIndex]!.ChargeTarget;
		Assert.True(hostPower < beforePower,
			$"Joiner slot {slot}'s lowered energy power never reached the host.");
		Assert.InRange(hostPower, lowered - 2, lowered);
		Assert.InRange(joinerPower, lowered - 2, lowered);
		Assert.Equal(hostMate.Weapons.Slots[energy.MountIndex]!.Charge,
			joinerMate.Weapons.Slots[energy.MountIndex]!.Charge);
	}

	private static void CheckJoinerSnapshot(CoopSession hostSession, CoopSession joiner1Session,
			CoopSession joiner2Session, MissionScene hostScene, MissionScene joiner1Scene,
			MissionScene joiner2Scene, MechObject hostMate, MechObject joinerMate) {
		hostMate.DrainEnergyPoolForTest();
		CoopRuntime.Session = hostSession;
		CoopRuntime.HostTick(hostScene.World, hostScene);
		byte[] snapshot = WorldSnapshot.Write(hostScene.World);
		joiner1Session.SetSnapshotForTest(snapshot);
		joiner2Session.SetSnapshotForTest(snapshot);
		PresentJoiner(joiner1Session, joiner1Scene, 1);
		PresentJoiner(joiner2Session, joiner2Scene, 2);

		Assert.Equal(hostMate.EnergyPool, joinerMate.EnergyPool);
		Assert.Equal(hostMate.Shields.Front, joinerMate.Shields.Front);
		Assert.Equal(hostMate.Shields.Rear, joinerMate.Shields.Rear);
		foreach (var mount in hostMate.Weapons.Mounts) {
			var joinerMount = joinerMate.Weapons.Slots[mount.MountIndex];
			Assert.NotNull(joinerMount);
			Assert.Equal(mount.ChargeTarget, joinerMount!.ChargeTarget);
			Assert.Equal(mount.Charge, joinerMount.Charge);
			Assert.Equal(mount.Selectable, joinerMount.Selectable);
		}
	}

	private static void StepJoinerHost(CoopSession hostSession, CoopSession joinerSession,
			MissionScene hostScene, MissionScene joinerScene, MechObject joinerMate, bool fire) {
		CoopRuntime.Session = joinerSession;
		joinerMate.Controls = new MechControls(0, 0, Fire: fire);
		joinerMate.Weapons.PerFrameUpdate();
		hostSession.LatestInputs[1] = new CoopInput((int)hostScene.World.TickCount,
			joinerMate.Controls, joinerMate.Target?.ListIndex ?? -1, default, false,
			CaptureCockpit(joinerMate));

		CoopRuntime.Session = hostSession;
		CoopRuntime.ApplyJoinerInputs(hostScene.World, hostScene);
		hostScene.World.Tick();
		CoopRuntime.HostTick(hostScene.World, hostScene);

		CoopRuntime.Session = joinerSession;
		joinerSession.SetSnapshotForTest(WorldSnapshot.Write(hostScene.World));
		CoopRuntime.JoinerPresent(joinerScene.World, joinerScene, joinerMate, 1f);
	}

	private static void StepTwoJoiners(CoopSession hostSession, CoopSession joiner1Session,
			CoopSession joiner2Session, MissionScene hostScene, MissionScene joiner1Scene,
			MissionScene joiner2Scene, byte fireSlot) {
		var joiner1Mate = CoopRuntime.SquadMachine(joiner1Scene, 1)!;
		var joiner2Mate = CoopRuntime.SquadMachine(joiner2Scene, 2)!;
		joiner1Mate.Controls = new MechControls(0, 0, Fire: fireSlot == 1);
		joiner2Mate.Controls = new MechControls(0, 0, Fire: fireSlot == 2);
		joiner1Mate.Weapons.PerFrameUpdate();
		joiner2Mate.Weapons.PerFrameUpdate();
		hostSession.LatestInputs[1] = new CoopInput((int)hostScene.World.TickCount,
			joiner1Mate.Controls, joiner1Mate.Target?.ListIndex ?? -1, default, false,
			CaptureCockpit(joiner1Mate));
		hostSession.LatestInputs[2] = new CoopInput((int)hostScene.World.TickCount,
			joiner2Mate.Controls, joiner2Mate.Target?.ListIndex ?? -1, default, false,
			CaptureCockpit(joiner2Mate));

		CoopRuntime.Session = hostSession;
		CoopRuntime.ApplyJoinerInputs(hostScene.World, hostScene);
		hostScene.World.Tick();
		CoopRuntime.HostTick(hostScene.World, hostScene);

		byte[] snapshot = WorldSnapshot.Write(hostScene.World);
		joiner1Session.SetSnapshotForTest(snapshot);
		joiner2Session.SetSnapshotForTest(snapshot);
		PresentJoiner(joiner1Session, joiner1Scene, 1);
		PresentJoiner(joiner2Session, joiner2Scene, 2);
	}

	private static void PresentJoiner(CoopSession session, MissionScene scene, byte slot) {
		CoopRuntime.Session = session;
		CoopRuntime.JoinerPresent(scene.World, scene, CoopRuntime.SquadMachine(scene, slot), 1f);
	}

	private static CoopCockpit CaptureCockpit(MechObject pilot) =>
		new(pilot.Weapons.Selected, pilot.Weapons.Group, pilot.Weapons.AutoTrack,
			pilot.Weapons.SingleFire, pilot.Shields.Balance,
			pilot.Weapons.Slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
			pilot.Weapons.Slots.Select(mount => mount?.Linked ?? false).ToArray(),
			pilot.Weapons.Slots.Select(mount => mount?.PodButton ?? false).ToArray(),
			pilot.Weapons.CaptureNetworkChain());

	private (string Install, MissionScene Scene, MechObject Host, MechObject Mate, string ScriptPath)? Load(
			int minimumSquad = 2) {
		if (GameInstall.Locate(null) is not { } install) {
			return null;
		}

		var handoff = ShellTrainingLaunch.Write(_root, GameInstall.MountShell(install), SimulatorPreferences.Defaults(),
			row: ShellPracticeScreen.RowCount, instantAction: true, new SimRandom(),
			new short[MissionGenerator.ClearListLength], held: null,
			out string? failure, wholeSquad: true, minimumSquad: minimumSquad);
		if (handoff == null) {
			Assert.Fail(failure);
			return null;
		}

		var scene = MissionScene.Load(GameInstall.MountSimulator(install), handoff.ScriptPath);
		if (scene.PlayerMech is not { } host) {
			return null;
		}

		var mate = CoopRuntime.SquadMachine(scene, 1);
		return mate == null ? null : (install, scene, host, mate, handoff.ScriptPath);
	}
}
