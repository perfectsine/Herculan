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

	/// <summary>Host to joiners: the host-owned career, hangar and working files. Reliable.</summary>
	CareerState = 11,

	/// <summary>Joiner to host: a hangar repair, fit, queue, build or crew command. Reliable.</summary>
	HangarCommand = 12,

	/// <summary>Host to joiners: the debrief the host just ran. Reliable.</summary>
	Debrief = 13,

	/// <summary>Host to joiners: positional sounds the host tick played. Reliable.</summary>
	Sounds = 14,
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

	/// <summary>A cockpit tone that belongs to this joiner's machine.</summary>
	CockpitPlay = 6,

	/// <summary>A computer line that belongs to this joiner's machine.</summary>
	CockpitSay = 7,

	/// <summary>A squad radio line the host posted. Extra is the speaker's list index.</summary>
	SquadSay = 8,

	/// <summary>A squad radio withdraw. Extra is the speaker's list index, or -1.</summary>
	SquadUnsay = 9,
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
/// <param name="ExtendedTerrainDistance">Whether the host has the extended-distance tweak on.</param>
public readonly record struct CoopHandoff(byte Slot, byte[] Script, byte[] Player, byte[] Counters, byte[] Text,
	bool ExtendedTerrainDistance = false);

/// <summary>Cockpit weapon, shield and pod state a joiner sends with each input tick.</summary>
/// <param name="Selected">The armed mount.</param>
/// <param name="Group">The selected fire chain.</param>
/// <param name="AutoTrack">Whether auto-track is on.</param>
/// <param name="SingleFire">Whether the chain is holding a single-fire selection.</param>
/// <param name="ShieldBalance">The shield balance slider.</param>
/// <param name="ChargeTargets">Each mount's charge-bar target. The host applies these only on energy and ELF mounts; ammunition mounts keep the host's remaining rounds.</param>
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

/// <summary>The host-owned career a joiner adopts. This is HERCULAN's own path.</summary>
/// <param name="InProgress">Whether the host has a game in progress.</param>
/// <param name="Mode">The host's <see cref="Herculan.Es2.Shell.ShellCampaignMode"/>.</param>
/// <param name="Save"><c>PlayerSave</c> bytes from <c>PlayerSaveTransform.Write</c>.</param>
/// <param name="Script">The <c>script.dat</c> bytes, empty when the host has none.</param>
/// <param name="Text">The <c>mission.str</c> bytes, empty when the host has none.</param>
/// <param name="Player">The <c>player.mec</c> bytes, empty when the host has none.</param>
public readonly record struct CoopCareerState(bool InProgress, byte Mode, byte[] Save, byte[] Script, byte[] Text,
	byte[] Player);

/// <summary>What a <see cref="CoopHangarCommand"/> does.</summary>
public enum CoopHangarKind : byte {
	/// <summary>Repair the selected component one level.</summary>
	Repair = 1,

	/// <summary>Repair the whole machine to 100.</summary>
	RepairAll = 2,

	/// <summary>Restore the shared repair snapshot.</summary>
	CancelRepair = 3,

	/// <summary>Fit a weapon into a hardpoint.</summary>
	FitMount = 4,

	/// <summary>Write a missile rack's guidance kind.</summary>
	SetGuidance = 5,

	/// <summary>Queue one unit of a weapon.</summary>
	QueueWeapon = 6,

	/// <summary>Take one queued unit of a weapon off.</summary>
	DequeueWeapon = 7,

	/// <summary>Take every queued unit of a weapon off.</summary>
	ClearQueue = 8,

	/// <summary>Sell the armory's whole stock of a weapon.</summary>
	ScrapStock = 9,

	/// <summary>Order a chassis into a bay.</summary>
	Build = 10,

	/// <summary>Scrap the machine in a bay.</summary>
	ScrapBay = 11,

	/// <summary>Assign a squad member to a crew row.</summary>
	AssignCrew = 12,

	/// <summary>Clear a crew row.</summary>
	ClearCrew = 13,

	/// <summary>Give the selected crew row's pilot a bay.</summary>
	AssignBay = 14,
}

/// <summary>A hangar mutation a joiner asks the host to apply. This is HERCULAN's own path.</summary>
/// <param name="Kind">The mutation.</param>
/// <param name="Bay">The hangar bay, or -1.</param>
/// <param name="Column">The repair list column.</param>
/// <param name="Row">The repair, weapons, armory or crew row.</param>
/// <param name="Hardpoint">The weapons hardpoint.</param>
/// <param name="Weapon">The weapon id.</param>
/// <param name="Chassis">The chassis type.</param>
/// <param name="Member">The squad member.</param>
/// <param name="Guidance">The guidance kind.</param>
public readonly record struct CoopHangarCommand(CoopHangarKind Kind, int Bay = -1, int Column = 0, int Row = 0,
	int Hardpoint = -1, int Weapon = 0, int Chassis = 0, int Member = -1, int Guidance = 0);

