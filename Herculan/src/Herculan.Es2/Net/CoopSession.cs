using System.Net;
using System.Net.Sockets;
using Herculan.Engine.Settings;
using Herculan.Es2.Terrain;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Herculan.Es2.Net;

/// <summary>
/// A LiteNetLib UDP session for LAN co-op. The host listens; joiners connect by IP. This is
/// HERCULAN's own path.
/// </summary>
public sealed class CoopSession : IDisposable {
	private readonly EventBasedNetListener _listener = new();
	private readonly NetManager _net;
	private readonly Dictionary<NetPeer, byte> _peerSlots = new();
	private readonly Dictionary<byte, NetPeer> _slotPeers = new();
	private readonly string _installStamp;
	private readonly string _hostName;
	private NetPeer? _hostPeer;
	private bool _disposed;
	private readonly Dictionary<int, SnapshotAssembly> _assembling = [];
	private readonly HashSet<byte> _testOccupiedSlots = [];

	/// <param name="role">Host or joiner.</param>
	/// <param name="installRoot">The install whose DBSIM.EXE stamps Hello.</param>
	/// <param name="hostName">The name shown in the lobby.</param>
	public CoopSession(CoopRole role, string installRoot, string hostName) {
		Role = role;
		_installStamp = CoopProtocol.InstallStamp(installRoot);
		_hostName = hostName;
		_net = new NetManager(_listener) {
			AutoRecycle = true,
			UnconnectedMessagesEnabled = false,
		};
		_listener.ConnectionRequestEvent += request => request.AcceptIfKey(CoopProtocol.ConnectionKey);
		_listener.PeerConnectedEvent += OnPeerConnected;
		_listener.PeerDisconnectedEvent += OnPeerDisconnected;
		_listener.NetworkReceiveEvent += OnReceive;
	}

	/// <summary>Host or joiner.</summary>
	public CoopRole Role { get; }

	/// <summary>The UDP port the host is listening on, or the joiner connected to.</summary>
	public int Port { get; private set; }

	/// <summary>The squad slot this process flies: 0 for the host, 1–3 for a joiner.</summary>
	public byte AssignedSlot { get; internal set; }

	/// <summary>Whether the session is listening or connected.</summary>
	public bool Active => Role == CoopRole.Host ? _net.IsRunning : _hostPeer is { ConnectionState: ConnectionState.Connected };

	/// <summary>The last lobby the host sent, or the host's own seats.</summary>
	public IReadOnlyList<CoopSeat> Seats { get; private set; } = [];

	/// <summary>The mission name the lobby last named.</summary>
	public string MissionName { get; private set; } = "";

	/// <summary>The host name the lobby last named.</summary>
	public string HostDisplayName => _hostName;

	/// <summary>The last refusal, or empty.</summary>
	public string LastError { get; private set; } = "";

	/// <summary>The handoff a joiner received, until the simulator takes it.</summary>
	public CoopHandoff? PendingHandoff { get; private set; }

	/// <summary>The host's extended-terrain flag from the last StartMission, for a joiner.</summary>
	public bool HostExtendedTerrain { get; private set; }

	/// <summary>The latest snapshot bytes, or null.</summary>
	public byte[]? LatestSnapshot { get; private set; }

	/// <summary>Events received since the last take.</summary>
	public List<(CoopEventKind Kind, int Payload, int Extra)> PendingEvents { get; } = [];

	/// <summary>Inputs received from joiners, keyed by slot.</summary>
	public Dictionary<byte, CoopInput> LatestInputs { get; } = [];

	/// <summary>Squad orders received from joiners since the last take.</summary>
	public List<(byte Slot, CoopSquadOrder Order)> PendingSquadOrders { get; } = [];

	/// <summary>The latest career the host sent, until the joiner takes it.</summary>
	public CoopCareerState? PendingCareer { get; private set; }

	/// <summary>The latest debrief the host sent, until the joiner takes it.</summary>
	public CoopDebrief? PendingDebrief { get; private set; }

