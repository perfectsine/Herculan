using HercWorks.Core.Data.File.Sav;
using HercWorks.Core.Io.Transform.Common;
using Herculan.Es2.Shell;
using Herculan.Es2.World;

namespace Herculan.Es2.Net;

/// <summary>
/// Captures and applies the host-owned career. Joiners write the working files into <c>data\</c>
/// and never into <c>sav\</c>. This is HERCULAN's own path.
/// </summary>
public static class CoopCareer {
	/// <summary>The career the host currently holds, ready to send.</summary>
	/// <param name="game">The host's game in progress.</param>
	public static CoopCareerState Capture(GameInProgress game) {
		byte[] save = [];
		if (game.InProgress && game.LoadedGame is { } loaded) {
			game.Hangar.Store(loaded);
			save = new PlayerSaveTransform().Write(loaded) ?? [];
		}

		return new CoopCareerState(game.InProgress, (byte)game.Mode, save,
			ReadOrEmpty(game.WorkingFiles.Script), ReadOrEmpty(game.WorkingFiles.Text),
			ReadOrEmpty(game.WorkingFiles.Player));
	}

	/// <summary>
	/// Writes the host's working files into <paramref name="installRoot"/>'s <c>data\</c> and
	/// adopts the career. Does not write <c>sav\</c>.
	/// </summary>
	/// <param name="installRoot">The joiner's install.</param>
	/// <param name="game">The joiner's game in progress.</param>
	/// <param name="state">The career the host sent.</param>
	/// <returns>The adopted save and working files, or null when the host has no game.</returns>
	public static (PlayerSave Game, ShellHangar Hangar, ShellWorkingFiles Files)? Apply(string installRoot,
			GameInProgress game, CoopCareerState state) {
		if (!state.InProgress || state.Save.Length == 0
				|| new PlayerSaveTransform().Parse(state.Save) is not { } restored) {
			return null;
		}

		string data = ShellWorkingFiles.DataDirectory(installRoot);
		Directory.CreateDirectory(data);
		WriteIfPresent(Path.Combine(data, MissionLoader.ScriptFileName), state.Script);
		WriteIfPresent(Path.Combine(data, MissionLoader.TextFileName), state.Text);
		WriteIfPresent(Path.Combine(data, MissionLoader.PlayerFileName), state.Player);

		var hangar = ShellHangar.From(restored);
		var files = ShellWorkingFiles.In(data);
		game.AdoptRemote(restored, hangar, files, (ShellCampaignMode)state.Mode);
		return (restored, hangar, files);
	}

	/// <summary>The debrief payload for a host result.</summary>
	/// <param name="result">The debrief the host just ran.</param>
	public static CoopDebrief FromResult(ShellDebriefResult result) {
		string text = result.Debrief is { } debrief ? ShellMissionTexts.AssembleDebrief(debrief) : "";
		short movie = result.Debrief?.Movie ?? -1;
		if (result.Report is not { } report) {
			return new CoopDebrief(result.State ?? -1, result.Outcome, result.SalvageAwarded, result.SalvageItems,
				result.PilotsLost, result.MachinesScrapped, text, movie, false, 0, 0, 0, 0, 0, 0, 0);
		}

		return new CoopDebrief(result.State ?? -1, result.Outcome, result.SalvageAwarded, result.SalvageItems,
			result.PilotsLost, result.MachinesScrapped, text, movie, true, report.WeaponsRecovered,
			report.PlayerKills.Hercs, report.PlayerKills.Bases, report.PlayerKills.Flyers,
			report.SquadKills.Hercs, report.SquadKills.Bases, report.SquadKills.Flyers);
	}

	/// <summary>The report figures a joiner writes, or null when the host sent none.</summary>
	/// <param name="debrief">The debrief the host sent.</param>
	public static ShellDebriefReport? ReportOf(CoopDebrief debrief) =>
		debrief.HasReport
			? new ShellDebriefReport(debrief.Outcome, debrief.SalvageAwarded, debrief.WeaponsRecovered,
				(debrief.PlayerHercs, debrief.PlayerBases, debrief.PlayerFlyers),
				(debrief.SquadHercs, debrief.SquadBases, debrief.SquadFlyers), debrief.PilotsLost)
			: null;

	private static byte[] ReadOrEmpty(string? path) =>
		path != null && File.Exists(path) ? File.ReadAllBytes(path) : [];

	private static void WriteIfPresent(string path, byte[] bytes) {
		if (bytes.Length > 0) {
			File.WriteAllBytes(path, bytes);
		}
	}
}
