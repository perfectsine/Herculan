using Herculan.Engine.Numerics;
using Herculan.Es2.Cockpit;
using Herculan.Es2.Scene;
using Herculan.Es2.Sim;
using Herculan.Es2.Sim.Ai;
using Herculan.Es2.Shell;
using Herculan.Es2.Terrain;
using Herculan.Es2.World;

namespace Herculan.Es2.Net;

/// <summary>
/// The process-wide co-op session and the mission bind that follows from it. Vanilla single-player
/// leaves <see cref="Session"/> null. This is HERCULAN's own path.
/// </summary>
public static class CoopRuntime {
	private static byte[]? _previousSnapshot;
	private static byte[]? _currentSnapshot;
	private static bool _loggedFirstSnapshot;
	private static byte[]? _loggedFailedSnapshot;
	private static readonly List<int> _pendingSays = [];
	private static readonly List<int> _pendingCommandSays = [];
	private static readonly List<CoopSoundEvent> _pendingSounds = [];
	private static readonly List<(byte Slot, CoopEventKind Kind, int Payload, int Extra)> _pendingCockpit = [];
	private static readonly List<(int MessageId, int SpeakerIndex)> _pendingSquadSays = [];
	private static readonly List<(int MessageId, int SpeakerIndex)> _pendingSquadUnsays = [];
	private static MissionScene? _boundScene;
	private static int _lastJoinerSelected = WeaponMounts.NoSelection;
	private static bool _lastJoinerSingleFire;
	private static bool _awaitingHostWeaponEcho;
	private static readonly Dictionary<byte, (int Selected, bool SingleFire)> _lastAppliedJoinerWeapon = [];

	/// <summary>The live session, or null in single-player.</summary>
	public static CoopSession? Session { get; set; }

	/// <summary>Who this process is.</summary>
	public static CoopRole Role => Session?.Role ?? CoopRole.None;

	/// <summary>Whether this process is a joiner in a live session.</summary>
	public static bool IsJoiner => Role == CoopRole.Joiner;

	/// <summary>Whether this process is the host of a live session.</summary>
	public static bool IsHost => Role == CoopRole.Host;

	/// <summary>Whether a co-op session is up.</summary>
	public static bool Active => Session != null && Role != CoopRole.None;

