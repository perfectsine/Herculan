using Herculan.Engine.Settings;
using Herculan.Engine;
using Herculan.Es2.Cockpit;

namespace Herculan.Es2.Settings;

/// <summary>
/// Earthsiege 2's tweak settings, which a host gives <see cref="TweakSettings"/> beside the core's
/// <see cref="TweakSettingDefinitions"/>, kept in <see cref="FileName"/>. Schema only, as the core's catalog is.
/// </summary>
public static class Es2TweakSettingDefinitions {
	/// <summary>
	/// The file Earthsiege 2's tweak settings are kept in, apart from Metaltech: Earthsiege's
	/// (docs/herculan/planning.md#how-the-two-games-share-code).
	/// </summary>
	public const string FileName = "tweak-settings.json";

	#region PREFERENCES/BALANCE
	/// <summary>Earthsiege 2's maximum height, whose own height is retail's 480 rows (<see cref="TweakSettingDefinitions.MaximumHeight"/>).</summary>
	public static readonly TweakChoiceDefinition MaximumHeight = TweakSettingDefinitions.MaximumHeight(480);

	/// <summary>Every Earthsiege 2 choice setting, the core's included, in the order the Tweaks menu's Preferences/Balance section lists them.</summary>
	public static readonly IReadOnlyList<TweakChoiceDefinition> Choices = [TweakSettingDefinitions.AspectRatio, MaximumHeight];
	#endregion