/// <summary>The debrief a host sends joiners after a campaign or training mission. This is HERCULAN's own path.</summary>
/// <param name="State">The debrief's next-state, or -1 when a training debrief leaves it alone.</param>
/// <param name="Outcome"><c>results.dat</c>'s outcome.</param>
/// <param name="SalvageAwarded">The salvage award in kilograms.</param>
/// <param name="SalvageItems">The salvage pairs plus granted weapons.</param>
/// <param name="PilotsLost">How many pilots the debrief lost.</param>
/// <param name="MachinesScrapped">How many machines the debrief scrapped.</param>
/// <param name="Text">The assembled debrief text.</param>
/// <param name="Movie">The debrief movie id, or -1.</param>
/// <param name="HasReport">Whether the report figures follow.</param>
/// <param name="WeaponsRecovered">The report's recovered weapons.</param>
/// <param name="PlayerHercs">The player's HERC kills.</param>
/// <param name="PlayerBases">The player's base kills.</param>
/// <param name="PlayerFlyers">The player's flyer kills.</param>
/// <param name="SquadHercs">The squad's HERC kills.</param>
/// <param name="SquadBases">The squad's base kills.</param>
/// <param name="SquadFlyers">The squad's flyer kills.</param>
public readonly record struct CoopDebrief(short State, short Outcome, int SalvageAwarded, int SalvageItems,
	int PilotsLost, int MachinesScrapped, string Text, short Movie, bool HasReport, int WeaponsRecovered,
	int PlayerHercs, int PlayerBases, int PlayerFlyers, int SquadHercs, int SquadBases, int SquadFlyers);

/// <summary>What a relayed sound call does.</summary>
public enum CoopSoundOp : byte {
	/// <summary><see cref="ISoundSink.PlayAt"/>.</summary>
	PlayAt = 1,

	/// <summary><see cref="ISoundSink.Stop"/>.</summary>
	Stop = 2,

	/// <summary><see cref="ISoundSink.MoveTo"/>.</summary>
	MoveTo = 3,

	/// <summary><see cref="ISoundSink.SetPitch"/>.</summary>
	SetPitch = 4,

	/// <summary><see cref="ISoundSink.Play"/>, for a non-positional loop joiners must start.</summary>
	Play = 5,
}

/// <summary>One positional sound the host tick played, for joiners to hear from their own camera.</summary>
/// <param name="Op">The sink call.</param>
/// <param name="Id">The catalog id.</param>
/// <param name="X">World X, for a placed sound.</param>
/// <param name="Y">World Y, for a placed sound.</param>
/// <param name="Z">World Z, for a placed sound.</param>
/// <param name="Rate">Playback rate, for <see cref="CoopSoundOp.SetPitch"/>.</param>
/// <param name="SourceIndex"><see cref="SimObject.ListIndex"/> of the sound's source, or -1.</param>
/// <param name="HasReach">Whether <paramref name="Volume"/> and the ranges replace the catalog row.</param>
/// <param name="Volume">Reach volume.</param>
/// <param name="MinRange">Reach minimum range, or -1 when the row's own is used.</param>
/// <param name="MaxRange">Reach cutoff.</param>
public readonly record struct CoopSoundEvent(CoopSoundOp Op, int Id, int X, int Y, int Z, int Rate,
	int SourceIndex, bool HasReach, int Volume, int MinRange, int MaxRange);

/// <summary>Reads and writes the co-op messages.</summary>
public static class CoopProtocol {
	/// <summary>
	/// The protocol this build speaks. A mismatch is refused at <see cref="CoopMessage.Hello"/>.
	/// Version 9 carries the host's extended-terrain flag on the mission handoff.
	/// </summary>
	public const ushort Version = 9;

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

