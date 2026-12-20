using Herculan.Engine.Content;
using Herculan.Es2.Shell;

namespace Herculan.Es2.Net;

/// <summary>
/// Applies a joiner's hangar command on the host with the same screen methods the host's own
/// clicks use. Repair CANCEL restores the snapshot taken when repair last started; a Cancel
/// from any peer restores it, so the last Cancel undoes repairs since the last non-repair
/// hangar change. This is HERCULAN's own path.
/// </summary>
public sealed class CoopHangarApply {
	private readonly ShellRepairCosts? _repairCosts;
	private readonly ShellArmoryCatalog _armoryCatalog;
	private readonly IReadOnlyList<HercWorks.Core.Data.Struct.Vshell.Hercs.HercInfEntry>? _chassisCatalog;
	private ShellRepairScreen? _repair;
	private ShellHangar? _repairHangar;
	private int _snapshotSalvage;
	private readonly Dictionary<int, ShellMachineStatus> _snapshotStatus = [];
	private bool _repairOpen;

	/// <param name="content">The install the catalogs are read from.</param>
	public CoopHangarApply(GameContent content) {
		_repairCosts = ShellRepairCosts.Load(content);
		_armoryCatalog = ShellArmoryCatalog.Load(content);
		_chassisCatalog = ShellBuildScreen.LoadCatalog(content);
	}

	/// <summary>Applies <paramref name="command"/> to <paramref name="hangar"/>.</summary>
	/// <param name="hangar">The host hangar.</param>
	/// <param name="manualBuild">Whether weapons are built by hand.</param>
	/// <param name="command">The command.</param>
	/// <returns>Whether the hangar changed.</returns>
	public bool Apply(ShellHangar hangar, bool manualBuild, CoopHangarCommand command) {
		return command.Kind switch {
			CoopHangarKind.Repair => Repair(hangar, command, all: false),
			CoopHangarKind.RepairAll => Repair(hangar, command, all: true),
			CoopHangarKind.CancelRepair => CancelRepair(hangar),
			CoopHangarKind.FitMount => FitMount(hangar, command),
			CoopHangarKind.SetGuidance => SetGuidance(hangar, command),
			CoopHangarKind.QueueWeapon => QueueWeapon(hangar, manualBuild, command.Weapon),
			CoopHangarKind.DequeueWeapon => DequeueWeapon(hangar, manualBuild, command.Weapon),
			CoopHangarKind.ClearQueue => ClearQueue(hangar, command.Weapon),
			CoopHangarKind.ScrapStock => ScrapStock(hangar, manualBuild, command.Weapon),
			CoopHangarKind.Build => Build(hangar, command),
			CoopHangarKind.ScrapBay => ScrapBay(hangar, command.Bay),
			CoopHangarKind.AssignCrew => AssignCrew(hangar, command),
			CoopHangarKind.ClearCrew => ClearCrew(hangar, command.Row),
			CoopHangarKind.AssignBay => AssignBay(hangar, command),
			_ => false,
		};
	}

	private bool Repair(ShellHangar hangar, CoopHangarCommand command, bool all) {
		var screen = RepairScreen(hangar);
		screen.SelectBay(command.Bay);
		if (!all) {
			screen.Select(command.Column, command.Row);
		}

		OpenRepair(hangar);
		if (all) {
			screen.RepairAll();
		} else {
			screen.Repair();
		}

		return true;
	}

	private bool CancelRepair(ShellHangar hangar) {
		if (!_repairOpen) {
			return false;
		}

		hangar.SalvageKilograms = _snapshotSalvage;
		foreach (var (bay, status) in _snapshotStatus) {
			hangar.Bay(bay)?.RestoreStatus(status);
		}

		_repairOpen = false;
		return true;
	}

	private bool FitMount(ShellHangar hangar, CoopHangarCommand command) {
		var screen = new ShellWeaponsScreen(hangar, command.Bay);
		screen.SelectHardpoint(command.Hardpoint);
		int row = ShellWeaponsScreen.RowOfWeapon(command.Weapon);
		bool fitted = row >= 0 && screen.SelectRow(row, fit: true);
		if (fitted) {
			CommitRepair();
		}

		return fitted;
	}

	private bool SetGuidance(ShellHangar hangar, CoopHangarCommand command) {
		if (hangar.Bay(command.Bay)?.Mount(command.Hardpoint) is not { } unit) {
			return false;
		}

		unit.Guidance = command.Guidance;
		CommitRepair();
		return true;
	}

