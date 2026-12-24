using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.Struct.Dbsim;
using Herculan.Engine.Numerics;
using Herculan.Es2.Sim;
using Herculan.Es2.Terrain;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// A joiner rebuilds every rocket from the snapshot each frame. The inbound-warning latch has to
/// survive that rebuild, and a human-flown squadmate's missiles must not warn this cockpit.
/// This is HERCULAN's own path.
/// </summary>
public sealed class CoopInboundWarningTests {
	[Fact]
	public void SnapshotRebuildKeepsTheInboundLatch() {
		var log = new CueLog();
		var world = FlatWorld(log);
		world.ListenerPosition = Vec3i.Zero;
		var first = EnemyRocket(new Vec3i(0, 1000, 0));
		world.ReplaceNetworkShots([], [first], []);

		first.InboundWarningTick(world);
		Assert.Equal(new[] { SoundId.MissileInbound }, log.Played);
		Assert.True(first.InboundWarned);

		var rebuilt = EnemyRocket(new Vec3i(0, 1200, 0));
		world.ReplaceNetworkShots([], [rebuilt], []);
		Assert.True(world.RocketsInFlight[0].InboundWarned);

		world.RocketsInFlight[0].InboundWarningTick(world);
		Assert.Equal(new[] { SoundId.MissileInbound }, log.Played);
	}

	[Fact]
	public void HumanFlownMissilesDoNotWarnThisCockpit() {
		if (ComputerWarningTests.Content() is not { } content
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } player
				|| ComputerWarningTests.Spawn(content, "OUTLAW") is not { } mate) {
			return;
		}

		player.IsPlayer = true;
		mate.HumanPiloted = true;
		mate.CockpitLocal = false;
		var log = new CueLog();
		var world = ComputerWarningTests.FlatWorld(log, player, mate);
		world.ListenerPosition = player.Position;

		var own = EnemyRocket(player.Position + new Vec3i(0, 1000, 0), player);
		var squad = EnemyRocket(player.Position + new Vec3i(0, 1000, 0), mate);
		own.InboundWarningTick(world);
		squad.InboundWarningTick(world);
		Assert.Empty(log.Played);
	}

	private static Rocket EnemyRocket(Vec3i position, SimObject? owner = null) {
		var data = new ProjectileData.Projectile { SubtypeId = 1 };
		var record = new RocketType { Lifetime = 80, Acceleration = 250 };
		return Rocket.ForNetwork(data, record, position, (0, 0, 0), owner);
	}

	private static SimWorld FlatWorld(ISoundSink sounds) {
		const int widthShift = 8;
		const int cellSizeShift = 12;
		const int cellCount = 1 << (widthShift * 2);
		var heights = new byte[cellCount];
		Array.Fill(heights, (byte)40);
		var terrain = new HeightGrid(widthShift, widthShift, cellSizeShift, 16, 10, heights, new byte[cellCount]);
		return new SimWorld(terrain) { Sounds = sounds };
	}

	private sealed class CueLog : ISoundSink {
		public List<int> Played { get; } = [];

		public void Play(int id) => Played.Add(id);

		public void PlayAt(int id, Vec3i position, SoundReach? reach, object? source) { }

		public void Stop(int id) { }

		public void MoveTo(int id, Vec3i position, SoundReach? reach, object? source) { }

		public void SetPitch(int id, int rate) { }

		public void Say(int messageId) { }

		public void SquadSay(int messageId, object speaker) { }

		public void CommandSay(int messageId) { }

		public void Unsay(int messageId) { }

		public void SquadUnsay(int messageId, object? speaker) { }
	}
}
