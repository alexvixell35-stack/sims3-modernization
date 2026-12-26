using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // guestfoodleak harness check (docs/2543). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GuestFoodLeakCheck run: rows for the orphan rule (out of the world and unreferenced -> destroy; in the world, in an
        //   inventory, carried, already destroyed or still queued -> keep), then a live count of queued TakeFoodToLot trips
        //   and how many carry a prepared meal. Force test: force a guest's food trip (PushComeToParty with
        //   ShouldGuestBringFood forced by the harness), cancel the guest's queue at once, read `result`: 13425 +1 with the
        //   switch on, 0 with it off.
        //   result  counters 13425-13427, 14180; also written to ts3native.log as
        //           "guestfoodleak result (switch on|off): would 14180=n, fixed 13425=n, errors 13427=n, kept 13426=n"
        //           (forced repro guestfoodleak-force, queue force-guestfoodleak-1221)
        public static object GuestFoodLeakCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "guestfoodleak: destroyed 13425=" + c[13425] + ", kept queued 13426=" + c[13426] + ", errors 13427=" + c[13427] + ", would 14180=" + c[14180];
            if (what == "result")
            {
                string line = "guestfoodleak result (switch " + (ShortcutOn("guestfoodleak") ? "on" : "off") + "): would 14180=" + c[14180] + ", fixed 13425=" + c[13425]
                    + ", errors 13427=" + c[13427] + ", kept 13426=" + c[13426];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "guestfoodleak <run|result>";
            bool rows = GflOrphan(true, false, false, false, false) && !GflOrphan(true, true, false, false, false)
                && !GflOrphan(true, false, true, false, false) && !GflOrphan(true, false, false, true, false)
                && !GflOrphan(false, false, false, false, false) && !GflOrphan(true, false, false, false, true)
                && !GflPlaced(true, Vector3.OutOfWorld) && !GflPlaced(false, Vector3.Origin) && GflPlaced(true, Vector3.Origin);
            int trips = 0, meals = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                {
                    if (!(ii is TakeFoodToLot)) continue;
                    trips++;
                    TakeFoodToLot.Definition d = ii.InteractionDefinition as TakeFoodToLot.Definition;
                    if (d != null && d.FoodToBring != null) meals++;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : sGflOn ? "FIXED" : "BROKEN";
            return "guestfoodleak check (switch " + (sGflOn ? "on" : "off") + ", cleanup swap " + (sSwapsByHook.ContainsKey(typeof(B12CvHook)) ? "in" : "missing")
                + "): rows=" + rows + "; live: " + trips + " queued food trips, " + meals + " with a meal; verdict: " + verdict + "; " + counters;
        }
    }
}
