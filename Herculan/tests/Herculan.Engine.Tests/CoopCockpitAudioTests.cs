using Herculan.Engine.Numerics;
using Herculan.Es2.Content;
using Herculan.Es2.Sim;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Co-op cockpit audio: a human-flown squadmate still fights as a human, but this process only
/// hears the machine it is flying. Skips silently when no Earthsiege 2 install can be found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class CoopCockpitAudioTests {
	[Fact]
	public void HumanSquadmateTargetingDoesNotPlayOnThisProcess() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } host
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } mate
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } enemy) {
			return;
		}

		host.IsPlayer = true;
		mate.HumanPiloted = true;
		mate.CockpitLocal = false;
		var log = new CueLog();
		var world = ComputerWarningTests.FlatWorld(log, host, mate, enemy);
		enemy.Position = host.Position + new Vec3i(0, 8000, 0);

		mate.Target = enemy;
		world.Tick();
		Assert.DoesNotContain(SoundId.TargetSelect, log.Played);

		host.Target = enemy;
		world.Tick();
		Assert.Contains(SoundId.TargetSelect, log.Played);
	}

	[Fact]
	public void HumanSquadmateShieldAlarmDoesNotSayOnThisProcess() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } shooter
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } victim) {
			return;
		}

		victim.HumanPiloted = true;
		victim.CockpitLocal = false;
		var log = new CueLog();
		var world = ComputerWarningTests.FlatWorld(log, shooter, victim);
		victim.Position = shooter.Position + new Vec3i(0, 6000, 0);

		var probe = ComputerWarningTests.Shot(shooter, 20);
		Assert.NotEqual(0, HitTests.Raycast(world, probe));
		short perShot = probe.DamageShield;
		short drainFront = (short)(victim.Shields.Front - perShot);
		short drainRear = (short)(victim.Shields.Rear - perShot);
		victim.Shields.AbsorbDirectFire(front: true, ref drainFront);
		victim.Shields.AbsorbDirectFire(front: false, ref drainRear);

		HitTests.Raycast(world, ComputerWarningTests.Shot(shooter, 20));
		HitTests.Raycast(world, ComputerWarningTests.Shot(shooter, 20));
		Assert.True(victim.ShieldsDownAlert, "the human mate's latch still arms for the joiner HUD");
		Assert.DoesNotContain(SystemMessages.ShieldsCritical, log.Said);
	}

	[Fact]
	public void CockpitLocalMachineStillHearsItsOwnShieldAlarm() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } shooter
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } victim) {
			return;
		}

		victim.IsPlayer = true;
		var log = new CueLog();
		var world = ComputerWarningTests.FlatWorld(log, shooter, victim);
		victim.Position = shooter.Position + new Vec3i(0, 6000, 0);

		var probe = ComputerWarningTests.Shot(shooter, 20);
		Assert.NotEqual(0, HitTests.Raycast(world, probe));
		short perShot = probe.DamageShield;
		short drainFront = (short)(victim.Shields.Front - perShot);
		short drainRear = (short)(victim.Shields.Rear - perShot);
		victim.Shields.AbsorbDirectFire(front: true, ref drainFront);
		victim.Shields.AbsorbDirectFire(front: false, ref drainRear);

		HitTests.Raycast(world, ComputerWarningTests.Shot(shooter, 20));
		HitTests.Raycast(world, ComputerWarningTests.Shot(shooter, 20));
		Assert.Contains(SystemMessages.ShieldsCritical, log.Said);
	}

	private sealed class CueLog : ISoundSink {
		public List<int> Played { get; } = [];
		public List<int> Said { get; } = [];

		public void Play(int id) => Played.Add(id);

		public void PlayAt(int id, Vec3i position, SoundReach? reach, object? source) { }

		public void Stop(int id) { }

		public void MoveTo(int id, Vec3i position, SoundReach? reach, object? source) { }

		public void SetPitch(int id, int rate) { }

		public void Say(int messageId) => Said.Add(messageId);

		public void SquadSay(int messageId, object speaker) { }

		public void CommandSay(int messageId) { }

		public void Unsay(int messageId) => Said.Remove(messageId);

		public void SquadUnsay(int messageId, object? speaker) { }
	}
}
