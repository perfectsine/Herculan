namespace Herculan.Es2.Sim;

/// <summary>
/// Routes a cockpit tone or computer line to the process that flies the machine.
/// Single-player plays on this process. A co-op host sends a remote human's cues to that joiner
/// instead of sounding them on the host. This is HERCULAN's own path.
/// </summary>
internal static class CockpitAudio {
	/// <summary>Host hook: a cockpit tone that belongs to a joiner's machine.</summary>
	internal static Action<MechObject, int>? RemotePlay { get; set; }

	/// <summary>Host hook: a computer line that belongs to a joiner's machine.</summary>
	internal static Action<MechObject, int>? RemoteSay { get; set; }

	/// <summary>Plays a cockpit tone for <paramref name="mech"/>, or forwards it to that machine's joiner.</summary>
	/// <param name="world">The world whose sound sink plays a local cue.</param>
	/// <param name="mech">The machine whose cockpit the cue belongs to.</param>
	/// <param name="id">The catalog id.</param>
	internal static void Play(SimWorld world, MechObject mech, int id) {
		if (mech.CockpitLocal) {
			world.Sounds?.Play(id);
			return;
		}

		RemotePlay?.Invoke(mech, id);
	}

	/// <summary>Posts a computer line for <paramref name="mech"/>, or forwards it to that machine's joiner.</summary>
	/// <param name="world">The world whose sound sink posts a local line.</param>
	/// <param name="mech">The machine whose cockpit the line belongs to.</param>
	/// <param name="messageId">The <c>SYSTEM.STR</c> id.</param>
	internal static void Say(SimWorld world, MechObject mech, int messageId) {
		if (mech.CockpitLocal) {
			world.Sounds?.Say(messageId);
			return;
		}

		RemoteSay?.Invoke(mech, messageId);
	}
}
