using System;
using System.Collections;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // daycareproblemtrait harness check (docs/2912). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DaycareProblemTraitCheck run: decision rows of DptAction, whether the dictionary has the entry (ours or another's) and whether
        //   EA's GetTraitFromDictionary finds it.
        //   result  one line "daycareproblemtrait result (switch on|off): would 30691=, fixed 30690=, errors 30692="
        //           (also to ts3native.log for the queue's logRequire)
        //   force   the dictionary entry synced to the runtime switch, then EA's own AddHiddenElement of the trait on an NPC child
        //           (as DaycareChildManagerProblemChild's ctor does) and EA's RemoveElement after the read. One line
        //           "daycareproblemtrait force (switch on|off): ...; verdict: BROKEN|FIXED|UNEXPECTED".
        public static object DaycareProblemTraitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("daycareproblemtrait");
            string counters = "would 30691=" + c[kDptWould] + ", fixed 30690=" + c[kDptRegistered] + ", errors 30692=" + c[kDptErrors];
            if (what == "result")
            {
                string line = "daycareproblemtrait result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what == "force") return DptForce(on);
            if (what != "run") return "daycareproblemtrait <run|force|result>";
            bool rows = DptAction(true, false, false) == 1 && DptAction(true, true, false) == 0 && DptAction(false, true, true) == -1
                && DptAction(false, true, false) == 0 && DptAction(false, false, false) == 2;
            IDictionary d = sDptDict == null ? null : sDptDict.GetValue(null) as IDictionary;
            object key = (ulong)TraitNames.DaycareProblemChildHiddenTrait;
            object cur = d != null && d.Contains(key) ? d[key] : null;
            Trait t = TraitManager.GetTraitFromDictionary(TraitNames.DaycareProblemChildHiddenTrait);
            return "daycareproblemtrait check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; entry " + (cur == null ? "none" : object.ReferenceEquals(cur, sDptOurs) ? "ours" : "another's")
                + ", EA lookup " + (t != null ? "found (hidden " + t.IsHidden + ")" : "null") + "; " + counters;
        }
    
        static string DptForce(bool on)
        {
            int[] c = PatchCounters();
            int w0 = c[kDptWould], f0 = c[kDptRegistered], e0 = c[kDptErrors];
            DaycareProblemTraitSync();
            TraitNames tn = TraitNames.DaycareProblemChildHiddenTrait;
            SimDescription child = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                if (d == null || d.TraitManager == null || !d.IsHuman || !d.ChildOrBelow || s.IsSelectable || d.TraitManager.HasElement(tn)) continue;
                if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                child = d; break;
            }
            if (child == null)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    SimDescription d = s == null || s.HasBeenDestroyed ? null : s.SimDescription;
                    if (d == null || d.TraitManager == null || !d.IsHuman || s.IsSelectable || d.TraitManager.HasElement(tn)) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    child = d; break;
                }
            if (child == null) return "daycareproblemtrait force (switch " + (on ? "on" : "off") + "): no NPC found; verdict: UNEXPECTED";
            bool added = false, has = false;
            try
            {
                added = child.TraitManager.AddHiddenElement(tn); // EA's own call (DaycareChildManagerProblemChild ctor)
                has = child.TraitManager.HasElement(tn);
            }
            finally { if (child.TraitManager.HasElement(tn)) child.TraitManager.RemoveElement(tn); } // EA's own removal (problem solved)
            int would = c[kDptWould] - w0, fixd = c[kDptRegistered] - f0, err = c[kDptErrors] - e0;
            bool entry = TraitManager.GetTraitFromDictionary(tn) != null;
            string verdict = err > 0 ? "UNEXPECTED" : !on && !added && !has && !entry ? "BROKEN" : on && added && has && entry ? "FIXED" : "UNEXPECTED";
            return "daycareproblemtrait force (switch " + (on ? "on" : "off") + "): " + child.FullName + " (" + child.Age + "): EA AddHiddenElement " + added + ", HasElement " + has
                + ", dictionary entry " + (entry ? "found" : "missing") + "; would 30691 +" + would + ", fixed 30690 +" + fixd + ", errors 30692 +" + err + "; verdict: " + verdict;
        }
    }
}
