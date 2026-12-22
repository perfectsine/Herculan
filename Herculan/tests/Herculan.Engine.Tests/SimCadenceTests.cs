using Herculan.Es2.Sim;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The live 60 Hz cadence: mixed 33/34 deltas that still sum to the original 2,025 Q8 units a
/// second, and successive-floor budgets that keep 25 Hz per-tick constants on the same wall clock.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public class SimCadenceTests {
	[Fact]
	public void LegacyDeltasAreAlwaysEightyOne() {
		for (int step = 0; step < 50; step++) {
			Assert.Equal(SimClock.VanillaTickDelta, SimCadence.Delta(step, SimCadence.LegacyHz));
		}
	}

	[Fact]
	public void LiveDeltasSumToOneSecondOfUnits() {
		int sum = 0;
		int thirtyThree = 0;
		int thirtyFour = 0;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			short delta = SimCadence.Delta(step);
			Assert.InRange(delta, (short)33, (short)34);
			sum += delta;
			if (delta == 33) {
				thirtyThree++;
			} else {
				thirtyFour++;
			}
		}

		Assert.Equal(SimCadence.UnitsPerSecond, sum);
		Assert.Equal(15, thirtyThree);
		Assert.Equal(45, thirtyFour);
	}

	[Theory]
	[InlineData(5)]
	[InlineData(20)]
	[InlineData(65)]
	public void BudgetsSumToTheLegacySecond(short legacyPerTick) {
		int live = 0;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			live += SimCadence.Budget(legacyPerTick, step);
		}

		Assert.Equal(legacyPerTick * SimCadence.LegacyHz, live);
	}

	[Fact]
	public void BudgetAtANonzeroStartStillSumsOverASecond() {
		int live = 0;
		for (int step = 17; step < 17 + SimCadence.LiveHz; step++) {
			live += SimCadence.Budget(5, step);
		}

		Assert.Equal(5 * SimCadence.LegacyHz, live);
	}

	[Fact]
	public void LiveWorldResetStartsTheCadenceOver() {
		SimClock.BeginLiveStep(0);
		Assert.Equal(SimCadence.Delta(0), SimClock.TickDelta);
		Assert.Equal(60, SimWorld.TicksPerSecond);
		Assert.Equal(25, SimWorld.LegacyTicksPerSecond);

		int pulses = 0;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			SimClock.BeginLiveStep(step);
			if (SimClock.LegacyPulse) {
				pulses++;
			}
		}

		Assert.Equal(SimCadence.LegacyHz, pulses);
	}

	[Fact]
	public void RemainderCarryKeepsASmallRateOnTheLegacySecond() {
		int withCarry = 0;
		int remainder = 0;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			SimClock.BeginLiveStep(step);
			withCarry += SimClock.IntegrateRateOverTick(20, ref remainder);
		}

		int vanilla = 0;
		SimClock.BeginExternalStep(SimClock.VanillaTickDelta);
		for (int step = 0; step < SimCadence.LegacyHz; step++) {
			vanilla += SimClock.IntegrateRateOverTick(20);
		}

		Assert.Equal(vanilla, withCarry);
	}
}
