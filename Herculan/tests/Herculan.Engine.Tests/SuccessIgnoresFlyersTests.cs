using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Io.Transform.Dbsim;
using Herculan.Engine.Content;
using Herculan.Engine.Numerics;
using Herculan.Engine.Settings;
using Herculan.Es2.Content;
using Herculan.Es2.Settings;
using Herculan.Es2.Sim;
using Herculan.Es2.Terrain;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The opt-in success gate that leftover flyers no longer hold open. Off, success still waits on
/// retail's clear-of-threats test. Simulation cases skip when no Earthsiege 2 install is found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class SuccessIgnoresFlyersTests {
	[Fact]
	public void TheTweakIsOffByDefaultAndRecommendedOn() {
		Assert.False(Es2TweakSettingDefinitions.SuccessIgnoresFlyers.DefaultValue);
		Assert.True(Es2TweakSettingDefinitions.SuccessIgnoresFlyers.RecommendedValue);
		Assert.Contains(Es2TweakSettingDefinitions.SuccessIgnoresFlyers, Es2TweakSettingDefinitions.All);
	}

	[Fact]
	public void ALeftoverFlyerHoldsSuccessUntilTheTweakIsOn() {
		if (Scene() is not { } scene) {
			return;
		}

		Assert.Equal(MissionStatus.DecidedButEngaged, Evaluate(scene, mandatory: true));
		Assert.False(MissionObjectives.IsClearOfThreats(scene.World, scene.Player));

		scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SuccessIgnoresFlyers, true);
		Assert.Equal(MissionStatus.Complete, Evaluate(scene, mandatory: true));
		Assert.False(MissionObjectives.IsClearOfThreats(scene.World, scene.Player));
	}

	[Fact]
	public void ALeftoverHercStillHoldsSuccessWithTheTweakOn() {
		if (Scene(herc: true) is not { } scene) {
			return;
		}

		scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SuccessIgnoresFlyers, true);
		Assert.Equal(MissionStatus.DecidedButEngaged, Evaluate(scene, mandatory: true));
	}

	[Fact]
	public void ALeftoverFlyerStillHoldsFailureWithTheTweakOn() {
		if (Scene() is not { } scene) {
			return;
		}

		scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SuccessIgnoresFlyers, true);
		Assert.Equal(MissionStatus.DecidedButEngaged, Evaluate(scene, mandatory: false));
	}

	[Fact]
	public void AnEscortStillCountsANearbyFlyerWithTheTweakOn() {
		if (Scene() is not { } scene) {
			return;
		}

		scene.World.Tweaks.SetSettingValue(Es2TweakSettingDefinitions.SuccessIgnoresFlyers, true);
		var escort = new MissionObjectiveState(Objective(MissionObjective.Mandatory, MissionObjective.ConditionClear,
			MissionObjectiveSubject.Mech, 0)) {
			SubjectObject = scene.Player,
		};
		scene.World.Mission.SetObjectives(new MissionObjectives([escort]));

		Assert.Equal(MissionStatus.InProgressEngaged, scene.World.Mission.Objectives.EvaluateObjectives(scene.World, scene.Player));
		Assert.False(escort.Satisfied);
	}

	private static MissionStatus Evaluate(Fight scene, bool mandatory) {
		short required = mandatory ? MissionObjective.Mandatory : (short)0;
		scene.World.Mission.SetObjectives(new MissionObjectives([
			new MissionObjectiveState(Objective(required, MissionObjective.ConditionNoDataLink,
				MissionObjectiveSubject.Group, 0)),
		]));
		return scene.World.Mission.Objectives.EvaluateObjectives(scene.World, scene.Player);
	}

	private static MissionObjective Objective(short required, short condition, MissionObjectiveSubject kind, int subject) =>
		new(required, condition, kind, subject, null, -1, -1, [], []);

	private static Fight? Scene(bool herc = false) {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "ACHILLES") is not { } player
				|| SpawnFlyer(content) is not { } flyer) {
			return null;
		}

		MechObject? leftover = herc ? ComputerWarningTests.Spawn(content, "ACHILLES") : null;
		if (herc && leftover == null) {
			return null;
		}

		var world = FlatWorld();
		world.Tweaks = new TweakSettings(Es2TweakSettingDefinitions.All, Es2TweakSettingDefinitions.FileName);

		int mid = Mid(world);
		PlaceMech(world, player, mid, mid);
		player.IsPlayer = true;
		player.Side = MissionSide.Human;
		player.RadarVisible = true;
		world.Add(player);
		world.PlayerMech = player;

		var squad = new MissionGroup(0, MissionUnitKind.Mech, MissionSide.Human, Array.Empty<MissionOrder?>());
		squad.Add(player);
		world.AddGroup(squad);

		flyer.Position = new Vec3i(mid + 10000, mid, 30000);
		flyer.Side = MissionSide.Cybrid;
		world.Add(flyer);
		var flight = new MissionGroup(1, MissionUnitKind.Flyer, MissionSide.Cybrid, Array.Empty<MissionOrder?>());
		flight.Add(flyer);
		world.AddGroup(flight);

		if (leftover != null) {
			PlaceMech(world, leftover, mid + 12000, mid);
			leftover.Side = MissionSide.Cybrid;
			world.Add(leftover);
			var hostiles = new MissionGroup(2, MissionUnitKind.Mech, MissionSide.Cybrid, Array.Empty<MissionOrder?>());
			hostiles.Add(leftover);
			world.AddGroup(hostiles);
		}

		return new Fight(world, player);
	}

	private static FlyerObject? SpawnFlyer(GameContent content) {
		if (content.Read("dat", "SKIMMER.DAT") is not { } bytes
				|| new FlyerSimDataTransformer().Parse(bytes) is not FlyerSimData data) {
			return null;
		}

		return new FlyerObject("SKIMMER", data, 0);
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

	private static void PlaceMech(SimWorld world, MechObject mech, int x, int y) =>
		mech.Position = new Vec3i(x, y, world.Terrain.HeightAtWorld(x, y));

	private sealed record Fight(SimWorld World, MechObject Player);
}
