using HercWorks.Core.Data.File.Dat.Sim;
using Herculan.Engine.Numerics;
using Herculan.Es2.Sim.Ai;
using Herculan.Es2.World;

namespace Herculan.Es2.Sim;

// A Cybrid flyer's AI — docs/retail/simulation/ai-flyers.md. The Flyer class has a behaviour table of its
// own, seven states at 00499cf8 built by Flyer_BuildStateTable (00414c68), reached through its own
// three descriptor dispatchers and so driven by the same Mech_AiTick (00411cec) a walking machine
// is; docs/retail/simulation/ai-dispatch.md owns that shared dispatch model.
public sealed partial class FlyerObject {
	/// <summary>
	/// The 10000 both acquiring thinks reload <c>flyer+0x5b</c> with after a sweep. It never runs
	/// out: the countdown is behaviour-block scratch that <see cref="SetBehaviourState"/> zeroes, and
	/// the state's own 5000-count dwell reinstalls it first, so the leader sweeps at every reassess
	/// instead (docs/retail/simulation/ai-flyers.md, "The thinks").
	/// </summary>
	private const short TargetSweepInterval = 10000;

	/// <summary>
	/// Ground range inside which the leader's route step takes the next waypoint — the original's
	/// 15000, half again what a walking machine wants, because an aircraft cannot stop and turn.
	/// </summary>
	private const int WaypointArrivalRange = 15000;

	/// <summary>
	/// The altitude a flight cruises at when it is not attacking anything, in world units — an
	/// absolute world height, not a height above the ground. 180 metres.
	/// </summary>
	private const int CruiseAltitude = 30000;

	/// <summary>Q16 gain from the bearing error to a waypoint to the steering command.</summary>
	private const int RouteTurnGain = 28000;

	/// <summary>
	/// How far ahead of its leader a wingman's station is set before the formation offset is added —
	/// so the flight's anchor is a point the leader is flying toward rather than the leader itself,
	/// and a wingman is chasing a moving spot instead of a machine that keeps turning under it.
	/// </summary>
	private const int StationLead = 0x2000;

	/// <summary>Distance inside which a wingman that has overshot its station turns back rather than through.</summary>
	private const int StationOvershootRange = 10000;

	/// <summary>Range cap on the figure the lead calculation works from.</summary>
	private const int LeadRangeCap = 200000;

	/// <summary>How far above its target an extending aircraft holds, in world units.</summary>
	private const int AttackApproachHeight = 10000;

	/// <summary>
	/// The muzzle point in the airframe's own frame. The gun pair is fired from this and from its
	/// mirror; the missile comes off this one alone.
	/// </summary>
	private static readonly Vec3i Muzzle = new(500, 200, -100);

	/// <summary>
	/// <c>PROJ.DAT</c> row 2 — the flat index <c>Proj_LookupRecordByIndex</c> is handed for the
	/// projectile speed the lead calculation works from, and the same record the guns fire
	/// (<c>Bullet_Fire</c>'s subtype 2, which in the retail file is that row).
	/// </summary>
	public const int GunProjectileIndex = 2;

	/// <summary>The missile subtype the launcher fires — <c>Rocket_Fire</c>'s literal 0.</summary>
	public const short MissileSubtype = 0;

	/// <summary>
	/// <c>flyer+0x4d</c> — the behaviour block. <c>Flyer_Constructor</c> installs
	/// <see cref="FlyerBehaviourState.Deciding"/> into it, so an aircraft that has not yet been given
	/// an order sits still.
	/// </summary>
	public FlyerBehaviourBlock Behaviour;

	/// <inheritdoc cref="MechObject.DwellJitter"/>
	internal DwellJitter DwellJitter { get; set; }

	/// <summary>
	/// <c>flyer+0x9d</c> — what this aircraft adds to a <see cref="SimObject.Target"/> change. The
	/// field and its refcount bookkeeping are the shared base's.
	/// </summary>
	private protected override void OnTargetChanged(SimObject? previous) => TargetChanged = true;

	/// <summary>
	/// <c>flyer+0x9d</c> — raised whenever <see cref="SimObject.Target"/> changes. Set for the same reason
	/// <see cref="MechObject.TargetChanged"/> is: the setter is the only place that can.
	/// </summary>
	public bool TargetChanged { get; set; }

	/// <inheritdoc />
	/// <remarks>
	/// <c>Flyer_GetSpeed</c> (<c>00421584</c>), the flyer's vtable <c>+0x38</c> — <c>Q10(1000, flyer+0x233)</c>, and
	/// <c>flyer+0x233</c> is the type record's <c>SpeedForward</c>, written once at construction and
	/// never again. So an aircraft's travel speed is a chassis constant rather than anything it is
	/// actually doing, which is what the lead calculation and every shot's inherited speed read.
	/// </remarks>
	public override short TravelSpeed => (short)SimMath.Q10Multiply(1000, ChassisSpeed);

	/// <summary><c>flyer+0x233</c>, the type record's <c>+0x04</c>.</summary>
	private short ChassisSpeed => SimData?.SpeedForward ?? 0;

	/// <summary>
	/// <c>Flyer_Constructor</c>'s <c>Behaviour_SetState(flyer+0x4d, 0x499cf8)</c> — every aircraft
	/// starts in <c>deciding</c>, which has no think and no move, and waits for the reassess to read
	/// its group's order.
	/// </summary>
	internal void InstallInitialBehaviour() => SetBehaviourState(FlyerBehaviourState.Deciding);

