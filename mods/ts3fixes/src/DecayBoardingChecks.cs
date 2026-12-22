using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // decayboarding harness check (docs/3005). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DecayBoardingCheck run: the rule rows (the owner-at-boarding-school pair is skipped only with the switch on) and,
        //   live, the pairs of the save each decay path would skip for it: EA's path (the DecayAll hook's list, easpreaddecay
        //   off) and our copy (EaSpread.cs DecayExcludedOwner, easpreaddecay on). Both must name the same pairs.
        //   result  one line "decayboarding result (switch on|off, easpreaddecay on|off): would 31640=, fixed 31641=,
        //           errors 31642=, ea runs 31643=" (also to ts3native.log for the queue's logRequire)
        public static object DecayBoardingCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("decayboarding");
            string head = "(switch " + (on ? "on" : "off") + ", easpreaddecay " + (ShortcutOn("easpreaddecay") ? "on" : "off") + ")";
            string counters = "would 31640=" + c[kDbsWould] + ", fixed 31641=" + c[kDbsFixed] + ", errors 31642=" + c[kDbsErrors] + ", ea runs 31643=" + c[kDbsEaRuns];
            if (what == "result")
            {
                string line = "decayboarding result " + head + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "decayboarding <run|result>";
            bool rows = DbsSkip(true, true) && !DbsSkip(true, false) && !DbsSkip(false, true) && !DbsSkip(false, false);
            int students = 0, ea = -1, ours = 0, mismatch = 0;
            Dictionary<Relationship, bool> eaSet = new Dictionary<Relationship, bool>();
            if (sDbsGenie != null) { foreach (Relationship r in DbsEaPairs()) eaSet[r] = true; ea = eaSet.Count; }
            foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
            {
                if (kv.Key == null || kv.Value == null) continue;
                if (kv.Key.IsEnrolledInBoardingSchool()) students++;
                foreach (KeyValuePair<SimDescription, Relationship> p in kv.Value)
                {
                    if (p.Value == null || kv.Key.SimDescriptionId >= p.Key.SimDescriptionId) continue;
                    if (sGenieRel == null || DecayExcluded(p.Value, p.Key) || kv.Key.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.LongDistanceFriend)) continue;
                    bool oursSkips = DbsCase(kv.Key, p.Key, false);  // our copy's extra skip, switch aside
                    if (oursSkips) ours++;
                    if (ea >= 0 && oursSkips != eaSet.ContainsKey(p.Value)) mismatch++;
                }
            }
            bool agree = ea < 0 || (mismatch == 0 && ea == ours);
            string verdict = !rows || !agree ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "decayboarding check " + head + ": rows=" + rows + "; live: " + students + " Sims at boarding school with relationships, owner-side pairs EA's path "
                + (ea < 0 ? "n/a (hook not in)" : ea.ToString()) + ", our copy " + ours + ", mismatches " + mismatch + "; verdict: " + verdict + "; " + counters;
        }
    }
}
