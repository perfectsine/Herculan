using System.Net;
using System.Text;
using Herculan.Es2.Sim;

namespace Herculan.Es2.Net;

/// <summary>
/// The co-op session's messages. This is HERCULAN's own protocol, not a retail feature: vanilla
/// Earthsiege 2 is single-player. Every message starts with a <see cref="CoopMessage"/> byte.
/// </summary>
public enum CoopMessage : byte {
	/// <summary>Joiner to host: protocol version and install stamp. Reliable.</summary>
	Hello = 1,

	/// <summary>Host to joiner: accepted or refused. Reliable.</summary>
	Welcome = 2,

	/// <summary>Host to joiners: occupancy of the four seats. Reliable.</summary>
	Lobby = 3,

	/// <summary>Host to joiners: the handoff files and the assigned squad slot. Reliable.</summary>
	StartMission = 4,

	/// <summary>Joiner to host: one tick of <see cref="MechControls"/>, target and missile steer. Unreliable.</summary>
	Input = 5,

	/// <summary>Host to joiners: the live world. Unreliable.</summary>
	Snapshot = 6,

	/// <summary>Host to joiners: a computer post, mission end, or slot reclaim. Reliable.</summary>
	Event = 7,

	/// <summary>Either way: leaving the session. Reliable.</summary>
	Disconnect = 8,

	/// <summary>One unreliable slice of a snapshot that does not fit in a single UDP packet.</summary>
	SnapshotChunk = 9,

	/// <summary>Joiner to host: a squad order the joiner's cockpit transmitted. Reliable.</summary>
	SquadOrder = 10,
}

/// <summary>What an <see cref="CoopMessage.Event"/> carries.</summary>
public enum CoopEventKind : byte {
	/// <summary>A <c>SYSTEM.STR</c> line the host's mission posted.</summary>
	ComputerSay = 1,

	/// <summary>The host's mission ended.</summary>
	MissionEnd = 2,

	/// <summary>A joiner left; that squad slot is AI again.</summary>
	SlotReclaimed = 3,

	/// <summary>The host paused or resumed the match.</summary>
	Pause = 4,

	/// <summary>A mission computer line the host posted with <c>CommandSay</c>.</summary>
	CommandSay = 5,
}

/// <summary>Who this process is in a co-op session.</summary>
public enum CoopRole : byte {
	/// <summary>Vanilla single-player.</summary>
	None = 0,

	/// <summary>Player 1: the authoritative sim.</summary>
	Host = 1,

	/// <summary>A squadmate flying from snapshots.</summary>
	Joiner = 2,
}

/// <summary>One occupied or empty lobby seat.</summary>
/// <param name="Slot">0 is the host; 1–3 are squad slots.</param>
/// <param name="Name">The peer's name, empty when the seat is empty.</param>
/// <param name="Occupied">Whether a human holds the seat.</param>
public readonly record struct CoopSeat(byte Slot, string Name, bool Occupied);

/// <summary>The handoff a host sends so every joiner loads the same mission.</summary>
/// <param name="Slot">The squad slot this joiner flies, 1–3.</param>
/// <param name="Script">The <c>script.dat</c> bytes.</param>
/// <param name="Player">The <c>player.mec</c> bytes.</param>
/// <param name="Counters">The <c>mission.var</c> bytes.</param>
/// <param name="Text">The <c>mission.str</c> bytes, empty when the mission has none.</param>
public readonly record struct CoopHandoff(byte Slot, byte[] Script, byte[] Player, byte[] Counters, byte[] Text);

/// <summary>Cockpit weapon, shield and pod state a joiner sends with each input tick.</summary>
/// <param name="Selected">The armed mount.</param>
/// <param name="Group">The selected fire chain.</param>
/// <param name="AutoTrack">Whether auto-track is on.</param>
/// <param name="SingleFire">Whether the chain is holding a single-fire selection.</param>
/// <param name="ShieldBalance">The shield balance slider.</param>
/// <param name="ChargeTargets">Each mount's charge-bar target.</param>
/// <param name="Linked">Each mount's link-fire flag.</param>
/// <param name="PodButtons">Each mount's ECM/turbo latch.</param>
/// <param name="Chain">Fire-group membership, group-major.</param>
public readonly record struct CoopCockpit(int Selected, int Group, bool AutoTrack, bool SingleFire,
	short ShieldBalance, short[] ChargeTargets, bool[] Linked, bool[] PodButtons, bool[] Chain);

