namespace Herculan.Es2.Cockpit;

/// <summary>
/// How the mission is ending, once something has decided it: Sim_Shutdown (00461eec) reads it after the window
/// has gone, to write the results and pick the exit code.
/// </summary>
public sealed class MissionOutcome {
	/// <summary>
	/// Whether the mission is over and only its window has still to go. It stops the last few frames before
	/// that from ticking or raising another panel.
	/// </summary>
	public bool Over { get; private set; }

	/// <summary>DAT_004d2582, the global quit flag EXIT EARTHSIEGE?'s QUIT sets, which makes the mission's exit code 0.</summary>
	public bool QuitGame { get; set; }

	/// <summary>
	/// The status-alert row the mission ended on, or -1 when the window closed without one.
	/// Co-op writes this into the snapshot so joiners leave on the same ending.
	/// </summary>
	public int EndStatus { get; private set; } = -1;

	/// <summary>Ends the mission: an answer on the status alert, or a demo running out.</summary>
	public void End(bool quitGame = false, int status = -1) {
		Over = true;
		QuitGame = quitGame;
		if (status >= 0) {
			EndStatus = status;
		}
	}
}
