using Herculan.Engine.Settings;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// The FPS overlay is this engine's own, off unless the player turns it on.
/// </summary>
public sealed class FpsOverlayTests {
	[Fact]
	public void TheTweakDefaultsOff() {
		Assert.False(TweakSettingDefinitions.ShowFps.DefaultValue);
		Assert.Contains(TweakSettingDefinitions.ShowFps, TweakSettingDefinitions.All);
	}
}
