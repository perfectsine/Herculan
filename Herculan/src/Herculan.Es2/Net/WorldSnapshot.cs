using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.Struct;
using Herculan.Engine.Anim;
using Herculan.Engine.Numerics;
using Herculan.Es2.Sim;

namespace Herculan.Es2.Net;

/// <summary>
/// One host tick of the live world, keyed by <see cref="SimObject.ListIndex"/>. Joiners apply this
/// instead of ticking the sim. This is HERCULAN's own format.
/// </summary>
public static class WorldSnapshot {
	private const byte KindOther = 0;
	private const byte KindMech = 1;
	private const byte KindBase = 2;
	private const byte KindFlyer = 3;

	/// <summary>Writes the world as a <see cref="CoopMessage.Snapshot"/>.</summary>
	public static byte[] Write(SimWorld world) {
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		writer.Write((byte)CoopMessage.Snapshot);
		writer.Write(world.TickCount);
		writer.Write((int)world.Mission.Objectives.Status);
		writer.Write((int)world.Mission.PendingAlert);
		writer.Write(world.Mission.MatchOver);
		writer.Write(world.Mission.MatchQuitGame);
		writer.Write((int)world.Mission.MatchEndStatus);
		int outstanding = -1;
		if (world.Mission.Objectives.Outstanding is { } outstandingObjective) {
			for (int i = 0; i < world.Mission.Objectives.Objectives.Count; i++) {
				if (ReferenceEquals(world.Mission.Objectives.Objectives[i], outstandingObjective)) {
					outstanding = i;
					break;
				}
			}
		}

		writer.Write(outstanding);
		writer.Write(world.PlayerMech?.DataLinkComplete ?? false);

		writer.Write(world.Objects.Count);
		foreach (var obj in world.Objects) {
			writer.Write(obj.ListIndex);
			writer.Write(obj.Position.X);
			writer.Write(obj.Position.Y);
			writer.Write(obj.Position.Z);
			writer.Write(obj.Pitch);
			writer.Write(obj.Roll);
			writer.Write(obj.Heading);
			writer.Write(obj.Destroyed);
			writer.Write(obj.Removed);
			writer.Write(obj.AwaitingDeployment);
			writer.Write(obj.RadarVisible);
			WriteCellFrames(writer, obj.CellFrames);
			writer.Write(obj.Target?.ListIndex ?? -1);
			if (obj is MechObject mech) {
				writer.Write(KindMech);
				writer.Write(mech.Immobilised);
				writer.Write(mech.Speed);
				writer.Write(mech.Throttle);
				writer.Write(mech.TorsoTwistAngle);
				writer.Write(mech.TorsoPitchAngle);
				writer.Write(mech.EnergyPool);
				writer.Write(mech.Shields.Front);
				writer.Write(mech.Shields.Rear);
				writer.Write(mech.Shields.Balance);
				writer.Write(mech.Weapons.Selected);
				writer.Write(mech.Weapons.Group);
				writer.Write(mech.Weapons.AutoTrack);
				writer.Write(mech.Weapons.SingleFire);
				writer.Write(mech.LockAcquired);
				writer.Write(mech.HumanPiloted);
				writer.Write(mech.Scanner);
				writer.Write(mech.ShieldsDownAlert);
				writer.Write(mech.CockpitHits);
				writer.Write(mech.MissileState.Flown);
				writer.Write(mech.MissileState.Struck);
				writer.Write(RocketIndex(world, mech.MissileState.Missile));
				for (int i = 0; i < WeaponMount.NotAMissile; i++) {
					writer.Write(i < mech.Weapons.MissileLock.Count && mech.Weapons.MissileLock[i]);
				}

				WriteDamage(writer, mech);
				WriteMounts(writer, mech);
				WriteChain(writer, mech);
				WriteThread(writer, mech.Thread);
			} else if (obj is BaseObject structure) {
				writer.Write(KindBase);
				writer.Write(structure.ShowingHulk);
				writer.Write(structure.ScannerActive);
				WriteThread(writer, structure.NetworkThread(0));
				WriteThread(writer, structure.NetworkThread(1));
			} else if (obj is FlyerObject) {
				writer.Write(KindFlyer);
			} else {
				writer.Write(KindOther);
			}
		}

		writer.Write(world.Groups.Count);
		foreach (var group in world.Groups) {
			writer.Write(group.RouteCursor);
		}

		writer.Write(world.Mission.Actions.Count);
		foreach (var action in world.Mission.Actions) {
			writer.Write(action.Activated);
		}

		writer.Write(world.Projectiles.Count);
		foreach (var shot in world.Projectiles) {
			writer.Write(shot.SubtypeId);
			writer.Write(shot.Owner?.ListIndex ?? -1);
			writer.Write(shot.Position.X);
			writer.Write(shot.Position.Y);
			writer.Write(shot.Position.Z);
			var euler = shot.Euler;
			writer.Write(euler.X);
			writer.Write(euler.Y);
			writer.Write(euler.Z);
			writer.Write(shot.AnimationFrame);
		}

		writer.Write(world.RocketsInFlight.Count);
		foreach (var rocket in world.RocketsInFlight) {
			writer.Write(rocket.SubtypeId);
			writer.Write(rocket.Owner?.ListIndex ?? -1);
			writer.Write(rocket.Position.X);
			writer.Write(rocket.Position.Y);
			writer.Write(rocket.Position.Z);
			var euler = rocket.Euler;
			writer.Write(euler.X);
			writer.Write(euler.Y);
			writer.Write(euler.Z);
			writer.Write(rocket.AnimationFrame);
		}

		writer.Write(world.Tracers.Count);
		foreach (var tracer in world.Tracers) {
			writer.Write(tracer.SubtypeId);
			writer.Write(tracer.Start.X);
			writer.Write(tracer.Start.Y);
			writer.Write(tracer.Start.Z);
			writer.Write(tracer.End.X);
			writer.Write(tracer.End.Y);
			writer.Write(tracer.End.Z);
			writer.Write(tracer.SpanStep.X);
			writer.Write(tracer.SpanStep.Y);
			writer.Write(tracer.SpanStep.Z);
			writer.Write(tracer.SpanCount);
		}

		writer.Write(world.Effects.ImpactEffects.Count);
		foreach (var effect in world.Effects.ImpactEffects) {
			writer.Write(effect.TypeId);
			writer.Write(effect.Owner?.ListIndex ?? -1);
			writer.Write(effect.Position.X);
			writer.Write(effect.Position.Y);
			writer.Write(effect.Position.Z);
			writer.Write(effect.Frame);
		}

		writer.Write(world.Effects.DebrisInFlight.Count);
		foreach (var piece in world.Effects.DebrisInFlight) {
			CoopProtocol.WriteString(writer, piece.ShapeLibrary);
			writer.Write(piece.ShapeIndex);
			writer.Write(piece.Position.X);
			writer.Write(piece.Position.Y);
			writer.Write(piece.Position.Z);
			writer.Write(piece.Euler.X);
			writer.Write(piece.Euler.Y);
			writer.Write(piece.Euler.Z);
			writer.Write(piece.HercDetailBias);
		}

		writer.Write(world.Effects.Fires.Count);
		foreach (var fire in world.Effects.Fires) {
			writer.Write(fire.Owner.ListIndex);
			writer.Write(fire.ComponentIndex);
			writer.Write(fire.LocalPoint.X);
			writer.Write(fire.LocalPoint.Y);
			writer.Write(fire.LocalPoint.Z);
			writer.Write(fire.ShapeIndex);
			writer.Write(fire.Frame);
			writer.Write(fire.LoopsRemaining);
			writer.Write(fire.Position.X);
			writer.Write(fire.Position.Y);
			writer.Write(fire.Position.Z);
		}

		writer.Write(world.DropPods.Count);
		foreach (var pod in world.DropPods) {
			writer.Write(pod.Position.X);
			writer.Write(pod.Position.Y);
			writer.Write(pod.Position.Z);
			writer.Write(pod.Heading);
			writer.Write(pod.Pitch);
			writer.Write(pod.Landed);
			writer.Write(pod.OpenProgress);
		}

		writer.Write(world.GroundShapes.Count);
		foreach (var shape in world.GroundShapes) {
			writer.Write(shape.ShapeIndex);
			writer.Write(shape.Position.X);
			writer.Write(shape.Position.Y);
			writer.Write(shape.Position.Z);
			writer.Write(shape.Heading);
			writer.Write(shape.Pitch);
			writer.Write(shape.Roll);
			writer.Write(shape.Frame);
		}

		foreach (var human in world.Objects.OfType<MechObject>().Where(m => m.LocallyPiloted)) {
			writer.Write(human.ListIndex);
			writer.Write(world.Objects.Count);
			foreach (var other in world.Objects) {
				writer.Write(human.Detects(other));
			}
		}

		writer.Write(-1);
		return stream.ToArray();
	}

