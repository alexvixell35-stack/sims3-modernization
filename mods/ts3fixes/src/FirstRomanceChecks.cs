using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of FirstRomance.cs (docs/12620). Real: EA's relationship change and moodlets.
    // SIMULATED: the moodlet is given and the relationship levels are set by the test.
    public static partial class Fixes
    {
        static bool FrkGive(Sim s)
        {
            s.BuffManager.RemoveElement(BuffNames.FirstRomance);
            s.BuffManager.AddElement(BuffNames.FirstRomance, Origin.FromSocialization);
            return s.BuffManager.HasElement(BuffNames.FirstRomance);
        }

        static string FrkRun()
        {
            List<Sim> t = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (t.Count == 3) break;
                if (!s.IsNPC || !s.SimDescription.IsHuman || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.HasActiveRole || s.Partner != null || s.Household == null || s.Household.LotHome == null) continue;
                bool ok = true;
                foreach (Sim o in t) if (o.Household == s.Household || o.Genealogy.IsBloodRelated(s.Genealogy) || !FrkNeverRomantic(o.SimDescription, s.SimDescription)) ok = false;
                if (ok || t.Count == 1 && t[0].Household != s.Household && !t[0].Genealogy.IsBloodRelated(s.Genealogy)) t.Add(s);
            }
            if (t.Count < 3) return "too few single townspeople; verdict: SETUP";
            Sim a = t[0], love = t[1], other = t[2];
            LongTermRelationship ao = Relationship.Get(a, other, true).LTR, al = Relationship.Get(a, love, true).LTR;
            ao.ForceChangeState(LongTermRelationshipTypes.Acquaintance);
            if (ao.CurrentLTR != LongTermRelationshipTypes.Acquaintance || !FrkGive(a)) return "no setup; verdict: SETUP";
            ao.ForceChangeState(LongTermRelationshipTypes.Friend);
            bool friend = ao.CurrentLTR == LongTermRelationshipTypes.Friend, kept = a.BuffManager.HasElement(BuffNames.FirstRomance);
            al.ForceChangeState(LongTermRelationshipTypes.RomanticInterest);
            bool romance = al.CurrentLTR == LongTermRelationshipTypes.RomanticInterest && FrkGive(a);
            al.ForceChangeState(LongTermRelationshipTypes.Friend);
            bool ended = !a.BuffManager.HasElement(BuffNames.FirstRomance);
            a.BuffManager.RemoveElement(BuffNames.FirstRomance);
            return "a new friend is made: " + friend + ", First Romance stays: " + kept + "; a romance is there: " + romance + ", it ends and the moodlet goes: " + ended
                + "; verdict: " + (!friend || !romance || !ended ? "WRONG" : kept ? "FIXED" : "BROKEN");
        }

        public static object FirstRomanceCheck(string what)
        {
            string line = "firstromance " + what + " (switch " + (ShortcutOn("firstromance") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kFrkWould + "=" + (c[kFrkWould] > 0 ? 1 : 0) + ", done " + (kFrkWould + 1) + "=" + (c[kFrkWould + 1] > 0 ? 1 : 0) + ", errors " + (kFrkWould + 2) + "=" + c[kFrkWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kFrkWould + i] = 0;
                    line += FrkRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