	#region COSMETIC
	/// <summary>
	/// Fix issues where HERC or weapon stats were displayed in the UI with incorrect
	/// values in vanilla.
	/// <para>CATEGORY: Cosmetic</para>
	/// <para>Changes:</para>
	/// <list type="bullet">
	/// <item><description>Display each walker's top speed in VSHELL as the cockpit readout shows it, not
	/// <c>herc_inf.dat</c>'s figure (Outlaw 100 kph, not 80) — see <see cref="Shell.ShellBuildScreen"/></description></item>
	/// <item><description>Display correct hardpoints for Raptor II in VSHELL (5, not 4)</description></item>
	/// <item><description>Display the L100's true range on the weapons screen and in the armory (330 m, not 320), and
	/// the missiles' (320 m for every launcher and guidance kind) — see <see cref="Shell.ShellWeaponProse"/></description></item>
	/// <item><description>Display every guidance kind's true warhead damage on the weapons screen (2000, not 2250 to
	/// 3500) — see <see cref="Shell.ShellWeaponProse"/></description></item>
	/// <item><description>Re-rate the weapons screen's Power Consumption and Recharge words so weapons with the same
	/// cost and refill time read alike (PBW2 as PBW, ELF as ELF2, EMP2 as EMPC) — HERCULAN's ratings, see
	/// <see cref="Shell.ShellWeaponProse"/></description></item>
	/// </list>
	///
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShowCorrectStats = new("tweak.show_correct_stats", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Show accurate movement speed on HUD. Retail shows an inaccurate reading when the
	/// player's HERC is in walking stride. See <see cref="Sim.MechObject.GroundSpeedKph"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShowAccurateSpeed = new("tweak.show_accurate_speed", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// On the MFD status screen (F1, F5), show a hostile's range as the F4 scanner measures it: metres along the
	/// ground. Off, each release reads as its own executable does — v1.0 in raw world units, v1.10 in metres of
	/// the range including height. See <see cref="Cockpit.MfdStatusSubject.Range"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShowTargetDistanceInMeters = new("tweak.target_distance_meters", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// A hit on the right nacelle of the Razor will draw the impact effect at the
	/// correct side instead of at the left nacelle.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixNacelleImpactEffectPosition = new("tweak.fix_nacelle_impact_position", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false, hidden: true);

	/// <summary>
	/// Fix new sound effects overwriting the volume and position of previous sound
	/// effects of the same type.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> PreserveSoundPosition = new("tweak.preserve_sound_position", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false, hidden: true);

	/// <summary>
	/// When the player takes critical damage, play "Damage Level Critical". Does not
	/// work in retail due to a typo in the code.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> CriticalDamageMessage = new("tweak.critical_damage_message", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// On the Heads-Down Display, number each occupied squad comm box with the key that selects that
	/// squadmate. Retail builds a label for it in every box but never gives it any text, so it never
	/// appears.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShowSquadmateNumber = new("tweak.show_squadmate_number", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// On the Heads-Down Display's structural and internal damage views, draw the weapon icons over the paper doll, and
	/// turn only the icons blue. Retail tints the doll's regions after blitting the icons, so a region's own colour is
	/// drawn back over any icon on it, and the doll's other green inside an icon's rect turns blue with the icon. The
	/// weapons view already draws its icons last. See <see cref="Render.Cockpit.PaperDollPainter.AddHddWeaponIcons"/>.
	/// </summary>
	/// <remarks>
	/// This setting is recommended, because retail's draw order looks like a bug.
	/// </remarks>
	public static readonly TweakSettingDefinition<bool> HddWeaponIconsOnTop = new("tweak.hdd_weapon_icons_on_top", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// A squadmate picks evenly among every recording of a reply, so a yes can be <c>ROGER.</c> Retail picks the
	/// first recording or the one after it, never a third, so a yes is <c>YES SIR.</c> two times in three and
	/// <c>AFFIRMATIVE!</c> otherwise. See <see cref="Content.SquadMessages.Pick"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> EverySquadmateReply = new("tweak.every_squadmate_reply", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Cockpit computer voiceover is controlled by the COMPUTER MESSAGE preference
	/// instead of the PILOT MESSAGE preference.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixComputerMessagePreference = new("tweak.fix_computer_message_pref", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true, hidden: true);

	/// <summary>
	/// A second hit on the cockpit inside the damage shake keeps the palette flash going for the rest
	/// of the shake. Retail stops the flash when the second hit lands while the impact palette is
	/// showing. See <see cref="CockpitHitShake.FlashSurvivesRestart"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FlashThroughSecondHit = new("tweak.flash_through_second_hit", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Draw the tick tape that scrolls with height beside the RAZOR's altitude scale. Retail blits it
	/// through a clip rect that the cockpit canvas's translation pushes it out of, so it never shows.
	/// See <see cref="AltitudeScale.TapeFrame"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShowAltitudeTape = new("tweak.show_altitude_tape", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// A drop pod's whistle and landing are heard from the pod, the whistle following it down, louder
	/// and much further off than the sounds' own catalog rows allow. Retail plays both at the camera
	/// itself, so they are the same wherever the pod is. See <see cref="Sim.MeteorObject.TweakSoundReach"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> DropPodSoundFromPod = new("tweak.drop_pod_sound_from_pod", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// On the REPAIR screen's damage diagram, the part drawn as each torso shows the other torso's damage and selects
	/// its row, so the torsos and the legs both read as seen from the front. Retail puts <c>Left Torso</c> on the
	/// viewer's left and <c>Left Leg</c> on the viewer's right. See <see cref="Shell.ShellRepairDiagrams"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixRepairDiagramSides = new("tweak.fix_repair_diagram_sides", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Mission music takes turns through all six of the disc's music tracks, 2 to 7. Retail's track choice
	/// reaches 2 to 6 only, so track 7 never plays. See <see cref="Audio.CdMusic.MissionTrack"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> PlayLastMusicTrack = new("tweak.play_last_music_track", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Each mission plays a track drawn at random, never the one the mission before it played. Retail
	/// rotates through the tracks in disc order, one per mission. See <see cref="Audio.CdMusic.ShuffledTrack"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ShuffleMissionMusic = new("tweak.shuffle_mission_music", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Draw the PBW beam blue and the PBW2 beam green instead of fire orange, after the colours Metaltech: Earthsiege gives
	/// them. Retail draws every straight beam from the one <c>BEAMTEX.DBA</c> frame (docs/retail/formats/beam-dat.md), so
	/// a particle beam differs from a laser only in width. The shades are HERCULAN's, not retail's. See
	/// <see cref="Content.BeamAppearance.ParticleBeamHue"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ChangePbwBeamHue = new("tweak.change_pbw_beam_hue", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Draw a mission's 3D view with a depth test at every pixel, so wherever two surfaces overlap the nearer one shows,
	/// whichever object it belongs to. Off, the view is painted in retail's order (docs/retail/rendering/terrain-drawing.md,
	/// "The cell walk", "Objects in the walk", "The draw order within a cell" and "After the walk"): the terrain a cell at
	/// a time, far to near, each cell's objects straight after its ground, farthest first, each object whole over what came
	/// before, so an impact effect on a building shows whole in front of it or not at all, and a ground shape filed under
	/// a later cell covers a HERC filed under an earlier one. The mission editor always draws per pixel. See
	/// <see cref="Render.WorldDrawPass"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> PerPixelDepthSorting = new("tweak.per_pixel_depth_sorting", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Draw the mission terrain from a higher-resolution RGB atlas, sampled with bilinear filtering
	/// and lit from the baked shade byte. Off, the terrain is the original's 256-texel indexed
	/// frames, point-sampled through the theater ramp. Replacement frames, when present, are read
	/// from <c>ENHANCED\terrain\{bank}\{nn}.png</c> beside the executable or under the install; otherwise the original frames
	/// are upscaled in memory. Heightmaps and the simulation stay as they are. See
	/// <see cref="Render.EnhancedTerrain"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> EnhancedTerrain = new("tweak.enhanced_terrain", TweakCategory.Cosmetic, defaultValue: true, recommendedValue: true);

	/// <summary>
	/// Draw a chassis from a remeshed glTF when one is present under
	/// <c>ENHANCED\hercs\{name}\{name}.gltf</c> beside the executable or under the install. Off,
	/// every HERC is the original DTS mesh. A missing file falls back to that mesh. Simulation,
	/// hardpoints, damage cells and the retail weapon models stay as they are. See
	/// <see cref="Render.EnhancedHercs"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> EnhancedHercs = new("tweak.enhanced_hercs", TweakCategory.Cosmetic, defaultValue: true, recommendedValue: true);

	/// <summary>
	/// Draw bases and structure vehicles from a higher-resolution RGB atlas, sampled with bilinear
	/// filtering and lit from the baked shade byte. Off, structures are the original indexed frames,
	/// point-sampled through the theater ramp. Replacement frames, when present, are read from
	/// <c>ENHANCED\structures\{bank}\{nn}.png</c> beside the executable or under the install; otherwise
	/// the original frames are upscaled in memory. Lattice cutouts stay holes. The simulation stays as
	/// it is. See <see cref="Render.EnhancedStructures"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> EnhancedStructures = new("tweak.enhanced_structures", TweakCategory.Cosmetic, defaultValue: true, recommendedValue: true);

	/// <summary>
	/// Scatter theater plants over open ground. Earthsiege 2 draws no flora; this is HERCULAN's own
	/// cosmetic layer. Placement is a hash of the zone and the cell, so the simulation is unchanged.
	/// Pads, roads, steep faces and the ground around structures stay clear. Replacement cards, when
	/// present, are read from <c>ENHANCED\flora\{bank}\{nn}.png</c> beside the executable or under
	/// the install. See
	/// <see cref="Render.TerrainFlora"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> TerrainFlora = new("tweak.terrain_flora", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Draw and fog the mission half again as far as TERRAIN DISTANCE selects. Retail's MAXIMUM
	/// radius is 14 cells; this raises every setting by 50%, so MAXIMUM reaches 21 cells. The far
	/// clip, the fog and the object draw distances move together. Enemy HERCs also see, share
	/// contacts, engage, and take ordinary targets half again as far, so a machine that drops or
	/// walks in still triggers at the new horizon. See <see cref="Terrain.TerrainDetail"/> and
	/// <see cref="Sim.Detection"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ExtendedTerrainDistance = new("tweak.extended_terrain_distance", TweakCategory.Cosmetic, defaultValue: false, recommendedValue: false);
	#endregion

	#region AI
	/// <summary>
	/// A Cybrid flyer's speed ignores the player's own throttle setup: it always reads its throttle as a
	/// rate, so a SKIMMER cruises at 875. Retail tests the player's stick and RAZOR THROTTLE binding for
	/// every aircraft, and with a throttle lever bound holds every Cybrid flyer at 750. See
	/// <see cref="Sim.SimWorld.FlightThrottleIsLever"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FlyerIgnoresPlayerThrottle = new("tweak.flyer_ignores_player_throttle", TweakCategory.AI, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Cybrid Landskimmers use difficulty tactics. Off, every difficulty keeps the retail flyer AI
	/// and retail flyer damage. On, Rookie stays that retail logic, and Regular, Veteran and Elite
	/// search for squad HERCs, break onto a known one, hold that lock, fire guns with a missile,
	/// aim those shots at the target, fight back, hunt after a named target, and — from Veteran —
	/// change speed, split attack passes, fire through the pass, and hit harder. Elite also pulls
	/// nearby Cybrid groups into the fight. Flyer gun and missile damage rise with difficulty on
	/// top of the retail Cybrid damage scale.
	/// This is HERCULAN's own path.
	/// See <see cref="Sim.Ai.FlyerDifficultyProfile"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> LandskimmerDifficultyTactics = new("tweak.landskimmer_difficulty_tactics", TweakCategory.AI, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// In <c>C2_05</c>, once the Raptor II prototype is brought home, the Cybrid Stingray hunting it leaves its corner
	/// of the map and walks straight at the prototype. Retail's never leaves its corner, and the mission cannot be won
	/// until the player finds it and puts it out of the fight. See <see cref="Sim.StrandedStingrayFix"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> StrandedStingrayClosesIn = new("tweak.c2_05_stingray_closes_in", TweakCategory.AI, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// In <c>C5_10</c>, the six Cybrids that guard the base and then sleep keep their guard order until the base is
	/// destroyed. Retail also ends a guard order as soon as no enemy group's order names the same subject, so they fall
	/// asleep on arrival, standing still and ignoring fire. Only those six groups are affected; every other guard order,
	/// in any mission, behaves as retail's. See <see cref="Sim.SleepingGuardsFix"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> GuardHoldsUntilDestroyed = new("tweak.c5_10_guards_hold", TweakCategory.AI, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// A squadmate with no standing move or guard order joins a fight the player is already in: it
	/// takes the player's selected target inside the usual 600 m acquisition range, or whatever is
	/// shooting at the player. <c>ATTACK MY TARGET</c> and <c>HELP ME OUT!</c> go to every live
	/// squadmate who can take them, not only the first. <c>HOLD YOUR FIRE</c> and <c>JOIN ON ME</c>
	/// still call them off, and <c>GOTO GRIDPOINT</c> still ends a fight. <c>FIRE AT WILL</c> stays
	/// the order that lets them hunt on their own. Retail leaves followers in formation until they
	/// are shot or given an order, because the player is the group leader and the player think never
	/// runs the combat reassess that would drag the squad in. See <see cref="Sim.MechObject"/> and
	/// <see cref="Sim.Ai.SquadOrders.Broadcast"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> SquadmatesJoinFight = new("tweak.squadmates_join_fight", TweakCategory.AI, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Correct the retail AI defects listed in <c>KNOWN_ISSUES_ES2.md</c>: aim reads the target's
	/// damage and mount count, weapon choice scores the shield the shot actually faces, combat-rating
	/// jitter is <c>% 1000</c>, Cybrid aim scatter is signed, a wreck blocks line of sight, obstacle
	/// avoidance backs off close terrain and machines, only the travelling leader advances the route
	/// cursor, a later order loads its own route, a follow order completes inside its standoff, a ram
	/// detonates on the intended target and the run-into latch is cleared, and a sleeping flyer
	/// reassesses when its group's order advances. Off, each path is the current transcription.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixAiBugs = new("tweak.fix_ai_bugs", TweakCategory.AI, defaultValue: false, recommendedValue: true);
	#endregion

	#region FUNCTIONAL
	/// <summary>
	/// Build each order the Heads-Down Display transmits from scratch. Retail reuses one order record
	/// and overwrites only the half the new order picks, so DEFEND POSITION on bare ground can guard a
	/// unit an earlier order named instead. See <see cref="HddCommandScreen.Transmit"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixDefendPositionOrder = new("tweak.fix_defend_position_order", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Each weapon's shots apply its own <c>PROJ.DAT</c> record. Retail applies the first record that
	/// shares its type and subtype id, so <c>ATC75</c> and <c>ATC100</c> hit like <c>ATC35</c> and
	/// <c>ATC50</c>, <c>LAS500</c> like <c>LAS300</c>, and <c>LAS400</c> like <c>LAS200</c> at a
	/// higher power. The four also take their own <c>BULLETS.DAT</c> and <c>BEAM.DAT</c> records, so
	/// <c>ATC75</c> and <c>ATC100</c> rounds expire sooner and the two lasers draw wider.
	/// <para>Defaults on, an exception to the retail-by-default rule. See <see cref="Sim.WeaponMount.ShotProjectile"/>.</para>
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixWeaponDamageRecords = new("tweak.fix_weapon_damage_records", TweakCategory.Functional, defaultValue: true, recommendedValue: true);

	/// <summary>
	/// Click or drag an energy weapon row's charge bar to set that weapon's power level, as the
	/// <c>[-]</c>/<c>[=]</c> keys do. Retail builds the bar as a slider whose position the mount reads back as its charge
	/// target, but the row's select gadget is registered first over the whole row and takes every
	/// press, so the bar can never be reached. See <see cref="ChargeBarSlider"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ChargeBarPowerLevel = new("tweak.charge_bar_power_level", TweakCategory.Functional, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// Shots and lines of sight meet the ground where it is. On a third of the terrain's cells retail
	/// solves where a ray strikes the ground against a plane that can be metres off it, so a shot's
	/// impact lands early or late there. Where that puts the point outside the cell, a v1.10 shot or
	/// line of sight goes on through the ground; a v1.0 shot already stops on the ground there in this
	/// engine (retail v1.0 stops it at a range read from stale memory), and a v1.0 line of sight is
	/// unchanged by it. See <see cref="Terrain.ThinRayRules.ExactFarPlane"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixTerrainHitPoint = new("tweak.fix_terrain_hit_point", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Hold the right mouse button on the front window and move the mouse to aim the turret. Retail has the control,
	/// but its mouse record drops the held right button at the first move, so the drag never acts; this feeds it the
	/// button itself, and turns the turret no faster than a stick pushed all the way, where retail's term grows without
	/// limit. While the drag aims, the left button fires as [Space] does, which retail has no counterpart for. Off, it
	/// reads the record's bit as retail does. See <see cref="Input.GunsightDrag"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixGunsightDrag = new("tweak.fix_gunsight_drag", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// Put the Raptor II pilot's eye in its cockpit. Retail's <c>RAPTOR2.DAT</c> lifts it above the top of the
	/// model; this keeps the file's fore/aft offset and drops the lift. Turret tracking and gun convergence
	/// measure from the same lift, so they move with the view, for every Raptor II in the mission. See
	/// <see cref="Sim.MechObject.EyeLift"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FixRaptorIIPerspective = new("tweak.fix_raptor2_perspective", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// REPLAY MISSION? restarts the mission from the campaign flags it was first launched with. Retail
	/// replays it beside the counters the failed attempt left, so an unlock that needs an exact tally (the
	/// Raptor II's in <c>C2_05</c>) can be lost by winning the replay, and the failed attempt's kills and
	/// destroyed buildings carry into later missions.
	/// <para>Defaults on, an exception to the retail-by-default rule. See <see cref="Shell.ShellCampaignLoop.Replay"/>.</para>
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ResetCountersOnReplay = new("tweak.reset_counters_on_replay", TweakCategory.Functional, defaultValue: true, recommendedValue: true);

	/// <summary>
	/// In <c>C5_05</c>, the first squadmate starts a short way clear of the lunar outpost's supply transport. Retail
	/// starts it inside the vehicle's collision volume, which refuses every step it tries until the transport is destroyed. See
	/// <see cref="World.StuckSquadmateFix"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> SquadmateClearOfTransport = new("tweak.c5_05_squadmate_clear", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// A failure condition that comes true fails the mission even while the player is still in a fight, when it is one
	/// that cannot turn false again (an order finished, a subject destroyed or disarmed). Retail announces a failure,
	/// like a success, only once the player is clear of threats, so a convoy that reaches its exit while the player
	/// fights its escort fails the mission only after the escort is dealt with. A failure that can still be taken back,
	/// and success, still wait. See <see cref="Sim.MissionObjectives.EvaluateObjectives"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> FailWhileEngaged = new("tweak.fail_while_engaged", TweakCategory.Functional, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// A completed mission is announced as successful even while leftover flyers still know about the player and
	/// are nearby. Retail waits until no hostile nearby is aware of the player or hunting them, so a Landskimmer
	/// still on the map holds <c>MISSION SUCCESSFUL</c> and a win in <c>results.dat</c>. Failure, escort
	/// objectives, leftover HERCs, and outnumbered damage still use that retail test. See
	/// <see cref="Sim.MissionObjectives.EvaluateObjectives"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> SuccessIgnoresFlyers = new("tweak.success_ignores_flyers", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	/// <summary>
	/// SAVE starts the slot's new name filled in as the pilot's name, the sector and the mission number, for the player to
	/// edit or ACCEPT, as it always does when clicked with a gamepad. Retail empties the name. See
	/// <see cref="Shell.ShellSaveScreen.AutoName"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> AutoFillSaveName = new("tweak.auto_fill_save_name", TweakCategory.Functional, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// After a debrief that goes on to the next mission, the game is saved to the save screen's tenth row, named
	/// <c>AUTO SAVE</c> and the pilot's name, the sector and the mission number, over whatever the row held. Retail saves
	/// only to its hidden current-game slot then. See <see cref="Shell.ShellSaveScreen.AutoName"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> AutoSaveSlot10 = new("tweak.auto_save_slot_10", TweakCategory.Functional, defaultValue: false, recommendedValue: false);

	/// <summary>
	/// FLASH COMM marks each order as going to the whole squad or to one machine, F7 names the
	/// selected pilot on the message row, and each comm box prints the standing order rather than
	/// only what the pilot is doing. Retail's FLASH COMM does not say who will hear a row, F7's
	/// prompt does not name the recipient, and the OBJECTIVE: line reports the behaviour state, so a
	/// fight overwrites a standing GOTO with ATTACK. See <see cref="Cockpit.MfdFlashCommScreen"/>,
	/// <see cref="Cockpit.HddCommandScreen"/> and <see cref="Sim.MechObject.StandingOrderCaption"/>.
	/// </summary>
	public static readonly TweakSettingDefinition<bool> ClearerSquadOrders = new("tweak.clearer_squad_orders", TweakCategory.Functional, defaultValue: false, recommendedValue: true);

	#endregion

	/// <summary>Every Earthsiege 2 tweak setting, listed after the core's in the Tweaks menu.</summary>
	public static readonly IReadOnlyList<TweakSettingDefinition<bool>> All = new[] {
		ShowCorrectStats, ShowAccurateSpeed, ShowTargetDistanceInMeters, FixNacelleImpactEffectPosition,
		PreserveSoundPosition, CriticalDamageMessage, ShowSquadmateNumber, HddWeaponIconsOnTop, EverySquadmateReply, FixComputerMessagePreference,
		FixDefendPositionOrder, FixWeaponDamageRecords,
		ChargeBarPowerLevel, FlashThroughSecondHit, ShowAltitudeTape, DropPodSoundFromPod, FixRepairDiagramSides,
		FixTerrainHitPoint, FlyerIgnoresPlayerThrottle, LandskimmerDifficultyTactics, StrandedStingrayClosesIn, GuardHoldsUntilDestroyed, SquadmatesJoinFight, FixAiBugs, FixGunsightDrag, FixRaptorIIPerspective, ResetCountersOnReplay, SquadmateClearOfTransport, FailWhileEngaged, SuccessIgnoresFlyers,
		AutoFillSaveName, AutoSaveSlot10, ClearerSquadOrders, PlayLastMusicTrack, ShuffleMissionMusic, ChangePbwBeamHue, PerPixelDepthSorting,
		EnhancedTerrain, EnhancedHercs, EnhancedStructures, TerrainFlora, ExtendedTerrainDistance,
	};
}
