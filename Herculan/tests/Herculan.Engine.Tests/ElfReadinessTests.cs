using HercWorks.Core.Data.File.Dat.Sim;
using HercWorks.Core.Data.File.Dbsim;
using HercWorks.Core.Data.Struct;
using HercWorks.Core.Data.Struct.Herc;
using HercWorks.Core.Io.Transform.Dbsim;
using Herculan.Es2.Sim;
using Herculan.Es2.World;
using Xunit;

namespace Herculan.Engine.Tests;

/// <summary>
/// An ELF's ready box follows the capacitor, not the 25 Hz fire pulse. Live play ticks at 60 Hz,
/// and tying readiness to that pulse made the host HUD flicker red and green. Skips silently when
/// no Earthsiege 2 install can be found.
/// </summary>
[Collection(SimTimestepCollection.Name)]
public sealed class ElfReadinessTests {
	[Fact]
	public void ChargedElfStaysReadyOffTheLegacyPulse() {
		if (SpawnOutlawElf() is not { } mount) {
			return;
		}

		Assert.Equal(WeaponMountKind.Elf, mount.Kind);
		Assert.True(mount.CanFire);

		bool sawPulse = false;
		bool sawGap = false;
		for (int step = 0; step < SimCadence.LiveHz; step++) {
			SimClock.BeginLiveStep(step);
			Assert.True(mount.CanFire);
			if (SimClock.LegacyPulse) {
				sawPulse = true;
				Assert.True(mount.CanFireThisTick);
			} else {
				sawGap = true;
				Assert.False(mount.CanFireThisTick);
			}
		}

		Assert.True(sawPulse);
		Assert.True(sawGap);
	}

	private static WeaponMount? SpawnOutlawElf() {
		if (ComputerWarningTests.Content() is not { } content
				|| content.Read("dat", "OUTLAW.DAT") is not { } datBytes
				|| new HercSimDataTransformer().Parse(datBytes) is not HercSimDat data
				|| content.Read("gl", "OUTLAW.GL") is not { } glBytes
				|| new GunLayoutTransformer().Parse(glBytes) is not GunLayout hardpoints
				|| WeaponCatalog.Load(content.Read("dat", "WEAPONS.DAT"), content.Read("dat", "PROJ.DAT"))
					is not { } catalog) {
			return null;
		}

		var mech = new MechObject("OUTLAW", data, 0,
			new MechLoadout([WeaponMount.ElfWeaponId], []), hardpoints: hardpoints, weapons: catalog);
		return mech.Weapons.Mounts.FirstOrDefault(mount => mount.Kind == WeaponMountKind.Elf);
	}
}
