using HercWorks.Core.Io.Transform.Common;
using Herculan.Engine.Numerics;
using Herculan.Es2.Content;
using Herculan.Es2.Install;
using Herculan.Es2.Scene;
using Herculan.Es2.Shell;
using Herculan.Es2.Sim;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Two human-flown machines in one mission: the host stays <see cref="MechObject.IsPlayer"/> and
/// <see cref="SimWorld.PlayerMech"/>, a squadmate marked <see cref="MechObject.HumanPiloted"/> walks
/// and fires from its own <see cref="MechControls"/>, and the mission still polls the host.
///
/// <para>Skips silently when no Earthsiege 2 install or mission with a squadmate can be found.</para>
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class DualPilotTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), "herculan-tests", "dual-" + Guid.NewGuid().ToString("N"));

	public void Dispose() {
		try {
			Directory.Delete(_root, recursive: true);
		} catch (IOException) {
		}
	}

	[Fact]
	public void HumanSquadmateWalksWithoutBecomingTheMissionPlayer() {
		if (LoadSquadMission() is not { } loaded) {
			return;
		}

		var (scene, host, mate) = loaded;
		Assert.True(host.IsPlayer);
		Assert.True(host.LocallyPiloted);
		Assert.False(mate.IsPlayer);
		Assert.True(mate.HumanPiloted);
		Assert.True(mate.LocallyPiloted);
		Assert.Same(host, scene.World.PlayerMech);
		Assert.True(host.Group is { LedByPlayer: true });

		var hostStart = host.Position;
		var mateStart = mate.Position;
		var full = new MechControls(0, -MechControls.AxisFull);

		for (int i = 0; i < 200; i++) {
			host.Controls = full;
			mate.Controls = full;
			scene.World.Tick();
		}

		int hostTravel = SimMath.FastMagnitude2D(host.Position.X - hostStart.X, host.Position.Y - hostStart.Y);
		int mateTravel = SimMath.FastMagnitude2D(mate.Position.X - mateStart.X, mate.Position.Y - mateStart.Y);

		Assert.True(hostTravel > 5000, $"host covered only {hostTravel} world units");
		Assert.True(mateTravel > 5000, $"human squadmate covered only {mateTravel} world units");
		Assert.Same(host, scene.World.PlayerMech);
		Assert.False(mate.IsPlayer);
	}

	[Fact]
	public void MissionPollStillKeysOffTheHost() {
		if (LoadSquadMission() is not { } loaded) {
			return;
		}

		var (scene, host, mate) = loaded;
		scene.World.Tick();

		Assert.False(host.Destroyed);
		Assert.False(mate.IsPlayer);
		Assert.Same(host, scene.World.PlayerMech);
		Assert.NotEqual(MissionStatus.PlayerDestroyed, scene.World.Mission.Objectives.Status);
	}

	private (MissionScene Scene, MechObject Host, MechObject Mate)? LoadSquadMission() {
		if (GameInstall.Locate(null) is not { } install) {
			return null;
		}

		var handoff = ShellTrainingLaunch.Write(_root, GameInstall.MountShell(install), SimulatorPreferences.Defaults(),
			row: 0, instantAction: true, new SimRandom(), new short[MissionGenerator.ClearListLength], held: null,
			out string? failure);
		if (handoff == null) {
			Assert.Fail(failure);
			return null;
		}

		var scene = MissionScene.Load(GameInstall.MountSimulator(install), handoff.ScriptPath);
		if (scene.PlayerMech is not { } host) {
			return null;
		}

		var mate = scene.Objects
			.Select(o => o.Object)
			.OfType<MechObject>()
			.FirstOrDefault(mech => mech.Group is { LedByPlayer: true } && !ReferenceEquals(mech, host));
		if (mate == null) {
			return null;
		}

		mate.HumanPiloted = true;
		return (scene, host, mate);
	}
}
