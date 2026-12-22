using Herculan.Engine.Numerics;
using Herculan.Es2.Sim;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// Covers <see cref="SimClock.Budget"/>, the live replacement for the old per-tick scale: a 25 Hz
/// constant is distributed across the 60 Hz tick so a second still sums to the original total.
///
/// <para>These tests write <see cref="SimClock"/> statics, which <see cref="SimWorld.Tick"/> also
/// writes — hence the shared collection with the other tests that run a world, so they never
/// interleave.</para>
/// </summary>
[Collection(SimTimestepCollection.Name)]
public class SimMathTests {
	[Fact]
	public void BudgetIsExactAtTheVanillaRate() {
		SimClock.BeginExternalStep(SimClock.VanillaTickDelta);
		SimClock.PerTickStepsScaled = true;
		Assert.Equal(3000, SimClock.ScalePerTickStep(3000));
		Assert.Equal(3000, SimClock.Budget(3000));
	}

	[Fact]
	public void BudgetDistributesALiveSecond() {
		int sum = 0;
		SimClock.PerTickStepsScaled = true;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			SimClock.BeginLiveStep(step);
			sum += SimClock.Budget(5);
		}

		Assert.Equal(5 * SimCadence.LegacyHz, sum);
	}

	[Fact]
	public void BudgetLeavesNonPositiveStepsAlone() {
		SimClock.BeginLiveStep(0);
		Assert.Equal(0, SimClock.ScalePerTickStep(0));
		Assert.Equal(0, SimClock.Budget(0));
	}

	[Fact]
	public void BudgetIsOffWhenPerTickStepsAreUnscaled() {
		SimClock.BeginLiveStep(0);
		SimClock.PerTickStepsScaled = false;
		try {
			Assert.Equal(5, SimClock.Budget(5));
		} finally {
			SimClock.PerTickStepsScaled = true;
		}
	}

	/// <summary>
	/// ES1's rounded Q14 multiply, hand-worked from its disassembly (<c>ES1DBSIM 0005e838</c>). Catches the
	/// overflow branch dropped for a plain <c>+ 0x2000</c>: 0x10000000 × 16 is 2³², which overflows, so it
	/// gains 0xffffdfff and shifts to 524287 where a rounding would give 262144.
	/// </summary>
	[Theory]
	[InlineData(0x10000000, 16, 524287)]
	[InlineData(3, 0x2000, 2)] // 1.5 rounds up.
	[InlineData(-3, 0x2000, -1)] // −1.5 rounds up too: the half is added, not taken toward zero.
	public void Q14MultiplyRoundedFollowsEs1sAdd(int a, short b, int expected) {
		Assert.Equal(expected, SimMath.Q14MultiplyRounded(a, b));
	}

	/// <summary>
	/// ES1's rounded Q8 and Q10 multiplies, hand-worked: 0x10000000 × 16 is 2³² and 0x10000000 × 64 is 2³⁴, which
	/// overflow, so they gain <c>0xffffff7f</c> and <c>0xfffffdff</c> before the shift. Catches either left on a plain
	/// half-unit add (as the Q10 multiply was), or the complement sign-extended rather than added unsigned (which gives
	/// the rounding's 2²⁴ less one).
	/// </summary>
	[Fact]
	public void Q8AndQ10MultiplyRoundedAddTheComplementUnsignedOnOverflow() {
		Assert.Equal(0x1ffffff, SimMath.Q8MultiplyRounded(0x10000000, 16));
		Assert.Equal(0x13fffff, SimMath.Q10MultiplyRounded(0x10000000, 64));
		Assert.Equal(2, SimMath.Q10MultiplyRounded(3, 0x200)); // 1.5 rounds up.
	}

	/// <summary>
	/// ES1's rounded Q16 divide, hand-worked: the magnitudes are divided and rounded half away from zero, then the
	/// sign restored. Catches a truncating divide (−43690 for 2 / −3), and a signed rounding such as
	/// <c>((a &lt;&lt; 16) + b / 2) / b</c>, which takes −0.5 to 0.
	/// </summary>
	[Theory]
	[InlineData(1, 3, 21845)] // 0.333 rounds down: the remainder 1 is under 2, three halved and rounded up.
	[InlineData(2, 3, 43691)]
	[InlineData(2, -3, -43691)]
	[InlineData(-2, -3, 43691)]
	[InlineData(-1, 0x20000, -1)] // −0.5
	public void Q16DivideRoundedRoundsTheMagnitude(int a, int b, int expected) {
		Assert.Equal(expected, SimMath.Q16DivideRounded(a, b));
	}
}

/// <summary>
/// Serializes every test class that reads or writes <see cref="SimClock.TickDelta"/>. xUnit runs
/// separate classes in parallel by default, and that global is shared.
/// </summary>
[CollectionDefinition(Name)]
public class SimTimestepCollection {
	public const string Name = "sim timestep";
}