	/// <summary>
	/// <c>Behaviour_SetState</c> (<c>00413e50</c>) as the aircraft sees it: the descriptor and its
	/// countdown go into <see cref="Behaviour"/>, and the block's <c>0x28</c>-byte scratch from
	/// <c>flyer+0x5a</c> — which here is <see cref="_missileFired"/> and
	/// <see cref="_targetSweepTimer"/> — is zeroed. So every attack starts with its missile, and a
	/// leader sweeps on the first tick of every state it is put in.
	///
	/// <para>Every flyer state change goes through this rather than through
	/// <see cref="FlyerBehaviourBlock.SetState"/> directly, as a machine's go through
	/// <c>MechObject.SetBehaviourState</c>.</para>
	/// </summary>
	private void SetBehaviourState(FlyerBehaviourState state) {
		_missileFired = false;
		_targetSweepTimer = 0;

		Behaviour.SetState(state, DwellJitter);
	}

	/// <summary>
	/// <c>Mech_AiTick</c> (<c>00411cec</c>) as an aircraft runs it. Identical in shape to
	/// <see cref="MechObject.AiTick"/> — the dispatchers are the flyer's own vtable slots but the
	/// tick that drives them is the same function — so the order is reassess, dwell countdown, move,
	/// think. The move is <c>Flyer_DispatchMove</c> (<c>004217fc</c>): <see cref="MovementTick"/> for
	/// the four states that carry one, and nothing at all for <c>deciding</c>, <c>sleeping</c> and
	/// <c>dead</c>, whose triples are null.
	///
	/// <para>The reassess is <c>Flyer_AiSelectBehaviour</c> (<c>00422d00</c>); there is no combat form.
	/// An aircraft picks its target inside its think and never changes state to do it. <c>sleeping</c>
	/// and <c>dead</c> have no reassess (<see cref="FlyerBehaviourState.Reassesses"/>), so an order
	/// advance cannot wake a sleeping aircraft or put a wreck back in the air.</para>
	/// </summary>
	public void AiTick(SimWorld world) {
		if (Behaviour.State is not { } state) {
			return;
		}

		if (Behaviour.DwellCountdown == 0 && (state.Reassesses
				|| (world.Tweaks.GetSettingValue(Settings.Es2TweakSettingDefinitions.FixAiBugs)
					&& ReferenceEquals(state, FlyerBehaviourState.Sleeping)))) {
			SelectBehaviour(world);
		}

		if (Behaviour.State is { SuppressesDwell: false }) {
			SimClock.TimerCountDown(ref Behaviour.DwellCountdown);
		}

		if (Behaviour.State is { Moves: true } && Flight != null) {
			MovementTick(world);
		}

		bool finished = Behaviour.State?.Think switch {
			FlyerThinkSlot.Attack => AttackThink(world),
			FlyerThinkSlot.Patrol => PatrolThink(world),
			FlyerThinkSlot.SearchDestroy => SearchDestroyThink(world),
			FlyerThinkSlot.Scout => ScoutThink(world),
			_ => false
		};

		if (finished) {
			Behaviour.DwellCountdown = 0;
		}

		Behaviour.CountTick();
	}

	/// <summary>
	/// <c>Flyer_AiSelectBehaviour</c> (<c>00422d00</c>) — the flyer's one reassess: map the group's current order verb onto a
	/// state. Four of the seven verbs land somewhere.
	///
	/// <list type="bullet">
	/// <item>0 <c>search and destroy</c> → <see cref="FlyerBehaviourState.SearchAndDestroy"/></item>
	/// <item>3 <c>patrol</c> → <see cref="FlyerBehaviourState.Patrolling"/></item>
	/// <item>4 <c>sleep</c> → <see cref="FlyerBehaviourState.Sleeping"/>, and the aircraft is marked
	/// out of the fight (<see cref="Disarmed"/>)</item>
	/// <item>5 <c>travel</c> → <see cref="FlyerBehaviourState.Scouting"/>, same</item>
	/// </list>
	///
	/// <para><b>Verbs 1, 2 and 6 install nothing here</b>, and neither does an empty order slot. The
	/// original puts the aircraft in a "state" made of its own code bytes
	/// (docs/retail/simulation/ai-flyers.md#orders--flyer_aiselectbehaviour-00422d00, and
	/// KNOWN_ISSUES_ES2.md); this engine leaves the aircraft in the state it has instead.</para>
	/// </summary>
	private void SelectBehaviour(SimWorld world) {
		bool wake = world.Tweaks.GetSettingValue(Settings.Es2TweakSettingDefinitions.FixAiBugs);
		switch (Group?.OrderVerb ?? MissionGroup.NoOrder) {
			case MissionOrder.VerbSearchDestroy:
				if (wake) {
					Disarmed = false;
				}

				SetBehaviourState(FlyerBehaviourState.SearchAndDestroy);
				break;
			case MissionOrder.VerbPatrol:
				if (wake) {
					Disarmed = false;
				}

				SetBehaviourState(FlyerBehaviourState.Patrolling);
				break;
			case MissionOrder.VerbSleep:
				Disarmed = true;
				SetBehaviourState(FlyerBehaviourState.Sleeping);
				break;
			case MissionOrder.VerbTravel:
				Disarmed = true;
				SetBehaviourState(FlyerBehaviourState.Scouting);
				break;
		}
	}

	/// <summary>
	/// <c>Flyer_BehaviourScoutThink</c> (<c>00422bdc</c>) — <c>scouting</c>'s think, which is the movement step and nothing else.
	/// An aircraft travelling to somewhere does not look for anything on the way.
	/// </summary>
	private bool ScoutThink(SimWorld world) {
		FollowStep(world);
		return false;
	}

