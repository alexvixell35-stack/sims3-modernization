using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;

namespace Ts3Fixes
{
    // leftoversoonest harness check (docs/2186). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LeftoverSoonestCheck run: the pure pick rule (rows), then live: fridges whose shared inventory holds two or more
        //   leftovers the selected Sim could eat, and how many of those have plates with different spoil times.
        //   result  one line "leftoversoonest result (switch on|off): would 47010=, fixed 47011=, fixed hh 47012=, errors 47013=, same 47014="
        //           (also to ts3native.log for the queue's logRequire)
        public static object LeftoverSoonestCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("leftoversoonest");
            if (what == "result")
            {
                string line = "leftoversoonest result (switch " + (on ? "on" : "off") + "): would 47010=" + c[47010] + ", fixed 47011=" + c[47011]
                    + ", fixed hh 47012=" + c[47012] + ", errors 47013=" + c[47013] + ", same 47014=" + c[47014];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "leftoversoonest <run|result>";
            bool rows = LsPick(new float[] { 20f, 2f, 9f }, 0) == 1      // a sooner plate than EA's pick: taken
                && LsPick(new float[] { 20f, 2f, 9f }, 1) == 1           // EA's pick is the soonest: kept
                && LsPick(new float[] { 5f, 5f, 9f }, 1) == 1            // EA's pick ties for soonest: kept (stays random)
                && LsPick(new float[] { 5f, 5f, 9f }, 2) == 0            // else the first of the soonest
                && LsPick(new float[] { 0f, 7f, 0f }, 0) == 1            // no alarm counts as last
                && LsPick(new float[] { 0f, 0f }, 1) == 1                // nothing spoils: EA's pick
                && LsPick(new float[] { 3f }, 0) == 0;
            bool bound = LsBind();
            int fridges = 0, differ = 0;
            Sim sel = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            if (bound && sel != null)
                foreach (Fridge f in Sims3.Gameplay.Queries.GetObjects<Fridge>())
                {
                    List<ServingContainer> list = LsCandidates(sel, f);
                    if (list == null || list.Count < 2) continue;
                    fridges++;
                    float[] h = LsHours(list);
                    for (int i = 1; i < h.Length; i++) if (h[i] != h[0]) { differ++; break; }
                }
            string verdict = !rows || !bound ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "leftoversoonest check (switch " + (on ? "on" : "off") + "): rows=" + rows + " bound=" + bound + " hook=" + EpSwapCount(typeof(LsHook))
                + "; live: " + fridges + " fridges with 2+ leftovers for the selected Sim, " + differ + " with different spoil times; verdict: " + verdict
                + "; would 47010=" + c[47010] + ", fixed 47011=" + c[47011] + ", fixed hh 47012=" + c[47012] + ", errors 47013=" + c[47013] + ", same 47014=" + c[47014];
        }
    }
}
