using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Register;

namespace Ts3Fixes
{
    // regrolenull (docs/2280): ShoppingRegister.BuyWithRegister.TryGetRegister(Sim tender) [verified, decompiled] tests
    // `role == null && role.RoleGivingObject == null`, the same typo as rolenullguard (docs/582 B5 §1), so a tender with no
    // role throws NullReferenceException instead of returning EA's false. BuyWithRegister.Run calls it after the customer has
    // routed to the tender's lot (master side, TryGetRegister(Target)) and again on the tender's side (TryGetRegister(Actor)),
    // so a register tender whose role ended at shift end while a purchase was queued throws in Run. rolenullguard hooks only
    // the barista and future-food waiter menus and tests; this Run path was not covered.
    // Fix: a null tender or a tender with no role gets EA's own false (Run then returns false, as for a role with no giver);
    // everyone else runs EA's body. ResortFoodStand overrides TryGetRegister with its own body and is not touched.
    // A null guard with EA's result for valid tenders, so no household variant. Swapped only when the switch is True at load.
    // Counters: [12520] tenders with no role answered false, [12521] seen with the switch off, [12522] errors (EA's body ran).
    // Check: tools/selftest/regrolenull.
    public static partial class Fixes
    {
        static void ApplyRegRoleNull()
        {
            if (Instantiator.kRegRoleNull)
                Patch(typeof(ShoppingRegister.BuyWithRegister), "TryGetRegister", new Type[] { typeof(Sim) }, typeof(RegRoleNullHook), "TryHook", "TryOrig");
        }

        public class RegRoleNullHook
        {
            public bool TryHook(Sim tender)
            {
                try
                {
                    bool tenderNull = tender == null || tender.SimDescription == null;
                    bool roleNull = !tenderNull && tender.SimDescription.AssignedRole == null;
                    if (tenderNull || roleNull)
                    {
                        if (RegRoleNullCore.Skip(ShortcutOn("regrolenull"), tenderNull, roleNull)) { PatchCounters()[12520]++; return false; }
                        PatchCounters()[12521]++;
                    }
                }
                catch (Exception) { PatchCounters()[12522]++; }
                return TryOrig(tender);
            }
            public bool TryOrig(Sim tender) { return false; } // receives ShoppingRegister.BuyWithRegister.TryGetRegister's original body
        }
    }
}
