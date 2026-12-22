using Herculan.Engine.Numerics;

namespace Herculan.Es2.Sim;

/// <summary>
/// ES2's simulation clock: the tick length DBSIM measures once a frame and the helpers that scale by it
/// (docs/retail/simulation/dbsim-physics-notes.md, "Fixed-point math toolkit" and "Timer units"). The pure fixed-point
/// arithmetic they build on is <see cref="SimMath"/>'s; ES1's clock is its own (<c>Es1SimClock</c>).
///
/// <para>It is static because DBSIM's is one global, <c>SimTickDelta</c>, which the simulation's code reads from
/// anywhere; the game's simulation loop owns its value.</para>
/// </summary>
public static class SimClock {
	/// <summary>
	/// The global simulation timestep — DBSIM's <c>SimTickDelta</c> (<c>004d3be8</c>), read by
	/// <see cref="IntegrateRateOverTick"/> and <see cref="CountdownTimerTick"/>. In DBSIM this is
	/// refreshed once per frame from a hardware timer by the per-frame sim tick
	/// (<c>Sim_MainTick</c>, <c>0045f464</c>); here the game's simulation loop owns it the same way.
	///
	/// Everything scaled by it is a "per this tick" quantity, not "per second" — which is what
	/// makes DBSIM a discrete fixed/semi-fixed timestep sim rather than a continuous-time
	/// integrator.
	///
	/// <para><b>It is Q8 where 1.0 = 125 ms</b>, not a count of milliseconds:
	/// <c>Time_BeginSimTick</c> (<c>004677bc</c>) waits out its 40 ms frame cap and then writes
	/// <c>clamp((elapsedMs &lt;&lt; 8) / 125, 0x40, 0x1c2)</c>, which is
	/// <see cref="VanillaTickDelta"/>'s 81 on hardware that keeps up. That makes the unit of every
	/// countdown in the simulation 125/256 ms ≈ 0.49 ms — so a timer reload of 10000 is about 4.9
	/// seconds of wall clock, and a rate is "per 125 ms".</para>
	/// </summary>
	public static short TickDelta { get; set; }

	/// <summary>
	/// The live rate this process is ticking at. 60 for live play; 25 while a tape or a test-only
	/// 25 Hz driver is running a recorded or vanilla delta. This is HERCULAN's own.
	/// </summary>
	public static int Hz { get; private set; } = SimCadence.LiveHz;

	/// <summary>The zero-based live step <see cref="Budget"/> and <see cref="SimCadence.Delta"/> read.</summary>
	public static long StepIndex { get; private set; }

	/// <summary>
	/// Whether this tick should run a once-per-25 Hz action: ELF fire, muzzle-flash cells, ELF
	/// spin-up, missile-tower launch rolls, squad-comm frames. True on every tick of a 25 Hz driver
	/// or a tape; mixed true/false at 60 Hz so those actions still fire 25 times a second.
	/// </summary>
	public static bool LegacyPulse { get; private set; } = true;

	/// <summary>
	/// Whether Q8 integration and animation advance keep a fractional remainder. On for the live
	/// 60 Hz tick so small rates are not starved by truncation; off for tapes and the 25 Hz test
	/// driver, which keep retail truncation.
	/// </summary>
	public static bool CarryRemainders { get; private set; } = true;

	private static int _legacyPhase;

	/// <summary>Publishes a live 60 Hz step: mixed 33/34 delta, budget index, and the 25 Hz pulse.</summary>
	/// <param name="tickCount">The world's <see cref="SimWorld.TickCount"/> before the tick runs.</param>
	public static void BeginLiveStep(long tickCount) {
		if (tickCount == 0) {
			ResetLegacyPhase();
		}

		Hz = SimCadence.LiveHz;
		StepIndex = tickCount;
		TickDelta = SimCadence.Delta(tickCount);
		CarryRemainders = true;
		LegacyPulse = SimCadence.AdvanceLegacyPhase(ref _legacyPhase, Hz);
		PerTickStepsScaled = true;
	}