	/// <summary>Hangar commands received from joiners since the last take.</summary>
	public List<(byte Slot, CoopHangarCommand Command)> PendingHangarCommands { get; } = [];

	/// <summary>Sound batches received from the host since the last take.</summary>
	public List<CoopSoundEvent> PendingSounds { get; } = [];

	/// <summary>Whether a joiner has joined since the host last sent the career.</summary>
	public bool CareerNeeded { get; private set; }

	/// <summary>Whether the match is paused by the host.</summary>
	public bool MatchPaused { get; private set; }

	/// <summary>
	/// Drops snapshot, pause and event leftovers from the mission that just ended, so the next
	/// load does not apply the previous world's last packet. This is HERCULAN's own path.
	/// </summary>
	internal void ClearMissionTraffic() {
		LatestSnapshot = null;
		MatchPaused = false;
		PendingEvents.Clear();
		PendingSounds.Clear();
		LatestInputs.Clear();
		_assembling.Clear();
	}

	/// <summary>Starts listening on <paramref name="port"/>.</summary>
	public bool StartHost(int port) {
		Port = port;
		AssignedSlot = 0;
		if (!_net.Start(port)) {
			LastError = $"Could not listen on UDP {port}.";
			return false;
		}

		RefreshHostSeats();
		return true;
	}

	/// <summary>Connects to <paramref name="host"/> on <paramref name="port"/>.</summary>
	public bool StartJoin(string host, int port) {
		Port = port;
		if (!_net.Start()) {
			LastError = "Could not open a UDP socket.";
			return false;
		}

		_net.Connect(host, port, CoopProtocol.ConnectionKey);
		return true;
	}

	/// <summary>Pumps LiteNetLib. Call once a frame.</summary>
	public void Poll() => _net.PollEvents();