	/// <summary>Writes a Welcome. An accepted welcome carries the joiner's squad slot.</summary>
	/// <param name="accepted">Whether the host accepted the join.</param>
	/// <param name="reason">The refusal text, or empty when accepted.</param>
	/// <param name="slot">The joiner's squad slot, 1–3. Ignored when the join is refused.</param>
	public static byte[] WriteWelcome(bool accepted, string reason, byte slot = 0) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Welcome);
		writer.Write(accepted);
		writer.Write(accepted ? slot : (byte)0);
		WriteString(writer, reason);
		return stream.ToArray();
	}

	/// <summary>Reads a Welcome.</summary>
	public static (bool Accepted, byte Slot, string Reason) ReadWelcome(BinaryReader reader) =>
		(reader.ReadBoolean(), reader.ReadByte(), ReadString(reader));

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
		writer.Write(handoff.ExtendedTerrainDistance);
		return stream.ToArray();
	}

	/// <summary>Reads a StartMission.</summary>
	public static CoopHandoff ReadStartMission(BinaryReader reader) => new(
		reader.ReadByte(), ReadBlob(reader), ReadBlob(reader), ReadBlob(reader), ReadBlob(reader),
		reader.ReadBoolean());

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

	/// <summary>Writes a CareerState.</summary>
	public static byte[] WriteCareerState(CoopCareerState state) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.CareerState);
		writer.Write(state.InProgress);
		writer.Write(state.Mode);
		WriteBlob(writer, state.Save);
		WriteBlob(writer, state.Script);
		WriteBlob(writer, state.Text);
		WriteBlob(writer, state.Player);
		return stream.ToArray();
	}

	/// <summary>Reads a CareerState.</summary>
	public static CoopCareerState ReadCareerState(BinaryReader reader) => new(
		reader.ReadBoolean(), reader.ReadByte(), ReadBlob(reader), ReadBlob(reader), ReadBlob(reader),
		ReadBlob(reader));

	/// <summary>Writes a HangarCommand.</summary>
	public static byte[] WriteHangarCommand(CoopHangarCommand command) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.HangarCommand);
		writer.Write((byte)command.Kind);
		writer.Write(command.Bay);
		writer.Write(command.Column);
		writer.Write(command.Row);
		writer.Write(command.Hardpoint);
		writer.Write(command.Weapon);
		writer.Write(command.Chassis);
		writer.Write(command.Member);
		writer.Write(command.Guidance);
		return stream.ToArray();
	}

	/// <summary>Reads a HangarCommand.</summary>
	public static CoopHangarCommand ReadHangarCommand(BinaryReader reader) => new(
		(CoopHangarKind)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
		reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());

	/// <summary>Writes a Debrief.</summary>
	public static byte[] WriteDebrief(CoopDebrief debrief) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Debrief);
		writer.Write(debrief.State);
		writer.Write(debrief.Outcome);
		writer.Write(debrief.SalvageAwarded);
		writer.Write(debrief.SalvageItems);
		writer.Write(debrief.PilotsLost);
		writer.Write(debrief.MachinesScrapped);
		WriteString(writer, debrief.Text);
		writer.Write(debrief.Movie);
		writer.Write(debrief.HasReport);
		writer.Write(debrief.WeaponsRecovered);
		writer.Write(debrief.PlayerHercs);
		writer.Write(debrief.PlayerBases);
		writer.Write(debrief.PlayerFlyers);
		writer.Write(debrief.SquadHercs);
		writer.Write(debrief.SquadBases);
		writer.Write(debrief.SquadFlyers);
		return stream.ToArray();
	}

	/// <summary>Reads a Debrief.</summary>
	public static CoopDebrief ReadDebrief(BinaryReader reader) => new(
		reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
		reader.ReadInt32(), ReadString(reader), reader.ReadInt16(), reader.ReadBoolean(), reader.ReadInt32(),
		reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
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
	public static byte[] WriteEvent(CoopEventKind kind, int payload, int extra = 0) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Event);
		writer.Write((byte)kind);
		writer.Write(payload);
		writer.Write(extra);
		return stream.ToArray();
	}

	/// <summary>Reads an Event.</summary>
	public static (CoopEventKind Kind, int Payload, int Extra) ReadEvent(BinaryReader reader) =>
		((CoopEventKind)reader.ReadByte(), reader.ReadInt32(), reader.ReadInt32());

	/// <summary>Writes a sound batch.</summary>
	public static byte[] WriteSounds(IReadOnlyList<CoopSoundEvent> sounds) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Sounds);
		writer.Write(sounds.Count);
		foreach (var sound in sounds) {
			writer.Write((byte)sound.Op);
			writer.Write(sound.Id);
			writer.Write(sound.X);
			writer.Write(sound.Y);
			writer.Write(sound.Z);
			writer.Write(sound.Rate);
			writer.Write(sound.SourceIndex);
			writer.Write(sound.HasReach);
			writer.Write(sound.Volume);
			writer.Write(sound.MinRange);
			writer.Write(sound.MaxRange);
		}

		return stream.ToArray();
	}

	/// <summary>Reads a sound batch.</summary>
	public static CoopSoundEvent[] ReadSounds(BinaryReader reader) {
		int count = reader.ReadInt32();
		if (count < 0 || count > 512) {
			return [];
		}

		var sounds = new CoopSoundEvent[count];
		for (int i = 0; i < count; i++) {
			sounds[i] = new CoopSoundEvent((CoopSoundOp)reader.ReadByte(), reader.ReadInt32(),
				reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
				reader.ReadInt32(), reader.ReadBoolean(), reader.ReadInt32(), reader.ReadInt32(),
				reader.ReadInt32());
		}

		return sounds;
	}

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
