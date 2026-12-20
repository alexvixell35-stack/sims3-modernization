using System;
using Ts3Fixes;

// Offline self-check of RoleDupSlotCore (docs/2241).
static class RoleDupSlotTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    const int Keep = RoleDupSlotCore.kKeep, Release = RoleDupSlotCore.kRelease;
    const int Prot = RoleDupSlotCore.kSkipProtected, Other = RoleDupSlotCore.kSkipOtherRole;

    static int Main()
    {
        // Keeper: the slot's own Role wins, even when another one's Sim is on the lot.
        Check(RoleDupSlotCore.Keeper(new[] { false, true, false }, new[] { true, false, true }) == 1, "slot role kept");
        // Slot cleared under live Roles (EA's RemoveSimFromRole on a stale one): the first on the lot, else the first.
        Check(RoleDupSlotCore.Keeper(new[] { false, false, false }, new[] { false, true, true }) == 1, "on-lot role adopted");
        Check(RoleDupSlotCore.Keeper(new[] { false, false }, new[] { false, false }) == 0, "first role adopted");
        Check(RoleDupSlotCore.Keeper(new bool[0], new bool[0]) == -1, "no role");
        Check(RoleDupSlotCore.Keeper(new[] { false }, null) == 0, "no lot info");

        // Act: the keeper stays whatever its Sim; others released unless protected or holding another Role.
        Check(RoleDupSlotCore.Act(true, true, true, false, true) == Keep, "keeper kept");
        Check(RoleDupSlotCore.Act(false, false, false, false, false) == Release, "plain duplicate released");
        Check(RoleDupSlotCore.Act(false, true, false, true, false) == Prot, "active / selected never touched, even with hh");
        Check(RoleDupSlotCore.Act(false, false, true, false, false) == Prot, "played household needs hh");
        Check(RoleDupSlotCore.Act(false, false, true, true, false) == Release, "played household released with hh");
        Check(RoleDupSlotCore.Act(false, false, false, false, true) == Other, "Sim in another Role left alone");

        // Model (ours, not EA code): a giver with one live Role L; a stale Role S naming it is removed by EA.
        // Without the fix the slot empties and the next pass adds a new Role, L stays: count 1 -> 2 for good.
        // With the fix the slot goes back to L before the pass fills it: count stays 1.
        int withoutFix = 1 /* L */ + 1 /* new Role from the emptied slot */;
        int k = RoleDupSlotCore.Keeper(new[] { false }, new[] { true });  // slot empty, L on the lot
        int withFix = k == 0 ? 1 : 2;
        Check(withoutFix == 2 && withFix == 1, "stale-role removal model");

        Console.WriteLine(sFails == 0 ? "roledupslot selftest ok" : "roledupslot selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