	/// <summary>
	/// <c>Flyer_BehaviourPatrolThink</c> (<c>00422b34</c>) — <c>patrolling</c>'s think. The movement step, and then, for the leader
	/// only and only once the sweep timer expires, a target sweep that takes <b>anything</b> it can
	/// see. <see cref="Ai.TargetFilter.RejectOwnClass"/> is the whole of the filter, so a flight on
	/// patrol will not chase other aircraft but will take any machine or structure.
	/// </summary>
	private bool PatrolThink(SimWorld world) {
		FollowStep(world);

		if (!IsFlightLeader || SimClock.CountdownTimerTick(ref _targetSweepTimer) != 0) {
			return false;
		}

		_targetSweepTimer = TargetSweepInterval;
		SearchSquadHercs(world);
		Target = ClosestSquadHercInCommitRange(world)
			?? AiTargeting.SelectTarget(world, this, TargetFilter.RejectOwnClass);

		if (Target == null) {
			Target = DifficultyFightBackTarget(world);
		}

		if (Target != null) {
			EngageWithFlight(world);
		} else {
			TryJoinEliteFight(world);
		}

		return false;
	}

	/// <summary>
	/// <c>Flyer_BehaviourSearchDestroyThink</c> (<c>00422a80</c>) — <c>search and destroy</c>'s think. The same shape as
	/// <see cref="PatrolThink"/> with two differences: the sweep also carries
	/// <see cref="Ai.TargetFilter.MissionTargetOnly"/>, and whatever it finds is then checked against
	/// <see cref="MissionGroup.IsOrderTarget"/> before it is taken. A flight under this order engages
	/// <b>only the thing the mission named</b> and ignores everything else it flies over.
	/// </summary>
	private bool SearchDestroyThink(SimWorld world) {
		FollowStep(world);

		if (!IsFlightLeader || SimClock.CountdownTimerTick(ref _targetSweepTimer) != 0) {
			return false;
		}

		_targetSweepTimer = TargetSweepInterval;
		SearchSquadHercs(world);

		if (ClosestSquadHercInCommitRange(world) is { } squadHerc) {
			Target = squadHerc;
			EngageWithFlight(world);
			return false;
		}

		var found = AiTargeting.SelectTarget(world, this,
			TargetFilter.MissionTargetOnly | TargetFilter.RejectOwnClass);

		if (found != null && Group?.IsOrderTarget(found) == true) {
			Target = found;
			EngageWithFlight(world);
			return false;
		}

		if (DifficultyFightBackTarget(world) is { } threat) {
			Target = threat;
			EngageWithFlight(world);
			return false;
		}

		var profile = Ai.FlyerDifficultyProfile.For(world);
		if (profile.HuntAfterNamedTarget && !HasLivingOrderTarget()) {
			found = AiTargeting.SelectTarget(world, this, TargetFilter.RejectOwnClass);
			if (found != null) {
				Target = found;
				EngageWithFlight(world);
				return false;
			}
		}

		TryJoinEliteFight(world);
		return false;
	}

	/// <summary>
	/// <c>Flyer_BehaviourAttackThink</c> (<c>00422ca8</c>) — <c>attacking</c>'s think. It answers <b>finished</b> as soon as the
	/// target is crippled or destroyed, which zeroes the dwell and sends the aircraft back through
	/// the reassess onto whatever its group's order still says. Otherwise the leader flies the attack
	/// run and everyone else holds station on it.
	///
	/// <para>An aircraft in this state with nothing selected also answers finished. The original
	/// dereferences the null target here; there is no state in which it can legitimately be null,
	/// since the only way into <c>attacking</c> is a think that has just set one.</para>
	/// </summary>
	private bool AttackThink(SimWorld world) {
		if (Target is not { } target) {
			return true;
		}

		if (target.Destroyed || target is MechObject { Immobilised: true }) {
			return true;
		}

		var profile = Ai.FlyerDifficultyProfile.For(world);
		if (IsFlightLeader) {
			SearchSquadHercs(world);
		}

		if (IsFlightLeader && FightBackThreat is { } threat
				&& threat is MechObject or FlyerObject
				&& threat.Side != Side && !threat.Destroyed && !threat.Removed
				&& !threat.OutOfAction && !ReferenceEquals(target, threat)
				&& profile.FightBack) {
			Target = threat;
			EngageWithFlight(world);
			target = threat;
		} else if (IsFlightLeader
				&& ClosestSquadHercInCommitRange(world) is { } squadHerc
				&& !ReferenceEquals(target, squadHerc)
				&& !HoldsSquadHerc(world, target, profile)) {
			Target = squadHerc;
			EngageWithFlight(world);
			target = squadHerc;
		}

		if (IsFlightLeader) {
			AttackRun(world, target);
			if (profile.EliteCoordination) {
				PullNearbyCybrids(world, target);
			}
		} else if (profile.SplitPasses) {
			if (profile.WingmanMayPeel) {
				TryPeelWingman(world, target);
			}

			if (Target is { } own) {
				AttackRun(world, own);
			}
		} else {
			FormationStep(world);
		}

		return false;
	}

