using System;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // giftexistfast (tuning kGiftExistFast, ON by default; docs/5105). Give Gift's availability test copies both inventories.
    //
    // [verified, decompiled Sim.GiveGift.Definition.DoesGiftForTargetSimExist] it allocates an unused List<GameObject>, then
    // calls FindAll<GameObject>(checkInUse: true) on the Sim's inventory and on the family inventory (full copies: hundreds of
    // items in a large family inventory) and runs CanObjectBeGivenAsGift (up to four native calls plus target.Inventory.CanAdd)
    // on each item until one passes. It runs per target Sim each time the social menu is built (the social is auto="False",
    // so not in autonomy).
    // Fix: EA's Inventory.Find with the same test (CanObjectBeGivenAsGift, Sim inventory first, then the family inventory):
    // it stops at the first giftable item and copies nothing. Same answer, except that Find skips in-use items and FindAll
    // also skips items of a stack marked in use as a whole (rare; such an item fails CanObjectBeGivenAsGift's own InUse test
    // in most cases anyway). A missing household gives false instead of EA's NullReferenceException. All Sims.
    //
    // Counters: [44250] tests answered by the early-exit scan, [44251] would (switch off: EA's copying scan ran), [44252]
    // errors (EA's method then runs).
    // Check: GiftExistFastCheck (run | result | force).
    public static partial class Fixes
    {
        const int kGefFixed = 44250, kGefWould = 44251, kGefErrors = 44252;

        static void ApplyGiftExistFast()
        {
            if (!ShortcutOn("giftexistfast")) return;
            Patch(typeof(Sim.GiveGift.Definition), "DoesGiftForTargetSimExist", null, typeof(GefHook), "ExistHook", "ExistOrig");
        }

        class GefCtx { public Sim Actor, Target; public bool FromSim; }

        static bool GefGiftable(IGameObject o, object d)
        {
            GefCtx x = (GefCtx)d;
            GameObject g = o as GameObject;
            return g != null && Sim.GiveGift.CanObjectBeGivenAsGift(x.Actor, x.Target, g, x.FromSim);
        }
        static readonly ItemTestFunction sGefFn = GefGiftable;

        // Pure: items EA's scan touches before its answer (two full copies) vs the early-exit scan (up to the first hit).
        internal static int GefTouched(bool on, int simItems, int famItems, int firstHit)
        {
            if (!on) return simItems + famItems;
            return firstHit < 0 ? simItems + famItems : firstHit + 1;
        }

        static bool GefFast(Sim actor, Sim target)
        {
            GefCtx ctx = new GefCtx();
            ctx.Actor = actor; ctx.Target = target; ctx.FromSim = true;
            if (actor.Inventory != null && actor.Inventory.Find<GameObject>(sGefFn, ctx, true) != null) return true;
            Household h = actor.Household;
            if (h == null || h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null) return false;
            ctx.FromSim = false;
            return h.SharedFamilyInventory.Inventory.Find<GameObject>(sGefFn, ctx, true) != null;
        }

        public class GefHook
        {
            public static bool ExistHook(Sim actor, Sim target)
            {
                int[] c = PatchCounters();
                if (!ShortcutOn("giftexistfast") || actor == null) { c[kGefWould]++; return ExistOrig(actor, target); }
                try { bool r = GefFast(actor, target); c[kGefFixed]++; return r; }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGefErrors]++; }
                return ExistOrig(actor, target);
            }
            public static bool ExistOrig(Sim actor, Sim target) { return false; } // Sim.GiveGift.Definition.DoesGiftForTargetSimExist
        }

        // GiftExistFastCheck run     pure rows
        //                    force   the active Sim and another Sim on its lot (else any): EA's DoesGiftForTargetSimExist, timed,
        //                            and the answer compared with EA's own picker list (GetPossibleGiftsForSim non-empty).
        //                            "giftexistfast force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG" (BROKEN = EA's
        //                            copying scan ran)
        //                    result  "giftexistfast result (switch on|off): would 44251=<n>, fixed 44250=<n>, errors 44252=<n>"
        public static object GiftExistFastCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("giftexistfast");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "giftexistfast result " + sw + ": would 44251=" + c[kGefWould] + ", fixed 44250=" + c[kGefFixed] + ", errors 44252=" + c[kGefErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = GefTouched(false, 300, 200, 0) == 500 && GefTouched(true, 300, 200, 0) == 1 && GefTouched(true, 300, 200, -1) == 500;
                return "giftexistfast check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "giftexistfast <run|result|force>";
            Sim actor = Sim.ActiveActor, target = null;
            if (actor == null || actor.Household == null) return "giftexistfast force " + sw + ": no active Sim; verdict: NOBUG";
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && s != actor && !s.HasBeenDestroyed && s.Inventory != null && s.SimDescription != null && s.SimDescription.IsHuman)
                {
                    target = s;
                    if (s.LotCurrent == actor.LotCurrent) break;
                }
            if (target == null) return "giftexistfast force " + sw + ": no other Sim; verdict: NOBUG";
            int f0 = c[kGefFixed], w0 = c[kGefWould], e0 = c[kGefErrors];
            int items = actor.Inventory.AmountIn<GameObject>() + actor.Household.SharedFamilyInventory.Inventory.AmountIn<GameObject>();
            long t0 = DateTime.Now.Ticks;
            bool r = Sim.GiveGift.Definition.DoesGiftForTargetSimExist(actor, target);
            long us = (DateTime.Now.Ticks - t0) / 10;
            string picker = "?";
            System.Reflection.MethodInfo pm = typeof(Sim.GiveGift.Definition).GetMethod("GetPossibleGiftsForSim", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            try { System.Collections.ICollection l = pm != null ? pm.Invoke(null, new object[] { actor, target }) as System.Collections.ICollection : null; if (l != null) picker = (l.Count > 0).ToString(); }
            catch (ResetException) { throw; }
            catch (Exception) { }
            int fixd = c[kGefFixed] - f0, would = c[kGefWould] - w0, err = c[kGefErrors] - e0;
            string verdict = err > 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "giftexistfast force " + sw + ": " + actor.FullName + " -> " + target.FullName + ", " + items + " items in the two inventories, answer " + r
                + " (picker non-empty " + picker + "), " + us + " us; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
