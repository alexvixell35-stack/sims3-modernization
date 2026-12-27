using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;
using Sims3.Gameplay.Opportunities;

namespace Ts3Fixes
{
    // schooloppkeep (kSchoolOppKeep, default off; docs/972). [verified, decompiled + shipped opportunity data] EA bug fix,
    // state only; no Sim is moved and no interaction is pushed.
    // A Sim has one opportunity slot per category. School opportunities (SchoolGrade_*, the SchoolElementary / SchoolHigh
    // career event tables) and job opportunities are both OpportunityType Career (the data's default row), so a teen with
    // a part-time job has one Career slot for two careers. Career.LeaveJobNow ends with
    // `OpportunityManager.CancelOpportunityByCategory(OpportunityCategory.Career)` whatever career the opportunity came
    // from: a teen who quits or is fired from the part-time job loses the running school opportunity (honor roll, teacher's
    // pet, research ...) with no notice, and nothing offers it again that day. Part-time careers have no event table, so
    // the cancelled opportunity is always the school's. (EA's two age-up cancels in AgingState are explicit and stay.)
    // Fix: when the cancel comes from a LeaveJobNow (the Sim holds a school and a job, and exactly one of them has just
    // had its CareerLoc set to null and is still assigned), the opportunity is kept if it is one of the remaining
    // career's event opportunities (or in its parent / follow-up chain) and not one of the leaving career's. Every other
    // cancel runs EA's body. The hook is installed only when the package has kSchoolOppKeep True.
    // Counters: [7050] opportunities kept, [7051] would (switch off), [7052] errors. Check: SchoolOppKeepCheck run|census|result
    // (result also writes "schooloppkeep result (switch on|off): would 7051=n, fixed 7050=n, errors 7052=n" to the log). Forced repro
    // schooloppkeep-force (agent step schooloppkeep_force).
    public static partial class Fixes
    {
        const int kSokKept = 7050, kSokWould = 7051, kSokErrors = 7052;
        const int kSokChainMax = 16;

        static void ApplySchoolOppKeep()
        {
            if (!Instantiator.kSchoolOppKeep) return;  // installed only when the package turns it on
            Patch(typeof(OpportunityManager), "CancelOpportunityByCategory", new Type[] { typeof(OpportunityCategory) }, typeof(SokHook), "Hook", "Orig");
        }

        public class SokHook
        {
            public bool Hook(OpportunityCategory cat)
            {
                bool keep = false;
                try { keep = SokKeep((OpportunityManager)(object)this, cat); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kSokErrors]++; }
                if (keep) return false;  // EA's "nothing cancelled"
                return Orig(cat);
            }
            public bool Orig(OpportunityCategory cat) { return false; }  // receives CancelOpportunityByCategory's original body
        }

        // The opportunity, its parents (mParentOpportunity) and nothing else: at most kSokChainMax ids.
        static int SokUp(OpportunityNames guid, ulong[] chain)
        {
            int n = 0;
            while (guid != OpportunityNames.Undefined && n < chain.Length)
            {
                chain[n++] = (ulong)guid;
                Opportunity st = OpportunityManager.GetStaticOpportunity(guid);
                guid = st == null || st.SharedData == null ? OpportunityNames.Undefined : st.SharedData.mParentOpportunity;
            }
            return n;
        }

        // True when the career's event table offers the opportunity: directly, through a parent of it, or as a follow-up
        // (mCompletionTriggerOpportunity) of one the table offers.
        static bool SokOffers(Career career, ulong[] chain, int chainCount)
        {
            if (career == null || career.CareerEventList == null) return false;
            ulong[] one = new ulong[1];
            foreach (Career.EventDaily e in career.CareerEventList)
            {
                Career.EventOpportunity eo = e as Career.EventOpportunity;
                if (eo == null) continue;
                OpportunityNames g = eo.Opportunity;
                for (int step = 0; step < kSokChainMax && g != OpportunityNames.Undefined; step++)
                {
                    one[0] = (ulong)g;
                    if (SchoolOppKeepCore.InChain(chain, chainCount, one, 1)) return true;
                    Opportunity st = OpportunityManager.GetStaticOpportunity(g);
                    g = st == null || st.SharedData == null ? OpportunityNames.Undefined : st.SharedData.mCompletionTriggerOpportunity;
                }
            }
            return false;
        }