	/// <summary>
	/// Publishes a tape or 25 Hz test step. Per-tick constants stay raw when
	/// <see cref="PerTickStepsScaled"/> is false; the 25 Hz pulse fires every step.
	/// </summary>
	/// <param name="tickDelta">The recorded or vanilla <c>SimTickDelta</c>.</param>
	public static void BeginExternalStep(short tickDelta) {
		Hz = SimCadence.LegacyHz;
		StepIndex = 0;
		TickDelta = tickDelta;
		CarryRemainders = false;
		LegacyPulse = true;
	}

	/// <summary>Resets the 25 Hz pulse so a new world or a tape hand-over starts in phase.</summary>
	public static void ResetLegacyPhase() => _legacyPhase = 0;

	/// <summary>
	/// Joiner torso prediction: use the live 60 Hz clock without advancing the world's pulse.
	/// </summary>
	public static void HzForPresentation() {
		Hz = SimCadence.LiveHz;
		CarryRemainders = true;
		PerTickStepsScaled = true;
	}

	/// <summary>
	/// <c>Math_IntegrateRateOverTick</c> (<c>00467820</c>) — "apply a per-unit-time rate as this
	/// tick's delta": <c>Q8Multiply(TickDelta, rate)</c>, clamped to signed 16-bit range. Called on
	/// velocity- and acceleration-like fields to get a position or speed delta.
	/// </summary>
	public static int IntegrateRateOverTick(short rate) {
		int value = SimMath.Q8Multiply(TickDelta, rate);
		return ClampIntegrate(value);
	}

	/// <summary>
	/// <see cref="IntegrateRateOverTick(short)"/> with a per-field remainder, so a small rate at
	/// 60 Hz still delivers the same units a second as 25 Hz, including that rate's truncation.
	/// When <see cref="CarryRemainders"/> is false this is the retail truncated multiply and the
	/// remainder is left alone.
	/// </summary>
	/// <param name="rate">The per-125 ms rate.</param>
	/// <param name="remainder">The leftover Q8 time this field has not yet spent toward a vanilla tick.</param>
	public static int IntegrateRateOverTick(short rate, ref int remainder) {
		if (!CarryRemainders) {
			return IntegrateRateOverTick(rate);
		}

		// Spend live deltas in vanilla 81-unit buckets so a second matches 25 Hz truncation
		// (rate 20 yields 6 per vanilla tick, 150 a second) rather than the untruncated 158.
		remainder += TickDelta;
		int total = 0;
		while (remainder >= VanillaTickDelta) {
			remainder -= VanillaTickDelta;
			total += ClampIntegrate(SimMath.Q8Multiply(VanillaTickDelta, rate));
		}

		return ClampIntegrate(total);
	}

	private static int ClampIntegrate(int value) {
		if (value < -0x7fff) {
			return -0x7fff;
		}
		if (value > 0x7fff) {
			return 0x7fff;
		}
		return value;
	}

	/// <summary>
	/// The <see cref="TickDelta"/> the original produces on hardware fast enough to hit its own
	/// 40 ms frame cap: <c>40 * 256 / 125</c>. It is the reference point
	/// <see cref="Budget"/> measures against, and the delta a 25 Hz test driver or a vanilla tape
	/// still uses.
	/// </summary>
	public const short VanillaTickDelta = 81;

	/// <summary>
	/// Whether <see cref="Budget"/> rescales at all. On by default. A replayed tape turns it
	/// off: its ticks run at the recording machine's own deltas, and matching the recording means
	/// applying each step once per frame whatever that frame's length, as the original did.
	/// </summary>
	public static bool PerTickStepsScaled { get; set; } = true;