	/// <summary>
	/// <c>Flyer_EngageWithFlight</c> (<c>00422bf0</c>) — puts the whole flight onto the leader's target. Called from a sweep that
	/// has just found something: the leader enters <c>attacking</c> and then hands every surviving
	/// wingman the same target and the same state, so a flight commits as one.
	///
	/// <para>The original is recursive and the recursion terminates because only the leader takes the
	/// loop; a wingman reached from it does no more than change state.</para>
	/// </summary>
	private void EngageWithFlight(SimWorld world) {
		SetBehaviourState(FlyerBehaviourState.Attacking);
		FightBackThreat = null;

		if (!IsFlightLeader || Group is not { } group) {
			return;
		}

		bool split = Ai.FlyerDifficultyProfile.For(world).SplitPasses;
		for (int i = 0; i < group.Members.Count; i++) {
			if (group.Members[i] is not FlyerObject wingman
					|| ReferenceEquals(wingman, this) || wingman.Destroyed) {
				continue;
			}

			wingman.Target = Target;
			wingman.EngageWithFlight(world);
			if (split) {
				wingman._attackPhase = PhaseRunIn;
			}
		}

		if (split) {
			_attackPhase = PhaseExtend;
		}

		if (Ai.FlyerDifficultyProfile.For(world).EliteCoordination && Target is { } engaged) {
			PullNearbyCybrids(world, engaged);
		}
	}

	/// <summary>
	/// <c>Flyer_FollowStep</c> (<c>00422a50</c>) — the movement step the three non-combat thinks all open with: the flight
	/// leader flies the group's route, everybody else holds station on the leader.
	///
	/// <para>The original also zeroes <c>flyer+0x96</c> here, the radar mode — an aircraft's radar is
	/// held passive every tick it is not fighting. A flyer has no active-radar state in this engine
	/// (<see cref="SimObject.ScannerActive"/> is false for the class), so there is nothing to
	/// clear.</para>
	/// </summary>
	private void FollowStep(SimWorld world) {
		if (IsFlightLeader) {
			LeadRouteStep(world);
		} else {
			FormationStep(world);
		}
	}

	/// <summary>
	/// <c>Flyer_LeadRouteStep</c> (<c>004224c4</c>) — the flight leader's route step. It looks one waypoint past the cursor,
	/// advances when it is within <see cref="WaypointArrivalRange"/>, and flies at the one it
	/// settled on while holding <see cref="CruiseAltitude"/>.
	///
	/// <para><b>The last waypoint is never reached.</b> The advance only runs on the look-ahead
	/// waypoint, so once there is nothing past the cursor the flight steers at the final point
	/// forever — and, since the route cursor is the group's, that is also what ends a movement order.
	/// See docs/retail/simulation/ai-goals.md.</para>
	///
	/// <para>A group with no route at all leaves the original dereferencing a null waypoint. Here the
	/// aircraft flies straight and holds its altitude instead.</para>
	/// </summary>
	private void LeadRouteStep(SimWorld world) {
		int elevator;
		var group = Group;
		var ahead = group?.WaypointAt(group.RouteCursor + 1);
		var waypoint = ahead ?? group?.WaypointAt(group.RouteCursor);

		if (waypoint is not { } target) {
			elevator = PitchToAltitude(CruiseAltitude);
			_throttleCommand = 0;
			SteerAndFly(world, 0, elevator);
			return;
		}

		if (ahead != null && GroundDistanceTo(target) < WaypointArrivalRange) {
			group!.AdvanceRouteCursor();
		}

		elevator = PitchToAltitude(CruiseAltitude);

		short turn = (short)SimMath.Q16Multiply(
			(short)(Detection.HeadingToward(target, Position) - (short)Heading), RouteTurnGain);

		_throttleCommand = 0;
		SteerAndFly(world, turn, elevator);
	}

	/// <summary>
	/// <c>Flyer_FormationStep</c> (<c>00422598</c>) — a wingman's station-keeping. Its station is a point
	/// <see cref="StationLead"/> ahead of the leader along the leader's own heading, plus this
	/// aircraft's <c>FFORMS.DAT</c> offset rotated by that same heading — so the flight tracks a spot
	/// the leader is flying into rather than the leader itself.
	///
	/// <para>The overshoot case is worth reading twice: a wingman that is <i>ahead</i> of its station
	/// (the station bearing outside ±90°) while still lined up with the leader and inside
	/// <see cref="StationOvershootRange"/> has its steering command <b>mirrored</b> rather than
	/// reversed, so it eases back onto the station from in front instead of hauling round through a
	/// half turn.</para>
	///
	/// <para>Retail does not reproduce <c>Flyer_FormationThrottle</c> (<c>00422260</c>): that
	/// accumulator at <c>flyer+0x21c</c> is never handed to the flight model, so a retail Cybrid
	/// flyer cannot change its airspeed (docs/retail/simulation/ai-flyers.md, "A flyer cannot change
	/// speed"). With <see cref="Settings.Es2TweakSettingDefinitions.LandskimmerDifficultyTactics"/>
	/// on at Veteran or Elite, <see cref="FormationThrottle"/> writes a throttle axis the flight
	/// model does read. That path is HERCULAN's own.</para>
	/// </summary>
	private void FormationStep(SimWorld world) {
		if (Group?.Leader is not { } leader) {
			return;
		}

		var station = FormationStation(leader);
		int distance = station.ApproxDistanceTo(Position);
		short bearing = (short)(Detection.HeadingToward(station, Position) - (short)Heading);

		bool alignedWithLeader =
			(ushort)((short)Heading - (short)leader.Heading + 0x4000) < 0x8000;
		bool stationBehind = (ushort)(bearing + 0x4000) > 0x7fff;

		if (alignedWithLeader && stationBehind && distance < StationOvershootRange) {
			bearing = (short)(short.MinValue - bearing);
		}

		int elevator = PitchToAltitude(CruiseAltitude);
		_throttleCommand = FormationThrottle(world, distance, stationBehind);
		SteerAndFly(world, bearing, elevator);
	}

