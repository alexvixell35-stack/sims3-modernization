using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Insect;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // beeattackstale / beeattackstalehh (tunings kBeeAttackStale / kBeeAttackStaleHousehold, off by default; docs/2345). EA bug
    // fix in the beekeeping box (Seasons).
    //
    // [verified, decompiled] When the bees attack the Sim using the box, BeekeepingBox stores that Sim in mCurrentAttackTarget
    // (saved) and arms a repeating "CheckForBeeAttackEnding" alarm on the Sim; only that alarm sets the field back to null.
    // Feed, Clean, Harvest and Smoke Out refuse while the field is set. A Sim's alarms are removed when the Sim is disposed
    // (AlarmManager.OnDispose), so when the attacked Sim leaves the world during the attack (a visitor going home, a Sim
    // moved out), the field keeps the disposed Sim for good: the box refuses all four interactions, and the box's own reset
    // (DoReset) throws on the disposed Sim's InteractionQueue (Sim.Dispose sets it to null), so a reset does not free it either.
    // Fix: before those Tests and before DoReset, a stored Sim that has been destroyed or disposed is released the way EA's
    // alarm releases it (the attack effect is stopped, the field is set to null). A live attack is left to EA's alarm.
    // The field is saved box data: a box on the active household's home lot, or a household or unknown-scope Sim, needs
    // beeattackstalehh.
    //
    // Counters: [12700] stale attack targets cleared (non-household), [12701] cleared (household), [12702] household left to EA
    // (beeattackstalehh off), [12703] stale targets seen with both switches off, [12704] errors.
    // Check: BeeAttackStaleChecks.cs.
    public static partial class Fixes
    {
        const int kBasNpc = 12700, kBasHh = 12701, kBasHhLeft = 12702, kBasSeenOff = 12703, kBasErrors = 12704;
        const BindingFlags kBasAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sBasTarget = typeof(BeekeepingBox).GetField("mCurrentAttackTarget", kBasAll);
        static readonly MethodInfo sBasVfx = typeof(BeekeepingBox).GetMethod("BeeAttackVfxCleanup", kBasAll, null, Type.EmptyTypes, null);

        static void ApplyBeeAttackStale()
        {
            if (sBasTarget == null) { AppliedLog().Add("beeattackstale: BeekeepingBox.mCurrentAttackTarget not found, not patched"); return; }
            Type[] test = { typeof(Sim), typeof(BeekeepingBox), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Type feed = BasDef("Feed"), clean = BasDef("Clean"), harvest = BasDef("Harvest"), smoke = BasDef("SmokeOut");
            if (feed != null) Patch(feed, "Test", test, typeof(BasFeedHook), "TestHook", "TestOrig");
            if (clean != null) Patch(clean, "Test", test, typeof(BasCleanHook), "TestHook", "TestOrig");
            if (harvest != null) Patch(harvest, "Test", test, typeof(BasHarvestHook), "TestHook", "TestOrig");
            if (smoke != null) Patch(smoke, "Test", test, typeof(BasSmokeHook), "TestHook", "TestOrig");
            Type ri = typeof(GameObject).GetNestedType("ResetInformation", kBasAll);
            if (ri == null) AppliedLog().Add("beeattackstale: GameObject+ResetInformation not found, DoReset not patched");
            else Patch(typeof(BeekeepingBox), "DoReset", new Type[] { ri }, typeof(BasResetHook), "ResetHook", "ResetOrig");
        }

        static Type BasDef(string name)
        {
            Type ii = typeof(BeekeepingBox).GetNestedType(name, kBasAll);
            Type def = ii == null ? null : ii.GetNestedType("Definition", kBasAll);
            if (def == null) AppliedLog().Add("beeattackstale: BeekeepingBox+" + name + "+Definition not found, not patched");
            return def;
        }

        // ---- decision (also used by the check): 0 = leave, 1 = release the stale target, 2 = household left to EA ----
        internal static int BasDecide(bool on, bool onHh, bool household, bool stale)
        {
            if (!stale) return 0;  // no target, or a live attack: EA's alarm ends it
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        // A target that has been destroyed or disposed (EA's alarm on it is gone).
        internal static bool BasStale(Sim s)
        {
            return s != null && (s.HasBeenDestroyed || s.InteractionQueue == null);
        }

        static void BasSweep(BeekeepingBox box)
        {
            int[] c = PatchCounters();
            try
            {
                if (box == null || sBasTarget == null) return;
                Sim s = sBasTarget.GetValue(box) as Sim;
                if (!BasStale(s)) return;
                bool on = ShortcutOn("beeattackstale"), onHh = ShortcutOn("beeattackstalehh");
                if (!on && !onHh) { c[kBasSeenOff]++; return; }
                SimDescription d = null;
                try { d = s.SimDescription; } catch (Exception) { }
                Household active = Household.ActiveHousehold;
                bool hh = d == null || IsPlayerDesc(d) || (active != null && box.LotCurrent != null && box.LotCurrent == active.LotHome);
                int r = BasDecide(on, onHh, hh, true);
                if (r == 2) { c[kBasHhLeft]++; return; }
                if (r != 1) return;
                if (sBasVfx != null) { try { sBasVfx.Invoke(box, null); } catch (Exception) { c[kBasErrors]++; } }  // EA's alarm stops the effect
                sBasTarget.SetValue(box, null);  // EA's alarm release
                c[hh ? kBasHh : kBasNpc]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kBasErrors]++; }
        }

        public class BasFeedHook
        {
            public bool TestHook(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                BasSweep(target);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // BeekeepingBox+Feed+Definition.Test
        }

        public class BasCleanHook
        {
            public bool TestHook(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                BasSweep(target);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // BeekeepingBox+Clean+Definition.Test
        }

        public class BasHarvestHook
        {
            public bool TestHook(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                BasSweep(target);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // BeekeepingBox+Harvest+Definition.Test
        }

        public class BasSmokeHook
        {
            public bool TestHook(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                BasSweep(target);
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, BeekeepingBox target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // BeekeepingBox+SmokeOut+Definition.Test
        }

        public class BasResetHook
        {
            public void ResetHook(object resetInformation)
            {
                BasSweep((BeekeepingBox)(object)this);  // before EA's DoReset, which throws on a disposed target
                ResetOrig(resetInformation);
            }
            public void ResetOrig(object resetInformation) { } // BeekeepingBox.DoReset
        }
    }
}
