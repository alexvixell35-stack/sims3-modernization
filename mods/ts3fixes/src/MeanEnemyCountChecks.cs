using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // meanenemycount harness check (docs/3205), on the sim thread.
    //   force   the active Sim (the Mean-Spirited trait added for the call when missing, removed again): 200 calls of
    //           TraitFunctions.MeanTraitMoodPenaltyForEnemies, timed, against EA's own count over a copied array. Line
    //           "meanenemycount check (switch off|on): relationships <n>, enemies <e>, penalty <p>, same answer <bool>, us <t>;
    //           memo +a, counted +b, would +w, errors +e; verdict: BROKEN|FIXED|UNEXPECTED". BROKEN = EA's copying body ran
    //           (would +200); FIXED = one in-place count, the rest from the memo, the same answer.
    //   result  one line "meanenemycount result (switch on|off): memo 32856=, counted 32857=, would 32858=, errors 32859="
    public static partial class Fixes
    {
        public static object MeanEnemyCountCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("meanenemycount");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "memo 32856=" + c[kMeMemo] + ", counted 32857=" + c[kMeCounted] + ", would 32858=" + c[kMeWould] + ", errors 32859=" + c[kMeErrors];
            string line;
            if (what == "result") { line = "meanenemycount result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what != "force") return "meanenemycount <force|result>";
            Sim s = Sim.ActiveActor;
            if (s == null) return "meanenemycount check: no active Sim";
            bool added = false;
            Trait gone = null;  // makes room when the Sim has five traits, or one that excludes this one
            if (!s.HasTrait(TraitNames.MeanSpirited)) added = s.TraitManager.AddElement(TraitNames.MeanSpirited);
            if (!s.HasTrait(TraitNames.MeanSpirited))
                foreach (Trait t in new System.Collections.Generic.List<Trait>(s.TraitManager.List))
                {
                    if (!t.IsVisible) continue;
                    s.TraitManager.RemoveElement(t.Guid);
                    added = s.TraitManager.AddElement(TraitNames.MeanSpirited);
                    if (added) { gone = t; break; }
                    s.TraitManager.AddElement(t.Guid);
                }
            try
            {
                if (!s.HasTrait(TraitNames.MeanSpirited)) { line = "meanenemycount check " + sw + ": the active Sim did not take the Mean-Spirited trait; verdict: UNEXPECTED"; DiagLine(line); return line; }
                Relationship[] all = Relationship.GetRelationships(s);
                int ea = 0;
                foreach (Relationship r in all) if (r.AreEnemies()) ea++;
                float want = ea * TraitTuning.MeanTraitMoodPenaltyPerEnemy;
                sMeMemo.Remove(s.SimDescription.SimDescriptionId);
                int m0 = c[kMeMemo], k0 = c[kMeCounted], w0 = c[kMeWould], e0 = c[kMeErrors];
                bool same = true;
                float got = 0f;
                StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                t.Restart();
                for (int i = 0; i < 200; i++) { got = TraitFunctions.MeanTraitMoodPenaltyForEnemies(s); same &= got == want; }
                t.Stop();
                int m = c[kMeMemo] - m0, k = c[kMeCounted] - k0, w = c[kMeWould] - w0, e = c[kMeErrors] - e0;
                string v = e > 0 || !same ? "UNEXPECTED" : !on && w == 200 ? "BROKEN" : on && w == 0 && k >= 1 && m + k == 200 ? "FIXED" : "UNEXPECTED";
                line = "meanenemycount check " + sw + ": relationships " + all.Length + ", enemies " + ea + ", penalty " + got + ", same answer " + same + ", us " + t.GetElapsedTimeFloat().ToString("F0")
                    + "; memo +" + m + ", counted +" + k + ", would +" + w + ", errors +" + e + "; verdict: " + v;
            }
            finally { if (added) s.TraitManager.RemoveElement(TraitNames.MeanSpirited); if (gone != null) s.TraitManager.AddElement(gone.Guid); }
            DiagLine(line);
            return line;
        }
    }
}