	/// <summary>
	/// Where this wingman should be — <c>Math_OffsetPointByBearing</c> onto the leader's position
	/// followed by the flyer's own vtable <c>+0x78</c> (<c>Flyer_ApplyFormationOffset</c>, <c>00421e98</c>), which is
	/// <c>Formation_RotateAndAddOffset</c> (<c>00411d64</c>) with an <c>FFORMS.DAT</c> slot. The
	/// rotation is by the <b>leader's</b> heading, not this aircraft's — the original looks the
	/// leader up out of the group rather than using the object it was handed — and the offset's Z
	/// goes on unrotated, which is what stacks a flight vertically.
	/// </summary>
	private Vec3i FormationStation(SimObject leader) =>
		FormationPostAround(
			SimTrig.OffsetPointByBearing(leader.Position, (short)leader.Heading, StationLead),
			leader.Heading);

	/// <summary>
	/// <c>Flyer_ApplyFormationOffset</c> (<c>00421e98</c>) applied to an anchor and a leader heading:
	/// the anchor itself for the flight leader or a formation with no slot for this aircraft,
	/// otherwise the <c>FFORMS.DAT</c> offset's X and Y rotated by that heading and its Z added
	/// unrotated. Station keeping anchors it ahead of the leader (<see cref="FormationStation"/>);
	/// a group arriving on foot anchors it on the arrival point (<see cref="MissionGroup.PlaceOnFoot"/>,
	/// docs/retail/simulation/mission-deployment.md, "Arrival").
	/// </summary>
	internal Vec3i FormationPostAround(Vec3i anchor, int heading) {
		if (FormationOffset is not { } offset) {
			return anchor;
		}

		short cos = BinaryAngle.Cos(heading);
		short sin = BinaryAngle.Sin(heading);

		return new Vec3i(
			anchor.X + (int)(((long)offset.X * cos - (long)offset.Y * sin + 0x2000) >> 14),
			anchor.Y + (int)(((long)offset.X * sin + (long)offset.Y * cos + 0x2000) >> 14),
			anchor.Z + offset.Z);
	}

	/// <summary>
	/// <c>Flyer_AttackRun</c> (<c>004226a0</c>) — the attack run, and the only place a Cybrid flyer shoots. It is a
	/// two-phase circuit rather than a pursuit: an aircraft <b>extends away</b> from its target until
	/// it has room to turn in, makes one pass, and breaks off again the moment the pass is over.
	/// Retail behavior:
	/// docs/retail/simulation/ai-flyers.md#the-attack-run--flyer_attackrun-004226a0.
	/// Regular and above use <see cref="FlyerDifficultyProfile"/> for the turn-in range, the run
	/// window and the firing gate. Veteran and Elite also refire sooner. This is HERCULAN's own
	/// path.
	///
	/// <list type="number">
	/// <item><b>Extending</b> (<see cref="_attackPhase"/> 0). The steering command is reversed — the
	/// aircraft flies <i>away</i> — and it holds <see cref="AttackApproachHeight"/> above the target.
	/// Past the profile turn-in range it turns in. Retail is 90000.</item>
	/// <item><b>Running in</b> (phase 1). Outside the profile attack-run range it is still just
	/// closing at the approach height; inside it, it aims its nose at the target itself. The run ends
	/// — back to extending — as soon as the target leaves the profile bearing window, the aircraft
	/// drops below the profile height floor, or it gets inside the profile breakoff range. Retail is
	/// ±45°, 3000 and 10000.</item>
	/// </list>
	///
	/// <para><b>The aim is led.</b> The target's position is offset along its own heading by the
	/// flight time of the shot, at the projectile's speed rather than the aircraft's once the run is
	/// close enough to shoot.</para>
	///
	/// <para><b>The first shot of a pass is a missile</b>, inside the profile missile range; every
	/// shot after it on that pass is a pair of gun rounds from the mirrored muzzle points. Retail
	/// fires along the nose. Regular and above point each shot at the led aim, which is
	/// HERCULAN's own.</para>
	///
	/// <para>Two retail tests are left out, each on a field no retail writer has been found for, which
	/// therefore stays at 0 (docs/retail/simulation/ai-flyers.md#open): the fire gate
	/// <c>|flyer+0x1f4| &lt; 10</c>, so it always passes, and the run-in's test of the base object's
	/// <c>+0xae</c>, so the run-in always aims at the target.</para>
	/// </summary>
	private void AttackRun(SimWorld world, SimObject target) {
		var aim = target.Position;
		var profile = Ai.FlyerDifficultyProfile.For(world);
		int range = profile.BetterLead
			? Position.ApproxDistanceTo(aim)
			: GroundDistanceTo(aim);
		short bearing = (short)(Detection.HeadingToward(aim, Position) - (short)Heading);

		short shotSpeed = TravelSpeed;
		short targetSpeed = target.TravelSpeed;

		if (_attackPhase == PhaseRunIn && range < profile.AttackRunRange && GunProjectile is { } gun) {
			shotSpeed = gun.Speed;
		}

		if (shotSpeed > 0 && targetSpeed != 0) {
			int capped = range > LeadRangeCap ? LeadRangeCap : range;
			short lead = (short)((short)(capped >> 3) * (targetSpeed << 3) / shotSpeed);
			aim = SimTrig.OffsetPointByBearing(aim, (short)target.Heading, lead);
			bearing = (short)(Detection.HeadingToward(aim, Position) - (short)Heading);
		}

		int elevator;

		if (_attackPhase == PhaseExtend) {
			bearing = (short)(bearing + short.MinValue);
			_missileFired = false;

			if (range > Detection.Scale(world, profile.AttackTurnInRange)) {
				_attackPhase = PhaseRunIn;
			}

			elevator = PitchToAltitude(target.Position.Z + AttackApproachHeight);
			_throttleCommand = profile.AllowThrottle ? ExtendThrottle : (short)0;
		} else if (range < profile.AttackRunRange) {
			elevator = PitchCommand((short)ElevationToward(aim));

			bool onTheRun = (ushort)(bearing + profile.RunBearingLimit) < profile.RunBearingLimit * 2
				&& Position.Z - target.Position.Z >= profile.RunHeightFloor
				&& range >= profile.RunBreakoffRange;

			if (!onTheRun) {
				_attackPhase = PhaseExtend;
			}

			_throttleCommand = profile.AllowThrottle ? RunInThrottle : (short)0;
		} else {
			elevator = PitchToAltitude(target.Position.Z + AttackApproachHeight);
			_throttleCommand = profile.AllowThrottle ? ExtendThrottle : (short)0;
		}

		if (_attackPhase != PhaseExtend && range < profile.AttackRunRange
				&& (ushort)(bearing + profile.FiringError) < profile.FiringError * 2
				&& (ushort)(ElevationToward(aim) - Pitch + profile.FiringError) < profile.FiringError * 2
				&& SimClock.CountdownTimerTick(ref _refireTimer) == 0) {
			Shoot(world, range, profile, aim);
			_refireTimer = profile.RefireDelay;
		}

		SteerAndFly(world, bearing, elevator);
	}

