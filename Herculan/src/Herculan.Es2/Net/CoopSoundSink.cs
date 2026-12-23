using Herculan.Engine.Numerics;
using Herculan.Es2.Sim;

namespace Herculan.Es2.Net;

/// <summary>
/// Wraps the mission's sound sink so the host can replicate world sounds, objective computer
/// lines and squad radio to joiners. A human machine's own cockpit tones and damage lines go
/// through <see cref="CockpitAudio"/> to the process that flies it. This is HERCULAN's own path.
/// </summary>
public sealed class CoopSoundSink(ISoundSink inner) : ISoundSink {
	/// <inheritdoc/>
	public void Play(int id) {
		inner.Play(id);
		if (id == SoundId.BurningObject) {
			CoopRuntime.NoteSound(CoopSoundOp.Play, id, default, 0, null, null);
		}
	}

	/// <inheritdoc/>
	public void PlayAt(int id, Vec3i position, SoundReach? reach = null, object? source = null) {
		inner.PlayAt(id, position, reach, source);
		CoopRuntime.NoteSound(CoopSoundOp.PlayAt, id, position, 0, source, reach);
	}

	/// <inheritdoc/>
	public void Stop(int id) {
		inner.Stop(id);
		CoopRuntime.NoteSound(CoopSoundOp.Stop, id, default, 0, null, null);
	}

	/// <inheritdoc/>
	public void MoveTo(int id, Vec3i position, SoundReach? reach = null, object? source = null) {
		inner.MoveTo(id, position, reach, source);
		CoopRuntime.NoteSound(CoopSoundOp.MoveTo, id, position, 0, source, reach);
	}

	/// <inheritdoc/>
	public void SetPitch(int id, int rate) {
		inner.SetPitch(id, rate);
		CoopRuntime.NoteSound(CoopSoundOp.SetPitch, id, default, rate, null, null);
	}

	/// <inheritdoc/>
	public void Say(int messageId) {
		inner.Say(messageId);
		CoopRuntime.NoteComputerSay(messageId);
	}

	/// <inheritdoc/>
	public void SquadSay(int messageId, object speaker) {
		inner.SquadSay(messageId, speaker);
		CoopRuntime.NoteSquadSay(messageId, speaker);
	}

	/// <inheritdoc/>
	public void CommandSay(int messageId) {
		inner.CommandSay(messageId);
		CoopRuntime.NoteCommandSay(messageId);
	}

	/// <inheritdoc/>
	public void Unsay(int messageId) => inner.Unsay(messageId);

	/// <inheritdoc/>
	public void SquadUnsay(int messageId, object? speaker) {
		inner.SquadUnsay(messageId, speaker);
		CoopRuntime.NoteSquadUnsay(messageId, speaker);
	}
}