	/// <summary>
	/// Applies a snapshot to a joiner's world. Poses interpolate from <paramref name="previous"/>
	/// toward this snapshot by <paramref name="alpha"/> in 0–1.
	/// </summary>
	public static void Apply(SimWorld world, byte[] snapshot, byte[]? previous, float alpha) {
		using var stream = new MemoryStream(snapshot);
		using var reader = new BinaryReader(stream);
		if ((CoopMessage)reader.ReadByte() != CoopMessage.Snapshot) {
			return;
		}

		world.ApplyNetworkTickCount(reader.ReadInt64());
		var status = (MissionStatus)reader.ReadInt32();
		var pending = (MissionStatus)reader.ReadInt32();
		bool matchOver = reader.ReadBoolean();
		bool matchQuitGame = reader.ReadBoolean();
		var matchEndStatus = (MissionStatus)reader.ReadInt32();
		int outstanding = reader.ReadInt32();
		bool dataLink = reader.ReadBoolean();
		world.Mission.Objectives.ApplyNetworkStatus(status, outstanding);
		world.Mission.PendingAlert = pending;
		world.Mission.MatchOver = matchOver;
		world.Mission.MatchQuitGame = matchQuitGame;
		world.Mission.MatchEndStatus = matchEndStatus;
		if (matchOver && pending == MissionStatus.None && matchEndStatus != MissionStatus.None) {
			world.Mission.PendingAlert = matchEndStatus;
		}
		if (world.PlayerMech is { } host) {
			host.DataLinkComplete = dataLink;
		}

		Dictionary<int, Pose>? previousPoses = previous == null ? null : ReadPoses(previous);
		int objectCount = reader.ReadInt32();
		var byIndex = world.Objects.ToDictionary(o => o.ListIndex);
		var pendingLocks = new List<(MechObject Mech, MechState State)>();
		for (int i = 0; i < objectCount; i++) {
			var record = ReadObject(reader);
			if (!byIndex.TryGetValue(record.Index, out var obj)) {
				continue;
			}

			var pose = record.Pose;
			if (previousPoses != null && previousPoses.TryGetValue(record.Index, out var from) && alpha < 1f) {
				pose = Pose.Lerp(from, pose, alpha);
			}

			obj.Position = new Vec3i(pose.X, pose.Y, pose.Z);
			obj.Pitch = pose.Pitch;
			obj.Roll = pose.Roll;
			obj.Face(pose.Heading);
			obj.Removed = record.Removed;
			obj.RadarVisible = record.RadarVisible;
			if (!record.Awaiting && obj.Group is { AwaitingDeployment: true } group) {
				group.Deploy();
			}

			if (record.CellFrames != null && obj.CellFrames is { } frames) {
				for (int cell = 0; cell < record.CellFrames.Length; cell++) {
					frames[cell] = record.CellFrames[cell];
				}
			}

			obj.Target = record.TargetIndex >= 0 && byIndex.TryGetValue(record.TargetIndex, out var target)
				? target
				: null;
			if (obj is MechObject mech && record.Mech is { } state) {
				mech.ApplyNetworkState(record.Destroyed, state, record.Components, record.Dependents, record.Mounts);
				mech.Shields.ApplyNetworkBalance(state.ShieldBalance);
				mech.Weapons.ApplyNetworkCockpit(state.Group, state.AutoTrack, state.SingleFire,
					state.MissileLock ?? []);
				if (record.Chain != null) {
					mech.Weapons.ApplyNetworkChain(record.Chain);
				}

				mech.ApplyNetworkScanner(state.Scanner);
				mech.ShieldsDownAlert = state.ShieldsDownAlert;
				mech.ApplyNetworkCockpitHits(state.CockpitHits);
				mech.ApplyNetworkAnimation(record.Locomotion);
				pendingLocks.Add((mech, state));
			} else if (obj is BaseObject structure) {
				structure.ApplyNetworkState(record.Destroyed, record.ShowingHulk, record.ScannerActive,
					record.Thread0, record.Thread1);
			} else if (obj is FlyerObject flyer) {
				flyer.ApplyNetworkDestroyed(record.Destroyed);
			}
		}

		int groupCount = reader.ReadInt32();
		for (int i = 0; i < groupCount; i++) {
			int cursor = reader.ReadInt32();
			if (i < world.Groups.Count) {
				world.Groups[i].ApplyNetworkRouteCursor(cursor);
			}
		}

		int actionCount = reader.ReadInt32();
		for (int i = 0; i < actionCount; i++) {
			bool activated = reader.ReadBoolean();
			if (i < world.Mission.Actions.Count) {
				world.Mission.Actions[i].ApplyNetworkActivated(activated);
			}
		}

		ApplyShots(world, reader, byIndex);
		foreach (var (mech, state) in pendingLocks) {
			Rocket? missile = state.MissileRocketIndex >= 0 && state.MissileRocketIndex < world.RocketsInFlight.Count
				? world.RocketsInFlight[state.MissileRocketIndex]
				: null;
			mech.ApplyNetworkLock(state.LockAcquired, state.Flown, state.Struck, missile);
		}

		ApplyEffects(world, reader, byIndex);
		ApplyContacts(world, reader, byIndex);
	}