	/// <summary>
	/// One trigger pull: the missile if this pass still has it and the target is inside
	/// the profile missile range, otherwise a pair of gun rounds off the two mirrored muzzles.
	/// Regular and above also fire the guns on that same pull, so a missile pass still shows fire
	/// before the run breaks off, and they point each shot at <paramref name="aimPoint"/>.
	/// Retail fires the missile alone, along the nose.
	/// </summary>
	/// <param name="world">The world the shots are spawned into.</param>
	/// <param name="range">Range to the target, which gates the missile.</param>
	/// <param name="profile">The difficulty profile for this shot.</param>
	/// <param name="aimPoint">The led point Regular and above aim at.</param>
	private void Shoot(SimWorld world, int range, FlyerDifficultyProfile profile, Vec3i aimPoint) {
		var frame = Rotation();
		var nose = ((short)Pitch, (short)Roll, (short)Heading);
		var right = frame.TransformPoint(Muzzle.X, Muzzle.Y, Muzzle.Z);
		var left = frame.TransformPoint(-Muzzle.X, Muzzle.Y, Muzzle.Z);

		if (!_missileFired && range < profile.MissileRange && MissileProjectile is { } missile) {
			world.FireRocket(missile, right, ShotAim(profile.AimedShots, aimPoint, right, nose),
				ChassisSpeed, this);
			_missileFired = true;
			if (!profile.GunsWithMissile) {
				return;
			}
		}

		if (GunProjectile is not { } gun) {
			return;
		}

		world.FireBullet(gun, right, ShotAim(profile.AimedShots, aimPoint, right, nose),
			TravelSpeed, 0, this);
		world.FireBullet(gun, left, ShotAim(profile.AimedShots, aimPoint, left, nose),
			TravelSpeed, 0, this);
	}

	/// <summary>
	/// The euler triple a Regular-or-better shot flies: from the muzzle to the led aim. Retail
	/// keeps the aircraft's own nose.
	/// </summary>
	/// <param name="aimed">Whether this shot is pointed at <paramref name="aimPoint"/>.</param>
	/// <param name="aimPoint">The led point to fly at.</param>
	/// <param name="muzzle">The world muzzle the shot leaves from.</param>
	/// <param name="nose">The aircraft's own pitch, roll and heading.</param>
	private static (short X, short Y, short Z) ShotAim(bool aimed, Vec3i aimPoint, Vec3i muzzle,
			(short X, short Y, short Z) nose) =>
		aimed ? SimTrig.EulerToward(aimPoint, muzzle) : nose;

	/// <summary>
	/// <c>Math_ElevationAngle</c> (<c>00492850</c>) — the elevation angle from this aircraft to a point, against the
	/// simulation's own sqrt-free ground distance.
	/// </summary>
	private int ElevationToward(Vec3i point) =>
		SimTrig.Atan2Guarded(point.Z - Position.Z, GroundDistanceTo(point));


	/// <summary>
	/// Whether this aircraft is its group's first member, which is the whole of what the flyer AI
	/// means by a leader: the leader decides and everyone else keeps station.
	/// </summary>
	private bool IsFlightLeader => ReferenceEquals(this, Group?.Leader);

	/// <summary><c>flyer+0x1fe</c> is 0 while the aircraft is extending away from its target.</summary>
	private const short PhaseExtend = 0;

	/// <summary>And 1 while it is running in.</summary>
	private const short PhaseRunIn = 1;

	// flyer+0x1fe, +0x5a, +0x5b and +0x21f. The sweep timer and the missile flag share a word in the
	// original, which writes the flag two bytes wide over the timer's own low byte; they are separate
	// here because no state runs both and SetBehaviourState zeroes both.
	private short _attackPhase;
	private bool _missileFired;
	private short _targetSweepTimer;
	private short _refireTimer;
	private short _throttleCommand;

	/// <summary>Throttle axis while a Veteran-or-better aircraft is extending away.</summary>
	private const short ExtendThrottle = 0x80;