	/// <summary>
	/// This tick's share of a constant the original applied once per 25 Hz tick.
	/// <b>An engine invention, not a DBSIM function.</b>
	///
	/// <para>DBSIM feeds a handful of constants — the locomotion accel/decel pair, notably —
	/// straight into <see cref="SimMath.RateLimitedMoveToward"/> without routing them through
	/// <see cref="IntegrateRateOverTick"/>, so their ramps take a fixed number of <i>ticks</i>
	/// rather than a fixed amount of <i>time</i>. Live 60 Hz play distributes those constants with
	/// <see cref="SimCadence.Budget"/> so a second still sums to the 25 Hz total. Off while
	/// <see cref="PerTickStepsScaled"/> is false, and a no-op at 25 Hz.</para>
	/// </summary>
	/// <param name="step">The 25 Hz step, non-negative.</param>
	public static short Budget(short step) {
		if (step <= 0 || !PerTickStepsScaled) {
			return step;
		}

		return SimCadence.Budget(step, StepIndex, Hz);
	}

	/// <summary>Signed form of <see cref="Budget"/>, for a step that may reverse.</summary>
	/// <param name="step">The 25 Hz step.</param>
	public static short BudgetSigned(short step) {
		if (step == 0 || !PerTickStepsScaled) {
			return step;
		}

		return SimCadence.BudgetSigned(step, StepIndex, Hz);
	}

	/// <summary>
	/// Signed share of a 25 Hz world-unit step that may exceed a <c>short</c>.
	/// </summary>
	/// <param name="step">The 25 Hz step.</param>
	/// <returns>This tick's share of <paramref name="step"/>.</returns>
	public static int BudgetSigned(int step) {
		if (step == 0 || !PerTickStepsScaled) {
			return step;
		}

		return SimCadence.BudgetSigned(step, StepIndex, Hz);
	}

	/// <summary>
	/// Converts a constant the original applied as a raw per-tick step into this tick's equivalent.
	/// Live 60 Hz play uses <see cref="Budget"/>; kept so existing call sites keep compiling.
	/// </summary>
	public static short ScalePerTickStep(short step) => Budget(step);

	/// <summary>
	/// <c>Math_CountdownTimerTick</c> (<c>00467944</c>) — decrements a timer by one tick, clamped
	/// at 0, returning the new value. DBSIM takes a pointer into a struct (the timer lives at a
	/// +1 byte offset inside its owner); the engine passes the field by reference instead, which
	/// is the same operation without the unaligned-pointer arithmetic.
	/// The owning record is 3 bytes and the meaning of its leading byte is still open — see
	/// <c>docs/retail/simulation/dbsim-physics-notes.md</c>.
	///
	/// <para><b>These counters are not in milliseconds.</b> What is subtracted is
	/// <see cref="TickDelta"/>, which is Q8 with 1.0 = 125 ms, so one count is 125/256 ms ≈ 0.49 ms
	/// and a reload of 10000 expires in about 4.9 seconds — not ten. Every constant handed to this
	/// function or to <see cref="TimerCountDown"/> is in that unit, and reading one as milliseconds
	/// overstates it by a factor of about two. See <see cref="TickDelta"/>.</para>
	/// </summary>
	public static short CountdownTimerTick(ref short timer) {
		timer = (short)(timer - TickDelta);
		if (timer < 0) {
			timer = 0;
		}
		return timer;
	}

	/// <summary>
	/// <c>Timer_CountDown</c> (<c>004679a4</c>) — the 32-bit sibling of
	/// <see cref="CountdownTimerTick"/>, for the countdowns that hold values a <c>short</c> cannot:
	/// the AI's behaviour dwell runs to 50000 counts and its friendly-fire cooldown to 40000. DBSIM is
	/// handed a pointer one byte before the value and steps the int that follows it, which is the
	/// same operation without the unaligned-pointer arithmetic.
	/// </summary>
	public static int TimerCountDown(ref int timer) {
		timer -= TickDelta;
		if (timer < 0) {
			timer = 0;
		}
		return timer;
	}
}
