using System.Numerics;
using Herculan.Engine.Localization;
using Herculan.Engine.Menus;
using Herculan.Engine.Platform;
using Herculan.Es2.Net;
using ImGuiNET;

namespace Herculan.Es2.Host.Shell;

/// <summary>
/// The Multiplayer window the shell's menu bar opens, HERCULAN's own: host a LAN session or join one
/// by IP. Retail's ten-button main menu stays unchanged.
/// </summary>
sealed class MultiplayerWindow : IDrawnMenuBarPanel {
	private const float PanelWidth = 480f;
	private const float PanelHeight = 320f;

	private readonly LocalizationTable _localization;
	private readonly string _installRoot;
	private string _joinAddress = "127.0.0.1";
	private int _port = CoopProtocol.DefaultPort;
	private string? _status;

	/// <param name="localization">The UI strings.</param>
	/// <param name="installRoot">The install Hello stamps.</param>
	public MultiplayerWindow(LocalizationTable localization, string installRoot) {
		_localization = localization;
		_installRoot = installRoot;
	}

	/// <inheritdoc/>
	public bool IsOpen { get; private set; }

	/// <inheritdoc/>
	public void Open() {
		IsOpen = true;
		_status = null;
	}

	/// <summary>Closes the window. The session stays up.</summary>
	public void Close() => IsOpen = false;

	/// <inheritdoc/>
	public void BackOut() => Close();

	/// <summary>Starts hosting if the command line asked.</summary>
	public void StartFromOptions(int? hostPort, string? joinAddress) {
		if (hostPort is { } port) {
			Host(port);
			Open();
		} else if (joinAddress != null && CoopProtocol.TryParseEndpoint(joinAddress, out string host, out int joinPort)) {
			_joinAddress = host;
			_port = joinPort;
			Join();
			Open();
		}
	}

	/// <inheritdoc/>
	public void Draw(nint owner, ImGuiCond centre) {
		if (!IsOpen) {
			return;
		}

		CoopRuntime.Session?.Poll();
		ImGui.SetNextWindowSize(new Vector2(ScaledImGui.Scaled(PanelWidth), ScaledImGui.Scaled(PanelHeight)), ImGuiCond.Appearing);
		ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), centre, new Vector2(0.5f, 0.5f));
		bool stayOpen = true;
		if (ImGui.Begin(Text("multiplayer.title") + "###multiplayer", ref stayOpen, ImGuiWindowFlags.NoCollapse)) {
			ImGui.TextWrapped(Text("multiplayer.blurb"));
			ImGui.Separator();

			ImGui.SetNextItemWidth(ScaledImGui.Scaled(160f));
			ImGui.InputInt(Text("multiplayer.port"), ref _port);
			_port = Math.Clamp(_port, 1, 65535);

			if (CoopRuntime.Session == null) {
				if (ImGui.Button(Text("multiplayer.host"))) {
					Host(_port);
				}

				ImGui.SameLine();
				ImGui.SetNextItemWidth(ScaledImGui.Scaled(180f));
				ImGui.InputText(Text("multiplayer.address"), ref _joinAddress, 64);
				ImGui.SameLine();
				if (ImGui.Button(Text("multiplayer.join"))) {
					Join();
				}
			} else {
				var session = CoopRuntime.Session;
				if (session.Role == CoopRole.Host) {
					ImGui.TextUnformatted(string.Format(Text("multiplayer.hosting"), CoopProtocol.LocalAddress(), session.Port));
				} else {
					ImGui.TextUnformatted(session.Active ? Text("multiplayer.connected") : Text("multiplayer.connecting"));
				}

				foreach (var seat in session.Seats) {
					string who = seat.Occupied ? seat.Name : Text("multiplayer.empty_slot");
					ImGui.BulletText(string.Format(Text("multiplayer.slot"), seat.Slot + 1, who));
				}

				if (!string.IsNullOrEmpty(session.LastError)) {
					ImGui.TextWrapped(session.LastError);
				}

				if (ImGui.Button(Text("multiplayer.leave"))) {
					CoopRuntime.Stop();
				}
			}

			if (_status != null) {
				ImGui.TextWrapped(_status);
			}
		}

		ImGui.End();
		if (!stayOpen) {
			Close();
		}
	}

	private void Host(int port) {
		CoopRuntime.Stop();
		var session = new CoopSession(CoopRole.Host, _installRoot, Environment.MachineName);
		if (!session.StartHost(port)) {
			_status = session.LastError;
			session.Dispose();
			return;
		}

		CoopRuntime.Session = session;
		session.BroadcastLobby("");
		_status = null;
	}

	private void Join() {
		CoopRuntime.Stop();
		var session = new CoopSession(CoopRole.Joiner, _installRoot, Environment.MachineName);
		if (!session.StartJoin(_joinAddress, _port)) {
			_status = session.LastError;
			session.Dispose();
			return;
		}

		CoopRuntime.Session = session;
		_status = null;
	}

	private string Text(string key) => _localization.GetStringOrKey(key);
}
