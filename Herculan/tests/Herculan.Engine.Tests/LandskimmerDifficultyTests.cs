using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Io.Transform.Dbsim;
using Herculan.Engine.Content;
using Herculan.Engine.Numerics;
using Herculan.Engine.Settings;
using Herculan.Es2.Content;
using Herculan.Es2.Install;
using Herculan.Es2.Net;
using Herculan.Es2.Scene;
using Herculan.Es2.Settings;
using Herculan.Es2.Shell;
using Herculan.Es2.Sim;
using Herculan.Es2.Sim.Ai;
using Herculan.Es2.Terrain;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The opt-in Landskimmer difficulty tactics. Off, and on at Rookie, flyer AI and flyer damage stay
/// retail. Simulation cases skip when no Earthsiege 2 install is found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class LandskimmerDifficultyTests {
	[Fact]
	public void TheTweakIsOffByDefaultAndRecommendedOn() {
		Assert.False(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics.DefaultValue);
		Assert.True(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics.RecommendedValue);
		Assert.Contains(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics,
			Es2TweakSettingDefinitions.All);
	}

	[Fact]
	public void TheProfileStaysRetailUntilTheTweakIsOnAboveRookie() {
		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);

		world.Difficulty = 3;
		Assert.Equal(FlyerDifficultyProfile.Retail, FlyerDifficultyProfile.For(world));
		Assert.False(FlyerDifficultyProfile.Retail.AimedShots);
		Assert.Equal(30000, FlyerDifficultyProfile.Retail.MissileRange);
		Assert.Equal(65000, FlyerDifficultyProfile.Retail.AttackRunRange);
		Assert.Equal(0x5dc, FlyerDifficultyProfile.Retail.RefireDelay);
		Assert.Equal(1024, FlyerDifficultyProfile.DamageScaleFor(world, owner: null));

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, true);
		world.Difficulty = 0;
		Assert.Equal(FlyerDifficultyProfile.Retail, FlyerDifficultyProfile.For(world));

		world.Difficulty = 1;
		var regular = FlyerDifficultyProfile.For(world);
		Assert.True(regular.FightBack);
		Assert.True(regular.HuntAfterNamedTarget);
		Assert.False(regular.AllowThrottle);
		Assert.False(regular.SplitPasses);
		Assert.False(regular.EliteCoordination);
		Assert.Equal(100000, regular.SquadSearchRange);
		Assert.Equal(100000, regular.SquadCommitRange);
		Assert.Equal(80000, regular.AttackTurnInRange);
		Assert.Equal(1600, regular.FiringError);
		Assert.True(regular.GunsWithMissile);
		Assert.True(regular.HoldSquadLock);
		Assert.True(regular.AimedShots);
		Assert.Equal(50000, regular.MissileRange);
		Assert.Equal(65000, regular.AttackRunRange);
		Assert.Equal(0x5dc, regular.RefireDelay);
		Assert.Equal(1280, regular.DamageScaleQ10);

		world.Difficulty = 2;
		var veteran = FlyerDifficultyProfile.For(world);
		Assert.True(veteran.AllowThrottle);
		Assert.True(veteran.BetterLead);
		Assert.True(veteran.SplitPasses);
		Assert.True(veteran.WingmanMayPeel);
		Assert.False(veteran.EliteCoordination);
		Assert.Equal(140000, veteran.SquadSearchRange);
		Assert.Equal(140000, veteran.SquadCommitRange);
		Assert.Equal(65000, veteran.AttackTurnInRange);
		Assert.Equal(2600, veteran.FiringError);
		Assert.True(veteran.AimedShots);
		Assert.Equal(50000, veteran.MissileRange);
		Assert.Equal(65000, veteran.AttackRunRange);
		Assert.Equal(0x4b0, veteran.RefireDelay);
		Assert.Equal(1920, veteran.DamageScaleQ10);

		world.Difficulty = 3;
		var elite = FlyerDifficultyProfile.For(world);
		Assert.True(elite.EliteCoordination);
		Assert.Equal(140000, elite.SquadSearchRange);
		Assert.Equal(200000, elite.SquadCommitRange);
		Assert.Equal(45000, elite.AttackTurnInRange);
		Assert.Equal(2800, elite.FiringError);
		Assert.True(elite.AimedShots);
		Assert.Equal(50000, elite.MissileRange);
		Assert.Equal(65000, elite.AttackRunRange);
		Assert.Equal(0x44c, elite.RefireDelay);
		Assert.Equal(2048, elite.DamageScaleQ10);
	}

	[Fact]
	public void FlyerDamageScaleAppliesOnlyToFlyersWithTheTweakOn() {
		if (SpawnFlyer() is not { } flyer) {
			return;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		world.Difficulty = 2;
		Assert.Equal(1024, FlyerDifficultyProfile.DamageScaleFor(world, flyer));

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, true);
		Assert.Equal(1920, FlyerDifficultyProfile.DamageScaleFor(world, flyer));
		Assert.Equal(1024, FlyerDifficultyProfile.DamageScaleFor(world, owner: null));
	}

	[Fact]
	public void SearchDestroyIgnoresACloseHumanUntilTheTweakIsOnAtRegular() {
		if (SearchScene(difficulty: 1, tweak: false, bindNamed: true) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Equal(FlyerBehaviourState.SearchAndDestroy, scene.Flyer.Behaviour.State);
		Assert.Null(scene.Flyer.Target);

		scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, true);
		scene.Flyer.Behaviour.DwellCountdown = 0;
		TickKnown(scene, 4);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
	}

	[Fact]
	public void RookieKeepsRetailSearchDestroyEvenWithTheTweakOn() {
		if (SearchScene(difficulty: 0, tweak: true, bindNamed: true) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Equal(FlyerBehaviourState.SearchAndDestroy, scene.Flyer.Behaviour.State);
		Assert.Null(scene.Flyer.Target);
	}

	[Fact]
	public void RegularFightsBackWhenShot() {
		if (SearchScene(difficulty: 1, tweak: true, nearbyVisible: false, bindNamed: true,
				nearbyOffset: 120000) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Null(scene.Flyer.Target);

		scene.Flyer.OnTakingFire(scene.World, scene.Nearby, 10);
		scene.Flyer.Behaviour.DwellCountdown = 0;
		TickKnown(scene, 4);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
	}

	[Fact]
	public void RegularRetargetsOntoASquadHercInsideCommitRange() {
		if (SearchScene(difficulty: 1, tweak: true, nearbyVisible: true, bindNamed: true,
				knowNamed: true, namedOffset: 80000, nearbyOffset: 25000) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
	}

	[Fact]
	public void RegularFindsAPassiveSquadHercInsideSearchRange() {
		if (SearchScene(difficulty: 1, tweak: true, nearbyVisible: false, bindNamed: true,
				knowNamed: true, namedOffset: 80000, nearbyOffset: 80000) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
		Assert.True(scene.Flyer.Detects(scene.Nearby));
	}

	[Fact]
	public void RegularTurnsOntoWhoeverShotItDuringANamedAttack() {
		if (SearchScene(difficulty: 1, tweak: true, nearbyVisible: true, bindNamed: true,
				knowNamed: true, nearbyOffset: 120000) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Same(scene.Named, scene.Flyer.Target);

		scene.Flyer.OnTakingFire(scene.World, scene.Nearby, 10);
		TickKnown(scene, 4);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
	}

	[Fact]
	public void RegularSearchDestroyDoesNotLockOntoABuilding() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		string root = Path.Combine(Path.GetTempPath(), "herculan-landskimmer-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(root, "data"));
		Directory.CreateDirectory(Path.Combine(root, "sav"));
		try {
			var slots = new List<ShellSaveSlot>();
			for (int i = 0; i < 10; i++) {
				slots.Add(new ShellSaveSlot($"GAME_{i}.SAV", $"{i + 1,2}. EMPTY", false, null));
			}

			slots.Add(new ShellSaveSlot("GAME_R.SAV", "RESUME", false, null));
			slots.Add(new ShellSaveSlot("GAME_T.SAV", "TRAINING", false, null));
			var saveScreen = new ShellSaveScreen(slots, canSave: false);
			var game = new GameInProgress(root, saveScreen, new ShellMainMenu(false),
				SimulatorPreferences.Defaults(), ShellCampaignMode.Campaign, null, ShellHangar.From(null),
				ShellWorkingFiles.ForSlot(root, -1));
			var loop = new ShellCampaignLoop(root, GameInstall.MountShell(install), game, saveScreen);
			Assert.True(loop.StartCampaign("TESTER", 2));
			Assert.True(loop.LoadCareerMission(@"msn\c1_01.msn"));
			var scene = MissionScene.Load(GameInstall.MountSimulator(install), game.WorkingFiles.Script!);
			scene.World.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
			scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, true);
			scene.World.Difficulty = 2;

			for (int t = 0; t < 1500; t++) {
				scene.World.Tick();
				foreach (var flyer in scene.World.Objects.OfType<FlyerObject>()) {
					if (flyer.AwaitingDeployment || flyer.Destroyed) {
						continue;
					}

					Assert.False(flyer.Target is BaseObject,
						$"a C1_01 Landskimmer took building {flyer.Target} while the player was still unknown");
				}
			}
		} finally {
			try {
				Directory.Delete(root, recursive: true);
			} catch (IOException) {
			}
		}
	}

	[Fact]
	public void RegularHuntsAfterTheNamedTargetIsDead() {
		if (SearchScene(difficulty: 1, tweak: true, nearbyVisible: true, bindNamed: true, knowNamed: true,
				nearbyOffset: 70000, nearbyIsSquad: false) is not { } scene) {
			return;
		}

		TickKnown(scene, 40);
		Assert.Same(scene.Named, scene.Flyer.Target);

		scene.Named.ApplyNetworkState(destroyed: true, default(WorldSnapshot.MechState));
		TickKnown(scene, 8);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Nearby, scene.Flyer.Target);
	}

	[Fact]
	public void VeteranSplitsPassesAndChangesThrottle() {
		if (SearchScene(difficulty: 2, tweak: true, bindNamed: true, knowNamed: true, wingman: true,
				flight: true, nearbyVisible: false, nearbyOffset: 160000) is not { } scene) {
			return;
		}

		TickUntilAttacking(scene, 40);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Wingman!.Behaviour.State);

		short throttle = scene.Flyer.Throttle;
		int wingmanHeight = scene.Wingman.Position.Z;
		TickKnown(scene, 20);
		Assert.NotEqual(throttle, scene.Flyer.Throttle);
		Assert.True(scene.Wingman.Position.Z < wingmanHeight - 1000,
			"a Veteran wingman should leave cruise altitude and fly its own pass");
	}

	[Fact]
	public void EliteAimedShotsDamageThePlayerOnC1_01() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		string root = Path.Combine(Path.GetTempPath(), "herculan-landskimmer-hit-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(root, "data"));
		Directory.CreateDirectory(Path.Combine(root, "sav"));
		try {
			var slots = new List<ShellSaveSlot>();
			for (int i = 0; i < 10; i++) {
				slots.Add(new ShellSaveSlot($"GAME_{i}.SAV", $"{i + 1,2}. EMPTY", false, null));
			}

			slots.Add(new ShellSaveSlot("GAME_R.SAV", "RESUME", false, null));
			slots.Add(new ShellSaveSlot("GAME_T.SAV", "TRAINING", false, null));
			var saveScreen = new ShellSaveScreen(slots, canSave: false);
			var game = new GameInProgress(root, saveScreen, new ShellMainMenu(false),
				SimulatorPreferences.Defaults(), ShellCampaignMode.Campaign, null, ShellHangar.From(null),
				ShellWorkingFiles.ForSlot(root, -1));
			var loop = new ShellCampaignLoop(root, GameInstall.MountShell(install), game, saveScreen);
			Assert.True(loop.StartCampaign("TESTER", 2));
			Assert.True(loop.LoadCareerMission(@"msn\c1_01.msn"));
			var scene = MissionScene.Load(GameInstall.MountSimulator(install), game.WorkingFiles.Script!);
			scene.World.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
			scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, true);
			scene.World.Difficulty = 3;
			var player = scene.World.PlayerMech!;
			int startShields = player.Shields.Total;
			int minShields = startShields;
			var seen = new HashSet<Projectile>();
			var hits = new HashSet<Projectile>();

			for (int t = 0; t < 5000; t++) {
				player.SetScanner(true);
				scene.World.Tick();
				foreach (var shot in scene.World.Projectiles) {
					if (shot.Owner is FlyerObject) {
						seen.Add(shot);
					}
				}

				foreach (var shot in seen) {
					if (ReferenceEquals(shot.HitObject, player)) {
						hits.Add(shot);
					}
				}

				if (player.Shields.Total < minShields) {
					minShields = player.Shields.Total;
				}
			}

			Assert.True(hits.Count > 0, "Elite Landskimmer guns should hit the player");
			Assert.True(minShields < startShields - 700 || player.OverallDamage > 0,
				$"the player should take noticeable damage, min shields {minShields} damage {player.OverallDamage}");
		} finally {
			try {
				Directory.Delete(root, recursive: true);
			} catch (IOException) {
			}
		}
	}

	[Fact]
	public void ElitePullsANearbyCybridHercAndLeavesASleeperAlone() {
		if (SearchScene(difficulty: 3, tweak: true, bindNamed: true, knowNamed: true, herc: true,
				sleeper: true, nearbyVisible: false, nearbyOffset: 160000) is not { } scene) {
			return;
		}

		Assert.Equal(BehaviourState.Sleeping, scene.Sleeper!.Behaviour.State);

		TickKnown(scene, 40);
		Assert.Equal(FlyerBehaviourState.Attacking, scene.Flyer.Behaviour.State);
		Assert.Same(scene.Named, scene.Herc!.Target);
		Assert.True(scene.Herc.Behaviour.State is { Committed: true });
		Assert.Equal(BehaviourState.Sleeping, scene.Sleeper!.Behaviour.State);
		Assert.Null(scene.Sleeper.Target);
	}

	private static SearchFlight? SearchScene(int difficulty, bool tweak, bool nearbyVisible = true,
			bool bindNamed = false, bool knowNamed = false, bool wingman = false, bool flight = false,
			bool herc = false, bool sleeper = false, int namedOffset = 40000, int nearbyOffset = 25000,
			bool nearbyIsSquad = true) {
		if (ComputerWarningTests.Content() is not { } content
				|| SpawnFlyer(content, flight) is not { } leader
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } named
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } nearby) {
			return null;
		}

		FlyerObject? mate = wingman ? SpawnFlyer(content, flight) : null;
		if (wingman && mate == null) {
			return null;
		}

		MechObject? cybrid = herc ? ComputerWarningTests.Spawn(content, "ACHILLES") : null;
		MechObject? sleeperMech = sleeper ? ComputerWarningTests.Spawn(content, "ACHILLES") : null;
		if ((herc && cybrid == null) || (sleeper && sleeperMech == null)) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics, tweak);
		world.Difficulty = difficulty;

		int mid = Mid(world);
		PlaceFlyer(leader, mid, mid, 30000);
		leader.Side = MissionSide.Cybrid;
		world.Add(leader);

		if (mate != null) {
			PlaceFlyer(mate, mid + 4000, mid, 30000);
			mate.Side = MissionSide.Cybrid;
			world.Add(mate);
		}

		PlaceMech(world, named, mid + namedOffset, mid);
		named.Side = MissionSide.Human;
		world.Add(named);

		PlaceMech(world, nearby, mid + nearbyOffset, mid);
		nearby.Side = MissionSide.Human;
		world.Add(nearby);
		if (nearbyIsSquad) {
			nearby.IsPlayer = true;
			world.PlayerMech = nearby;
			var squad = new MissionGroup(3, MissionUnitKind.Mech, MissionSide.Human,
				Array.Empty<MissionOrder?>());
			squad.Add(nearby);
			world.AddGroup(squad);
		} else {
			named.IsPlayer = true;
			world.PlayerMech = named;
			var squad = new MissionGroup(3, MissionUnitKind.Mech, MissionSide.Human,
				Array.Empty<MissionOrder?>());
			squad.Add(named);
			world.AddGroup(squad);
		}

		if (sleeperMech != null) {
			PlaceMech(world, sleeperMech, mid - 8000, mid);
			sleeperMech.Side = MissionSide.Cybrid;
			world.Add(sleeperMech);
			var sleep = new MissionOrder(MissionOrder.VerbSleep, MissionOrderSubject.None, -1,
				Array.Empty<Vec3i>(), 0);
			var sleepGroup = new MissionGroup(2, MissionUnitKind.Mech, MissionSide.Cybrid,
				new MissionOrder?[] { sleep });
			sleepGroup.Add(sleeperMech);
			world.AddGroup(sleepGroup);
			for (int i = 0; i < 80 && sleeperMech.Behaviour.State != BehaviourState.Sleeping; i++) {
				world.Tick();
			}
		}

		if (knowNamed) {
			leader.SetDetects(named, true);
		}

		if (nearbyVisible) {
			leader.SetDetects(nearby, true);
		}

		var hunt = new MissionOrder(MissionOrder.VerbSearchDestroy, MissionOrderSubject.Mech, 0,
			new[] { new Vec3i(mid, mid, 0), new Vec3i(mid + 8000, mid, 0) }, -1);
		var flightGroup = new MissionGroup(0, MissionUnitKind.Flyer, MissionSide.Cybrid,
			new MissionOrder?[] { hunt });
		flightGroup.Add(leader);
		if (mate != null) {
			flightGroup.Add(mate);
		}

		if (bindNamed) {
			flightGroup.BindOrderSubject(0, null, named);
		}

		world.AddGroup(flightGroup);

		if (cybrid != null) {
			PlaceMech(world, cybrid, mid + 8000, mid + 8000);
			cybrid.Side = MissionSide.Cybrid;
			world.Add(cybrid);
			var patrol = new MissionOrder(MissionOrder.VerbPatrol, MissionOrderSubject.None, -1,
				new[] { cybrid.Position, new Vec3i(cybrid.Position.X + 4000, cybrid.Position.Y, 0) }, -1);
			var hercGroup = new MissionGroup(1, MissionUnitKind.Mech, MissionSide.Cybrid,
				new MissionOrder?[] { patrol });
			hercGroup.Add(cybrid);
			world.AddGroup(hercGroup);
		}

		return new SearchFlight(world, leader, mate, named, nearby, cybrid, sleeperMech);
	}

	private static FlyerObject? SpawnFlyer() =>
		ComputerWarningTests.Content() is { } content ? SpawnFlyer(content, flight: false) : null;

	private static FlyerObject? SpawnFlyer(GameContent content, bool flight) {
		if (content.Read("dat", "SKIMMER.DAT") is not { } bytes
				|| new FlyerSimDataTransformer().Parse(bytes) is not FlyerSimData data) {
			return null;
		}

		FlightModelRecord? model = null;
		if (flight) {
			if (content.Read("fm", "SKIMMER.FM") is not { } fmBytes
					|| new FlightModelTransformer().Parse(fmBytes) is not FlightModel fm) {
				return null;
			}

			model = new FlightModelRecord(fm);
		}

		return new FlyerObject("SKIMMER", data, 0, flight: model);
	}

	private static SimWorld FlatWorld() {
		const int widthShift = 8;
		const int cellSizeShift = 12;
		const int cellCount = 1 << (widthShift * 2);
		var heights = new byte[cellCount];
		Array.Fill(heights, (byte)40);
		var terrain = new HeightGrid(widthShift, widthShift, cellSizeShift, 16, 10, heights, new byte[cellCount]);
		return new SimWorld(terrain);
	}

	private static int Mid(SimWorld world) => (1 << (8 + 12)) / 2;

	private static void PlaceFlyer(FlyerObject flyer, int x, int y, int z) =>
		flyer.Position = new Vec3i(x, y, z);

	private static void PlaceMech(SimWorld world, MechObject mech, int x, int y) =>
		mech.Position = new Vec3i(x, y, world.Terrain.HeightAtWorld(x, y));

	private static void Tick(SimWorld world, int ticks) {
		for (int i = 0; i < ticks; i++) {
			world.Tick();
		}
	}

	private static void TickKnown(SearchFlight scene, int ticks) {
		int live = ticks * SimWorld.TicksPerSecond / SimWorld.LegacyTicksPerSecond;
		for (int i = 0; i < live; i++) {
			HoldContacts(scene);
			scene.World.Tick();
		}
	}

	private static void TickUntilAttacking(SearchFlight scene, int ticks) {
		int live = ticks * SimWorld.TicksPerSecond / SimWorld.LegacyTicksPerSecond;
		for (int i = 0; i < live; i++) {
			HoldContacts(scene);
			scene.World.Tick();
			if (scene.Flyer.Behaviour.State == FlyerBehaviourState.Attacking
					&& (scene.Wingman == null
						|| scene.Wingman.Behaviour.State == FlyerBehaviourState.Attacking)) {
				return;
			}
		}

		Assert.Fail($"the flight never attacked, still {scene.Flyer.Behaviour.State}");
	}

	private static void HoldContacts(SearchFlight scene) {
		if (scene.Flyer.Detects(scene.Named) && !scene.Named.Destroyed) {
			scene.Flyer.SetDetects(scene.Named, true);
		} else if (scene.Named.Destroyed) {
			scene.Flyer.SetDetects(scene.Named, false);
		}

		if (scene.Nearby.RadarVisible || scene.Flyer.Detects(scene.Nearby)
				|| scene.Flyer.FightBackThreat == scene.Nearby) {
			scene.Flyer.SetDetects(scene.Nearby, true);
		}

		if (scene.Wingman is { } wingman) {
			wingman.SetDetects(scene.Named, !scene.Named.Destroyed);
			wingman.SetDetects(scene.Nearby, scene.Flyer.Detects(scene.Nearby));
		}
	}

	private sealed record SearchFlight(SimWorld World, FlyerObject Flyer, FlyerObject? Wingman,
		MechObject Named, MechObject Nearby, MechObject? Herc, MechObject? Sleeper);
}