/// <summary>One joiner's input for a host tick.</summary>
/// <param name="Tick">The host tick this input is for.</param>
/// <param name="Controls">The machine's controls.</param>
/// <param name="TargetIndex"><see cref="SimObject.ListIndex"/> of the selected target, or -1.</param>
/// <param name="Steer">The flown-missile steer, when one is in the air.</param>
/// <param name="Scanner">Whether this joiner's radar is active.</param>
/// <param name="Cockpit">Weapon, shield and pod commands, or null when none were captured.</param>
public readonly record struct CoopInput(int Tick, MechControls Controls, int TargetIndex, MissileSteerInput Steer,
	bool Scanner = false, CoopCockpit? Cockpit = null);

/// <summary>A squad order a joiner transmitted.</summary>
/// <param name="RecipientSlot">The [F7] squad slot, or -1 for a FLASH COMM broadcast.</param>
/// <param name="Verb">The order verb.</param>
/// <param name="PointX">The named gridpoint X.</param>
/// <param name="PointY">The named gridpoint Y.</param>
/// <param name="PointZ">The named gridpoint Z.</param>
/// <param name="SubjectIndex"><see cref="SimObject.ListIndex"/> of the named unit, or -1.</param>
public readonly record struct CoopSquadOrder(int RecipientSlot, byte Verb, int PointX, int PointY, int PointZ,
	int SubjectIndex);

/// <summary>Reads and writes the co-op messages.</summary>
public static class CoopProtocol {
	/// <summary>The protocol this build speaks. A mismatch is refused at <see cref="CoopMessage.Hello"/>.</summary>
	public const ushort Version = 3;

	/// <summary>The default UDP port.</summary>
	public const int DefaultPort = 7777;

	/// <summary>How many humans a session holds, host included.</summary>
	public const int MaxPlayers = 4;

	/// <summary>The connection key LiteNetLib matches on.</summary>
	public const string ConnectionKey = "herculan-es2-coop";

	/// <summary>
	/// Largest unreliable payload LiteNetLib accepts at the default MTU, minus a snapshot-chunk header.
	/// </summary>
	public const int SnapshotChunkPayload = 1000;

	/// <summary>Writes a length-prefixed UTF-8 string.</summary>
	public static void WriteString(BinaryWriter writer, string value) {
		byte[] bytes = Encoding.UTF8.GetBytes(value);
		writer.Write((ushort)bytes.Length);
		writer.Write(bytes);
	}

	/// <summary>Reads a length-prefixed UTF-8 string.</summary>
	public static string ReadString(BinaryReader reader) {
		int length = reader.ReadUInt16();
		return Encoding.UTF8.GetString(reader.ReadBytes(length));
	}

	/// <summary>Writes a length-prefixed blob.</summary>
	public static void WriteBlob(BinaryWriter writer, byte[] bytes) {
		writer.Write(bytes.Length);
		writer.Write(bytes);
	}

	/// <summary>Reads a length-prefixed blob.</summary>
	public static byte[] ReadBlob(BinaryReader reader) {
		int length = reader.ReadInt32();
		return reader.ReadBytes(length);
	}

	/// <summary>Writes <see cref="MechControls"/>.</summary>
	public static void WriteControls(BinaryWriter writer, MechControls controls) {
		writer.Write(controls.Turn);
		writer.Write(controls.Throttle);
		writer.Write(controls.ThrottleLever);
		writer.Write(controls.TorsoTwist);
		writer.Write(controls.TorsoPitch);
		writer.Write(controls.CenterTorso);
		writer.Write(controls.CenterBody);
		writer.Write(controls.Fire);
		writer.Write(controls.FlightThrottleLever);
	}

	/// <summary>Reads <see cref="MechControls"/>.</summary>
	public static MechControls ReadControls(BinaryReader reader) => new(
		reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt32(),
		reader.ReadInt16(), reader.ReadInt16(), reader.ReadBoolean(),
		reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadBoolean());

