using HercWorks.Core.Io.Transform.Common;
using Herculan.Engine.Numerics;
using Herculan.Es2.Content;
using Herculan.Es2.Install;
using Herculan.Es2.Net;
using Herculan.Es2.Scene;
using Herculan.Es2.Shell;
using Herculan.Es2.Sim;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// A co-op Instant Action on a solo demo still fields a machine for the joiner, and that joiner
/// does not fly the host's HERC. Skips silently when no Earthsiege 2 install can be found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class CoopSquadFieldingTests : IDisposable {
	private readonly string _root = Path.Combine(Path.GetTempPath(), "herculan-tests", "coop-squad-" + Guid.NewGuid().ToString("N"));

	public void Dispose() {
		try {
			Directory.Delete(_root, recursive: true);
		} catch (IOException) {
		}
	}

	[Fact]
	public void InstantActionDemoFieldsAJoinerMachineApartFromTheHost() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		var content = GameInstall.MountShell(install);
		int row = ShellPracticeScreen.RowCount;
		var handoff = ShellTrainingLaunch.Write(_root, content, SimulatorPreferences.Defaults(),
			row, instantAction: true, new SimRandom(), new short[MissionGenerator.ClearListLength], held: null,
			out string? failure, wholeSquad: true, minimumSquad: 2);
		if (handoff == null) {
			Assert.Fail(failure);
			return;
		}

		Assert.True(handoff.Hangar.MachinesOnStrength >= 2,
			$"DEMO fielded {handoff.Hangar.MachinesOnStrength} machine(s); co-op needs a joiner HERC.");

		CoopRuntime.Session = new CoopSession(CoopRole.Host, install, "test");
		try {
			var scene = MissionScene.Load(GameInstall.MountSimulator(install), handoff.ScriptPath);
			Assert.NotNull(scene.PlayerMech);
			var mate = CoopRuntime.SquadMachine(scene, 1);
			Assert.NotNull(mate);
			Assert.False(mate.IsPlayer);
			Assert.NotEqual(scene.PlayerMech!.Position, mate.Position);
		} finally {
			CoopRuntime.Stop();
		}
	}

	[Fact]
	public void JoinerPilotDoesNotFallBackToTheHostMachine() {
		if (GameInstall.Locate(null) is not { } install) {
			return;
		}

		var solo = Path.Combine(_root, "solo");
		Directory.CreateDirectory(solo);
		var handoff = ShellTrainingLaunch.Write(solo, GameInstall.MountShell(install), SimulatorPreferences.Defaults(),
			ShellPracticeScreen.RowCount, instantAction: true, new SimRandom(), new short[MissionGenerator.ClearListLength],
			held: null, out string? failure);
		if (handoff == null) {
			Assert.Fail(failure);
			return;
		}

		var scene = MissionScene.Load(GameInstall.MountSimulator(install), handoff.ScriptPath);
		Assert.NotNull(scene.PlayerMech);
		Assert.Null(CoopRuntime.SquadMachine(scene, 1));

		CoopRuntime.Session = new CoopSession(CoopRole.Joiner, install, "test");
		try {
			Assert.Null(CoopRuntime.PilotOf(scene));
		} finally {
			CoopRuntime.Stop();
		}
	}
}
