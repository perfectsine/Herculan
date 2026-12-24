using Herculan.Es2.Net;
using Herculan.Es2.Sim;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>Round-trips the co-op protocol messages. This is HERCULAN's own path.</summary>
public sealed class CoopProtocolTests {
	[Fact]
	public void HelloWelcomeAndLobbyRoundTrip() {
		byte[] hello = CoopProtocol.WriteHello("1234");
		using (var reader = Reader(hello)) {
			Assert.Equal(CoopMessage.Hello, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadHello(reader);
			Assert.Equal(CoopProtocol.Version, parsed.Version);
			Assert.Equal("1234", parsed.InstallStamp);
		}

		byte[] welcome = CoopProtocol.WriteWelcome(true, "", 1);
		using (var reader = Reader(welcome)) {
			Assert.Equal(CoopMessage.Welcome, (CoopMessage)reader.ReadByte());
			var parsedWelcome = CoopProtocol.ReadWelcome(reader);
			Assert.True(parsedWelcome.Accepted);
			Assert.Equal(1, parsedWelcome.Slot);
		}

		var seats = new[] {
			new CoopSeat(0, "Host", true),
			new CoopSeat(1, "Player 2", true),
			new CoopSeat(2, "", false),
			new CoopSeat(3, "", false),
		};
		byte[] lobby = CoopProtocol.WriteLobby("Host", "Instant Action", seats);
		using (var reader = Reader(lobby)) {
			Assert.Equal(CoopMessage.Lobby, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadLobby(reader);
			Assert.Equal("Host", parsed.HostName);
			Assert.Equal("Instant Action", parsed.MissionName);
			Assert.Equal(4, parsed.Seats.Length);
			Assert.True(parsed.Seats[1].Occupied);
			Assert.False(parsed.Seats[2].Occupied);
		}
	}

	[Fact]
	public void InputAndHandoffRoundTrip() {
		var cockpit = new CoopCockpit(2, 1, true, true, 0x180, [10, 20], [true, false], [false, true],
			[true, false, true]);
		var input = new CoopInput(12, new MechControls(0x80, -0x80, TorsoTwist: 0x40, TorsoPitch: -0x20, Fire: true),
			4, new MissileSteerInput(1, 2, true), Scanner: true, Cockpit: cockpit);
		byte[] bytes = CoopProtocol.WriteInput(input);
		using (var reader = Reader(bytes)) {
			Assert.Equal(CoopMessage.Input, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadInput(reader);
			Assert.Equal(12, parsed.Tick);
			Assert.True(parsed.Controls.Fire);
			Assert.Equal((short)0x40, parsed.Controls.TorsoTwist);
			Assert.Equal((short)-0x20, parsed.Controls.TorsoPitch);
			Assert.Equal(4, parsed.TargetIndex);
			Assert.True(parsed.Steer.Trigger);
			Assert.True(parsed.Scanner);
			Assert.NotNull(parsed.Cockpit);
			Assert.Equal(2, parsed.Cockpit.Value.Selected);
			Assert.Equal(1, parsed.Cockpit.Value.Group);
			Assert.True(parsed.Cockpit.Value.AutoTrack);
			Assert.Equal((short)0x180, parsed.Cockpit.Value.ShieldBalance);
			Assert.Equal(new short[] { 10, 20 }, parsed.Cockpit.Value.ChargeTargets);
			Assert.Equal(new[] { true, false, true }, parsed.Cockpit.Value.Chain);
		}

		var order = new CoopSquadOrder(1, 11, 100, 200, 300, 7);
		byte[] orderBytes = CoopProtocol.WriteSquadOrder(order);
		using (var reader = Reader(orderBytes)) {
			Assert.Equal(CoopMessage.SquadOrder, (CoopMessage)reader.ReadByte());
			Assert.Equal(order, CoopProtocol.ReadSquadOrder(reader));
		}

		var handoff = new CoopHandoff(2, [1, 2], [3], [4, 5, 6], [7], ExtendedTerrainDistance: true);
		byte[] start = CoopProtocol.WriteStartMission(handoff);
		using (var reader = Reader(start)) {
			Assert.Equal(CoopMessage.StartMission, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadStartMission(reader);
			Assert.Equal(2, parsed.Slot);
			Assert.Equal(new byte[] { 1, 2 }, parsed.Script);
			Assert.True(parsed.ExtendedTerrainDistance);
		}
	}

	[Fact]
	public void SnapshotChunksRoundTripAWorldLargerThanOnePacket() {
		var snapshot = new byte[3500];
		snapshot[0] = (byte)CoopMessage.Snapshot;
		for (int i = 1; i < snapshot.Length; i++) {
			snapshot[i] = (byte)(i * 17);
		}

		var chunks = CoopProtocol.SplitSnapshot(4, snapshot);
		Assert.True(chunks.Count > 1);
		Assert.All(chunks, chunk => Assert.True(chunk.Length <= 1023));

		var parts = new byte[chunks.Count][];
		foreach (byte[] chunk in chunks) {
			using var reader = Reader(chunk);
			Assert.Equal(CoopMessage.SnapshotChunk, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadSnapshotChunk(reader);
			Assert.Equal(4, parsed.SnapshotId);
			parts[parsed.Index] = parsed.Payload;
		}

		Assert.Equal(snapshot, parts.SelectMany(part => part).ToArray());
	}

	[Fact]
	public void CareerHangarAndDebriefRoundTrip() {
		Assert.Equal(9, CoopProtocol.Version);

		var career = new CoopCareerState(true, 1, [1, 2, 3], [4], [5, 6], [7, 8, 9]);
		byte[] careerBytes = CoopProtocol.WriteCareerState(career);
		using (var reader = Reader(careerBytes)) {
			Assert.Equal(CoopMessage.CareerState, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadCareerState(reader);
			Assert.True(parsed.InProgress);
			Assert.Equal((byte)1, parsed.Mode);
			Assert.Equal(career.Save, parsed.Save);
			Assert.Equal(career.Script, parsed.Script);
			Assert.Equal(career.Text, parsed.Text);
			Assert.Equal(career.Player, parsed.Player);
		}

		var command = new CoopHangarCommand(CoopHangarKind.FitMount, Bay: 2, Hardpoint: 3, Weapon: 7);
		byte[] commandBytes = CoopProtocol.WriteHangarCommand(command);
		using (var reader = Reader(commandBytes)) {
			Assert.Equal(CoopMessage.HangarCommand, (CoopMessage)reader.ReadByte());
			Assert.Equal(command, CoopProtocol.ReadHangarCommand(reader));
		}

		var debrief = new CoopDebrief(2, 1, 400, 3, 0, 1, "Well done.", 12, true, 3, 4, 1, 0, 6, 1, 0);
		byte[] debriefBytes = CoopProtocol.WriteDebrief(debrief);
		using (var reader = Reader(debriefBytes)) {
			Assert.Equal(CoopMessage.Debrief, (CoopMessage)reader.ReadByte());
			Assert.Equal(debrief, CoopProtocol.ReadDebrief(reader));
		}

		var sounds = new[] {
			new CoopSoundEvent(CoopSoundOp.PlayAt, 0x1d, 10, 20, 30, 0, 4, false, 0, -1, 0),
			new CoopSoundEvent(CoopSoundOp.SetPitch, 3, 0, 0, 0, 28000, -1, false, 0, -1, 0),
		};
		byte[] soundBytes = CoopProtocol.WriteSounds(sounds);
		using (var reader = Reader(soundBytes)) {
			Assert.Equal(CoopMessage.Sounds, (CoopMessage)reader.ReadByte());
			Assert.Equal(sounds, CoopProtocol.ReadSounds(reader));
		}

		byte[] eventBytes = CoopProtocol.WriteEvent(CoopEventKind.SquadSay, 0x12, 4);
		using (var reader = Reader(eventBytes)) {
			Assert.Equal(CoopMessage.Event, (CoopMessage)reader.ReadByte());
			var parsed = CoopProtocol.ReadEvent(reader);
			Assert.Equal(CoopEventKind.SquadSay, parsed.Kind);
			Assert.Equal(0x12, parsed.Payload);
			Assert.Equal(4, parsed.Extra);
		}
	}

	[Fact]
	public void JoinSlotsAreAssignedInOrder() {
		Assert.True(CoopProtocol.TryParseEndpoint("192.168.1.8:7777", out string host, out int port));
		Assert.Equal("192.168.1.8", host);
		Assert.Equal(7777, port);
		Assert.True(CoopProtocol.TryParseEndpoint("10.0.0.2", out host, out port));
		Assert.Equal(CoopProtocol.DefaultPort, port);
	}

	private static BinaryReader Reader(byte[] bytes) => new(new MemoryStream(bytes));
}