	private static void SkipHeader(BinaryReader reader) {
		_ = reader.ReadByte();
		_ = reader.ReadInt64();
		_ = reader.ReadInt32();
		_ = reader.ReadInt32();
		_ = reader.ReadBoolean();
		_ = reader.ReadBoolean();
		_ = reader.ReadInt32();
		_ = reader.ReadInt32();
		_ = reader.ReadBoolean();
	}

	private static Dictionary<int, Pose> ReadPoses(byte[] snapshot) {
		using var stream = new MemoryStream(snapshot);
		using var reader = new BinaryReader(stream);
		SkipHeader(reader);
		int objectCount = reader.ReadInt32();
		var poses = new Dictionary<int, Pose>(objectCount);
		for (int i = 0; i < objectCount; i++) {
			var record = ReadObject(reader);
			poses[record.Index] = record.Pose;
		}

		return poses;
	}

	private static ObjectRecord ReadObject(BinaryReader reader) {
		int index = reader.ReadInt32();
		var pose = ReadPose(reader);
		bool destroyed = reader.ReadBoolean();
		bool removed = reader.ReadBoolean();
		bool awaiting = reader.ReadBoolean();
		bool radarVisible = reader.ReadBoolean();
		short[]? cellFrames = ReadCellFrames(reader);
		int targetIndex = reader.ReadInt32();
		byte kind = reader.ReadByte();
		MechState? mech = null;
		short[]? components = null;
		short[]? dependents = null;
		WorldMountState[]? mounts = null;
		bool[]? chain = null;
		AnimationThread.State? locomotion = null;
		bool showingHulk = false;
		bool scannerActive = false;
		AnimationThread.State? thread0 = null;
		AnimationThread.State? thread1 = null;
		if (kind == KindMech) {
			mech = ReadMech(reader);
			components = ReadShorts(reader);
			dependents = ReadShorts(reader);
			mounts = ReadMounts(reader);
			chain = ReadChain(reader);
			locomotion = ReadThread(reader);
		} else if (kind == KindBase) {
			showingHulk = reader.ReadBoolean();
			scannerActive = reader.ReadBoolean();
			thread0 = ReadThread(reader);
			thread1 = ReadThread(reader);
		}

		return new ObjectRecord(index, pose, destroyed, removed, awaiting, radarVisible, cellFrames, targetIndex,
			mech, components, dependents, mounts, chain, locomotion, showingHulk, scannerActive, thread0, thread1);
	}

