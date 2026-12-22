using Herculan.Es2.Settings;

namespace Herculan.Es2.Sim.Ai;

/// <summary>
/// How a Cybrid Landskimmer fights at one mission difficulty when
/// <see cref="Es2TweakSettingDefinitions.LandskimmerDifficultyTactics"/> is on. Rookie, and every
/// difficulty with the tweak off, is <see cref="Retail"/>: the retail flyer transcription, including
/// gun and missile damage. This is HERCULAN's own path, not a retail feature.
/// </summary>
internal readonly record struct FlyerDifficultyProfile(
	bool FightBack,
	int FightBackRange,
	int SquadSearchRange,
	int SquadCommitRange,
	bool HuntAfterNamedTarget,
	bool AllowThrottle,
	int AttackTurnInRange,
	short RunBearingLimit,
	int RunHeightFloor,
	int RunBreakoffRange,
	bool BetterLead,
	bool SplitPasses,
	bool WingmanMayPeel,
	bool EliteCoordination,
	short FiringError,
	bool GunsWithMissile,
	bool HoldSquadLock,
	bool AimedShots,
	int MissileRange,
	int AttackRunRange,
	short RefireDelay,
	int DamageScaleQ10) {

	/// <summary>Close enough for a Regular-or-better flight to treat a known human as a fight-back threat. 360 m.</summary>
	public const int RegularFightBackRange = 60000;

	/// <summary>How far Elite coordination looks for another Cybrid group. The contact-share range.</summary>
	public const int CoordinationRange = 100000;

	/// <summary>Retail flyer AI and retail flyer damage.</summary>
	public static FlyerDifficultyProfile Retail { get; } = new(
		FightBack: false,
		FightBackRange: 0,
		SquadSearchRange: 0,
		SquadCommitRange: 0,
		HuntAfterNamedTarget: false,
		AllowThrottle: false,
		AttackTurnInRange: 90000,
		RunBearingLimit: 0x2000,
		RunHeightFloor: 3000,
		RunBreakoffRange: 10000,
		BetterLead: false,
		SplitPasses: false,
		WingmanMayPeel: false,
		EliteCoordination: false,
		FiringError: 1000,
		GunsWithMissile: false,
		HoldSquadLock: false,
		AimedShots: false,
		MissileRange: 30000,
		AttackRunRange: 65000,
		RefireDelay: 0x5dc,
		DamageScaleQ10: 1024);

	/// <summary>
	/// The profile for <paramref name="world"/>. The tweak off, or Rookie, returns <see cref="Retail"/>.
	/// </summary>
	public static FlyerDifficultyProfile For(SimWorld world) {
		if (!world.Tweaks.GetSettingValue(Es2TweakSettingDefinitions.LandskimmerDifficultyTactics)) {
			return Retail;
		}

		return world.Difficulty switch {
			1 => Regular,
			2 => Veteran,
			>= 3 => Elite,
			_ => Retail
		};
	}

	/// <summary>
	/// Q10 damage factor for a shot fired by <paramref name="owner"/>. 1024 when the owner is not a
	/// flyer, the tweak is off, or the mission is Rookie.
	/// </summary>
	public static int DamageScaleFor(SimWorld world, SimObject? owner) =>
		owner is FlyerObject ? For(world).DamageScaleQ10 : 1024;

	private static FlyerDifficultyProfile Regular { get; } = new(
		FightBack: true,
		FightBackRange: RegularFightBackRange,
		SquadSearchRange: 100000,
		SquadCommitRange: 100000,
		HuntAfterNamedTarget: true,
		AllowThrottle: false,
		AttackTurnInRange: 80000,
		RunBearingLimit: 0x2000,
		RunHeightFloor: 3000,
		RunBreakoffRange: 10000,
		BetterLead: false,
		SplitPasses: false,
		WingmanMayPeel: false,
		EliteCoordination: false,
		FiringError: 1600,
		GunsWithMissile: true,
		HoldSquadLock: true,
		AimedShots: true,
		MissileRange: 50000,
		AttackRunRange: 65000,
		RefireDelay: 0x5dc,
		DamageScaleQ10: 1280);

	private static FlyerDifficultyProfile Veteran { get; } = new(
		FightBack: true,
		FightBackRange: RegularFightBackRange,
		SquadSearchRange: 140000,
		SquadCommitRange: 140000,
		HuntAfterNamedTarget: true,
		AllowThrottle: true,
		AttackTurnInRange: 65000,
		RunBearingLimit: 0x2800,
		RunHeightFloor: 2000,
		RunBreakoffRange: 7000,
		BetterLead: true,
		SplitPasses: true,
		WingmanMayPeel: true,
		EliteCoordination: false,
		FiringError: 2600,
		GunsWithMissile: true,
		HoldSquadLock: true,
		AimedShots: true,
		MissileRange: 50000,
		AttackRunRange: 65000,
		RefireDelay: 0x4b0,
		DamageScaleQ10: 1920);

	private static FlyerDifficultyProfile Elite { get; } = new(
		FightBack: true,
		FightBackRange: RegularFightBackRange,
		SquadSearchRange: 140000,
		SquadCommitRange: 200000,
		HuntAfterNamedTarget: true,
		AllowThrottle: true,
		AttackTurnInRange: 45000,
		RunBearingLimit: 0x3000,
		RunHeightFloor: 1500,
		RunBreakoffRange: 5000,
		BetterLead: true,
		SplitPasses: true,
		WingmanMayPeel: true,
		EliteCoordination: true,
		FiringError: 2800,
		GunsWithMissile: true,
		HoldSquadLock: true,
		AimedShots: true,
		MissileRange: 50000,
		AttackRunRange: 65000,
		RefireDelay: 0x44c,
		DamageScaleQ10: 2048);
}