	/// <summary>Throttle axis while a Veteran-or-better aircraft is running in.</summary>
	private const short RunInThrottle = 0x40;

	/// <summary>Throttle axis while a wingman is catching its station.</summary>
	private const short CatchUpThrottle = 0x60;

	/// <summary>Throttle axis while a wingman is ahead of its station.</summary>
	private const short EaseBackThrottle = -0x40;

	/// <summary>
	/// This aircraft's unrotated <c>FFORMS.DAT</c> station offset, or null for the flight leader and
	/// for a formation that names no slot for it. Resolved at mission load and applied to the
	/// leader's live position every tick by <see cref="FormationStation"/>.
	/// </summary>
	public Vec3i? FormationOffset { get; set; }

	/// <summary>The <c>PROJ.DAT</c> record the guns fire — see <see cref="GunProjectileIndex"/>.</summary>
	public ProjectileData.Projectile? GunProjectile { get; init; }

	/// <summary>The one the launcher fires — see <see cref="MissileSubtype"/>.</summary>
	public ProjectileData.Projectile? MissileProjectile { get; init; }

	/// <summary>The attack-run phase, for tests of Veteran split passes.</summary>
	internal short AttackPhase => _attackPhase;

	/// <summary>
	/// Regular and above look for player-squad HERCs inside
	/// <see cref="FlyerDifficultyProfile.SquadSearchRange"/> with a clear line of sight, and share
	/// each find with the rest of the Cybrid side. Retail flyers wait for the ordinary sensor
	/// model. This is HERCULAN's own path.
	/// </summary>
	private void SearchSquadHercs(SimWorld world) {
		var profile = FlyerDifficultyProfile.For(world);
		if (profile.SquadSearchRange <= 0 || world.PlayerMech?.Group is not { } squad) {
			return;
		}

		for (int i = 0; i < squad.Members.Count; i++) {
			if (squad.Members[i] is not MechObject herc
					|| herc.Destroyed || herc.Removed || herc.AwaitingDeployment
					|| herc.Side == Side) {
				continue;
			}

			if (Position.ApproxDistanceTo(herc.Position) > Detection.Scale(world, profile.SquadSearchRange)
					|| !Detection.LineOfSight(world, this, herc)) {
				continue;
			}

			Detection.ShareContact(world, this, herc);
		}
	}

	/// <summary>
	/// The closest known HERC in the player's squad inside
	/// <see cref="FlyerDifficultyProfile.SquadCommitRange"/>. Regular and above take this over the
	/// mission's named target, so a flight ordered onto a base still breaks onto the squad.
	/// Null when the tweak is off or the mission is Rookie.
	/// </summary>
	private MechObject? ClosestSquadHercInCommitRange(SimWorld world) {
		var profile = FlyerDifficultyProfile.For(world);
		if (!profile.FightBack || profile.SquadCommitRange <= 0
				|| world.PlayerMech?.Group is not { } squad) {
			return null;
		}

		MechObject? best = null;
		int bestRange = Detection.Scale(world, profile.SquadCommitRange);
		for (int i = 0; i < squad.Members.Count; i++) {
			if (squad.Members[i] is not MechObject herc
					|| !AiTargeting.IsTargetable(world, this, herc, TargetFilter.RejectOwnClass)) {
				continue;
			}

			int range = Position.ApproxDistanceTo(herc.Position);
			if (range <= bestRange) {
				best = herc;
				bestRange = range;
			}
		}

		return best;
	}

	/// <summary>
	/// Whether the current attack should stay on <paramref name="target"/>. A Regular-or-better
	/// lock holds a living squad HERC through a missed pass; otherwise the HERC has to still be
	/// inside commit range.
	/// </summary>
	private bool HoldsSquadHerc(SimWorld world, SimObject target, FlyerDifficultyProfile profile) =>
		target is MechObject herc
			&& world.PlayerMech?.Group is { } squad
			&& ReferenceEquals(herc.Group, squad)
			&& !herc.Destroyed && !herc.Removed
			&& (profile.HoldSquadLock
				|| Position.ApproxDistanceTo(herc.Position) <= Detection.Scale(world, profile.SquadCommitRange));

	/// <summary>
	/// A Regular-or-better fight-back pick: the last attacker, or the closest known human machine
	/// inside <see cref="FlyerDifficultyProfile.FightBackRange"/>. Structures are not fight-back
	/// targets: a search-destroy flight that has not yet seen its named machine would otherwise
	/// lock onto the first building it flew over. Null when the tweak is off or the mission is
	/// Rookie.
	/// </summary>
	private SimObject? DifficultyFightBackTarget(SimWorld world) {
		var profile = FlyerDifficultyProfile.For(world);
		if (!profile.FightBack) {
			return null;
		}

		if (FightBackThreat is { } threat
				&& threat is MechObject or FlyerObject
				&& threat.Side != Side && !threat.Destroyed && !threat.Removed
				&& !threat.OutOfAction) {
			return threat;
		}

		SimObject? best = null;
		int bestRange = Detection.Scale(world, profile.FightBackRange);
		var objects = world.Objects;
		for (int i = 0; i < objects.Count; i++) {
			var candidate = objects[i];
			if (candidate is not (MechObject or FlyerObject)
					|| candidate.Side != MissionSide.Human
					|| !AiTargeting.IsTargetable(world, this, candidate, TargetFilter.RejectOwnClass)) {
				continue;
			}

			int range = Position.ApproxDistanceTo(candidate.Position);
			if (range <= bestRange) {
				best = candidate;
				bestRange = range;
			}
		}

		return best;
	}