	private static Pose ReadPose(BinaryReader reader) => new(
		reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(),
		reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt32());

	private static MechState ReadMech(BinaryReader reader) {
		bool immobilised = reader.ReadBoolean();
		short speed = reader.ReadInt16();
		short throttle = reader.ReadInt16();
		short torsoTwist = reader.ReadInt16();
		short torsoPitch = reader.ReadInt16();
		short energy = reader.ReadInt16();
		short shieldFront = reader.ReadInt16();
		short shieldRear = reader.ReadInt16();
		short shieldBalance = reader.ReadInt16();
		int selected = reader.ReadInt32();
		int group = reader.ReadInt32();
		bool autoTrack = reader.ReadBoolean();
		bool singleFire = reader.ReadBoolean();
		bool lockAcquired = reader.ReadBoolean();
		bool humanPiloted = reader.ReadBoolean();
		bool scanner = reader.ReadBoolean();
		bool shieldsDownAlert = reader.ReadBoolean();
		int cockpitHits = reader.ReadInt32();
		bool flown = reader.ReadBoolean();
		bool struck = reader.ReadBoolean();
		int missileRocketIndex = reader.ReadInt32();
		var missileLock = new bool[WeaponMount.NotAMissile];
		for (int i = 0; i < missileLock.Length; i++) {
			missileLock[i] = reader.ReadBoolean();
		}

		return new MechState(immobilised, speed, throttle, torsoTwist, torsoPitch, energy, shieldFront, shieldRear,
			selected, humanPiloted, scanner, shieldBalance, group, autoTrack, singleFire, lockAcquired, flown,
			struck, missileRocketIndex, missileLock, shieldsDownAlert, cockpitHits);
	}

