using Silk.NET.OpenGL;

namespace Herculan.Es2.Host.Simulator.Rendering;

/// <summary>
/// An offscreen colour, depth and stencil frame the three-panel cockpit draws the shared world into once, then
/// copies into each panel's hole. This engine's own target: retail draws each view on its own, and GL's scissor
/// is one rectangle, so the three .VUE holes cannot share one pass on the window.
/// </summary>
sealed class CockpitWorldTarget : IDisposable {
	private readonly GL _gl;
	private uint _framebuffer;
	private uint _colorBuffer;
	private uint _depthStencilBuffer;
	private int _width;
	private int _height;

	public CockpitWorldTarget(GL gl) {
		_gl = gl;
	}

	/// <summary>The framebuffer the world is drawn into, valid after <see cref="Bind"/>.</summary>
	public uint Framebuffer => _framebuffer;

	/// <summary>
	/// Binds the target at <paramref name="width"/> by <paramref name="height"/>, clears colour, depth and stencil,
	/// and leaves the scissor test off.
	/// </summary>
	public void Bind(int width, int height) {
		width = Math.Max(width, 1);
		height = Math.Max(height, 1);
		if (_framebuffer == 0 || width != _width || height != _height) {
			DisposeBuffers();
			_width = width;
			_height = height;
			Create();
		}

		_gl.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
		_gl.Disable(EnableCap.ScissorTest);
		_gl.Viewport(0, 0, (uint)_width, (uint)_height);
		_gl.ColorMask(true, true, true, true);
		_gl.DepthMask(true);
		_gl.StencilMask(0xff);
		_gl.ClearColor(0f, 0f, 0f, 1f);
		_gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit | ClearBufferMask.StencilBufferBit);
	}

	/// <summary>
	/// Copies the rectangle (<paramref name="x"/>, <paramref name="y"/>, <paramref name="width"/>,
	/// <paramref name="height"/>) from this target onto <paramref name="destination"/>, nearest-filtered, and
	/// leaves <paramref name="destination"/> bound.
	/// </summary>
	public void BlitRect(uint destination, int x, int y, int width, int height) {
		if (_framebuffer == 0 || width <= 0 || height <= 0) {
			return;
		}

		_gl.BindFramebuffer(FramebufferTarget.ReadFramebuffer, _framebuffer);
		_gl.BindFramebuffer(FramebufferTarget.DrawFramebuffer, destination);
		_gl.BlitFramebuffer(x, y, x + width, y + height, x, y, x + width, y + height,
			ClearBufferMask.ColorBufferBit, BlitFramebufferFilter.Nearest);
		_gl.BindFramebuffer(FramebufferTarget.Framebuffer, destination);
	}

	private void Create() {
		_colorBuffer = _gl.GenRenderbuffer();
		_gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _colorBuffer);
		_gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Rgba8, (uint)_width, (uint)_height);

		_depthStencilBuffer = _gl.GenRenderbuffer();
		_gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depthStencilBuffer);
		_gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.Depth24Stencil8, (uint)_width, (uint)_height);
		_gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, 0);

		_gl.GetInteger(GetPName.DrawFramebufferBinding, out int previousFramebuffer);
		_framebuffer = _gl.GenFramebuffer();
		_gl.BindFramebuffer(FramebufferTarget.Framebuffer, _framebuffer);
		_gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
			RenderbufferTarget.Renderbuffer, _colorBuffer);
		_gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthStencilAttachment,
			RenderbufferTarget.Renderbuffer, _depthStencilBuffer);

		var status = _gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
		_gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)previousFramebuffer);
		if (status != GLEnum.FramebufferComplete) {
			DisposeBuffers();
			throw new InvalidOperationException($"The {_width}x{_height} cockpit world target is incomplete: {status}.");
		}
	}

	private void DisposeBuffers() {
		if (_framebuffer != 0) {
			_gl.DeleteFramebuffer(_framebuffer);
			_gl.DeleteRenderbuffer(_colorBuffer);
			_gl.DeleteRenderbuffer(_depthStencilBuffer);
			_framebuffer = _colorBuffer = _depthStencilBuffer = 0;
		}
	}

	public void Dispose() => DisposeBuffers();
}
