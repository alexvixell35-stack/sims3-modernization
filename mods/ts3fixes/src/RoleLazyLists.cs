using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Roles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rolelazylists (tuning kRoleLazyLists, ON by default, exact efficiency; docs/3007).
    //
    // [verified, decompiled Sims3.Gameplay.Roles.RoleManagerTask.Simulate] Each role pass (about every 2 sim-hours, and on
    // every forced pass) calls RoleManager.VerifyRoleGivingObjectRoles and right after it builds two lists of every
    // SimDescription: Household.AllSimsLivingInWorld() (residents) and Household.AllTownieSimDescriptions() (townies).
    // They are only read inside FillInWorldRole (from FillRoleGiverObjects and FillRoles), and most passes fill no role.
    // Fix: the two calls right after VerifyRoleGivingObjectRoles hand out empty lists of our own; the first FillInWorldRole
    // call of the pass fills both with EA's own builders before EA's body reads them. A pass that fills no role builds none.
    // Exact: before the first FillInWorldRole of a pass nothing yields (EA sleeps only after a fill) and nothing in between
    // moves a Sim between households (role-giver scan, IsValidTimeForRole, UpdateAndGetRolesThatNeedPeople whose
    // RemoveSimFromRole / EndRole overrides change roles, outfits and interactions, not households), so the late lists are
    // the lists EA built. Verify mode (RoleLazyVerify, for the check and the repro) also builds EA's lists at the pass top
    // and compares them element by element at the first fill.
    //
    // Counters: [31648] would (switch off: a pass built both lists and filled no role), [31649] fixed (a pass built none),
    // [31650] errors, [31651] passes that built them late (a role filled), [31652] verify compares, [31653] verify
    // mismatches, [31654] passes seen. Check: RoleLazyListsChecks.cs.
    public static partial class Fixes
    {
        const int kRllWould = 31648, kRllFixed = 31649, kRllErrors = 31650, kRllLate = 31651, kRllCmp = 31652, kRllMismatch = 31653, kRllPasses = 31654;

        static ulong sRllTask;                             // the role task's id at the pass top (the two calls must come from it)
        static int sRllPend;                               // 2 = next AllSimsLivingInWorld is the pass top's, 1 = next AllTownieSimDescriptions
        static bool sRllOpen, sRllLazy, sRllFilled, sRllUsed; // a pass is open / it got our empty lists / they were filled / a role fill ran
        static List<SimDescription> sRllRes, sRllTown;     // the lists the pass got (ours when lazy)
        static List<SimDescription> sRllVerRes, sRllVerTown; // verify: EA's lists built at the pass top
        internal static bool RoleLazyVerify;               // set by the check / repro

        static void ApplyRoleLazyLists()
        {
            if (!ShortcutOn("rolelazylists")) return;
            Patch(typeof(RoleManager), "VerifyRoleGivingObjectRoles", Type.EmptyTypes, typeof(RllVerifyHook), "VerifyHook", "VerifyOrig");
            Patch(typeof(Household), "AllSimsLivingInWorld", Type.EmptyTypes, typeof(RllHhHook), "ResHook", "ResOrig");
            Patch(typeof(Household), "AllTownieSimDescriptions", Type.EmptyTypes, typeof(RllHhHook), "TownHook", "TownOrig");
            Patch(typeof(RoleManagerTask), "FillInWorldRole", new Type[] { typeof(Role.RoleType), typeof(IRoleGiver), typeof(List<SimDescription>), typeof(List<SimDescription>) },
                typeof(RllTaskHook), "FillHook", "FillOrig");
        }

        // Pure (also used by the check): the counter a closed pass adds to. 0 = none (lists used), else the slot.
        internal static int RllPassSlot(bool lazy, bool used)
        {
            if (used) return lazy ? kRllLate : 0;
            return lazy ? kRllFixed : kRllWould;
        }

        // Pure: same SimDescriptions in the same order.
        internal static bool RllSame(List<SimDescription> a, List<SimDescription> b)
        {
            if (a == null || b == null || a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }

        static void RllClose()
        {
            if (!sRllOpen) return;
            sRllOpen = false;
            int slot = RllPassSlot(sRllLazy, sRllUsed);
            if (slot != 0 && sRllRes != null && sRllTown != null) PatchCounters()[slot]++;  // both lists came from this pass's top
            sRllRes = sRllTown = sRllVerRes = sRllVerTown = null;
        }

        public class RllVerifyHook
        {
            public void VerifyHook()
            {
                VerifyOrig();
                try
                {
                    RllClose();
                    // only EA's own task: NRaas Register runs a task of its own, never comes through EA's FillInWorldRole and would keep the empty lists
                    if (((RoleManager)(object)this).mRoleTask.Value != Simulator.CurrentTask.Value) { sRllPend = 0; return; }
                    PatchCounters()[kRllPasses]++;
                    sRllOpen = true; sRllLazy = ShortcutOn("rolelazylists"); sRllFilled = !sRllLazy; sRllUsed = false;
                    sRllTask = Simulator.CurrentTask.Value;
                    sRllPend = 2;
                }
                catch (Exception) { PatchCounters()[kRllErrors]++; sRllPend = 0; }
            }
            public void VerifyOrig() { } // receives RoleManager.VerifyRoleGivingObjectRoles' original body (after RoleNullPurge's hook)
        }

        public class RllHhHook
        {
            public static List<SimDescription> ResHook()
            {
                if (sRllPend != 2 || Simulator.CurrentTask.Value != sRllTask) { sRllPend = 0; return ResOrig(); }
                sRllPend = 1;
                if (!sRllLazy) return sRllRes = ResOrig();
                if (RoleLazyVerify) sRllVerRes = ResOrig();
                return sRllRes = new List<SimDescription>();
            }
            public static List<SimDescription> ResOrig() { return null; } // receives Household.AllSimsLivingInWorld's original body
            public static List<SimDescription> TownHook()
            {
                if (sRllPend != 1 || Simulator.CurrentTask.Value != sRllTask) { sRllPend = 0; return TownOrig(); }
                sRllPend = 0;
                if (!sRllLazy) return sRllTown = TownOrig();
                if (RoleLazyVerify) sRllVerTown = TownOrig();
                return sRllTown = new List<SimDescription>();
            }
            public static List<SimDescription> TownOrig() { return null; } // receives Household.AllTownieSimDescriptions()'s original body
        }

        public class RllTaskHook
        {
            public Role FillHook(Role.RoleType role, IRoleGiver roleGiver, List<SimDescription> residents, List<SimDescription> townies)
            {
                if (sRllOpen && ReferenceEquals(residents, sRllRes) && ReferenceEquals(townies, sRllTown))
                {
                    sRllUsed = true;
                    if (!sRllFilled)
                    {
                        sRllFilled = true;  // before the builders: a throw leaves EA's body with what it has, once
                        int[] c = PatchCounters();
                        try
                        {
                            residents.AddRange(Household.AllSimsLivingInWorld());
                            townies.AddRange(Household.AllTownieSimDescriptions());
                            if (sRllVerRes != null && sRllVerTown != null)
                            {
                                c[kRllCmp]++;
                                if (!RllSame(sRllVerRes, residents) || !RllSame(sRllVerTown, townies)) c[kRllMismatch]++;
                            }
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { c[kRllErrors]++; }
                    }
                }
                return FillOrig(role, roleGiver, residents, townies);
            }
            public Role FillOrig(Role.RoleType role, IRoleGiver roleGiver, List<SimDescription> residents, List<SimDescription> townies) { return null; } // receives RoleManagerTask.FillInWorldRole's original body (after DoorGen's hook)
        }
    }
}