	private static void WriteCellFrames(BinaryWriter writer, ShapeCellFrames? frames) {
		writer.Write(frames != null);
		if (frames == null) {
			return;
		}

		for (int i = 0; i < ShapeCellFrames.SequenceCount; i++) {
			writer.Write(frames[i]);
		}
	}

	private static short[]? ReadCellFrames(BinaryReader reader) {
		if (!reader.ReadBoolean()) {
			return null;
		}

		var frames = new short[ShapeCellFrames.SequenceCount];
		for (int i = 0; i < frames.Length; i++) {
			frames[i] = reader.ReadInt16();
		}

		return frames;
	}

	private static void WriteDamage(BinaryWriter writer, MechObject mech) {
		var damage = mech.Damage;
		if (damage == null) {
			writer.Write(0);
			writer.Write(0);
			return;
		}

		writer.Write(damage.Damage.Count);
		foreach (short value in damage.Damage) {
			writer.Write(value);
		}

		writer.Write(damage.DependentDamage.Count);
		foreach (short value in damage.DependentDamage) {
			writer.Write(value);
		}
	}

	private static void WriteMounts(BinaryWriter writer, MechObject mech) {
		writer.Write(mech.Weapons.Slots.Count);
		foreach (var mount in mech.Weapons.Slots) {
			writer.Write(mount?.ChargeTarget ?? 0);
			writer.Write(mount?.Charge ?? 0);
			writer.Write(mount?.FlashCell ?? 0);
			writer.Write(mount?.Disabled ?? false);
			writer.Write(mount?.ModelShapeIndex ?? -1);
			writer.Write(mount?.Linked ?? false);
			writer.Write(mount?.PodButton ?? false);
			writer.Write(mount?.RefireTimer ?? 0);
		}
	}

