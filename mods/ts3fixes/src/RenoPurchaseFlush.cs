using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // renopurchaseflush (tuning kRenoPurchaseFlush, ON by default, restores EA intent; docs/4902).
    //
    // [verified, decompiled LotManager / GameObject / Household / InteriorDesigner] During build/buy every catalog placement
    // goes into GameObject's static sNewPurchases (OnHandToolPickupBase, flag JustPurchased), every moved object into
    // sObjectsPickedUpInBuildBuy, and every family funds change into sFundsDeltaInBuildBuy (Household.SetFamilyFunds while
    // sIsBuildBuyModeOn). ExitBuildBuyMode flushes them with DepreciateNewPurchasesAndSendBoughtEvent, which also nulls the
    // lists and zeroes the delta, but skips the call when InteriorDesigner.ActiveRenovation is set (an Interior Designer's
    // renovation of a client's lot: no depreciation and no "bought" events for the client's objects). Nothing clears the
    // lists in that branch. At the player's next normal build/buy exit the client lot's new objects get InitialDepreciation
    // (the client loses value), the active household gets kBoughtObject / kHighTechCollector / opportunity events for
    // objects it never bought, and the carried funds delta is reported as a home-value and funds change. Until then every
    // GameObject.Dispose anywhere does a List.Remove on the stale list. The Edit Town branch (SendBoughtEventForEditTownMode)
    // does not clear them either.
    // Fix: at the end of ExitBuildBuyMode (LotManager.ExitingBuildBuyMode, EA's own event) whatever EA left in the three
    // statics is dropped without events, as EA's own flush leaves them (null lists, zero delta). After EA's normal flush they
    // are already empty, so the handler does nothing there. No swap: an event subscriber, added only when on at load.
    //
    // Counters: [43020] would (switch off at runtime: an exit left the purchase state for the next session), [43021] fixed
    // (dropped), [43022] errors, [43023] objects dropped from the stale purchase list.
    // Check: RenoPurchaseFlushChecks.cs.
    public static partial class Fixes
    {
        const int kRpfWould = 43020, kRpfFixed = 43021, kRpfErrors = 43022, kRpfObjects = 43023;

        static readonly FieldInfo sRpfNew = typeof(GameObject).GetField("sNewPurchases", kStaticAll);
        static readonly FieldInfo sRpfPicked = typeof(GameObject).GetField("sObjectsPickedUpInBuildBuy", kStaticAll);
        static bool sRpfListening;

        static void ApplyRenoPurchaseFlush()
        {
            if (!ShortcutOn("renopurchaseflush")) return;
            if (sRpfNew == null || sRpfPicked == null) { AppliedLog().Add("renopurchaseflush: GameObject.sNewPurchases / sObjectsPickedUpInBuildBuy not found, not installed"); return; }
            try
            {
                World.OnWorldLoadFinishedEventHandler -= RpfWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += RpfWorldLoaded;
                RpfListen();
                sRpfListening = true;
            }
            catch (Exception e) { AppliedLog().Add("renopurchaseflush: events threw " + e.GetType().Name); }
        }

        // LotManager's static events: re-added on every world load (removed first, so never twice)
        static void RpfListen()
        {
            LotManager.ExitingBuildBuyMode -= RpfExit;
            LotManager.ExitingBuildBuyMode += RpfExit;
        }

        static void RpfWorldLoaded(object sender, EventArgs e)
        {
            try { RpfListen(); } catch (Exception) { PatchCounters()[kRpfErrors]++; }
        }

        // Pure (also used by the check): is there state left after the exit, and is it dropped?
        internal static bool RpfStale(bool newList, bool pickedList, float delta) { return newList || pickedList || delta != 0f; }
        internal static bool RpfDrop(bool on, bool stale) { return on && stale; }

        internal static int RpfLeft(out bool picked, out float delta)
        {
            List<GameObject> n = sRpfNew == null ? null : sRpfNew.GetValue(null) as List<GameObject>;
            picked = sRpfPicked != null && sRpfPicked.GetValue(null) != null;
            delta = GameObject.sFundsDeltaInBuildBuy;
            return n == null ? -1 : n.Count;
        }

        static void RpfExit()
        {
            int[] c = PatchCounters();
            try
            {
                bool picked;
                float delta;
                int n = RpfLeft(out picked, out delta);
                if (!RpfStale(n >= 0, picked, delta)) return;
                if (!RpfDrop(ShortcutOn("renopurchaseflush"), true)) { c[kRpfWould]++; return; }
                sRpfNew.SetValue(null, null);
                sRpfPicked.SetValue(null, null);
                GameObject.sFundsDeltaInBuildBuy = 0f;
                c[kRpfFixed]++;
                if (n > 0) c[kRpfObjects] += n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRpfErrors]++; }
        }
    }
}
