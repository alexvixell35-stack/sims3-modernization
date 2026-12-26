using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Opportunities;

namespace Ts3Agent
{
    // Forced repro of ts3fixes schooloppkeep (repro schooloppkeep-force, docs/972): a household teen with a school and a
    // part-time job quits the job while a school opportunity runs. Test set-up only.
    // schooloppkeep_force {op: "setup"}: a household teen with a school that has a place of work; when it holds no job it
    //   joins the first part-time career EA accepts (AcquireOccupation, as the `career join` step); one of the school's event
    //   opportunities (Career.EventOpportunity in School.CareerEventList) is made the running Career opportunity with EA's
    //   OpportunityManager.AddOpportunityNow (a running Career opportunity of another origin is cancelled first, while no
    //   leave is in progress, so the fix leaves that cancel to EA). Counters snapshotted.
    // {op: "trigger"}: EA's Career.LeaveJob(false, kQuit) on the part-time job (LeaveJobNow cancels the Career slot); the facts
    //   are read at once (the school opportunity still running or gone).
    // {op: "read"}: "line" = "schooloppkeep force (switch off|on): <facts>; verdict: BROKEN|FIXED|NOBUG" + counter deltas.
    public static partial class Handlers
    {
        static void RegisterForceSchoolOppKeep() { Dispatcher.Register("schooloppkeep_force", ForceSchoolOppKeep); }

        static Sim sFsoSim;
        static Career sFsoJob;
        static OpportunityNames sFsoOpp;
        static int[] sFsoC0;
        static string sFsoFacts = "", sFsoVerdict = "";

        static int[] FsoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 7052) throw new McpException("schooloppkeep_force: ts3fixes counters 7050-7052 missing (ts3fixes without schooloppkeep loaded?)");
            return c;
        }

        static bool FsoSchoolOffers(School s, OpportunityNames g)
        {
            foreach (Career.EventDaily e in s.CareerEventList)
            {
                Career.EventOpportunity eo = e as Career.EventOpportunity;
                if (eo != null && eo.Opportunity == g) return true;
            }
            return false;
        }

        static object ForceSchoolOppKeep(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = FsoCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                Household hh = Household.ActiveHousehold;
                if (hh == null) throw new McpException("schooloppkeep_force setup: no active household");
                Sim teen = null;
                foreach (Sim x in hh.AllActors)
                    if (teen == null && x != null && x.InWorld && x.SimDescription.IsHuman && x.SimDescription.Teen && x.School != null && x.School.CareerLoc != null && x.OpportunityManager != null) teen = x;
                if (teen == null) throw new McpException("schooloppkeep_force setup: no household teen with a school (make_household with a Teen first)");
                string how = "had a job";
                if (!(teen.SimDescription.Occupation is Career))
                {
                    how = "";
                    foreach (Occupation o in CareerManager.OccupationList)
                    {
                        Career k = o as Career;
                        if (k == null || k is School) continue;
                        CareerLocation loc = Career.FindClosestCareerLocation(teen, k.Guid);
                        if (loc == null) continue;
                        AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, true);
                        p.CharacterImportRequest = false;
                        if (teen.AcquireOccupation(p) && teen.SimDescription.Occupation is Career) { how = "joined " + k.Guid; break; }
                    }
                    if (how.Length == 0) throw new McpException("schooloppkeep_force setup: " + teen.FullName + " could not join a part-time job in this world");
                }
                OpportunityManager om = teen.OpportunityManager;
                Opportunity active = om.GetActiveOpportunity(OpportunityCategory.Career);
                if (active != null && !FsoSchoolOffers(teen.School, active.Guid)) { om.CancelOpportunityByCategory(OpportunityCategory.Career); active = null; }
                if (active == null)
                    foreach (Career.EventDaily e in teen.School.CareerEventList)
                    {
                        Career.EventOpportunity eo = e as Career.EventOpportunity;
                        if (eo == null || eo.Opportunity == OpportunityNames.Undefined) continue;
                        try { om.AddOpportunityNow(eo.Opportunity, false, false); } catch (Exception) { }
                        active = om.GetActiveOpportunity(OpportunityCategory.Career);
                        if (active != null && active.Guid == eo.Opportunity) break;
                        if (active != null) { om.CancelOpportunityByCategory(OpportunityCategory.Career); active = null; }
                    }
                if (active == null) throw new McpException("schooloppkeep_force setup: none of the school's event opportunities could be started for " + teen.FullName);
                sFsoSim = teen; sFsoJob = (Career)teen.SimDescription.Occupation; sFsoOpp = active.Guid;
                sFsoC0 = (int[])c.Clone();
                sFsoFacts = ""; sFsoVerdict = "";
                r["sim"] = teen.FullName;
                r["job"] = sFsoJob.Guid.ToString();
                r["how"] = how;
                r["opportunity"] = sFsoOpp.ToString();
                return r;
            }
            if (op == "trigger")
            {
                if (sFsoSim == null || sFsoJob == null || sFsoC0 == null) throw new McpException("schooloppkeep_force trigger: run setup first");
                sFsoJob.LeaveJob(false, Career.LeaveJobReason.kQuit);  // EA's quit; LeaveJobNow cancels the Career opportunity slot
                Opportunity now = sFsoSim.OpportunityManager.GetActiveOpportunity(OpportunityCategory.Career);
                bool kept = now != null && now.Guid == sFsoOpp;
                bool left = !(sFsoSim.SimDescription.Occupation is Career);
                sFsoFacts = sFsoSim.FullName + " (household teen) quit " + sFsoJob.Guid + (left ? "" : " (job still held)") + ": school opportunity " + sFsoOpp + (kept ? " still running" : " cancelled");
                sFsoVerdict = !left ? "NOBUG" : kept ? "FIXED" : "BROKEN";
                r["facts"] = sFsoFacts;
                return r;
            }
            if (sFsoC0 == null) throw new McpException("schooloppkeep_force read: run setup and trigger first");
            int dWould = c[7051] - sFsoC0[7051], dFixed = c[7050] - sFsoC0[7050], dErr = c[7052] - sFsoC0[7052];
            bool on = ModOn("schooloppkeep") == true;
            // the hook must have seen the leave's cancel (would or fixed), else the case was not made
            string verdict = sFsoVerdict.Length == 0 || dWould + dFixed == 0 ? "NOBUG" : sFsoVerdict;
            string line = "schooloppkeep force (switch " + (on ? "on" : "off") + "): " + (sFsoFacts.Length > 0 ? sFsoFacts : "not triggered")
                + ", counters would +" + dWould + " fixed +" + dFixed + " errors +" + dErr + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["would"] = dWould; r["fixed"] = dFixed; r["errors"] = dErr;
            return r;
        }
    }
}