	/// <summary>Sends the lobby to every joiner.</summary>
	public void BroadcastLobby(string missionName) {
		MissionName = missionName;
		RefreshHostSeats();
		if (Role != CoopRole.Host) {
			return;
		}

		SendToAll(CoopProtocol.WriteLobby(_hostName, missionName, Seats), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends the handoff to each joiner with that joiner's slot.</summary>
	public void SendStartMission(byte[] script, byte[] player, byte[] counters, byte[] text) {
		if (Role != CoopRole.Host) {
			return;
		}

		bool extended = TerrainDetail.Extended(TweakSettings.Current);
		foreach (var (slot, peer) in _slotPeers) {
			var handoff = new CoopHandoff(slot, script, player, counters, text, extended);
			peer.Send(CoopProtocol.WriteStartMission(handoff), DeliveryMethod.ReliableOrdered);
		}
	}

	/// <summary>Sends this joiner's input.</summary>
	public void SendInput(CoopInput input) {
		_hostPeer?.Send(CoopProtocol.WriteInput(input), DeliveryMethod.Unreliable);
	}

	/// <summary>Sends a squad order this joiner transmitted.</summary>
	public void SendSquadOrder(CoopSquadOrder order) {
		_hostPeer?.Send(CoopProtocol.WriteSquadOrder(order), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends the host-owned career to every joiner.</summary>
	public void SendCareer(CoopCareerState state) {
		if (Role != CoopRole.Host) {
			return;
		}

		CareerNeeded = false;
		SendToAll(CoopProtocol.WriteCareerState(state), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends the host-owned career to one joiner.</summary>
	public void SendCareer(byte slot, CoopCareerState state) {
		if (Role != CoopRole.Host || !_slotPeers.TryGetValue(slot, out var peer)) {
			return;
		}

		try {
			peer.Send(CoopProtocol.WriteCareerState(state), DeliveryMethod.ReliableOrdered);
		} catch (TooBigPacketException) {
			LastError = "A co-op packet exceeded the UDP size limit.";
		}
	}

	/// <summary>Sends a hangar command this joiner asked the host to apply.</summary>
	public void SendHangarCommand(CoopHangarCommand command) {
		_hostPeer?.Send(CoopProtocol.WriteHangarCommand(command), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends the debrief the host just ran.</summary>
	public void SendDebrief(CoopDebrief debrief) {
		if (Role != CoopRole.Host) {
			return;
		}

		SendToAll(CoopProtocol.WriteDebrief(debrief), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Takes the pending career.</summary>
	public CoopCareerState? TakeCareer() {
		var career = PendingCareer;
		PendingCareer = null;
		return career;
	}

	/// <summary>Takes the pending debrief.</summary>
	public CoopDebrief? TakeDebrief() {
		var debrief = PendingDebrief;
		PendingDebrief = null;
		return debrief;
	}

	/// <summary>Takes the hangar commands received since the last take.</summary>
	public List<(byte Slot, CoopHangarCommand Command)> TakeHangarCommands() {
		var commands = PendingHangarCommands.ToList();
		PendingHangarCommands.Clear();
		return commands;
	}

	/// <summary>Hands the joiner a career without a live peer. Tests only.</summary>
	internal void SetCareerForTest(CoopCareerState state) => PendingCareer = state;

	/// <summary>Hands the host a hangar command without a live peer. Tests only.</summary>
	internal void QueueHangarCommandForTest(byte slot, CoopHangarCommand command) =>
		PendingHangarCommands.Add((slot, command));

	/// <summary>
	/// Sends a snapshot to every joiner. Reliable-ordered lets LiteNetLib fragment a world that
	/// does not fit in one UDP packet; unreliable chunks dropped or reordered and left the joiner
	/// with no complete state.
	/// </summary>
	public void SendSnapshot(byte[] snapshot) {
		if (Role != CoopRole.Host) {
			return;
		}

		SendToAll(snapshot, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends the host tick's positional sounds to every joiner.</summary>
	public void SendSounds(IReadOnlyList<CoopSoundEvent> sounds) {
		if (Role != CoopRole.Host || sounds.Count == 0) {
			return;
		}

		SendToAll(CoopProtocol.WriteSounds(sounds), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Takes the sound batches received since the last take.</summary>
	public List<CoopSoundEvent> TakeSounds() {
		var sounds = PendingSounds.ToList();
		PendingSounds.Clear();
		return sounds;
	}

	/// <summary>Sends an event to every joiner.</summary>
	public void SendEvent(CoopEventKind kind, int payload, int extra = 0) {
		if (Role != CoopRole.Host) {
			return;
		}

		if (kind == CoopEventKind.Pause) {
			MatchPaused = payload != 0;
		}

		SendToAll(CoopProtocol.WriteEvent(kind, payload, extra), DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Sends an event to one joiner slot.</summary>
	public void SendEventTo(byte slot, CoopEventKind kind, int payload, int extra = 0) {
		if (Role != CoopRole.Host || !_slotPeers.TryGetValue(slot, out var peer)) {
			return;
		}

		try {
			peer.Send(CoopProtocol.WriteEvent(kind, payload, extra), DeliveryMethod.ReliableOrdered);
		} catch (TooBigPacketException) {
			LastError = "A co-op packet exceeded the UDP size limit.";
		}
	}

	/// <summary>Takes the pending handoff.</summary>
	public CoopHandoff? TakeHandoff() {
		var handoff = PendingHandoff;
		PendingHandoff = null;
		return handoff;
	}

	/// <summary>The slots joiners currently occupy, 1–3.</summary>
	public IReadOnlyList<byte> OccupiedJoinerSlots =>
		_slotPeers.Keys.Concat(_testOccupiedSlots).Distinct().OrderBy(s => s).ToArray();

	/// <summary>Marks a joiner slot occupied without a live peer. Tests only.</summary>
	internal void OccupySlotForTest(byte slot) => _testOccupiedSlots.Add(slot);

	/// <summary>Hands the joiner a snapshot without a live peer. Tests only.</summary>
	internal void SetSnapshotForTest(byte[] snapshot) => LatestSnapshot = snapshot;

	/// <inheritdoc/>
	public void Dispose() {
		if (_disposed) {
			return;
		}

		_disposed = true;
		_net.Stop();
	}

	private void OnPeerConnected(NetPeer peer) {
		if (Role == CoopRole.Joiner) {
			_hostPeer = peer;
			peer.Send(CoopProtocol.WriteHello(_installStamp), DeliveryMethod.ReliableOrdered);
		}
	}

	private void OnPeerDisconnected(NetPeer peer, DisconnectInfo info) {
		if (Role == CoopRole.Host && _peerSlots.Remove(peer, out byte slot)) {
			_slotPeers.Remove(slot);
			LatestInputs.Remove(slot);
			RefreshHostSeats();
			SendEvent(CoopEventKind.SlotReclaimed, slot);
			BroadcastLobby(MissionName);
		} else if (Role == CoopRole.Joiner) {
			_hostPeer = null;
			LastError = "Disconnected from the host.";
		}
	}

	private void OnReceive(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method) {
		byte[] data = reader.GetRemainingBytes();
		if (data.Length == 0) {
			return;
		}

		using var stream = new MemoryStream(data);
		using var binary = new BinaryReader(stream);
		var kind = (CoopMessage)binary.ReadByte();
		switch (kind) {
			case CoopMessage.Hello when Role == CoopRole.Host:
				HandleHello(peer, binary);
				break;
			case CoopMessage.Welcome when Role == CoopRole.Joiner:
				var welcome = CoopProtocol.ReadWelcome(binary);
				if (!welcome.Accepted) {
					LastError = welcome.Reason;
					peer.Disconnect();
				} else {
					AssignedSlot = welcome.Slot;
				}

				break;
			case CoopMessage.Lobby when Role == CoopRole.Joiner:
				var lobby = CoopProtocol.ReadLobby(binary);
				Seats = lobby.Seats;
				MissionName = lobby.MissionName;
				break;
			case CoopMessage.StartMission when Role == CoopRole.Joiner:
				PendingHandoff = CoopProtocol.ReadStartMission(binary);
				AssignedSlot = PendingHandoff.Value.Slot;
				HostExtendedTerrain = PendingHandoff.Value.ExtendedTerrainDistance;
				break;
			case CoopMessage.Input when Role == CoopRole.Host:
				if (_peerSlots.TryGetValue(peer, out byte slot)) {
					LatestInputs[slot] = CoopProtocol.ReadInput(binary);
				}
				break;
			case CoopMessage.SquadOrder when Role == CoopRole.Host:
				if (_peerSlots.TryGetValue(peer, out byte orderSlot)) {
					PendingSquadOrders.Add((orderSlot, CoopProtocol.ReadSquadOrder(binary)));
				}
				break;
			case CoopMessage.CareerState when Role == CoopRole.Joiner:
				PendingCareer = CoopProtocol.ReadCareerState(binary);
				break;
			case CoopMessage.HangarCommand when Role == CoopRole.Host:
				if (_peerSlots.TryGetValue(peer, out byte hangarSlot)) {
					PendingHangarCommands.Add((hangarSlot, CoopProtocol.ReadHangarCommand(binary)));
				}
				break;
			case CoopMessage.Debrief when Role == CoopRole.Joiner:
				PendingDebrief = CoopProtocol.ReadDebrief(binary);
				break;
			case CoopMessage.Sounds when Role == CoopRole.Joiner:
				PendingSounds.AddRange(CoopProtocol.ReadSounds(binary));
				break;
			case CoopMessage.Snapshot when Role == CoopRole.Joiner:
				LatestSnapshot = (byte[])data.Clone();
				break;
			case CoopMessage.SnapshotChunk when Role == CoopRole.Joiner:
				TakeSnapshotChunk(binary);
				break;
			case CoopMessage.Event:
				var ev = CoopProtocol.ReadEvent(binary);
				if (ev.Kind == CoopEventKind.Pause) {
					MatchPaused = ev.Payload != 0;
				}

				PendingEvents.Add(ev);
				break;
			case CoopMessage.Disconnect:
				peer.Disconnect();
				break;
		}
	}

	private void HandleHello(NetPeer peer, BinaryReader reader) {
		var hello = CoopProtocol.ReadHello(reader);
		if (hello.Version != CoopProtocol.Version) {
			peer.Send(CoopProtocol.WriteWelcome(false, "Protocol version mismatch."), DeliveryMethod.ReliableOrdered);
			peer.Disconnect();
			return;
		}

		if (!string.Equals(hello.InstallStamp, _installStamp, StringComparison.Ordinal)) {
			peer.Send(CoopProtocol.WriteWelcome(false, "This install does not match the host's."), DeliveryMethod.ReliableOrdered);
			peer.Disconnect();
			return;
		}

		byte slot = NextFreeSlot();
		if (slot == 0) {
			peer.Send(CoopProtocol.WriteWelcome(false, "The session is full."), DeliveryMethod.ReliableOrdered);
			peer.Disconnect();
			return;
		}

		_peerSlots[peer] = slot;
		_slotPeers[slot] = peer;
		peer.Send(CoopProtocol.WriteWelcome(true, "", slot), DeliveryMethod.ReliableOrdered);
		RefreshHostSeats();
		BroadcastLobby(MissionName);
		CareerNeeded = true;
	}

	private byte NextFreeSlot() {
		for (byte slot = 1; slot < CoopProtocol.MaxPlayers; slot++) {
			if (!_slotPeers.ContainsKey(slot)) {
				return slot;
			}
		}

		return 0;
	}

	private void RefreshHostSeats() {
		var seats = new CoopSeat[CoopProtocol.MaxPlayers];
		seats[0] = new CoopSeat(0, _hostName, Occupied: true);
		for (byte slot = 1; slot < CoopProtocol.MaxPlayers; slot++) {
			bool occupied = _slotPeers.ContainsKey(slot);
			seats[slot] = new CoopSeat(slot, occupied ? $"Player {slot + 1}" : "", occupied);
		}

		Seats = seats;
	}

	private void SendToAll(byte[] data, DeliveryMethod method) {
		foreach (var peer in _slotPeers.Values) {
			try {
				peer.Send(data, method);
			} catch (TooBigPacketException) {
				LastError = "A co-op packet exceeded the UDP size limit.";
			}
		}
	}

	private void TakeSnapshotChunk(BinaryReader reader) {
		var chunk = CoopProtocol.ReadSnapshotChunk(reader);
		if (chunk.Count <= 0 || chunk.Index < 0 || chunk.Index >= chunk.Count || chunk.Count > 512) {
			return;
		}

		if (!_assembling.TryGetValue(chunk.SnapshotId, out var assembly) || assembly.Parts.Length != chunk.Count) {
			assembly = new SnapshotAssembly(chunk.Count);
			_assembling[chunk.SnapshotId] = assembly;
		}

		if (assembly.Parts[chunk.Index] != null) {
			return;
		}

		assembly.Parts[chunk.Index] = chunk.Payload;
		assembly.Received++;
		if (assembly.Received != assembly.Parts.Length) {
			return;
		}

		int total = 0;
		foreach (byte[]? part in assembly.Parts) {
			total += part!.Length;
		}

		var assembled = new byte[total];
		int offset = 0;
		foreach (byte[]? part in assembly.Parts) {
			Buffer.BlockCopy(part!, 0, assembled, offset, part!.Length);
			offset += part.Length;
		}

		LatestSnapshot = assembled;
		foreach (int id in _assembling.Keys.Where(id => id <= chunk.SnapshotId).ToArray()) {
			_assembling.Remove(id);
		}
	}

	private sealed class SnapshotAssembly(int count) {
		public byte[]?[] Parts { get; } = new byte[count][];
		public int Received { get; set; }
	}
}
