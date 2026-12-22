using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // takeariskguard (docs/529 §4, EA bug, default off): Political.PoliticalTakeARisk, the political career's Take a Risk tone
    // result, updates the boss's and co-workers' liking through OwnerDescription.GetRelationship(x, true).LTR with no check
    // [verified, the same in simler90's core]. GetRelationship returns null for a null boss or a description that is no
    // longer valid, so .LTR throws after the outcome's notification, and a gone co-worker stops the co-worker loop with the
    // rest unchanged. With the switch on the hook runs the same outcome (one RandomUtil.GetFloat(1, 100) draw against EA's
    // tunables, the same notification, ShouldPromote, liking deltas) and skips only an update whose relationship is null.
    // Results equal vanilla wherever vanilla does not throw; the career owner may be a household Sim (EA bug fix, crash guard
    // only, fix-ea-bugs-too). Fields missing (another game version): EA's own method runs. [997] updates skipped.
    //
    // takeariskscale / takeariskscalehh (docs/2220, EA bug, default off): EA draws GetFloat(1, 100) but ships the outcome
    // chances on a 0-1 scale (0.1 / 0.3 / 0.4 / 0.2, "Range:0-1f"), so every Take a Risk ends in "Proposal fail" (boss and
    // co-workers like the Sim less). With the switch for the career owner's scope on, the same hook compares the draw with
    // the chances times TakeARiskScaleCore.Scale (100 for EA's 0-1 tuning, 1 for any other), so outcomes 1-4 come up 10 /
    // 30 / 40 / 20 % as tuned. The liking changes are save data, so a career of an active-household Sim (or of unknown
    // scope) needs takeariskscalehh. Counters: [12100] draws scaled, [12101] of them for a household career, [12102] errors
    // (EA's comparison kept), [16253] would (switch off for the scope: a draw against EA's 0-1 chances).
    public static partial class Fixes
    {
        static float RiskTunable(string name)
        {
            FieldInfo f = typeof(Political).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (f == null) throw new MissingFieldException("Political", name);
            return (float)f.GetValue(null);
        }

        static void RiskLiking(Career c, SimDescription d, float delta)
        {
            Relationship r = d != null ? c.OwnerDescription.GetRelationship(d, true) : null;
            if (r == null || r.LTR == null) { PatchCounters()[997]++; return; }
            r.LTR.UpdateLiking(delta);
        }

        static void RiskTns(Career c, string what)
        {
            c.ShowOccupationTNS(Localization.LocalizeString(c.OwnerDescription.IsFemale, "Gameplay/Careers/Political:" + what, c.OwnerDescription));
        }

        // takeariskscale scope: a career owner of the active household, or of unknown scope, counts as household.
        static bool RiskHousehold(SimDescription d)
        {
            Household act = Household.ActiveHousehold;
            if (d.Household == null || act == null || d.Household == act) return true;
            return d.CreatedSim != null && IsPlayerSim(d.CreatedSim);
        }

        // takeariskscale off for this career's scope: count a draw EA compares with its 0-1 chances (read-only).
        static void RiskWould()
        {
            try
            {
                if (TakeARiskScaleCore.Scale(RiskTunable("kChanceRiskOutcome1"), RiskTunable("kChanceRiskOutcome2"), RiskTunable("kChanceRiskOutcome3"),
                    RiskTunable("kChanceRiskOutcome4")) != 1f) PatchCounters()[16253]++;
            }
            catch (Exception) { PatchCounters()[12102]++; }
        }

        public static class TakeARiskHook
        {
            public static void Hook(Career c)
            {
                if (c == null || c.OwnerDescription == null) { Orig(c); return; }
                bool household = RiskHousehold(c.OwnerDescription);
                bool scale = TakeARiskScaleCore.Want(household, ShortcutOn("takeariskscale"), ShortcutOn("takeariskscalehh"));
                if (!scale) RiskWould();
                if (!scale && !ShortcutOn("takeariskguard")) { Orig(c); return; }
                float o1, o2, o3, improve, brownBoss, brownCow, hurtBoss, hurtCow, k = 1f;
                try
                {
                    o1 = RiskTunable("kChanceRiskOutcome1"); o2 = RiskTunable("kChanceRiskOutcome2"); o3 = RiskTunable("kChanceRiskOutcome3");
                    improve = RiskTunable("kRiskImproveBoss"); brownBoss = RiskTunable("kRiskImproveBossByBrownnose");
                    brownCow = RiskTunable("kRiskHurtCowrkersByBrownnose"); hurtBoss = RiskTunable("kRiskHurtBoss"); hurtCow = RiskTunable("kRiskHurtCoworkers");
                    if (scale) k = TakeARiskScaleCore.Scale(o1, o2, o3, RiskTunable("kChanceRiskOutcome4"));
                }
                catch (Exception)
                {
                    if (scale) PatchCounters()[12102]++;
                    Orig(c); return;
                }
                if (k != 1f) { PatchCounters()[12100]++; if (household) PatchCounters()[12101]++; }
                float n = RandomUtil.GetFloat(1f, 100f);
                int outcome = TakeARiskScaleCore.Outcome(n, o1 * k, o2 * k, o3 * k);
                if (outcome == 1) { RiskTns(c, "Research"); c.ShouldPromote = true; return; }
                if (outcome == 2) { RiskTns(c, "Proposal"); RiskLiking(c, c.Boss, improve); return; }
                bool brown = outcome == 3;
                RiskTns(c, brown ? "BrownNose" : "ProposalFail");
                RiskLiking(c, c.Boss, brown ? brownBoss : hurtBoss);
                if (c.Coworkers == null) return; // EA's foreach would throw here; nothing left to do
                foreach (SimDescription w in new List<SimDescription>(c.Coworkers)) RiskLiking(c, w, brown ? brownCow : hurtCow);
            }

            // Hook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void Hook_v036(Career c)
            {
                if (c == null || c.OwnerDescription == null || !ShortcutOn("takeariskguard")) { Orig(c); return; }
                float o1, o2, o3, improve, brownBoss, brownCow, hurtBoss, hurtCow;
                try
                {
                    o1 = RiskTunable("kChanceRiskOutcome1"); o2 = RiskTunable("kChanceRiskOutcome2"); o3 = RiskTunable("kChanceRiskOutcome3");
                    improve = RiskTunable("kRiskImproveBoss"); brownBoss = RiskTunable("kRiskImproveBossByBrownnose");
                    brownCow = RiskTunable("kRiskHurtCowrkersByBrownnose"); hurtBoss = RiskTunable("kRiskHurtBoss"); hurtCow = RiskTunable("kRiskHurtCoworkers");
                }
                catch (Exception) { Orig(c); return; }
                float n = RandomUtil.GetFloat(1f, 100f);
                if (n < o1) { RiskTns(c, "Research"); c.ShouldPromote = true; return; }
                if (n < o1 + o2) { RiskTns(c, "Proposal"); RiskLiking(c, c.Boss, improve); return; }
                bool brown = n < o1 + o2 + o3;
                RiskTns(c, brown ? "BrownNose" : "ProposalFail");
                RiskLiking(c, c.Boss, brown ? brownBoss : hurtBoss);
                if (c.Coworkers == null) return; // EA's foreach would throw here; nothing left to do
                foreach (SimDescription w in new List<SimDescription>(c.Coworkers)) RiskLiking(c, w, brown ? brownCow : hurtCow);
            }
            public static void Orig(Career c) { } // receives Political.PoliticalTakeARisk's original header
        }

        // Agent check (repro takeariskguard-check): a townie's career (not of the active household, not selectable) gets no boss
        // and one never-valid co-worker for five Take a Risk results in a row, then its boss, co-workers and ShouldPromote are
        // put back. "expect throws" (switch off): at least one result threw (EA's bug). "expect guarded" (switch on): none
        // threw and [997] went up. Five draws: only outcome 1 (Research, no liking change) cannot show either side.
        public static string TakeARiskCheck(string what)
        {
            if (what != "expect throws" && what != "expect guarded") return "takearisk <expect throws|expect guarded>";
            Career c = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (IsPlayerSim(s) || s.SimDescription.CareerManager == null) continue;
                c = s.SimDescription.CareerManager.OccupationAsCareer;
                if (c != null) break;
            }
            if (c == null) throw new InvalidOperationException("takearisk check: no townie with a career");
            SimDescription boss = c.Boss; List<SimDescription> coworkers = c.Coworkers; bool promote = c.ShouldPromote;
            int[] n = PatchCounters(); int k0 = n[997], threw = 0;
            c.Boss = null; c.Coworkers = new List<SimDescription>(); c.Coworkers.Add(new SimDescription()); // never Fixup'd: invalid
            try { for (int i = 0; i < 5; i++) { try { Political.PoliticalTakeARisk(c); } catch (Exception) { threw++; } } }
            finally { c.Boss = boss; c.Coworkers = coworkers; c.ShouldPromote = promote; DdNote(c.OwnerDescription); } // restored; noted for deadrefdescrev
            bool on = ShortcutOn("takeariskguard");
            int skips = n[997] - k0;
            string line = "threw " + threw + "/5, skips " + skips + " (switch " + on + ", " + c.OwnerDescription.FullName + ")";
            bool ok = what == "expect throws" ? !on && threw > 0 : on && threw == 0 && skips > 0;
            if (!ok) throw new InvalidOperationException("takearisk " + what + ": wrong outcome; " + line);
            return "as expected; " + line;
        }
    }
}
