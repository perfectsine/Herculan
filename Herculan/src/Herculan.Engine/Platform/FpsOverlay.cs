using System.Diagnostics;
using System.Numerics;
using Herculan.Engine.Settings;
using ImGuiNET;

namespace Herculan.Engine.Platform;

/// <summary>
/// The frames-per-second readout <see cref="TweakSettingDefinitions.ShowFps"/> turns on. Drawn over the window
/// through ImGui, in the front end and in a mission, and never taking the pointer or the keyboard. This engine's
/// own overlay: retail has no such meter.
/// </summary>
public static class FpsOverlay {
	// How much of a new frame's rate the smoothed figure takes. Low enough that the number holds still enough to
	// read, high enough that a hitch shows within a few frames.
	private const float Smooth = 0.12f;

	// In pixels on a 100% display, from the window's top-right corner.
	private const float Inset = 12f;

	private static float _smoothed;
	private static float _frameMs;
	private static float _updateMs;
	private static float _renderMs;

	/// <summary>Records how long the turn's update took, from a <see cref="Stopwatch.GetTimestamp"/> start.</summary>
	public static void NoteUpdate(long started) =>
		_updateMs = SmoothMs(_updateMs, started);

	/// <summary>Records how long the turn's render took, from a <see cref="Stopwatch.GetTimestamp"/> start.</summary>
	public static void NoteRender(long started) =>
		_renderMs = SmoothMs(_renderMs, started);

	/// <summary>
	/// Draws the readout when the tweak is on. Call between ImGui's update and its render, after the rest of the
	/// frame's ImGui, so the number sits over the menus.
	/// </summary>
	public static void Draw() {
		if (!TweakSettings.Current.GetSettingValue(TweakSettingDefinitions.ShowFps)) {
			_smoothed = 0f;
			_frameMs = 0f;
			return;
		}

		float dt = ImGui.GetIO().DeltaTime;
		if (dt > 0f && dt < 1f) {
			float instant = 1f / dt;
			_smoothed = _smoothed <= 0f ? instant : _smoothed + (instant - _smoothed) * Smooth;
			float frame = dt * 1000f;
			_frameMs = _frameMs <= 0f ? frame : _frameMs + (frame - _frameMs) * Smooth;
		}

		var io = ImGui.GetIO();
		float pad = ScaledImGui.Scaled(Inset);
		ImGui.SetNextWindowPos(new Vector2(io.DisplaySize.X - pad, pad), ImGuiCond.Always, new Vector2(1f, 0f));
		ImGui.SetNextWindowBgAlpha(0.55f);
		const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
			| ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav
			| ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoInputs;
		if (ImGui.Begin("##fps", flags)) {
			ImGui.Text($"{Math.Round(_smoothed):0} FPS  {_frameMs:0.0} ms");
			ImGui.Text($"upd {_updateMs:0.0}  draw {_renderMs:0.0}");
		}

		ImGui.End();
	}

	private static float SmoothMs(float previous, long started) {
		float ms = (float)((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
		return previous <= 0f ? ms : previous + (ms - previous) * Smooth;
	}
}