	/// <summary>
	/// Whether the current order still names something that can fight. Hunt-after waits until this
	/// is false.
	/// </summary>
	private bool HasLivingOrderTarget() {
		if (Group is not { } group) {
			return false;
		}

		if (group.CurrentOrder?.SubjectKind == MissionOrderSubject.Group
				&& group.OrderSubjectGroup is { } subject) {
			for (int i = 0; i < subject.Members.Count; i++) {
				var member = subject.Members[i];
				if (!member.Destroyed && !member.OutOfAction && !member.Removed) {
					return true;
				}
			}

			return false;
		}

		return group.OrderTarget is { Destroyed: false, OutOfAction: false, Removed: false };
	}

	/// <summary>
	/// An Elite flight that has nothing of its own joins a nearby Cybrid flight that is already
	/// attacking.
	/// </summary>
	private void TryJoinEliteFight(SimWorld world) {
		if (!FlyerDifficultyProfile.For(world).EliteCoordination || !IsFlightLeader) {
			return;
		}

		SimObject? quarry = null;
		int best = Detection.Scale(world, FlyerDifficultyProfile.CoordinationRange);
		var objects = world.Objects;
		for (int i = 0; i < objects.Count; i++) {
			if (objects[i] is not FlyerObject other
					|| ReferenceEquals(other, this)
					|| other.Side != MissionSide.Cybrid
					|| other.Destroyed
					|| ReferenceEquals(other.Group, Group)
					|| other.Behaviour.State != FlyerBehaviourState.Attacking
					|| other.Target is not { Destroyed: false, OutOfAction: false } held) {
				continue;
			}

			int range = Position.ApproxDistanceTo(other.Position);
			if (range <= best) {
				quarry = held;
				best = range;
			}
		}

		if (quarry != null) {
			Target = quarry;
			EngageWithFlight(world);
		}
	}

	/// <summary>
	/// Elite coordination: nearby Cybrid flyer groups and Cybrid HERCs join this flight's fight.
	/// Sleeping aircraft and machines, the player, and the player's squad are left alone.
	/// </summary>
	private void PullNearbyCybrids(SimWorld world, SimObject target) {
		var objects = world.Objects;
		for (int i = 0; i < objects.Count; i++) {
			var candidate = objects[i];
			if (candidate.Destroyed || candidate.Removed
					|| Position.ApproxDistanceTo(candidate.Position)
						> Detection.Scale(world, FlyerDifficultyProfile.CoordinationRange)) {
				continue;
			}

			if (candidate is FlyerObject other) {
				if (other.Side != MissionSide.Cybrid
						|| ReferenceEquals(other.Group, Group)
						|| other.Group is { LedByPlayer: true }
						|| other.Behaviour.State == FlyerBehaviourState.Sleeping
						|| other.Behaviour.State == FlyerBehaviourState.Dead) {
					continue;
				}

				if (other.Group?.Leader is not FlyerObject leader
						|| leader.Destroyed
						|| leader.Behaviour.State == FlyerBehaviourState.Sleeping
						|| leader.Behaviour.State == FlyerBehaviourState.Dead
						|| (ReferenceEquals(leader.Target, target)
							&& leader.Behaviour.State == FlyerBehaviourState.Attacking)) {
					continue;
				}

				leader.Disarmed = false;
				leader.Target = target;
				leader.EngageWithFlight(world);
				continue;
			}

			if (candidate is MechObject mech) {
				mech.JoinFlyerFight(world, target);
			}
		}
	}

	/// <summary>
	/// A Veteran-or-better wingman leaves formation for a known human inside fight-back range, or
	/// for whoever just shot it.
	/// </summary>
	private void TryPeelWingman(SimWorld world, SimObject current) {
		if (FightBackThreat is { } threat
				&& threat is MechObject or FlyerObject
				&& threat.Side != Side && !threat.Destroyed && !threat.OutOfAction) {
			Target = threat;
			FightBackThreat = null;
			return;
		}

		SearchSquadHercs(world);
		if (ClosestSquadHercInCommitRange(world) is { } squadHerc
				&& !ReferenceEquals(current, squadHerc)) {
			Target = squadHerc;
			return;
		}

		int currentRange = Position.ApproxDistanceTo(current.Position);
		SimObject? peel = null;
		int best = Detection.Scale(world, FlyerDifficultyProfile.RegularFightBackRange);
		var objects = world.Objects;
		for (int i = 0; i < objects.Count; i++) {
			var candidate = objects[i];
			if (ReferenceEquals(candidate, current)
					|| candidate is not (MechObject or FlyerObject)
					|| candidate.Side != MissionSide.Human
					|| !AiTargeting.IsTargetable(world, this, candidate, TargetFilter.RejectOwnClass)) {
				continue;
			}

			int range = Position.ApproxDistanceTo(candidate.Position);
			if (range <= best && range < currentRange) {
				peel = candidate;
				best = range;
			}
		}

		if (peel != null) {
			Target = peel;
		}
	}

	/// <summary>
	/// Station-keeping throttle for a Veteran-or-better wingman. Retail leaves the axis at 0.
	/// </summary>
	private static short FormationThrottle(SimWorld world, int distance, bool stationBehind) {
		if (!FlyerDifficultyProfile.For(world).AllowThrottle) {
			return 0;
		}

		if (stationBehind || distance > StationOvershootRange) {
			return CatchUpThrottle;
		}

		return distance < StationOvershootRange / 2 ? EaseBackThrottle : (short)0;
	}
}
