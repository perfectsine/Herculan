using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Io.Transform.Dbsim;
using Herculan.Engine.Content;
using Herculan.Engine.Numerics;
using Herculan.Engine.Settings;
using Herculan.Es2.Cockpit;
using Herculan.Es2.Content;
using Herculan.Es2.Settings;
using Herculan.Es2.Sim;
using Herculan.Es2.Sim.Ai;
using Herculan.Es2.Terrain;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The three squad and AI Tweaks: clearer orders, squadmates join the fight, and the known AI
/// bugfixes. Each is off by default. Simulation cases skip when no Earthsiege 2 install is found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class SquadAiTweaksTests {
	[Fact]
	public void TheThreeTweaksAreOffByDefaultAndRecommendedOn() {
		Assert.False(Es2TweakSettingDefinitions.ClearerSquadOrders.DefaultValue);
		Assert.True(Es2TweakSettingDefinitions.ClearerSquadOrders.RecommendedValue);
		Assert.False(Es2TweakSettingDefinitions.SquadmatesJoinFight.DefaultValue);
		Assert.True(Es2TweakSettingDefinitions.SquadmatesJoinFight.RecommendedValue);
		Assert.False(Es2TweakSettingDefinitions.FixAiBugs.DefaultValue);
		Assert.True(Es2TweakSettingDefinitions.FixAiBugs.RecommendedValue);
		Assert.Contains(Es2TweakSettingDefinitions.ClearerSquadOrders, Es2TweakSettingDefinitions.All);
		Assert.Contains(Es2TweakSettingDefinitions.SquadmatesJoinFight, Es2TweakSettingDefinitions.All);
		Assert.Contains(Es2TweakSettingDefinitions.FixAiBugs, Es2TweakSettingDefinitions.All);
	}

	[Fact]
	public void FlashCommMarksAttackAndHelpAsOneUntilTheJoinTweak() {
		Assert.False(SquadOrders.BroadcastsToWholeSquad(SquadCommand.AttackMyTarget, joinFight: false));
		Assert.False(SquadOrders.BroadcastsToWholeSquad(SquadCommand.HelpMeOut, joinFight: false));
		Assert.True(SquadOrders.BroadcastsToWholeSquad(SquadCommand.JoinOnMe, joinFight: false));
		Assert.True(SquadOrders.BroadcastsToWholeSquad(SquadCommand.AttackMyTarget, joinFight: true));
		Assert.True(SquadOrders.BroadcastsToWholeSquad(SquadCommand.HelpMeOut, joinFight: true));
	}

	[Fact]
	public void FlashCommSnapshotShowsRecipientsOnlyWithTheClearerOrdersTweak() {
		var previous = TweakSettings.Current;
		try {
			var tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
			TweakSettings.Current = tweaks;
			var screen = new MfdFlashCommScreen();

			var vanilla = screen.Snapshot();
			Assert.False(vanilla.ShowRecipients);

			tweaks.SetSettingValue(Es2TweakSettingDefinitions.ClearerSquadOrders, true);
			var marked = screen.Snapshot();
			Assert.True(marked.ShowRecipients);
			Assert.False(marked.GoesToWholeSquad(0));
			Assert.True(marked.GoesToWholeSquad(1));
			Assert.False(marked.GoesToWholeSquad(2));

			tweaks.SetSettingValue(Es2TweakSettingDefinitions.SquadmatesJoinFight, true);
			var joined = screen.Snapshot();
			Assert.True(joined.GoesToWholeSquad(0));
			Assert.True(joined.GoesToWholeSquad(2));
		} finally {
			TweakSettings.Current = previous;
		}
	}

	[Fact]
	public void F7MessageNamesTheSelectedPilotOnlyWithTheClearerOrdersTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		var previous = TweakSettings.Current;
		try {
			var tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
			TweakSettings.Current = tweaks;
			pair.World.Tweaks = tweaks;

			var view = new HddMapView(new MissionBox(0, 0, 200000, 200000), 200, 200);
			var screen = new HddCommandScreen(view, null, new SimObject[] { pair.Mate }, pair.World);
			screen.PilotNameOf = _ => "ALPHA";
			screen.SelectPilot(0);

			var vanilla = screen.Build(pair.Player, pair.World.Objects, null, null);
			Assert.Null(vanilla.Message);

			tweaks.SetSettingValue(Es2TweakSettingDefinitions.ClearerSquadOrders, true);
			var named = screen.Build(pair.Player, pair.World.Objects, null, null);
			Assert.Equal("ALPHA", named.Message);
		} finally {
			TweakSettings.Current = previous;
		}
	}

	[Fact]
	public void F7TransmitReachesOnlyTheSelectedPilot() {
		if (SpawnSquad() is not { } squad) {
			return;
		}

		var view = new HddMapView(new MissionBox(0, 0, 200000, 200000), 200, 200);
		var screen = new HddCommandScreen(view, null, squad.Mates, squad.World);
		screen.SelectPilot(0);
		screen.SelectOrder(HddOrder.ScanForHostiles);
		Assert.True(screen.Transmit());

		Assert.True(squad.Mates[0].RadarForcedActive);
		Assert.False(squad.Mates[1].RadarForcedActive);
	}

	[Fact]
	public void CommBoxShowsTheStandingGotoOnlyWithTheClearerOrdersTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		pair.Mate.ReceiveSquadOrder(pair.World,
			new SquadOrderMessage(SquadCommand.GotoGridpoint, pair.Player, new Vec3i(80000, 80000, 0)),
			SquadOrderReply.Unsent);

		Assert.Null(pair.Mate.StandingOrderCaption);

		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.ClearerSquadOrders, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		Assert.Equal("GOTO", pair.Mate.StandingOrderCaption);
	}

	[Fact]
	public void AttackMyTargetStopsAtTheFirstSquadmateUnlessJoinFightIsOn() {
		if (SpawnSquad() is not { } squad) {
			return;
		}

		squad.Player.Target = squad.Enemy;
		Assert.True(SquadOrders.Broadcast(squad.World, squad.Group,
			new SquadOrderMessage(SquadCommand.AttackMyTarget)));
		Assert.Equal(1, squad.Mates.Count(mate => mate.SquadOrderVerb == MechObject.SquadOrderEngage));

		foreach (var mate in squad.Mates) {
			mate.ReceiveSquadOrder(squad.World, new SquadOrderMessage(SquadCommand.JoinOnMe, squad.Player),
				SquadOrderReply.Unsent);
		}

		squad.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SquadmatesJoinFight, true);
		Assert.True(SquadOrders.Broadcast(squad.World, squad.Group,
			new SquadOrderMessage(SquadCommand.AttackMyTarget)));
		Assert.Equal(2, squad.Mates.Count(mate => mate.SquadOrderVerb == MechObject.SquadOrderEngage));
	}

	[Fact]
	public void HelpMeOutStopsAtTheFirstSquadmateUnlessJoinFightIsOn() {
		if (SpawnSquad() is not { } squad) {
			return;
		}

		squad.Enemy.Target = squad.Player;
		Assert.True(SquadOrders.Broadcast(squad.World, squad.Group,
			new SquadOrderMessage(SquadCommand.HelpMeOut)));
		Assert.Equal(1, squad.Mates.Count(mate => mate.SquadOrderVerb == MechObject.SquadOrderEngage));

		foreach (var mate in squad.Mates) {
			mate.ReceiveSquadOrder(squad.World, new SquadOrderMessage(SquadCommand.JoinOnMe, squad.Player),
				SquadOrderReply.Unsent);
		}

		squad.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SquadmatesJoinFight, true);
		Assert.True(SquadOrders.Broadcast(squad.World, squad.Group,
			new SquadOrderMessage(SquadCommand.HelpMeOut)));
		Assert.Equal(2, squad.Mates.Count(mate => mate.SquadOrderVerb == MechObject.SquadOrderEngage));
	}

	[Fact]
	public void AFollowerJoinsThePlayersFightOnlyWithTheJoinTweak() {
		if (SpawnSquad() is not { } squad) {
			return;
		}

		Detection.ShareContact(squad.World, squad.Player, squad.Enemy);
		squad.Player.Target = squad.Enemy;

		Tick(squad.World, 20);
		squad.Player.Target = squad.Enemy;
		Detection.ShareContact(squad.World, squad.Player, squad.Enemy);
		Tick(squad.World, 5);
		Assert.All(squad.Mates, mate => Assert.Null(mate.Target));

		squad.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SquadmatesJoinFight, true);
		foreach (var mate in squad.Mates) {
			mate.WorldTweaks = squad.World.Tweaks;
		}

		squad.Player.Target = squad.Enemy;
		Tick(squad.World, 5);

		Assert.Contains(squad.Mates, mate => ReferenceEquals(mate.Target, squad.Enemy));
	}

	[Fact]
	public void JoinOnMeKeepsFollowersOutUntilThePlayerPicksANewTarget() {
		if (SpawnSquad() is not { } squad) {
			return;
		}

		squad.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SquadmatesJoinFight, true);
		foreach (var mate in squad.Mates) {
			mate.WorldTweaks = squad.World.Tweaks;
		}

		Tick(squad.World, 20);
		Detection.ShareContact(squad.World, squad.Player, squad.Enemy);
		squad.Player.Target = squad.Enemy;
		SquadOrders.Broadcast(squad.World, squad.Group, new SquadOrderMessage(SquadCommand.JoinOnMe));

		Tick(squad.World, 5);
		Assert.All(squad.Mates, mate => Assert.Null(mate.Target));
	}

	[Fact]
	public void TravellingFollowersAdvanceTheSharedCursorOnlyWithTheTweakOff() {
		if (SpawnTravelGroup() is not { } travel) {
			return;
		}

		TickUntilTravelling(travel);
		Assert.Equal(2, travel.Group.RouteCursor);

		if (SpawnTravelGroup() is not { } fixedTravel) {
			return;
		}

		fixedTravel.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		foreach (var member in fixedTravel.Members) {
			member.WorldTweaks = fixedTravel.World.Tweaks;
		}

		TickUntilTravelling(fixedTravel);
		Assert.Equal(1, fixedTravel.Group.RouteCursor);
	}

	[Fact]
	public void ALaterOrderLoadsItsRouteOnlyWithTheAiTweak() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } mech) {
			return;
		}

		var world = FlatWorld();
		world.Add(mech);
		var first = new MissionOrder(MissionOrder.VerbTravel, MissionOrderSubject.None, -1,
			Array.Empty<Vec3i>(), -1);
		var laterRoute = new[] { new Vec3i(10000, 10000, 0), new Vec3i(40000, 40000, 0) };
		var second = new MissionOrder(MissionOrder.VerbTravel, MissionOrderSubject.None, -1, laterRoute, -1);
		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { first, second });
		mech.Side = MissionSide.Cybrid;
		group.Add(mech);
		world.AddGroup(group);

		world.Tick();
		Assert.Empty(group.Route);

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		mech.WorldTweaks = world.Tweaks;
		var again = new MissionGroup(1, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { first, second });
		again.Add(mech);
		mech.Group = again;
		world.AddGroup(again);
		world.Tick();
		Assert.Equal(laterRoute, again.Route);
		Assert.Equal(0, again.RouteCursor);
	}

	[Fact]
	public void AFollowOrderCompletesInsideStandoffOnlyWithTheAiTweak() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } leader
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } quarry) {
			return;
		}

		var world = FlatWorld();
		int mid = Mid(world);
		leader.Position = new Vec3i(mid, mid, world.Terrain.HeightAtWorld(mid, mid));
		quarry.Position = new Vec3i(mid + 1000, mid, world.Terrain.HeightAtWorld(mid + 1000, mid));
		leader.Side = MissionSide.Cybrid;
		quarry.Side = MissionSide.Human;
		world.Add(leader);
		world.Add(quarry);

		var route = new[] { leader.Position, new Vec3i(mid + 80000, mid, 0) };
		var order = new MissionOrder(MissionOrder.VerbFollow, MissionOrderSubject.Mech, 0, route, -1);
		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { order, order });
		group.Add(leader);
		group.BindOrderSubject(0, null, quarry);
		group.BindOrderSubject(1, null, quarry);
		world.AddGroup(group);

		world.Tick();
		Assert.Equal(0, group.OrderIndex);

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		leader.WorldTweaks = world.Tweaks;
		world.Tick();
		Assert.Equal(1, group.OrderIndex);
	}

	[Fact]
	public void ARamDetonatesOnAStaleBumpOnlyWithTheTweakOff() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } rammer
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } quarry) {
			return;
		}

		var world = FlatWorld();
		int mid = Mid(world);
		rammer.Position = new Vec3i(mid, mid, world.Terrain.HeightAtWorld(mid, mid));
		quarry.Position = new Vec3i(mid + 80000, mid, world.Terrain.HeightAtWorld(mid + 80000, mid));
		rammer.Side = MissionSide.Cybrid;
		quarry.Side = MissionSide.Human;
		world.Add(rammer);
		world.Add(quarry);
		Detection.ShareContact(world, rammer, quarry);
		rammer.Target = quarry;
		rammer.RunInto = true;

		var order = new MissionOrder(MissionOrder.VerbRam, MissionOrderSubject.Mech, 0, Array.Empty<Vec3i>(), -1);
		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { order });
		group.Add(rammer);
		group.BindOrderSubject(0, null, quarry);
		world.AddGroup(group);

		TickUntil(world, rammer, BehaviourState.Ramming);
		Assert.True(rammer.Destroyed, $"state {rammer.Behaviour.State} runInto {rammer.RunInto}");

		if (ComputerWarningTests.Spawn(content, "ACHILLES") is not { } held
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } far) {
			return;
		}

		var heldWorld = FlatWorld();
		held.Position = rammer.Position;
		far.Position = quarry.Position;
		held.Side = MissionSide.Cybrid;
		far.Side = MissionSide.Human;
		heldWorld.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		heldWorld.Add(held);
		heldWorld.Add(far);
		Detection.ShareContact(heldWorld, held, far);
		held.Target = far;
		held.RunInto = true;
		var heldGroup = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { order });
		heldGroup.Add(held);
		heldGroup.BindOrderSubject(0, null, far);
		heldWorld.AddGroup(heldGroup);
		TickUntil(heldWorld, held, BehaviourState.Ramming);
		heldWorld.Tick();

		Assert.False(held.Destroyed, $"state {held.Behaviour.State} runInto {held.RunInto} target {held.Target}");
		Assert.False(held.RunInto);
	}

	[Fact]
	public void CombatRatingJitterUsesTheFullRangeOnlyWithTheAiTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		var masked = new HashSet<int>();
		var modulo = new HashSet<int>();
		var random = new SimRandom();
		for (int i = 0; i < 400; i++) {
			masked.Add(random.NextMasked(1000));
			modulo.Add(random.NextBelow(1000));
		}

		Assert.True(masked.Count < 80);
		Assert.True(modulo.Count > 200);

		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, false);
		pair.Mate.CompareCombatRating(pair.World, pair.Player);
		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		pair.Mate.CompareCombatRating(pair.World, pair.Player);
	}

	[Fact]
	public void AimComponentReadsTheTargetsDamageOnlyWithTheAiTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		int shooterSlot = FirstActiveChassisSlot(pair.Mate);
		int targetSlot = FirstActiveChassisSlot(pair.Player, skip: shooterSlot);
		pair.Mate.Damage!.ApplyDamage(shooterSlot, 400);
		pair.Player.Damage!.ApplyDamage(targetSlot, 400);
		pair.Mate.Target = pair.Player;
		pair.Mate.Side = MissionSide.Cybrid;
		pair.Player.Side = MissionSide.Human;

		int vanillaOnShooter = CountAimOnSlot(pair, shooterSlot, ticks: 120);
		int vanillaOnTarget = CountAimOnSlot(pair, targetSlot, ticks: 120);
		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		int tweakOnShooter = CountAimOnSlot(pair, shooterSlot, ticks: 120);
		int tweakOnTarget = CountAimOnSlot(pair, targetSlot, ticks: 120);

		Assert.True(vanillaOnShooter > vanillaOnTarget,
			$"vanilla shooter {vanillaOnShooter} target {vanillaOnTarget}");
		Assert.True(tweakOnTarget > tweakOnShooter,
			$"tweak shooter {tweakOnShooter} target {tweakOnTarget}");
	}

	[Fact]
	public void WeaponChoiceScoresTheRearShieldOnlyWithTheAiTweak() {
		if (SpawnArmedPair() is not { } pair) {
			return;
		}

		pair.Player.Shields.Empty();
		for (int i = 0; i < 80; i++) {
			pair.Player.Shields.AdjustBalance(towardFront: false);
		}

		pair.Player.Shields.RefillToBalance();
		Assert.True(pair.Player.Shields.Rear > pair.Player.Shields.Front,
			$"front {pair.Player.Shields.Front} rear {pair.Player.Shields.Rear}");

		short rear = unchecked((short)BinaryAngle.HalfTurn);
		var vanilla = pair.Mate.ChooseWeapon(pair.World, rear, 8000, pair.Player);
		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		var corrected = pair.Mate.ChooseWeapon(pair.World, rear, 8000, pair.Player);

		Assert.True(pair.Mate.Weapons.Mounts.Count() >= 2,
			$"mounts {pair.Mate.Weapons.Mounts.Count()}");
		Assert.NotNull(vanilla);
		Assert.NotNull(corrected);
		Assert.NotEqual(vanilla!.LoadoutSlot, corrected!.LoadoutSlot);
	}

	[Fact]
	public void CybridAimScatterGoesNegativeOnlyWithTheAiTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		bool vanillaNegative = false;
		bool tweakNegative = false;
		for (int i = 0; i < 80; i++) {
			if (pair.Mate.AimScatter(pair.World, 400) < 0) {
				vanillaNegative = true;
			}
		}

		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		for (int i = 0; i < 80; i++) {
			if (pair.Mate.AimScatter(pair.World, 400) < 0) {
				tweakNegative = true;
			}
		}

		Assert.False(vanillaNegative);
		Assert.True(tweakNegative);
	}

	[Fact]
	public void AWreckBlocksLineOfSightOnlyWithTheAiTweak() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } shooter
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } wreck
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } quarry) {
			return;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		int mid = Mid(world);
		shooter.Position = new Vec3i(mid, mid, world.Terrain.HeightAtWorld(mid, mid));
		wreck.Position = new Vec3i(mid, mid + 8000, world.Terrain.HeightAtWorld(mid, mid + 8000));
		quarry.Position = new Vec3i(mid, mid + 16000, world.Terrain.HeightAtWorld(mid, mid + 16000));
		shooter.Side = MissionSide.Cybrid;
		quarry.Side = MissionSide.Human;
		world.Add(shooter);
		world.Add(wreck);
		world.Add(quarry);

		for (int i = 0; i < 80 && !wreck.Destroyed; i++) {
			wreck.ExplosiveDamage(world, 4000, wreck.Position, 8000, shooter);
		}

		Assert.True(wreck.Destroyed);
		shooter.Target = quarry;

		Assert.Equal(MechObject.LineOfSight.Clear, shooter.LineOfSightToTarget(world));

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		shooter.WorldTweaks = world.Tweaks;
		Assert.Equal(MechObject.LineOfSight.BlockedByShape, shooter.LineOfSightToTarget(world));
	}

	[Fact]
	public void ObstacleAvoidanceBacksOffACloseMachineOnlyWithTheAiTweak() {
		if (SpawnPair() is not { } pair) {
			return;
		}

		pair.Mate.Face(0);
		pair.Mate.Speed = MechObject.DefaultCruiseSpeed;
		pair.Player.Position = new Vec3i(pair.Mate.Position.X, pair.Mate.Position.Y + 1000,
			pair.Player.Position.Z);

		short turn = 0;
		short desired = MechObject.DefaultCruiseSpeed;
		pair.Mate.ObstacleAvoidance(pair.World, ref turn, ref desired, ignoreObstacles: false);
		Assert.Equal(MechObject.DefaultCruiseSpeed, desired);

		pair.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		pair.Mate.WorldTweaks = pair.World.Tweaks;
		turn = 0;
		desired = MechObject.DefaultCruiseSpeed;
		pair.Mate.ObstacleAvoidance(pair.World, ref turn, ref desired, ignoreObstacles: false);
		Assert.Equal(pair.Mate.Type.MaxReverse, desired);
	}

	[Fact]
	public void ASleepingFlyerWakesWhenItsOrderAdvancesOnlyWithTheAiTweak() {
		if (SpawnFlyer() is not { } flyer) {
			return;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		world.Add(flyer);

		var sleep = new MissionOrder(MissionOrder.VerbSleep, MissionOrderSubject.None, -1,
			Array.Empty<Vec3i>(), 0);
		var hunt = new MissionOrder(MissionOrder.VerbSearchDestroy, MissionOrderSubject.None, -1,
			Array.Empty<Vec3i>(), -1);
		var group = new MissionGroup(0, MissionUnitKind.Flyer, MissionSide.Cybrid,
			new MissionOrder?[] { sleep, hunt });
		var wake = new MissionActionState(new MissionAction(0, 0, Array.Empty<MissionTriggerArea>(),
			Array.Empty<short>(), Array.Empty<short>(), 0, 0));
		group.Add(flyer);
		group.BindOrderAction(0, wake);
		world.AddGroup(group);

		for (int i = 0; i < 30 && flyer.Behaviour.State != FlyerBehaviourState.Sleeping; i++) {
			world.Tick();
		}

		Assert.Equal(FlyerBehaviourState.Sleeping, flyer.Behaviour.State);
		wake.Activate(world);
		world.Tick();
		Assert.Equal(FlyerBehaviourState.Sleeping, flyer.Behaviour.State);

		world.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.FixAiBugs, true);
		wake = new MissionActionState(new MissionAction(0, 0, Array.Empty<MissionTriggerArea>(),
			Array.Empty<short>(), Array.Empty<short>(), 0, 0));
		var again = new MissionGroup(1, MissionUnitKind.Flyer, MissionSide.Cybrid,
			new MissionOrder?[] { sleep, hunt });
		again.Add(flyer);
		flyer.Group = again;
		again.BindOrderAction(0, wake);
		world.AddGroup(again);
		for (int i = 0; i < 30 && flyer.Behaviour.State != FlyerBehaviourState.Sleeping; i++) {
			world.Tick();
		}

		wake.Activate(world);
		world.Tick();
		Assert.Equal(FlyerBehaviourState.SearchAndDestroy, flyer.Behaviour.State);
		Assert.False(flyer.Disarmed);
	}

	private static int FirstActiveChassisSlot(MechObject mech, int skip = -1) {
		for (int i = 0; i < MechObject.FirstSystemComponent; i++) {
			if (i != skip && mech.Damage is { } damage && damage.IsActive(i)) {
				return i;
			}
		}

		Assert.Fail("no active chassis slot");
		return -1;
	}

	private static int CountAimOnSlot(SquadPair pair, int slot, int ticks) {
		int hits = 0;
		for (int i = 0; i < ticks; i++) {
			pair.Mate.SelectAimComponent(pair.World);
			if (pair.Mate.AimComponent == slot) {
				hits++;
			}
		}

		return hits;
	}

	private static SquadPair? SpawnArmedPair() {
		if (ComputerWarningTests.Content() is not { } content
				|| SpawnArmed(content) is not { } player
				|| SpawnArmed(content) is not { } mate) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		Place(world, player, 0);
		Place(world, mate, 4000);
		player.IsPlayer = true;
		mate.Side = MissionSide.Cybrid;
		world.Add(player);
		world.Add(mate);
		world.PlayerMech = player;
		return new SquadPair(world, player, mate);
	}

	private static MechObject? SpawnArmed(GameContent content) {
		if (content.Read("dat", "ACHILLES.DAT") is not { } datBytes
				|| new HercSimDataTransformer().Parse(datBytes) is not HercSimDat data
				|| content.Read("dmg", "ACHILLES.DMG") is not { } dmgBytes
				|| new HercDamageFileTransformer().Parse(dmgBytes) is not HercSimDamage damageModel
				|| content.Read("gl", "ACHILLES.GL") is not { } glBytes
				|| new GunLayoutTransformer().Parse(glBytes) is not GunLayout hardpoints
				|| WeaponCatalog.Load(content.Read("dat", "WEAPONS.DAT"), content.Read("dat", "PROJ.DAT"))
					is not { } catalog) {
			return null;
		}

		var damage = new ComponentDamage(damageModel, ComponentDamage.MechComponentCount,
			ComponentDamage.MechDependentCount, new SimRandom(1));
		return new MechObject("ACHILLES", data, 0,
			new MechLoadout(new[] { 10, 5 }, Array.Empty<short>()), hardpoints: hardpoints,
			weapons: catalog, damage: damage);
	}

	private static FlyerObject? SpawnFlyer() {
		if (ComputerWarningTests.Content() is not { } content
				|| content.Read("dat", "SKIMMER.DAT") is not { } bytes
				|| new FlyerSimDataTransformer().Parse(bytes) is not FlyerSimData data) {
			return null;
		}

		return new FlyerObject("SKIMMER", data, 0);
	}

	private static SquadPair? SpawnPair() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } player
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } mate) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		Place(world, player, 0);
		Place(world, mate, 4000);
		player.IsPlayer = true;
		world.Add(player);
		world.Add(mate);
		world.PlayerMech = player;

		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Human, Array.Empty<MissionOrder?>());
		group.Add(player);
		group.Add(mate);
		world.AddGroup(group);
		return new SquadPair(world, player, mate);
	}

	private static SquadScene? SpawnSquad() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } player
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } mateA
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } mateB
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } enemy) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		Place(world, player, 0);
		Place(world, mateA, 4000);
		Place(world, mateB, 8000);
		Place(world, enemy, 20000);
		player.IsPlayer = true;
		enemy.Side = MissionSide.Cybrid;
		world.Add(player);
		world.Add(mateA);
		world.Add(mateB);
		world.Add(enemy);
		world.PlayerMech = player;

		var patrol = new MissionOrder(MissionOrder.VerbPatrol, MissionOrderSubject.None, -1,
			new[] { player.Position, new Vec3i(player.Position.X + 50000, player.Position.Y, 0) }, -1);
		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Human, new MissionOrder?[] { patrol });
		group.Add(player);
		group.Add(mateA);
		group.Add(mateB);
		world.AddGroup(group);
		return new SquadScene(world, group, player, new[] { mateA, mateB }, enemy);
	}

	private static TravelScene? SpawnTravelGroup() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } leader
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } follower) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);
		int mid = Mid(world);
		var route = new[] {
			new Vec3i(mid, mid, 0),
			new Vec3i(mid + 2000, mid, 0),
			new Vec3i(mid + 4000, mid, 0),
			new Vec3i(mid + 6000, mid, 0)
		};
		leader.Position = new Vec3i(route[1].X, route[1].Y, world.Terrain.HeightAtWorld(route[1].X, route[1].Y));
		follower.Position = leader.Position;
		leader.Side = MissionSide.Cybrid;
		follower.Side = MissionSide.Cybrid;
		world.Add(leader);
		world.Add(follower);

		var order = new MissionOrder(MissionOrder.VerbTravel, MissionOrderSubject.None, -1, route, -1);
		var group = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Cybrid, new MissionOrder?[] { order });
		group.Add(leader);
		group.Add(follower);
		world.AddGroup(group);
		return new TravelScene(world, group, new[] { leader, follower });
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

	private static void Tick(SimWorld world, int ticks) {
		for (int i = 0; i < ticks; i++) {
			world.Tick();
		}
	}

	private static void TickUntilTravelling(TravelScene travel) {
		for (int i = 0; i < 30; i++) {
			travel.World.Tick();
			if (travel.Members.All(member => member.Behaviour.State == BehaviourState.Travelling)) {
				return;
			}
		}

		Assert.Fail("the travel group never entered travelling");
	}

	private static void TickUntil(SimWorld world, MechObject mech, BehaviourState state) {
		for (int i = 0; i < 30; i++) {
			world.Tick();
			if (mech.Destroyed || mech.Behaviour.State == state) {
				return;
			}
		}

		Assert.Fail($"never entered {state}, still {mech.Behaviour.State}");
	}

	private static void Place(SimWorld world, MechObject mech, int offset) {
		int mid = Mid(world);
		mech.Position = new Vec3i(mid + offset, mid, world.Terrain.HeightAtWorld(mid + offset, mid));
	}

	private sealed record SquadPair(SimWorld World, MechObject Player, MechObject Mate);

	private sealed record SquadScene(SimWorld World, MissionGroup Group, MechObject Player, MechObject[] Mates,
		MechObject Enemy);

	private sealed record TravelScene(SimWorld World, MissionGroup Group, MechObject[] Members);
}
