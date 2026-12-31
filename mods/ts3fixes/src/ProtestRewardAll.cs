using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // protestrewardall (docs/12643), ON by default (EA bug). No tuning change, nothing new in a save.
    // A won protest for happiness, skills or grades gives the household a moodlet. EA's loop uses CreatedSim without a test, so it throws at the first member
    // without a body (at boarding school) and everybody after him gets nothing. Here: EA's method runs, then the members after him get the same moodlet.
    public static partial class Fixes
    {
        const int kPraWould = 121182;  // members left out (off) / moodlets given (on) / errors

        // The members EA's loop never reaches. Empty when everybody has a body: EA's method is then left alone.
        static List<Sim> PraMissed()
        {
            List<Sim> missed = new List<Sim>();
            Household h = Household.ActiveHousehold;
            if (h == null) return missed;
            bool stopped = false;
            foreach (SimDescription d in h.SimDescriptions)
            {
                if (d.CreatedSim == null) stopped = true;
                else if (stopped && d.CreatedSim.BuffManager != null) missed.Add(d.CreatedSim);
            }
            return missed;
        }

        // Before EA's loop: null = nothing to do here (nobody is missed, or the switch is off).
        static List<Sim> PraBefore(bool on)
        {
            try
            {
                List<Sim> missed = PraMissed();
                if (missed.Count == 0) return null;
                if (on) return missed;
                PatchCounters()[kPraWould] += missed.Count;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPraWould + 2]++; }
            return null;
        }

        static void PraGive(List<Sim> missed, BuffNames buff)
        {
            foreach (Sim s in missed)
            {
                try { if (s.BuffManager.AddElement(buff, Origin.FromImprovedProtest)) PatchCounters()[kPraWould + 1]++; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPraWould + 2]++; }
            }
        }

        static void ApplyProtestRewardAll()
        {
            Patch(typeof(ImprovedProtestSituation.ProtestOutcomeVictory), "GiveLifetimeHappiness", Type.EmptyTypes, typeof(PraHook), "HappyHook", "HappyOrig");
            Patch(typeof(ImprovedProtestSituation.ProtestOutcomeVictory), "AffectSkills", Type.EmptyTypes, typeof(PraHook), "SkillsHook", "SkillsOrig");
            Patch(typeof(ImprovedProtestSituation.ProtestOutcomeVictory), "AffectAcademics", Type.EmptyTypes, typeof(PraHook), "GradesHook", "GradesOrig");
        }

        // EA's method shows its message first and then loops, so it runs once and only its known exception ends here.
        public abstract class PraHook : ImprovedProtestSituation.ProtestOutcomeVictory
        {
            public void HappyHook()
            {
                List<Sim> missed = PraBefore(ShortcutOn("protestrewardall"));
                if (missed == null) { HappyOrig(); return; }
                try { HappyOrig(); } catch (NullReferenceException) { }
                PraGive(missed, BuffNames.HappilyEverAfter);
            }
            public void HappyOrig() { } // receives ProtestOutcomeVictory.GiveLifetimeHappiness

            public void SkillsHook()
            {
                List<Sim> missed = PraBefore(ShortcutOn("protestrewardall"));
                if (missed == null) { SkillsOrig(); return; }
                try { SkillsOrig(); } catch (NullReferenceException) { }
                PraGive(missed, BuffNames.IncreasedUnderstanding);
            }
            public void SkillsOrig() { } // receives ProtestOutcomeVictory.AffectSkills

            public void GradesHook()
            {
                List<Sim> missed = PraBefore(ShortcutOn("protestrewardall"));
                if (missed == null) { GradesOrig(); return; }
                try { GradesOrig(); } catch (NullReferenceException) { }
                PraGive(missed, BuffNames.ImprovedAcademicPerformanceFromProtest);
            }
            public void GradesOrig() { } // receives ProtestOutcomeVictory.AffectAcademics
        }
    }
}
