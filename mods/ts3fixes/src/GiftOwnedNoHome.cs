using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // giftownednohome (tuning kGiftOwnedNoHome, ON by default; docs/5103). Give Gift's "Spoiled already owns it" check throws
    // for a Sim with no home lot.
    //
    // [verified, decompiled Sim.GiveGift.DoesSimAlreadyOwnObject] it scans the Sim's inventory and the family inventory
    // (FindAll copies) and ends with s.LotHome.GetObjects<GameObject>() with no null check. CalculateAcceptReject (the
    // GiveGiftAccept ProcTest) calls it for a target with the Spoiled buff once the kChanceSpoiledRejectBecauseAlreadyHave roll
    // passes, and DoAcceptReject calls it again for the notice. A Spoiled child with no home lot (a townie household, or any
    // household that moved out) throws NullReferenceException inside social rule evaluation, so the Give Gift social fails.
    // Fix: the same three checks, the lot scan only when there is a home lot; the inventory scans use EA's Inventory.Find
    // (stops at the first match, no list copy) with the same test. Read-only: all Sims.
    //
    // Counters: [44230] checks answered with no home lot, [44231] would (switch off: EA throws), [44232] errors, [44233]
    // checks answered with a home lot (early-exit scans).
    // Check: GiftOwnedNoHomeCheck (run | result | force).
    public static partial class Fixes
    {
        const int kGonFixed = 44230, kGonWould = 44231, kGonErrors = 44232, kGonHome = 44233;

        static void ApplyGiftOwnedNoHome()
        {
            if (!ShortcutOn("giftownednohome")) return;
            Patch(typeof(Sim.GiveGift), "DoesSimAlreadyOwnObject", null, typeof(GonHook), "OwnHook", "OwnOrig");
        }

        // Pure: does the check scan the home lot? EA (off): always (throws without one); fix: only with one.
        internal static bool GonScanLot(bool on, bool hasHome) { return !on || hasHome; }

        static bool GonSameKey(IGameObject o, object key) { return o != null && o.GetResourceKey() == (ResourceKey)key; }
        static readonly ItemTestFunction sGonKeyFn = GonSameKey;

        public class GonHook
        {
            public static bool OwnHook(Sim s, GameObject givenObject)
            {
                if (s == null || givenObject == null) return OwnOrig(s, givenObject);
                int[] c = PatchCounters();
                bool hasHome = s.LotHome != null;
                if (!ShortcutOn("giftownednohome")) { if (!hasHome) c[kGonWould]++; return OwnOrig(s, givenObject); }
                try
                {
                    ResourceKey key = givenObject.GetResourceKey();
                    c[hasHome ? kGonHome : kGonFixed]++;
                    if (s.Inventory != null && s.Inventory.Find<GameObject>(sGonKeyFn, key, true) != null) return true;
                    if (s.Household != null && s.Household.SharedFamilyInventory != null && s.Household.SharedFamilyInventory.Inventory != null
                        && s.Household.SharedFamilyInventory.Inventory.Find<GameObject>(sGonKeyFn, key, true) != null) return true;
                    if (!GonScanLot(true, hasHome)) return false;
                    foreach (GameObject g in s.LotHome.GetObjects<GameObject>())
                        if (g.GetResourceKey() == key) return true;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGonErrors]++; }
                return false;
            }
            public static bool OwnOrig(Sim s, GameObject givenObject) { return false; } // Sim.GiveGift.DoesSimAlreadyOwnObject
        }

        // GiftOwnedNoHomeCheck run     pure rows
        //                      force   an instantiated Sim with no home lot (townie, service Sim) and any object: EA's
        //                              DoesSimAlreadyOwnObject (private, by reflection, as the Spoiled branch calls it).
        //                              "giftownednohome force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                      result  "giftownednohome result (switch on|off): would 44231=<n>, fixed 44230=<n>, ..., errors 44232=<n>"
        public static object GiftOwnedNoHomeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("giftownednohome");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "giftownednohome result " + sw + ": would 44231=" + c[kGonWould] + ", fixed 44230=" + c[kGonFixed] + ", with home 44233=" + c[kGonHome]
                    + ", errors 44232=" + c[kGonErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = GonScanLot(false, false) && GonScanLot(true, true) && !GonScanLot(true, false) && GonScanLot(false, true);
                return "giftownednohome check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "giftownednohome <run|result|force>";
            System.Reflection.MethodInfo m = typeof(Sim.GiveGift).GetMethod("DoesSimAlreadyOwnObject", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (m == null) return "giftownednohome force " + sw + ": DoesSimAlreadyOwnObject not found; verdict: NOBUG";
            Sim sim = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.LotHome == null && s.Household != null && s.Inventory != null
                    && s.SimDescription != null && s.SimDescription.IsHuman) { sim = s; break; }
            if (sim == null) return "giftownednohome force " + sw + ": no instantiated human Sim without a home lot; verdict: NOBUG";
            GameObject obj = null;
            if (sim.LotCurrent != null)
            foreach (GameObject g in Sims3.Gameplay.Queries.GetObjects<GameObject>(sim.LotCurrent))
                if (g != null && !(g is Sim) && !g.HasBeenDestroyed) { obj = g; break; }
            if (obj == null) return "giftownednohome force " + sw + ": no object near " + sim.FullName + "; verdict: NOBUG";
            int f0 = c[kGonFixed], w0 = c[kGonWould], e0 = c[kGonErrors];
            string res;
            try { res = "returned " + m.Invoke(null, new object[] { sim, obj }); }
            catch (System.Reflection.TargetInvocationException e) { res = "threw " + (e.InnerException != null ? e.InnerException.GetType().Name : e.GetType().Name); }
            int fixd = c[kGonFixed] - f0, would = c[kGonWould] - w0, err = c[kGonErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 && res.StartsWith("returned") ? "FIXED" : "NOBUG")
                : (would > 0 && fixd == 0 && res.StartsWith("threw") ? "BROKEN" : "NOBUG");
            string line2 = "giftownednohome force " + sw + ": " + sim.FullName + " (no home lot), " + obj.GetType().Name + ": check " + res
                + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
