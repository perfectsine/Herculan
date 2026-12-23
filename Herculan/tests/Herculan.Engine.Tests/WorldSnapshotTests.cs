using HercWorks.Core.Io.Transform.Common;
using Herculan.Engine.Numerics;
using Herculan.Es2.Content;
using Herculan.Es2.Cockpit;
using Herculan.Es2.Install;
using Herculan.Es2.Net;
using Herculan.Es2.Scene;
using Herculan.Es2.Shell;
using Herculan.Es2.Sim;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// A snapshot written from a ticked world and applied to a second load of the same handoff.
/// Skips silently when no Earthsiege 2 install can be found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class WorldSnapshotTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), "herculan-tests", "snap-" + Guid.NewGuid().ToString("N"));

	public void Dispose() {
		try {
			Directory.Delete(_root, recursive: true);
		} catch (IOException) {
		}
	}

	[Fact]
	public void SnapshotRoundTripKeepsHostPoseAndSlotAssign() {
		if (Load() is not { } loaded) {
			return;
		}

		var (scene, host, mate, scriptPath) = loaded;
		Assert.Same(mate, CoopRuntime.SquadMachine(scene, 1));
		mate.HumanPiloted = true;
		host.Controls = new MechControls(0, -MechControls.AxisFull);
		for (int i = 0; i < 40; i++) {
			scene.World.Tick();
		}

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		var copy = MissionScene.Load(GameInstall.MountSimulator(GameInstall.Locate(null)!), scriptPath);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);

		Assert.Equal(host.Position, copy.World.PlayerMech!.Position);
		Assert.Equal(host.Heading, copy.World.PlayerMech.Heading);
		Assert.Equal(scene.World.TickCount, copy.World.TickCount);
		Assert.NotNull(host.Thread);
		Assert.Equal(host.Thread.Sequence, copy.World.PlayerMech.Thread!.Sequence);
		Assert.Equal(host.Thread.Frame, copy.World.PlayerMech.Thread.Frame);
		Assert.NotEqual((short)0, host.Throttle);
		Assert.Equal(host.Throttle, copy.World.PlayerMech.ExchangeCockpitThrottle(0));
		Assert.Equal(host.Shields.Balance, copy.World.PlayerMech.Shields.Balance);
		Assert.Equal(host.Weapons.Group, copy.World.PlayerMech.Weapons.Group);
		Assert.Equal(host.Weapons.AutoTrack, copy.World.PlayerMech.Weapons.AutoTrack);
		Assert.Equal(host.LockAcquired, copy.World.PlayerMech.LockAcquired);
		Assert.Equal(scene.World.GroundShapes.Count, copy.World.GroundShapes.Count);
		Assert.Equal(scene.World.Groups.Select(group => group.RouteCursor),
			copy.World.Groups.Select(group => group.RouteCursor));
		foreach (var obj in scene.World.Objects) {
			var copyObj = copy.World.Objects.First(other => other.ListIndex == obj.ListIndex);
			Assert.Equal(obj.Destroyed, copyObj.Destroyed);
			if (obj is BaseObject structure && copyObj is BaseObject copyStructure) {
				Assert.Equal(structure.ShowingHulk, copyStructure.ShowingHulk);
				Assert.Equal(structure.ScannerActive, copyStructure.ScannerActive);
			}
		}

		Assert.False(copy.World.Mission.MatchOver);
	}

	[Fact]
	public void SnapshotRoundTripKeepsMatchEndForJoinersLeavingTheMission() {
		if (Load() is not { } loaded) {
			return;
		}

		var (scene, _, mate, scriptPath) = loaded;
		mate.HumanPiloted = true;
		scene.World.Tick();
		scene.World.Mission.NoteMatchEnd(quitGame: false, MissionStatus.Complete);

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		var copy = MissionScene.Load(GameInstall.MountSimulator(GameInstall.Locate(null)!), scriptPath);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);
		WorldSnapshot.Apply(copy.World, snapshot, previous: snapshot, alpha: 0.5f);

		Assert.True(copy.World.Mission.MatchOver);
		Assert.False(copy.World.Mission.MatchQuitGame);
		Assert.Equal(MissionStatus.Complete, copy.World.Mission.MatchEndStatus);
		Assert.Equal(MissionStatus.Complete, copy.World.Mission.PendingAlert);
	}

	[Fact]
	public void SnapshotRoundTripKeepsShotsBeamsAndMuzzleFlash() {
		if (Load() is not { } loaded) {
			return;
		}

		var (scene, host, mate, scriptPath) = loaded;
		mate.HumanPiloted = true;
		host.Controls = new MechControls(0, 0, Fire: true);
		bool sawShot = false;
		bool sawFlash = false;
		for (int i = 0; i < 80; i++) {
			scene.World.Tick();
			sawShot |= scene.World.Projectiles.Count + scene.World.RocketsInFlight.Count + scene.World.Tracers.Count > 0;
			sawFlash |= host.Weapons.Mounts.Any(mount => mount.FlashCell != 0);
			if (sawShot && sawFlash) {
				break;
			}
		}

		Assert.True(sawShot, "The host never put a shot, rocket or beam on the field.");
		Assert.True(sawFlash, "The host never lit a muzzle flash.");

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		var copy = MissionScene.Load(GameInstall.MountSimulator(GameInstall.Locate(null)!), scriptPath);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);
		WorldSnapshot.Apply(copy.World, snapshot, previous: snapshot, alpha: 0.5f);

		Assert.Equal(scene.World.Projectiles.Count, copy.World.Projectiles.Count);
		Assert.Equal(scene.World.RocketsInFlight.Count, copy.World.RocketsInFlight.Count);
		Assert.Equal(scene.World.Tracers.Count, copy.World.Tracers.Count);
		Assert.Equal(
			host.Weapons.Mounts.Select(mount => mount.FlashCell),
			copy.World.PlayerMech!.Weapons.Mounts.Select(mount => mount.FlashCell));
		Assert.Equal(
			host.Weapons.Mounts.Select(mount => mount.RefireTimer),
			copy.World.PlayerMech.Weapons.Mounts.Select(mount => mount.RefireTimer));
		if (scene.World.Projectiles.Count > 0) {
			Assert.Equal(scene.World.Projectiles[0].Position, copy.World.Projectiles[0].Position);
			Assert.Equal(scene.World.Projectiles[0].Euler, copy.World.Projectiles[0].Euler);
			Assert.Equal(scene.World.Projectiles[0].AnimationFrame, copy.World.Projectiles[0].AnimationFrame);
		}

		if (scene.World.Tracers.Count > 0) {
			Assert.Equal(scene.World.Tracers[0].Start, copy.World.Tracers[0].Start);
			Assert.Equal(scene.World.Tracers[0].End, copy.World.Tracers[0].End);
		}
	}

	[Fact]
	public void SnapshotRoundTripSurvivesEnemyKillAndKeepsRadarPaint() {
		if (Load(row: 9) is not { } loaded) {
			return;
		}

		var (scene, host, mate, scriptPath) = loaded;
		mate.HumanPiloted = true;
		host.ToggleScanner();
		mate.SetScanner(true);

		foreach (var group in scene.World.Groups) {
			group.DeploymentAction?.Activate(scene.World);
		}

		MechObject? enemy = null;
		for (int i = 0; i < 1500 && enemy == null; i++) {
			scene.World.Tick();
			enemy = scene.World.Objects.OfType<MechObject>()
				.FirstOrDefault(mech => mech.Side == MissionSide.Cybrid && !mech.Neutralised
					&& !mech.AwaitingDeployment);
		}

		Assert.True(enemy != null, "No live Cybrid HERC appeared. Objects: "
			+ string.Join(", ", scene.World.Objects.Select(obj =>
				$"{obj.GetType().Name}/{obj.Side}/{obj.TargetClass}/dead={obj.Neutralised}/wait={obj.AwaitingDeployment}")));
		enemy!.ApplyComponentDamage(scene.World, 0, 30000, host);
		Assert.True(enemy.Destroyed);

		var copy = MissionScene.Load(GameInstall.MountSimulator(GameInstall.Locate(null)!), scriptPath);
		byte[]? previous = null;
		for (int i = 0; i < 40; i++) {
			scene.World.Tick();
			byte[] tickSnapshot = WorldSnapshot.Write(scene.World);
			WorldSnapshot.Apply(copy.World, tickSnapshot, previous, alpha: 1f);
			previous = tickSnapshot;
			foreach (var obj in copy.World.Objects) {
				_ = obj.NodeTransform(0);
				if (obj is MechObject mech) {
					_ = mech.AimPoint;
					_ = mech.CameraNodeTransform;
				}
			}
		}

		byte[] snapshot = WorldSnapshot.Write(scene.World);
		WorldSnapshot.Apply(copy.World, snapshot, previous: null, alpha: 1f);
		WorldSnapshot.Apply(copy.World, snapshot, previous: snapshot, alpha: 0.5f);

		var copyEnemy = copy.World.Objects.OfType<MechObject>()
			.First(mech => mech.ListIndex == enemy.ListIndex);
		Assert.True(copyEnemy.Destroyed);
		Assert.False(copyEnemy.AwaitingDeployment);
		Assert.Equal(enemy.Thread?.Sequence, copyEnemy.Thread?.Sequence);
		Assert.Equal(enemy.Thread?.Frame, copyEnemy.Thread?.Frame);
		if (enemy.CellFrames is { } hostCells && copyEnemy.CellFrames is { } copyCells) {
			for (int cell = 0; cell < Herculan.Engine.Anim.ShapeCellFrames.SequenceCount; cell++) {
				Assert.Equal(hostCells[cell], copyCells[cell]);
			}
		}

		foreach (var obj in scene.World.Objects) {
			var copyObj = copy.World.Objects.First(other => other.ListIndex == obj.ListIndex);
			Assert.Equal(obj.RadarVisible, copyObj.RadarVisible);
			if (obj is MechObject mech && copyObj is MechObject copyMech) {
				Assert.Equal(mech.Scanner, copyMech.Scanner);
			}
		}

		var painted = scene.World.Objects.Where(obj => obj.Side == MissionSide.Cybrid && obj.RadarVisible).ToList();
		Assert.True(painted.Count > 0 || scene.World.Objects.OfType<MechObject>()
			.Any(mech => mech.Side == MissionSide.Cybrid && mech.Destroyed),
			"The host never painted a Cybrid and never left a wreck.");
		foreach (var obj in painted) {
			Assert.True(copy.World.Objects.First(other => other.ListIndex == obj.ListIndex).RadarVisible);
		}

		var joinerRadar = MfdScanner.Build(copy.World.Objects.OfType<MechObject>()
				.First(mech => mech.ListIndex == mate.ListIndex),
			copy.World.Objects, selected: null, MfdScannerState.Empty, copy.World.Tweaks);
		var hostRadar = MfdScanner.Build(mate, scene.World.Objects, selected: null, MfdScannerState.Empty,
			scene.World.Tweaks);
		Assert.Equal(hostRadar.Contacts.Count, joinerRadar.Contacts.Count);
		Assert.Equal(scene.World.Effects.ImpactEffects.Count, copy.World.Effects.ImpactEffects.Count);
		Assert.Equal(scene.World.Effects.DebrisInFlight.Count, copy.World.Effects.DebrisInFlight.Count);
		Assert.Equal(scene.World.Effects.Fires.Count, copy.World.Effects.Fires.Count);
		Assert.Equal(scene.World.DropPods.Count, copy.World.DropPods.Count);
		Assert.Equal(scene.World.GroundShapes.Count, copy.World.GroundShapes.Count);
		if (scene.World.Effects.ImpactEffects.Count > 0) {
			Assert.Equal(scene.World.Effects.ImpactEffects[0].TypeId, copy.World.Effects.ImpactEffects[0].TypeId);
			Assert.Equal(scene.World.Effects.ImpactEffects[0].Frame, copy.World.Effects.ImpactEffects[0].Frame);
		}
	}

	private (MissionScene Scene, MechObject Host, MechObject Mate, string ScriptPath)? Load(int row = 0) {
		if (GameInstall.Locate(null) is not { } install) {
			return null;
		}

		var handoff = ShellTrainingLaunch.Write(_root, GameInstall.MountShell(install), SimulatorPreferences.Defaults(),
			row, instantAction: true, new SimRandom(), new short[MissionGenerator.ClearListLength], held: null,
			out string? failure, wholeSquad: true, minimumSquad: 2);
		if (handoff == null) {
			Assert.Fail(failure);
			return null;
		}

		var scene = MissionScene.Load(GameInstall.MountSimulator(install), handoff.ScriptPath);
		if (scene.PlayerMech is not { } host) {
			return null;
		}

		var mate = CoopRuntime.SquadMachine(scene, 1);
		return mate == null ? null : (scene, host, mate, handoff.ScriptPath);
	}
}