	/// <summary>
	/// A joiner's own folder for career working files and the mission handoff, so clients sharing
	/// one install each keep their own <c>script.dat</c>. Prefs stay in the install's <c>data\</c>.
	/// This is HERCULAN's own path.
	/// </summary>
	public static string JoinerWorkingDirectory() {
		string directory = Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"HercWorks", "coop", Environment.ProcessId.ToString());
		Directory.CreateDirectory(directory);
		return directory;
	}

	/// <summary>Sends the host-owned career to every joiner.</summary>
	/// <param name="game">The host's game in progress.</param>
	public static void BroadcastCareer(GameInProgress game) {
		if (Session is not { Role: CoopRole.Host } session) {
			return;
		}

		session.SendCareer(CoopCareer.Capture(game));
	}

	/// <summary>Sends a hangar command this joiner asked the host to apply.</summary>
	/// <param name="command">The command.</param>
	public static void SendHangarCommand(CoopHangarCommand command) => Session?.SendHangarCommand(command);

	/// <summary>Sends the debrief the host just ran.</summary>
	/// <param name="result">The debrief.</param>
	public static void BroadcastDebrief(ShellDebriefResult result) =>
		Session?.SendDebrief(CoopCareer.FromResult(result));

	/// <summary>
	/// How many squad machines a co-op host must field: the host, plus one for each occupied joiner
	/// slot, capped at <see cref="CoopProtocol.MaxPlayers"/>. This is HERCULAN's own path.
	/// </summary>
	public static int NeededSquadSize =>
		IsHost && Session != null
			? Math.Min(CoopProtocol.MaxPlayers, 1 + Session.OccupiedJoinerSlots.Count)
			: 1;

	/// <summary>
	/// The crew-screen tag for a seat: the host flies row 0, and joiner slot <c>n</c> flies squad
	/// position <c>n</c>. Null when that seat is empty or no session is up. This is HERCULAN's own path.
	/// </summary>
	/// <param name="crewRow">The crew row, 0 for the player and 1–3 for squad positions.</param>
	public static string? CrewSeatLabel(int crewRow) {
		if (Session is not { } session || crewRow is < 0 or > 3) {
			return null;
		}

		if (crewRow == 0) {
			return session.Role == CoopRole.Host ? "YOU" : "HOST";
		}

		bool occupied = session.Role == CoopRole.Host
			? session.OccupiedJoinerSlots.Contains((byte)crewRow)
			: session.AssignedSlot == crewRow
				|| session.Seats.Any(seat => seat.Slot == crewRow && seat.Occupied);
		if (!occupied) {
			return null;
		}

		return session.AssignedSlot == crewRow ? "YOU" : $"P{crewRow + 1}";
	}

	/// <summary>The machine this process flies in the loaded mission, or the host's player machine.</summary>
	public static MechObject? PilotOf(MissionScene scene) {
		if (!IsJoiner || Session == null) {
			return scene.PlayerMech;
		}

		return SquadMachine(scene, Session.AssignedSlot);
	}

	/// <summary>The chassis name of the machine this process flies.</summary>
	public static string? PilotTypeName(MissionScene scene) {
		var pilot = PilotOf(scene);
		if (pilot == null) {
			return scene.Mission.Player?.TypeName;
		}

		return scene.Objects.FirstOrDefault(o => ReferenceEquals(o.Object, pilot))?.Placement.TypeName
			?? pilot.TypeName;
	}

	/// <summary>
	/// Marks occupied joiner slots human-piloted and binds the cockpit's machine. Call after the
	/// scene loads.
	/// </summary>
	public static void BindMission(MissionScene scene) {
		SimWorld world = scene.World;
		_previousSnapshot = null;
		_currentSnapshot = null;
		_loggedFirstSnapshot = false;
		_loggedFailedSnapshot = null;
		_pendingSays.Clear();
		_pendingCommandSays.Clear();
		_pendingSounds.Clear();
		_pendingCockpit.Clear();
		_pendingSquadSays.Clear();
		_pendingSquadUnsays.Clear();
		_boundScene = scene;
		world.EmitDistantFootfalls = IsHost;
		CockpitAudio.RemotePlay = IsHost ? NoteRemoteCockpitPlay : null;
		CockpitAudio.RemoteSay = IsHost ? NoteRemoteCockpitSay : null;
		_lastJoinerSelected = WeaponMounts.NoSelection;
		_lastJoinerSingleFire = false;
		_awaitingHostWeaponEcho = false;
		_lastAppliedJoinerWeapon.Clear();
		if (IsJoiner) {
			TerrainDetail.ExtendedOverride = Session?.HostExtendedTerrain;
		}

		Session?.ClearMissionTraffic();
		if (Session == null) {
			scene.LocalPilot = scene.PlayerMech;
			if (scene.PlayerMech is { } single) {
				single.CockpitLocal = true;
			}

			return;
		}

		if (scene.PlayerMech is { } hostPilot) {
			hostPilot.CockpitLocal = IsHost;
		}

		if (IsHost) {
			foreach (byte slot in Session.OccupiedJoinerSlots) {
				if (SquadMachine(scene, slot) is { } mate) {
					mate.HumanPiloted = true;
					mate.CockpitLocal = false;
					mate.Weapons.BuildGauges();
				}
			}
		}

		if (IsJoiner && PilotOf(scene) is { IsPlayer: false } joinerMate) {
			joinerMate.HumanPiloted = true;
			joinerMate.CockpitLocal = true;
			joinerMate.Weapons.BuildGauges();
			_lastJoinerSelected = joinerMate.Weapons.Selected;
			_lastJoinerSingleFire = joinerMate.Weapons.SingleFire;
		}

		scene.BindPilot(PilotOf(scene));
		if (IsJoiner) {
			scene.UseCockpitScheme(PilotTypeName(scene));
		}

		if (Active) {
			Console.WriteLine($"Co-op {Role}: slot {Session.AssignedSlot}, flying {PilotOf(scene)?.Name ?? "none"}.");
		}
	}

	/// <summary>
	/// The player-squad machines this cockpit treats as squadmates: every seated machine except the
	/// one being flown, in <c>player.mec</c> order. The host therefore sees the joiners, and a joiner
	/// sees the host and the other joiners. This is HERCULAN's own path.
	/// </summary>
	/// <param name="scene">The loaded mission.</param>
	/// <param name="pilot">The machine this process flies, or null to take the host.</param>
	public static IReadOnlyList<SceneObject> SquadMatesOf(MissionScene scene, SimObject? pilot) {
		var local = pilot ?? scene.LocalPilot ?? scene.PlayerObject?.Object;
		return scene.Objects
			.Where(o => o.Placement.IsPlayerSquad && !ReferenceEquals(o.Object, local))
			.Take(SquadCommChannel.SlotCount)
			.ToList();
	}

	/// <summary>The squad machine in <paramref name="slot"/> 1–3, or null.</summary>
	public static MechObject? SquadMachine(MissionScene scene, byte slot) {
		if (slot is < 1 or > 3 || scene.PlayerMech is not { } host) {
			return null;
		}

		var mates = scene.Objects
			.Select(o => o.Object)
			.OfType<MechObject>()
			.Where(mech => mech.Group is { LedByPlayer: true } && !ReferenceEquals(mech, host))
			.ToList();
		int index = slot - 1;
		return index < mates.Count ? mates[index] : null;
	}

	/// <summary>Reads the four handoff files beside <paramref name="scriptPath"/>.</summary>
	public static (byte[] Script, byte[] Player, byte[] Counters, byte[] Text) ReadHandoff(string scriptPath) {
		string folder = Path.GetDirectoryName(scriptPath) ?? ".";
		return (
			File.ReadAllBytes(scriptPath),
			ReadOrEmpty(Path.Combine(folder, MissionLoader.PlayerFileName)),
			ReadOrEmpty(Path.Combine(folder, MissionLoader.CountersFileName)),
			ReadOrEmpty(Path.Combine(folder, MissionLoader.TextFileName)));
	}

	/// <summary>Writes a received handoff into <paramref name="dataDirectory"/> and returns the script path.</summary>
	public static string WriteHandoff(string dataDirectory, CoopHandoff handoff) {
		Directory.CreateDirectory(dataDirectory);
		string script = Path.Combine(dataDirectory, MissionLoader.ScriptFileName);
		File.WriteAllBytes(script, handoff.Script);
		File.WriteAllBytes(Path.Combine(dataDirectory, MissionLoader.PlayerFileName), handoff.Player);
		File.WriteAllBytes(Path.Combine(dataDirectory, MissionLoader.CountersFileName), handoff.Counters);
		if (handoff.Text.Length > 0) {
			File.WriteAllBytes(Path.Combine(dataDirectory, MissionLoader.TextFileName), handoff.Text);
		}

		return script;
	}

	/// <summary>Host: poll joiners and write their latest input onto the squad machines they fly.</summary>
	public static void ApplyJoinerInputs(SimWorld world, MissionScene scene) {
		if (Session is not { Role: CoopRole.Host } session) {
			return;
		}

		session.Poll();
		foreach (byte slot in session.OccupiedJoinerSlots) {
			if (SquadMachine(scene, slot) is not { } mate) {
				continue;
			}

			mate.HumanPiloted = true;
			mate.CockpitLocal = false;
			if (session.LatestInputs.TryGetValue(slot, out var input)) {
				mate.Controls = input.Controls;
				mate.MissileState.Steer = input.Steer;
				mate.SetScanner(input.Scanner);
				mate.Target = input.TargetIndex >= 0
					? world.Objects.FirstOrDefault(obj => obj.ListIndex == input.TargetIndex)
					: null;

				if (input.Cockpit is { } cockpit) {
					ApplyCockpit(mate, cockpit, applySelection: JoinerWeaponCommandChanged(slot, cockpit));
				}
			}
		}

		foreach (var (slot, order) in session.PendingSquadOrders) {
			ApplySquadOrder(world, scene, slot, order);
		}

		session.PendingSquadOrders.Clear();
	}

	/// <summary>
	/// Host: reclaim empty slots, advance human-mate weapon chains, send a snapshot every 60 Hz
	/// tick, and replicate objective posts.
	/// </summary>
	public static void HostTick(SimWorld world, MissionScene scene) {
		if (Session is not { Role: CoopRole.Host } session) {
			return;
		}

		session.Poll();
		for (byte slot = 1; slot <= 3; slot++) {
			if (SquadMachine(scene, slot) is not { } mate) {
				continue;
			}

			if (session.OccupiedJoinerSlots.Contains(slot)) {
				mate.HumanPiloted = true;
				mate.CockpitLocal = false;
			} else if (mate.HumanPiloted) {
				mate.HumanPiloted = false;
				mate.CockpitLocal = false;
			}

			if (mate.HumanPiloted && !mate.Removed && !mate.AwaitingDeployment) {
				AdvanceMateChain(mate);
			}
		}

		session.SendSnapshot(WorldSnapshot.Write(world));
		foreach (int message in _pendingSays) {
			session.SendEvent(CoopEventKind.ComputerSay, message);
		}

		foreach (int message in _pendingCommandSays) {
			session.SendEvent(CoopEventKind.CommandSay, message);
		}

		session.SendSounds(_pendingSounds);
		foreach (var cue in _pendingCockpit) {
			session.SendEventTo(cue.Slot, cue.Kind, cue.Payload, cue.Extra);
		}

		foreach (var say in _pendingSquadSays) {
			session.SendEvent(CoopEventKind.SquadSay, say.MessageId, say.SpeakerIndex);
		}

		foreach (var unsay in _pendingSquadUnsays) {
			session.SendEvent(CoopEventKind.SquadUnsay, unsay.MessageId, unsay.SpeakerIndex);
		}

		_pendingSays.Clear();
		_pendingCommandSays.Clear();
		_pendingSounds.Clear();
		_pendingCockpit.Clear();
		_pendingSquadSays.Clear();
		_pendingSquadUnsays.Clear();
	}

	/// <summary>Joiner: send input and apply the latest snapshot without ticking.</summary>
	public static void JoinerPresent(SimWorld world, MissionScene scene, MechObject? pilot, float alpha) {
		if (Session is not { Role: CoopRole.Joiner } session) {
			return;
		}

		session.Poll();
		if (pilot != null) {
			session.SendInput(new CoopInput((int)world.TickCount, pilot.Controls, pilot.Target?.ListIndex ?? -1,
				pilot.MissileState.Steer, pilot.Scanner, CaptureCockpit(pilot)));
		}

		if (session.LatestSnapshot is { } snapshot) {
			if (!ReferenceEquals(snapshot, _currentSnapshot)) {
				_previousSnapshot = _currentSnapshot;
				_currentSnapshot = snapshot;
			}

			try {
				bool localScanner = pilot?.Scanner ?? false;
				CoopCockpit? localCockpit = pilot == null ? null : CaptureCockpit(pilot);
				MechObject.LocalTorso? localTorso = pilot?.CaptureLocalTorso();
				SimObject? localTarget = pilot?.Target;
				WorldSnapshot.Apply(world, snapshot, _previousSnapshot, alpha);
				pilot?.SetScanner(localScanner);
				if (pilot != null && localTarget is { Destroyed: false, Removed: false }) {
					pilot.Target = localTarget;
				}
				if (pilot != null && localCockpit is { } cockpit) {
					int snapshotSelected = pilot.Weapons.Selected;
					bool snapshotSingleFire = pilot.Weapons.SingleFire;
					bool localWeaponCommand = cockpit.Selected != _lastJoinerSelected
						|| cockpit.SingleFire != _lastJoinerSingleFire;
					ApplyCockpit(pilot, cockpit);
					if (localWeaponCommand) {
						_awaitingHostWeaponEcho = true;
					}

					if (_awaitingHostWeaponEcho && HostEchoedWeaponCommand(pilot, cockpit, snapshotSelected)) {
						_awaitingHostWeaponEcho = false;
					}

					if (!_awaitingHostWeaponEcho) {
						pilot.Weapons.ApplyNetworkSelected(snapshotSelected);
						pilot.Weapons.ApplyNetworkCockpit(pilot.Weapons.Group, pilot.Weapons.AutoTrack,
							snapshotSingleFire, pilot.Weapons.MissileLock);
					}

					_lastJoinerSelected = pilot.Weapons.Selected;
					_lastJoinerSingleFire = pilot.Weapons.SingleFire;
					pilot.Weapons.PushGaugeStates();
					if (localTorso is { } torso) {
						pilot.RestoreLocalTorso(torso);
					}

					// Snapshot apply poses the camera node from the host torso. Auto-track reads that
					// node, so the local pose has to be on the threads before the turret tick.
					pilot.ApplyNetworkAnimation(pilot.Thread?.Capture());

					// TickLive presents at alpha 1 once a 60 Hz tick is due; interpolation frames
					// keep the locally advanced pose. Advancing only on a new snapshot skips those
					// ticks whenever the packet was already applied on the previous frame.
					if (alpha >= 1f && !session.MatchPaused) {
						pilot.PresentLocalTorso(world);
					}
				}
				if (!_loggedFirstSnapshot) {
					_loggedFirstSnapshot = true;
					Console.WriteLine($"Co-op joiner applied first snapshot ({snapshot.Length} bytes) at tick {world.TickCount}.");
				}
			} catch (Exception ex) {
				if (!ReferenceEquals(snapshot, _loggedFailedSnapshot)) {
					_loggedFailedSnapshot = snapshot;
					Console.Error.WriteLine($"Co-op snapshot apply failed ({snapshot.Length} bytes): {ex.Message}");
				}
			}
		} else if (pilot != null && alpha >= 1f && !session.MatchPaused) {
			pilot.PresentLocalTorso(world);
		}

		foreach (var sound in session.TakeSounds()) {
			PlayRemoteSound(world, sound);
		}

		PresentJoinerCockpit(world, pilot);

		foreach (var (kind, payload, extra) in session.PendingEvents) {
			if (kind == CoopEventKind.ComputerSay) {
				world.Sounds?.Say(payload);
			} else if (kind == CoopEventKind.CommandSay) {
				world.Sounds?.CommandSay(payload);
			} else if (kind == CoopEventKind.CockpitPlay) {
				world.Sounds?.Play(payload);
			} else if (kind == CoopEventKind.CockpitSay) {
				world.Sounds?.Say(payload);
			} else if (kind == CoopEventKind.SquadSay) {
				if (world.Objects.FirstOrDefault(obj => obj.ListIndex == extra) is { } speaker) {
					world.Sounds?.SquadSay(payload, speaker);
				}
			} else if (kind == CoopEventKind.SquadUnsay) {
				object? speaker = extra >= 0
					? world.Objects.FirstOrDefault(obj => obj.ListIndex == extra)
					: null;
				world.Sounds?.SquadUnsay(payload, speaker);
			} else if (kind == CoopEventKind.MissionEnd) {
				var ending = (MissionStatus)payload;
				world.Mission.NoteMatchEnd(quitGame: false, ending);
				if (world.Mission.PendingAlert == MissionStatus.None) {
					world.Mission.PendingAlert = ending;
				}
			} else if (kind == CoopEventKind.SlotReclaimed) {
				if (SquadMachine(scene, (byte)payload) is { } dropped) {
					dropped.HumanPiloted = false;
					dropped.CockpitLocal = false;
				}
			}
		}

		session.PendingEvents.Clear();
	}

	/// <summary>Sends a squad order from a joiner's cockpit to the host. This is HERCULAN's own path.</summary>
	/// <param name="recipientSlot">The [F7] squad slot, or -1 for a FLASH COMM broadcast.</param>
	/// <param name="message">The order the cockpit built.</param>
	public static void SendSquadOrder(int recipientSlot, SquadOrderMessage message) {
		if (Session is not { Role: CoopRole.Joiner } session) {
			return;
		}

		session.SendSquadOrder(new CoopSquadOrder(recipientSlot, (byte)message.Verb,
			message.Point.X, message.Point.Y, message.Point.Z, message.Subject?.ListIndex ?? -1));
	}

	/// <summary>Records a positional sound the host tick played, for joiners to hear.</summary>
	/// <param name="op">The sink call.</param>
	/// <param name="id">The catalog id.</param>
	/// <param name="position">Where the sound is, for a placed call.</param>
	/// <param name="rate">Playback rate, for <see cref="CoopSoundOp.SetPitch"/>.</param>
	/// <param name="source">The sound's source, when it has one.</param>
	/// <param name="reach">A volume and range that replace the catalog row, or null.</param>
	public static void NoteSound(CoopSoundOp op, int id, Vec3i position, int rate, object? source, SoundReach? reach) {
		if (!IsHost) {
			return;
		}

		int sourceIndex = source is SimObject obj ? obj.ListIndex : -1;
		_pendingSounds.Add(new CoopSoundEvent(op, id, position.X, position.Y, position.Z, rate, sourceIndex,
			reach != null, reach?.Volume ?? 0, reach?.MinRange ?? -1, reach?.MaxRange ?? 0));
	}

	/// <summary>Records a squad radio line the host should replicate.</summary>
	public static void NoteSquadSay(int messageId, object speaker) {
		if (!IsHost) {
			return;
		}

		int index = speaker is SimObject obj ? obj.ListIndex : -1;
		_pendingSquadSays.Add((messageId, index));
	}

	/// <summary>Records a squad radio withdraw the host should replicate.</summary>
	public static void NoteSquadUnsay(int messageId, object? speaker) {
		if (!IsHost) {
			return;
		}

		int index = speaker is SimObject obj ? obj.ListIndex : -1;
		_pendingSquadUnsays.Add((messageId, index));
	}

	/// <summary>Records a computer line the host should replicate.</summary>
	public static void NoteComputerSay(int messageId) {
		if (IsHost && IsObjectiveMessage(messageId)) {
			_pendingSays.Add(messageId);
		}
	}

	/// <summary>Records a mission computer post the host should replicate.</summary>
	public static void NoteCommandSay(int messageId) {
		if (IsHost) {
			_pendingCommandSays.Add(messageId);
		}
	}

	/// <summary>Whether a <c>SYSTEM.STR</c> id is an objective or data-link line joiners should hear.</summary>
	public static bool IsObjectiveMessage(int messageId) => messageId is
		Content.SystemMessages.MissionFailed
		or Content.SystemMessages.MissionSuccessful
		or Content.SystemMessages.MissionTargetDetected
		or Content.SystemMessages.ApproachingZoneBoundary
		or Content.SystemMessages.RulesOfEngagementViolated
		or Content.SystemMessages.WaypointReached
		or Content.SystemMessages.EngagingDataLink
		or Content.SystemMessages.EngagingDataLink + 1
		or Content.SystemMessages.TransferringData
		or Content.SystemMessages.EngagingDataLink + 3
		or Content.SystemMessages.DataTransferAborted;

	/// <summary>
	/// Host: write the match ending onto the world, send a last snapshot, and tell joiners the
	/// mission is over. Call before the host window closes so joiners can return to the shell.
	/// This is HERCULAN's own path.
	/// </summary>
	/// <param name="world">The host's live world.</param>
	/// <param name="quitGame">Whether the host left the game as well as the mission.</param>
	/// <param name="endStatus">The status-alert row the host ended on, or -1 when none was shown.</param>
	public static void HostEndMatch(SimWorld world, bool quitGame, int endStatus) {
		if (!IsHost || Session == null) {
			return;
		}

		var status = endStatus >= 0 ? (MissionStatus)endStatus : world.Mission.Objectives.Status;
		if (status == MissionStatus.None) {
			status = world.Mission.PendingAlert;
		}

		world.Mission.NoteMatchEnd(quitGame, status);
		Session.SendSnapshot(WorldSnapshot.Write(world));
		Session.SendEvent(CoopEventKind.MissionEnd, (int)status);
		Session.Poll();
	}

	/// <summary>Ends the session.</summary>
	public static void Stop() {
		Session?.Dispose();
		Session = null;
		_previousSnapshot = null;
		_currentSnapshot = null;
		_loggedFailedSnapshot = null;
		_pendingSounds.Clear();
		_pendingCockpit.Clear();
		_pendingSquadSays.Clear();
		_pendingSquadUnsays.Clear();
		_boundScene = null;
		CockpitAudio.RemotePlay = null;
		CockpitAudio.RemoteSay = null;
		_lastJoinerSelected = WeaponMounts.NoSelection;
		_lastJoinerSingleFire = false;
		_awaitingHostWeaponEcho = false;
		_lastAppliedJoinerWeapon.Clear();
		TerrainDetail.ExtendedOverride = null;
	}

	private static void PlayRemoteSound(SimWorld world, CoopSoundEvent sound) {
		if (world.Sounds is not { } sounds) {
			return;
		}

		var position = new Vec3i(sound.X, sound.Y, sound.Z);
		SoundReach? reach = sound.HasReach
			? new SoundReach(sound.Volume, sound.MinRange < 0 ? null : sound.MinRange, sound.MaxRange)
			: null;
		object? source = sound.SourceIndex >= 0
			? world.Objects.FirstOrDefault(obj => obj.ListIndex == sound.SourceIndex)
			: null;
		switch (sound.Op) {
			case CoopSoundOp.Play:
				sounds.Play(sound.Id);
				break;
			case CoopSoundOp.PlayAt:
				sounds.PlayAt(sound.Id, position, reach, source);
				break;
			case CoopSoundOp.Stop:
				sounds.Stop(sound.Id);
				break;
			case CoopSoundOp.MoveTo:
				sounds.MoveTo(sound.Id, position, reach, source);
				break;
			case CoopSoundOp.SetPitch:
				sounds.SetPitch(sound.Id, sound.Rate);
				break;
		}
	}

	/// <summary>
	/// Host: run the chain pass a local cockpit would run, so a held trigger on a human mate
	/// steps to the next ready weapon. This is HERCULAN's own path.
	/// </summary>
	/// <param name="mate">The human-piloted squad machine.</param>
	private static void AdvanceMateChain(MechObject mate) {
		int targetRange = mate.Target is { } target
			? mate.Position.ApproxDistanceTo(target.Position)
			: 0;
		mate.Weapons.PerFrameUpdate(targetRange, mate.MissileState.Flown);
	}

	private static void NoteRemoteCockpitPlay(MechObject mech, int id) {
		if (SlotOf(mech) is { } slot) {
			_pendingCockpit.Add((slot, CoopEventKind.CockpitPlay, id, 0));
		}
	}

	private static void NoteRemoteCockpitSay(MechObject mech, int messageId) {
		if (SlotOf(mech) is { } slot) {
			_pendingCockpit.Add((slot, CoopEventKind.CockpitSay, messageId, 0));
		}
	}

	private static byte? SlotOf(MechObject mech) {
		if (_boundScene == null) {
			return null;
		}

		for (byte slot = 1; slot <= 3; slot++) {
			if (ReferenceEquals(SquadMachine(_boundScene, slot), mech)) {
				return slot;
			}
		}

		return null;
	}

	/// <summary>
	/// Joiner-local cockpit audio the snapshot cannot carry: lock tones from the local target,
	/// inbound missiles and flybys against this camera, and the RAZOR engine note.
	/// </summary>
	private static void PresentJoinerCockpit(SimWorld world, MechObject? pilot) {
		pilot?.PresentLockTone(world);
		if (pilot is { Flight: not null }) {
			pilot.UpdateEngineNote(world);
		}

		foreach (var rocket in world.RocketsInFlight) {
			rocket.InboundWarningTick(world);
		}

		foreach (var flyer in world.Objects.OfType<FlyerObject>()) {
			flyer.UpdateFlybySound(world);
		}
	}

	private static byte[] ReadOrEmpty(string path) => File.Exists(path) ? File.ReadAllBytes(path) : [];

	private static CoopCockpit CaptureCockpit(MechObject pilot) {
		var slots = pilot.Weapons.Slots;
		return new CoopCockpit(pilot.Weapons.Selected, pilot.Weapons.Group, pilot.Weapons.AutoTrack,
			pilot.Weapons.SingleFire, pilot.Shields.Balance,
			slots.Select(mount => mount?.ChargeTarget ?? 0).ToArray(),
			slots.Select(mount => mount?.Linked ?? false).ToArray(),
			slots.Select(mount => mount?.PodButton ?? false).ToArray(),
			pilot.Weapons.CaptureNetworkChain());
	}

	private static bool HostEchoedWeaponCommand(MechObject pilot, CoopCockpit cockpit, int snapshotSelected) {
		if (snapshotSelected == cockpit.Selected) {
			return true;
		}

		return pilot.Weapons.Slots.ElementAtOrDefault(cockpit.Selected) is { RefireTimer: not 0 };
	}

	private static bool JoinerWeaponCommandChanged(byte slot, CoopCockpit cockpit) {
		if (_lastAppliedJoinerWeapon.TryGetValue(slot, out var last)
			&& last.Selected == cockpit.Selected && last.SingleFire == cockpit.SingleFire) {
			return false;
		}

		_lastAppliedJoinerWeapon[slot] = (cockpit.Selected, cockpit.SingleFire);
		return true;
	}

	private static void ApplyCockpit(MechObject mate, CoopCockpit cockpit, bool applySelection = true) {
		int selected = applySelection ? cockpit.Selected : mate.Weapons.Selected;
		bool singleFire = applySelection ? cockpit.SingleFire : mate.Weapons.SingleFire;
		mate.Weapons.ApplyNetworkPilotCommands(selected, cockpit.Group, cockpit.AutoTrack,
			singleFire, cockpit.ChargeTargets, cockpit.Linked, cockpit.PodButtons, cockpit.Chain);
		mate.Shields.ApplyNetworkBalance(cockpit.ShieldBalance);
	}

	private static void ApplySquadOrder(SimWorld world, MissionScene scene, byte slot, CoopSquadOrder order) {
		if (SquadMachine(scene, slot) is not { } issuer) {
			return;
		}

		SimObject? subject = order.SubjectIndex >= 0
			? world.Objects.FirstOrDefault(obj => obj.ListIndex == order.SubjectIndex)
			: null;
		var message = new SquadOrderMessage((SquadCommand)order.Verb,
			Point: new Vec3i(order.PointX, order.PointY, order.PointZ), Subject: subject);
		if (order.RecipientSlot < 0) {
			SquadOrders.Broadcast(world, issuer.Group, message, issuer);
			return;
		}

		var squad = new SimObject?[3];
		for (byte mateSlot = 1; mateSlot <= 3; mateSlot++) {
			squad[mateSlot - 1] = SquadMachine(scene, mateSlot);
		}

		SquadOrders.SendToSlot(world, squad, order.RecipientSlot, message, issuer);
	}
}
