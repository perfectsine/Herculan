namespace Herculan.Es2.Sim;

/// <summary>
/// Distributes the original 25 Hz simulation's per-second Q8 budget across a faster live tick.
/// Retail DBSIM ran at a 40 ms cap with <see cref="SimClock.VanillaTickDelta"/> 81, so one second
/// is 2,025 Q8 units. A 60 Hz tick cannot use a constant 34: that would be 2,040 units a second.
/// Successive floor keeps the yearly total exact by mixing 33 and 34.
///
/// <para>This is HERCULAN's own clock, not a DBSIM function. Retail never ran a
/// <c>SimTickDelta</c> below 64.</para>
/// </summary>
public static class SimCadence {
	/// <summary>The original live rate, kept as the reference for per-tick constants and tapes.</summary>
	public const int LegacyHz = 25;

	/// <summary>The live simulation rate.</summary>
	public const int LiveHz = 60;

	/// <summary>Q8 units in one nominal second at the vanilla 25 Hz / 81 tick: <c>81 * 25</c>.</summary>
	public const int UnitsPerSecond = SimClock.VanillaTickDelta * LegacyHz;

	/// <summary>
	/// The Q8 delta for live step <paramref name="zeroBasedStep"/> at <paramref name="hz"/>.
	/// At 25 Hz this is always 81. At 60 Hz it is 33 or 34.
	/// </summary>
	/// <param name="zeroBasedStep">The world's <see cref="SimWorld.TickCount"/> before the tick runs.</param>
	/// <param name="hz">The live rate. Defaults to <see cref="LiveHz"/>.</param>
	public static short Delta(long zeroBasedStep, int hz = LiveHz) =>
		Budget(SimClock.VanillaTickDelta, zeroBasedStep, hz);

	/// <summary>
	/// This step's share of a constant the original applied once per 25 Hz tick.
	/// The shares of one second sum to <c>legacyPerTick * 25</c>.
	/// </summary>
	/// <param name="legacyPerTick">The 25 Hz step, non-negative.</param>
	/// <param name="zeroBasedStep">The world's tick index before this step.</param>
	/// <param name="hz">The live rate.</param>
	public static short Budget(short legacyPerTick, long zeroBasedStep, int hz = LiveHz) =>
		(short)Budget((int)legacyPerTick, zeroBasedStep, hz);

	/// <summary>
	/// This step's share of a 25 Hz integer that may exceed a <c>short</c>, such as a SKIMMER's
	/// world-velocity component.
	/// </summary>
	/// <param name="legacyPerTick">The 25 Hz step, non-negative.</param>
	/// <param name="zeroBasedStep">The world's tick index before this step.</param>
	/// <param name="hz">The live rate.</param>
	public static int Budget(int legacyPerTick, long zeroBasedStep, int hz = LiveHz) {
		ArgumentOutOfRangeException.ThrowIfNegative(zeroBasedStep);
		if (legacyPerTick <= 0) {
			return legacyPerTick;
		}

		if (hz == LegacyHz) {
			return legacyPerTick;
		}

		long phase = zeroBasedStep % hz;
		long units = (long)legacyPerTick * LegacyHz;
		return (int)(((phase + 1) * units / hz) - (phase * units / hz));
	}

	/// <summary>
	/// Signed form of <see cref="Budget(short, long, int)"/>, for a step that may reverse.
	/// </summary>
	public static short BudgetSigned(short legacyPerTick, long zeroBasedStep, int hz = LiveHz) =>
		(short)BudgetSigned((int)legacyPerTick, zeroBasedStep, hz);

	/// <summary>Signed form of <see cref="Budget(int, long, int)"/>.</summary>
	/// <param name="legacyPerTick">The 25 Hz step.</param>
	/// <param name="zeroBasedStep">The world's tick index before this step.</param>
	/// <param name="hz">The live rate.</param>
	public static int BudgetSigned(int legacyPerTick, long zeroBasedStep, int hz = LiveHz) {
		if (legacyPerTick >= 0) {
			return Budget(legacyPerTick, zeroBasedStep, hz);
		}

		return -Budget(-legacyPerTick, zeroBasedStep, hz);
	}

	/// <summary>
	/// Advances a 25 Hz pulse running inside a faster tick. Returns true on the steps that should
	/// run a once-per-legacy-tick action (ELF fire, muzzle flash, missile-tower launch).
	/// </summary>
	/// <param name="phase">The pulse accumulator, started at 0.</param>
	/// <param name="simulationHz">The live rate, at least <see cref="LegacyHz"/>.</param>
	public static bool AdvanceLegacyPhase(ref int phase, int simulationHz) {
		phase += LegacyHz;
		if (phase < simulationHz) {
			return false;
		}

		phase -= simulationHz;
		return true;
	}

	/// <summary>
	/// Rocket age in original 25 Hz ticks after <paramref name="flightSteps"/> live steps, and
	/// whether that age has passed <paramref name="lifetime25"/>. Preserves the original strict
	/// <c>Lifetime &lt; age</c> boundary.
	/// </summary>
	public static bool AdvanceRocketAge(int flightSteps, int lifetime25, int hz, out short age25) {
		int ageUnits = flightSteps * LegacyHz;
		age25 = (short)(ageUnits / hz);
		return ageUnits > lifetime25 * hz;
	}
}
