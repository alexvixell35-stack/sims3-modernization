using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.CookingObjects;

namespace Ts3Fixes
{
    // dishbcastend harness check (docs/2450). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DishBcastEndCheck run: decision rows (a dish with a broadcaster and the switch on -> ended; no broadcaster or the
        //   switch off -> EA's Dispose alone), then live: dishes in the world with a dirty broadcaster, and broadcasters on the
        //   lots' reaction lists whose dish has been destroyed (the leak this fixes).
        //   result  counters 13020-13022
        public static object DishBcastEndCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "dishbcastend: ended 13020=" + c[kDbeEnded] + ", left (off) 13021=" + c[kDbeSeenOff] + ", errors 13022=" + c[kDbeErrors];
            if (what == "result") return counters;
            if (what != "run") return "dishbcastend <run|result>";
            bool on = ShortcutOn("dishbcastend");
            bool rows = DbeEnds(true, true) && !DbeEnds(false, true) && !DbeEnds(true, false) && !DbeEnds(false, false);
            int live = 0, leaked = 0;
            if (sDbeDirty != null && sDbePet != null)
            {
                foreach (ServingContainer sc in Sims3.Gameplay.Queries.GetObjects<ServingContainer>())
                    if (sc != null && !sc.HasBeenDestroyed && DbeHas(sc)) live++;
                FieldInfo saved = typeof(Lot).GetField("mSavedData", kInstAll);
                foreach (Lot lot in LotManager.AllLots)
                {
                    object sd = saved != null && lot != null ? saved.GetValue(lot) : null;
                    FieldInfo rf = sd != null ? sd.GetType().GetField("mReactions", kInstAll) : null;
                    List<ReactionBroadcaster> list = rf != null ? rf.GetValue(sd) as List<ReactionBroadcaster> : null;
                    if (list == null) continue;
                    foreach (ReactionBroadcaster rb in list)
                    {
                        ServingContainer d = rb != null ? rb.BroadcastingObject as ServingContainer : null;
                        if (d != null && d.HasBeenDestroyed) leaked++;
                    }
                }
            }
            string verdict = !rows ? "UNEXPECTED" : sDbeDirty == null || sDbePet == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "dishbcastend check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + live + " dishes with a dirty broadcaster, "
                + leaked + " lot reactions of destroyed dishes; verdict: " + verdict + "; " + counters;
        }
    }
}