	/// <summary>Marks a non-repair hangar change, so the next repair takes a fresh CANCEL snapshot.</summary>
	public void Commit() => CommitRepair();

	private bool QueueWeapon(ShellHangar hangar, bool manualBuild, int weapon) {
		if (!manualBuild) {
			return false;
		}

		var screen = new ShellArmoryScreen(hangar, manualBuild, _armoryCatalog);
		int row = ArmoryRow(weapon);
		if (row < 0) {
			return false;
		}

		if (screen.SelectedRow != row) {
			screen.ClickRow(row);
		}

		bool queued = screen.ClickRow(row);
		if (queued) {
			CommitRepair();
		}

		return queued;
	}

	private bool DequeueWeapon(ShellHangar hangar, bool manualBuild, int weapon) {
		if (!manualBuild) {
			return false;
		}

		var screen = new ShellArmoryScreen(hangar, manualBuild, _armoryCatalog);
		int row = ArmoryRow(weapon);
		if (row < 0) {
			return false;
		}

		if (screen.SelectedRow != row) {
			screen.ClickRow(row);
		}

		bool dequeued = screen.RightClickRow(row);
		if (dequeued) {
			CommitRepair();
		}

		return dequeued;
	}

	private bool ClearQueue(ShellHangar hangar, int weapon) {
		hangar.Dequeue(weapon);
		CommitRepair();
		return true;
	}

	private bool ScrapStock(ShellHangar hangar, bool manualBuild, int weapon) {
		hangar.ScrapStock(weapon, _armoryCatalog.ScrapValueTons(hangar, weapon));
		_armoryCatalog.RefreshQueue(hangar, manualBuild);
		CommitRepair();
		return true;
	}

	private bool Build(ShellHangar hangar, CoopHangarCommand command) {
		var screen = new ShellBuildScreen(hangar, command.Bay, _chassisCatalog) {
			QueuedKilograms = _armoryCatalog.QueuedTotal(hangar),
		};
		screen.SelectChassis(command.Chassis);
		if (!screen.IsEnabled(ShellBuildButton.Build)) {
			return false;
		}

		screen.Build();
		CommitRepair();
		return true;
	}

	private bool ScrapBay(ShellHangar hangar, int bay) {
		hangar.Scrap(bay, _repairCosts);
		CommitRepair();
		return true;
	}

	private bool AssignCrew(ShellHangar hangar, CoopHangarCommand command) {
		var screen = new ShellCrewScreen(hangar, command.Bay);
		screen.SelectRow(command.Row);
		screen.ClickPortrait(command.Member);
		CommitRepair();
		return true;
	}

	private bool ClearCrew(ShellHangar hangar, int row) {
		var screen = new ShellCrewScreen(hangar);
		screen.SelectRow(row);
		screen.Clear();
		CommitRepair();
		return true;
	}

	private bool AssignBay(ShellHangar hangar, CoopHangarCommand command) {
		var screen = new ShellCrewScreen(hangar, command.Bay);
		screen.SelectRow(command.Row);
		bool moved = screen.ClickRoster(command.Bay);
		if (moved) {
			CommitRepair();
		}

		return moved;
	}

	private ShellRepairScreen RepairScreen(ShellHangar hangar) {
		if (_repair == null || !ReferenceEquals(_repairHangar, hangar)) {
			_repair = new ShellRepairScreen(hangar, _repairCosts);
			_repairHangar = hangar;
		}

		return _repair;
	}

	private void OpenRepair(ShellHangar hangar) {
		if (_repairOpen) {
			return;
		}

		_snapshotSalvage = hangar.SalvageKilograms;
		_snapshotStatus.Clear();
		for (int bay = 0; bay < ShellHangar.BayCount; bay++) {
			if (hangar.Bay(bay) is { } machine) {
				_snapshotStatus[bay] = machine.CaptureStatus();
			}
		}

		_repairOpen = true;
	}

	private void CommitRepair() => _repairOpen = false;

	private static int ArmoryRow(int weapon) {
		for (int row = 0; row < ShellArmoryScreen.RowCount; row++) {
			if (ShellArmoryScreen.WeaponOfRow(row) == weapon) {
				return row;
			}
		}

		return -1;
	}
}