	/// <summary>Writes a Hello.</summary>
	public static byte[] WriteHello(string installStamp) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Hello);
		writer.Write(Version);
		WriteString(writer, installStamp);
		return stream.ToArray();
	}

	/// <summary>Reads a Hello.</summary>
	public static (ushort Version, string InstallStamp) ReadHello(BinaryReader reader) =>
		(reader.ReadUInt16(), ReadString(reader));

	/// <summary>Writes a Welcome.</summary>
	public static byte[] WriteWelcome(bool accepted, string reason) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Welcome);
		writer.Write(accepted);
		WriteString(writer, reason);
		return stream.ToArray();
	}

	/// <summary>Reads a Welcome.</summary>
	public static (bool Accepted, string Reason) ReadWelcome(BinaryReader reader) =>
		(reader.ReadBoolean(), ReadString(reader));

	/// <summary>Writes a Lobby.</summary>
	public static byte[] WriteLobby(string hostName, string missionName, IReadOnlyList<CoopSeat> seats) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Lobby);
		WriteString(writer, hostName);
		WriteString(writer, missionName);
		writer.Write((byte)seats.Count);
		foreach (var seat in seats) {
			writer.Write(seat.Slot);
			writer.Write(seat.Occupied);
			WriteString(writer, seat.Name);
		}

		return stream.ToArray();
	}

	/// <summary>Reads a Lobby.</summary>
	public static (string HostName, string MissionName, CoopSeat[] Seats) ReadLobby(BinaryReader reader) {
		string hostName = ReadString(reader);
		string missionName = ReadString(reader);
		int count = reader.ReadByte();
		var seats = new CoopSeat[count];
		for (int i = 0; i < count; i++) {
			byte slot = reader.ReadByte();
			bool occupied = reader.ReadBoolean();
			seats[i] = new CoopSeat(slot, ReadString(reader), occupied);
		}

		return (hostName, missionName, seats);
	}

	/// <summary>Writes a StartMission.</summary>
	public static byte[] WriteStartMission(CoopHandoff handoff) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.StartMission);
		writer.Write(handoff.Slot);
		WriteBlob(writer, handoff.Script);
		WriteBlob(writer, handoff.Player);
		WriteBlob(writer, handoff.Counters);
		WriteBlob(writer, handoff.Text);
		return stream.ToArray();
	}

	/// <summary>Reads a StartMission.</summary>
	public static CoopHandoff ReadStartMission(BinaryReader reader) => new(
		reader.ReadByte(), ReadBlob(reader), ReadBlob(reader), ReadBlob(reader), ReadBlob(reader));

	/// <summary>Writes an Input.</summary>
	public static byte[] WriteInput(CoopInput input) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Input);
		writer.Write(input.Tick);
		WriteControls(writer, input.Controls);
		writer.Write(input.TargetIndex);
		writer.Write(input.Steer.Steer);
		writer.Write(input.Steer.Pitch);
		writer.Write(input.Steer.Trigger);
		writer.Write(input.Scanner);
		WriteCockpit(writer, input.Cockpit);
		return stream.ToArray();
	}

	/// <summary>Reads an Input.</summary>
	public static CoopInput ReadInput(BinaryReader reader) => new(
		reader.ReadInt32(), ReadControls(reader), reader.ReadInt32(),
		new MissileSteerInput(reader.ReadInt16(), reader.ReadInt16(), reader.ReadBoolean()),
		reader.ReadBoolean(), ReadCockpit(reader));

	/// <summary>Writes a squad order.</summary>
	public static byte[] WriteSquadOrder(CoopSquadOrder order) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.SquadOrder);
		writer.Write(order.RecipientSlot);
		writer.Write(order.Verb);
		writer.Write(order.PointX);
		writer.Write(order.PointY);
		writer.Write(order.PointZ);
		writer.Write(order.SubjectIndex);
		return stream.ToArray();
	}

	/// <summary>Reads a squad order.</summary>
	public static CoopSquadOrder ReadSquadOrder(BinaryReader reader) => new(
		reader.ReadInt32(), reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
		reader.ReadInt32());

	private static void WriteCockpit(BinaryWriter writer, CoopCockpit? cockpit) {
		writer.Write(cockpit != null);
		if (cockpit is not { } state) {
			return;
		}

		writer.Write(state.Selected);
		writer.Write(state.Group);
		writer.Write(state.AutoTrack);
		writer.Write(state.SingleFire);
		writer.Write(state.ShieldBalance);
		WriteShorts(writer, state.ChargeTargets);
		WriteBools(writer, state.Linked);
		WriteBools(writer, state.PodButtons);
		WriteBools(writer, state.Chain);
	}

	private static CoopCockpit? ReadCockpit(BinaryReader reader) {
		if (!reader.ReadBoolean()) {
			return null;
		}

		return new CoopCockpit(reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean(),
			reader.ReadInt16(), ReadShorts(reader), ReadBools(reader), ReadBools(reader), ReadBools(reader));
	}

	private static void WriteShorts(BinaryWriter writer, short[] values) {
		writer.Write(values.Length);
		foreach (short value in values) {
			writer.Write(value);
		}
	}

	private static short[] ReadShorts(BinaryReader reader) {
		int count = reader.ReadInt32();
		var values = new short[count];
		for (int i = 0; i < count; i++) {
			values[i] = reader.ReadInt16();
		}

		return values;
	}

	private static void WriteBools(BinaryWriter writer, bool[] values) {
		writer.Write(values.Length);
		foreach (bool value in values) {
			writer.Write(value);
		}
	}

	private static bool[] ReadBools(BinaryReader reader) {
		int count = reader.ReadInt32();
		var values = new bool[count];
		for (int i = 0; i < count; i++) {
			values[i] = reader.ReadBoolean();
		}

		return values;
	}

	/// <summary>Writes an Event.</summary>
	public static byte[] WriteEvent(CoopEventKind kind, int payload) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Event);
		writer.Write((byte)kind);
		writer.Write(payload);
		return stream.ToArray();
	}

	/// <summary>Reads an Event.</summary>
	public static (CoopEventKind Kind, int Payload) ReadEvent(BinaryReader reader) =>
		((CoopEventKind)reader.ReadByte(), reader.ReadInt32());

	/// <summary>Writes a Disconnect.</summary>
	public static byte[] WriteDisconnect(byte slot) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Disconnect);
		writer.Write(slot);
		return stream.ToArray();
	}

	/// <summary>Reads a Disconnect.</summary>
	public static byte ReadDisconnect(BinaryReader reader) => reader.ReadByte();

	/// <summary>Splits a snapshot into unreliable chunks that fit LiteNetLib's single-packet limit.</summary>
	public static List<byte[]> SplitSnapshot(int snapshotId, byte[] snapshot) {
		int payload = SnapshotChunkPayload;
		int count = Math.Max(1, (snapshot.Length + payload - 1) / payload);
		var chunks = new List<byte[]>(count);
		for (int i = 0; i < count; i++) {
			int offset = i * payload;
			int length = Math.Min(payload, snapshot.Length - offset);
			using var stream = new MemoryStream();
			using var writer = new BinaryWriter(stream);
			writer.Write((byte)CoopMessage.SnapshotChunk);
			writer.Write(snapshotId);
			writer.Write((ushort)i);
			writer.Write((ushort)count);
			writer.Write((ushort)length);
			writer.Write(snapshot, offset, length);
			chunks.Add(stream.ToArray());
		}

		return chunks;
	}

	/// <summary>Reads one snapshot chunk.</summary>
	public static (int SnapshotId, int Index, int Count, byte[] Payload) ReadSnapshotChunk(BinaryReader reader) {
		int snapshotId = reader.ReadInt32();
		int index = reader.ReadUInt16();
		int count = reader.ReadUInt16();
		int length = reader.ReadUInt16();
		return (snapshotId, index, count, reader.ReadBytes(length));
	}

	/// <summary>Parses <c>ip</c> or <c>ip:port</c>.</summary>
	public static bool TryParseEndpoint(string text, out string host, out int port) {
		host = text;
		port = DefaultPort;
		int colon = text.LastIndexOf(':');
		if (colon > 0 && colon < text.Length - 1 && int.TryParse(text[(colon + 1)..], out int parsed)
				&& parsed is > 0 and <= 65535 && text.IndexOf(':') == colon) {
			host = text[..colon];
			port = parsed;
		}

		return host.Length > 0;
	}

	/// <summary>The first IPv4 address of this machine that is not loopback, or 127.0.0.1.</summary>
	public static string LocalAddress() {
		try {
			foreach (var address in Dns.GetHostAddresses(Dns.GetHostName())) {
				if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
						&& !IPAddress.IsLoopback(address)) {
					return address.ToString();
				}
			}
		} catch (System.Net.Sockets.SocketException) {
		}

		return "127.0.0.1";
	}

	/// <summary>A stamp of the local install, so a mismatched peer can be refused.</summary>
	public static string InstallStamp(string installRoot) {
		string exe = Path.Combine(installRoot, "DBSIM.EXE");
		if (!File.Exists(exe)) {
			exe = Directory.EnumerateFiles(installRoot, "DBSIM.EXE",
				new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = true })
				.FirstOrDefault() ?? "";
		}

		if (exe.Length == 0 || !File.Exists(exe)) {
			return "missing";
		}

		var info = new FileInfo(exe);
		return $"{info.Length}";
	}
}