	private static void WriteChain(BinaryWriter writer, MechObject mech) {
		bool[] bits = mech.Weapons.CaptureNetworkChain();
		writer.Write(bits.Length);
		foreach (bool bit in bits) {
			writer.Write(bit);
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

	private static void WriteThread(BinaryWriter writer, AnimationThread? thread) {
		if (thread == null) {
			writer.Write(false);
			return;
		}

		writer.Write(true);
		var state = thread.Capture();
		writer.Write(state.Sequence);
		writer.Write(state.Frame);
		writer.Write(state.NextSequence);
		writer.Write(state.NextFrame);
		writer.Write(state.ScanFrame);
		writer.Write(state.TransitionSequence);
		writer.Write(state.TransitionFrame);
		writer.Write(state.TransitionDuration);
		writer.Write(state.TransitionTransform);
		writer.Write(state.TargetSequence);
		writer.Write(state.TargetFrame);
		writer.Write(state.TargetFlags);
		writer.Write(state.FrameAccumulator);
		writer.Write(state.FrameDuration);
		writer.Write(state.HasGroundMotion);
		writer.Write(state.GroundX);
		writer.Write(state.GroundY);
		writer.Write(state.GroundZ);
		writer.Write(state.GroundRotationX);
		writer.Write(state.GroundRotationY);
		writer.Write(state.GroundRotationZ);
		for (int i = 0; i < 9; i++) {
			writer.Write(state.Root.M[i]);
		}

		writer.Write(state.Root.Kind);
		writer.Write(state.Root.X);
		writer.Write(state.Root.Y);
		writer.Write(state.Root.Z);
		writer.Write(state.Rate);
		writer.Write(state.Flags);
		writer.Write(state.FrameAccumulatorFraction);
		writer.Write(state.AdvanceRemainder);
	}

	private static AnimationThread.State? ReadThread(BinaryReader reader) {
		if (!reader.ReadBoolean()) {
			return null;
		}

		short sequence = reader.ReadInt16();
		short frame = reader.ReadInt16();
		short nextSequence = reader.ReadInt16();
		short nextFrame = reader.ReadInt16();
		short scanFrame = reader.ReadInt16();
		short transitionSequence = reader.ReadInt16();
		short transitionFrame = reader.ReadInt16();
		short transitionDuration = reader.ReadInt16();
		short transitionTransform = reader.ReadInt16();
		short targetSequence = reader.ReadInt16();
		short targetFrame = reader.ReadInt16();
		short targetFlags = reader.ReadInt16();
		short frameAccumulator = reader.ReadInt16();
		short frameDuration = reader.ReadInt16();
		bool hasGroundMotion = reader.ReadBoolean();
		short groundX = reader.ReadInt16();
		short groundY = reader.ReadInt16();
		short groundZ = reader.ReadInt16();
		short groundRotationX = reader.ReadInt16();
		short groundRotationY = reader.ReadInt16();
		short groundRotationZ = reader.ReadInt16();
		var root = default(Transform3);
		for (int i = 0; i < 9; i++) {
			root.M[i] = reader.ReadInt16();
		}

		root.Kind = reader.ReadByte();
		root.X = reader.ReadInt32();
		root.Y = reader.ReadInt32();
		root.Z = reader.ReadInt32();
		return new AnimationThread.State(
			sequence, frame, nextSequence, nextFrame, scanFrame,
			transitionSequence, transitionFrame, transitionDuration, transitionTransform,
			targetSequence, targetFrame, targetFlags, frameAccumulator, frameDuration,
			hasGroundMotion, groundX, groundY, groundZ,
			groundRotationX, groundRotationY, groundRotationZ, root,
			reader.ReadInt16(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
	}

	private static WorldMountState[] ReadMounts(BinaryReader reader) {
		int count = reader.ReadInt32();
		var mounts = new WorldMountState[count];
		for (int i = 0; i < count; i++) {
			mounts[i] = new WorldMountState(
				reader.ReadInt16(), reader.ReadInt32(), reader.ReadInt32(),
				reader.ReadBoolean(), reader.ReadInt32(), reader.ReadBoolean(), reader.ReadBoolean(),
				reader.ReadInt16());
		}

		return mounts;
	}

	private static bool[] ReadChain(BinaryReader reader) {
		int count = reader.ReadInt32();
		var bits = new bool[count];
		for (int i = 0; i < count; i++) {
			bits[i] = reader.ReadBoolean();
		}

		return bits;
	}

	private static void ApplyShots(SimWorld world, BinaryReader reader, Dictionary<int, SimObject> byIndex) {
		int projectileCount = reader.ReadInt32();
		var projectiles = new List<Projectile>(projectileCount);
		for (int i = 0; i < projectileCount; i++) {
			short subtype = reader.ReadInt16();
			int ownerIndex = reader.ReadInt32();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			var aim = (reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
			int animationFrame = reader.ReadInt32();
			if (world.Bullets?.Record(subtype) is { } record) {
				var data = new ProjectileData.Projectile { SubtypeId = subtype };
				byIndex.TryGetValue(ownerIndex, out var owner);
				projectiles.Add(Projectile.ForNetwork(data, record, position, aim, owner, animationFrame));
			}
		}

		int rocketCount = reader.ReadInt32();
		var rockets = new List<Rocket>(rocketCount);
		for (int i = 0; i < rocketCount; i++) {
			short subtype = reader.ReadInt16();
			int ownerIndex = reader.ReadInt32();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			var aim = (reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
			int animationFrame = reader.ReadInt32();
			if (world.Rockets?.Record(subtype) is { } record) {
				var data = new ProjectileData.Projectile { SubtypeId = subtype };
				byIndex.TryGetValue(ownerIndex, out var owner);
				rockets.Add(Rocket.ForNetwork(data, record, position, aim, owner, animationFrame));
			}
		}

		int tracerCount = reader.ReadInt32();
		var tracers = new List<BeamTracer>(tracerCount);
		for (int i = 0; i < tracerCount; i++) {
			short subtype = reader.ReadInt16();
			var start = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			var end = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			var spanStep = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			int spanCount = reader.ReadInt32();
			tracers.Add(BeamTracer.ForNetwork(start, end, subtype,
				world.BeamTable?.HalfWidth(subtype) ?? 0, world.Random, spanStep, spanCount));
		}

		world.ReplaceNetworkShots(projectiles, rockets, tracers);
	}

	private static void ApplyEffects(SimWorld world, BinaryReader reader, Dictionary<int, SimObject> byIndex) {
		int effectCount = reader.ReadInt32();
		var effects = new List<ImpactEffect>(effectCount);
		for (int i = 0; i < effectCount; i++) {
			short typeId = reader.ReadInt16();
			int ownerIndex = reader.ReadInt32();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			int frame = reader.ReadInt32();
			if (world.Explosions?.Type(typeId) is { } record) {
				byIndex.TryGetValue(ownerIndex, out var owner);
				effects.Add(ImpactEffect.ForNetwork(typeId, world.Explosions, record,
					world.Explosions.FrameCount(record.ShapeIndex), position, owner, frame, world.Effects.Lights));
			}
		}

		int debrisCount = reader.ReadInt32();
		var debris = new List<DebrisObject>(debrisCount);
		for (int i = 0; i < debrisCount; i++) {
			string library = CoopProtocol.ReadString(reader);
			int shapeIndex = reader.ReadInt32();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			var euler = (reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16());
			bool hercDetailBias = reader.ReadBoolean();
			debris.Add(DebrisObject.ForNetwork(library, shapeIndex,
				world.Effects.DebrisShapeRadius(library, shapeIndex), position, euler, hercDetailBias));
		}

		int fireCount = reader.ReadInt32();
		var fires = new List<FireEffect>(fireCount);
		for (int i = 0; i < fireCount; i++) {
			int ownerIndex = reader.ReadInt32();
			short componentIndex = reader.ReadInt16();
			var localPoint = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			int shapeIndex = reader.ReadInt32();
			int frame = reader.ReadInt32();
			short loops = reader.ReadInt16();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			if (byIndex.TryGetValue(ownerIndex, out var owner)) {
				fires.Add(FireEffect.ForNetwork(owner, componentIndex, localPoint, shapeIndex,
					world.Effects.FireFrameCount(shapeIndex), loops, frame, position));
			}
		}

		world.Effects.ReplaceNetworkEffects(effects, debris, fires);

		int podCount = reader.ReadInt32();
		var pods = new List<MeteorObject>(podCount);
		for (int i = 0; i < podCount; i++) {
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			int heading = reader.ReadInt32();
			short pitch = reader.ReadInt16();
			bool landed = reader.ReadBoolean();
			int openProgress = reader.ReadInt32();
			pods.Add(MeteorObject.ForNetwork(position, heading, pitch, landed, openProgress));
		}

		world.ReplaceNetworkDropPods(pods);

		int shapeCount = reader.ReadInt32();
		var shapes = new List<GroundShape>(shapeCount);
		for (int i = 0; i < shapeCount; i++) {
			int shapeIndex = reader.ReadInt32();
			var position = new Vec3i(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32());
			int heading = reader.ReadInt32();
			short pitch = reader.ReadInt16();
			short roll = reader.ReadInt16();
			int frame = reader.ReadInt32();
			shapes.Add(GroundShape.ForNetwork(shapeIndex, world.GroundShapeRadius(shapeIndex), position,
				heading, pitch, roll, frame));
		}

		world.ReplaceNetworkGroundShapes(shapes);
	}

	private static void ApplyContacts(SimWorld world, BinaryReader reader, Dictionary<int, SimObject> byIndex) {
		while (reader.ReadInt32() is var humanIndex && humanIndex >= 0) {
			int count = reader.ReadInt32();
			byIndex.TryGetValue(humanIndex, out var human);
			for (int i = 0; i < count; i++) {
				bool detected = reader.ReadBoolean();
				if (human != null && i < world.Objects.Count) {
					human.SetDetects(world.Objects[i], detected);
				}
			}
		}
	}

	private static int RocketIndex(SimWorld world, Rocket? missile) {
		if (missile == null) {
			return -1;
		}

		for (int i = 0; i < world.RocketsInFlight.Count; i++) {
			if (ReferenceEquals(world.RocketsInFlight[i], missile)) {
				return i;
			}
		}

		return -1;
	}

	private readonly record struct Pose(int X, int Y, int Z, short Pitch, short Roll, int Heading) {
		public static Pose Lerp(Pose from, Pose to, float alpha) {
			int heading = from.Heading + (int)(BinaryAngle.Delta(from.Heading, to.Heading) * alpha);
			return new Pose(
				from.X + (int)((to.X - from.X) * alpha),
				from.Y + (int)((to.Y - from.Y) * alpha),
				from.Z + (int)((to.Z - from.Z) * alpha),
				(short)(from.Pitch + (short)((to.Pitch - from.Pitch) * alpha)),
				(short)(from.Roll + (short)((to.Roll - from.Roll) * alpha)),
				heading);
		}
	}

	private readonly record struct ObjectRecord(int Index, Pose Pose, bool Destroyed, bool Removed, bool Awaiting,
		bool RadarVisible, short[]? CellFrames, int TargetIndex, MechState? Mech, short[]? Components,
		short[]? Dependents, WorldMountState[]? Mounts, bool[]? Chain, AnimationThread.State? Locomotion,
		bool ShowingHulk, bool ScannerActive, AnimationThread.State? Thread0, AnimationThread.State? Thread1);

	internal readonly record struct MechState(bool Immobilised, short Speed, short Throttle,
		short TorsoTwist, short TorsoPitch, short Energy, short ShieldFront, short ShieldRear,
		int Selected, bool HumanPiloted, bool Scanner, short ShieldBalance = 0, int Group = 0,
		bool AutoTrack = false, bool SingleFire = false, bool LockAcquired = false, bool Flown = false,
		bool Struck = false, int MissileRocketIndex = -1, bool[]? MissileLock = null,
		bool ShieldsDownAlert = false, int CockpitHits = 0);
}