        static bool SokKeep(OpportunityManager om, OpportunityCategory cat)
        {
            if (cat != OpportunityCategory.Career) return false;
            Sim sim = om.Actor;
            SimDescription d = sim == null ? null : sim.SimDescription;
            CareerManager cm = d == null ? null : d.CareerManager;
            if (cm == null) return false;
            School school = cm.School;
            Career job = cm.Occupation as Career;
            if (school == null || job == null) return false;
            bool schoolNull = school.CareerLoc == null, jobNull = job.CareerLoc == null;
            if (schoolNull == jobNull) return false;
            Opportunity active = om.GetActiveOpportunity(OpportunityCategory.Career);
            if (active == null) return false;
            Career leaver = schoolNull ? (Career)school : job, keeper = schoolNull ? job : (Career)school;
            ulong[] chain = new ulong[kSokChainMax];
            int n = SokUp(active.Guid, chain);
            int what = SchoolOppKeepCore.Cancel(ShortcutOn("schooloppkeep"), true, true, true, schoolNull, jobNull, true, SokOffers(keeper, chain, n), SokOffers(leaver, chain, n));
            if (what == SchoolOppKeepCore.kWould) PatchCounters()[kSokWould]++;
            if (what != SchoolOppKeepCore.kKeep) return false;
            PatchCounters()[kSokKept]++;
            return true;
        }

        // SchoolOppKeepCheck run: the rule on stand-in values. census: read-only count, in the loaded world, of Sims who hold
        // a school and a job, and of them those with a running Career opportunity (the ones a job leave would hit).
        public static object SchoolOppKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string live = Instantiator.kSchoolOppKeep ? EpLive(typeof(SokHook), 1) : "hook not installed (package has kSchoolOppKeep False)";
            string counters = "schooloppkeep: kept 7050=" + c[kSokKept] + ", would 7051=" + c[kSokWould] + ", errors 7052=" + c[kSokErrors] + (live.Length != 0 ? "; " + live : "");
            if (what == "result")
            {
                // one log line per ask (queue logRequire reads ts3native.log): "would" = the school's opportunity cancelled by a job leave with
                // the switch off, "fixed" = kept
                string line = "schooloppkeep result (switch " + (ShortcutOn("schooloppkeep") ? "on" : "off") + "): would " + kSokWould + "=" + c[kSokWould]
                    + ", fixed " + kSokKept + "=" + c[kSokKept] + ", errors " + kSokErrors + "=" + c[kSokErrors] + (live.Length != 0 ? "; " + live : "");
                DiagLine(line);
                return line;
            }
            if (what == "census")
            {
                int both = 0, withOpp = 0, schoolOwned = 0;
                string first = "";
                ulong[] chain = new ulong[kSokChainMax];
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.SimDescriptions)
                    {
                        CareerManager cm = d == null ? null : d.CareerManager;
                        if (cm == null || cm.School == null || !(cm.Occupation is Career)) continue;
                        both++;
                        Sim sim = d.CreatedSim;
                        Opportunity active = sim == null || sim.OpportunityManager == null ? null : sim.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Career);
                        if (active == null) continue;
                        withOpp++;
                        int n = SokUp(active.Guid, chain);
                        if (SokOffers(cm.School, chain, n) && !SokOffers((Career)cm.Occupation, chain, n)) { schoolOwned++; if (first.Length == 0) first = d.FullName + " " + active.Guid; }
                    }
                }
                return "schooloppkeep census: Sims with a school and a job " + both + ", of them with a Career opportunity " + withOpp + ", of them the school's " + schoolOwned
                    + (first.Length != 0 ? " (first: " + first + ")" : "") + "; " + counters;
            }
            if (what != "run") return "schooloppkeep <run|census|result>";
            bool on = ShortcutOn("schooloppkeep");
            // the bug: the job is being left (its CareerLoc just nulled), the running opportunity is the school's
            bool ok = SchoolOppKeepCore.Cancel(on, true, true, true, false, true, true, true, false) == SchoolOppKeepCore.kKeep;
            bool ctl = SchoolOppKeepCore.Cancel(on, true, true, true, false, false, true, true, false) == SchoolOppKeepCore.kEa   // age-up cancel: no leave in progress
                && SchoolOppKeepCore.Cancel(on, true, true, true, false, true, true, false, true) == SchoolOppKeepCore.kEa        // the leaving job's own opportunity
                && SchoolOppKeepCore.Cancel(on, true, true, true, false, true, true, false, false) == SchoolOppKeepCore.kEa       // owner unknown
                && SchoolOppKeepCore.Cancel(on, false, true, true, false, true, true, true, false) == SchoolOppKeepCore.kEa       // another category
                && SchoolOppKeepCore.Cancel(on, true, false, true, false, true, true, true, false) == SchoolOppKeepCore.kEa;      // one career only
            return "schooloppkeep check (switch " + (on ? "on" : "off") + "): school opportunity kept when the job is left=" + ok + "; controls ok=" + ctl
                + "; verdict: " + GlVerdict(on, ok, ctl, true) + "; " + counters;
        }
    }
}
