using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.UI;

namespace Ts3Agent
{
    // oppsuppresscards_force (repro oppsuppresscards-force, docs/3503): with "suppress opportunity dialogs" on, EA still rolls
    // the career opportunity events, whose RunEvent then adds nothing.
    //   {op: "setup"}   with the option off, finds a career opportunity event that is eligible for the active Sim (a detached
    //                   career object of that event's career, owned by the Sim), then sets the option to 1 (old value kept)
    //   {op: "trigger"} calls that event's IsEligible(career) (what RollForEvent asks) and EA's AddOpportunityNow(guid, true, true)
    //                   (what its RunEvent does; with the option on it returns false at once)
    //   {op: "read"}    line "oppsuppresscards force (switch off|on): eligible <bool>, added <bool>; would .., out .., errors ..;
    //                   verdict: BROKEN|FIXED|NOBUG". BROKEN = eligible but nothing added, would up; FIXED = not eligible, out up.
    //   {op: "undo"}    puts the option back.
    public static partial class Handlers
    {
        static void RegisterForceOppSuppressCards() { Dispatcher.Register("oppsuppresscards_force", ForceOppSuppressCards); }

        const int kOscW = 34624, kOscO = 34625, kOscE = 34626;
        static Career.EventOpportunity sOscEv;
        static Career sOscCareer;
        static Sim sOscSim;
        static uint sOscOld;
        static bool sOscHadOld, sOscSet, sOscElig, sOscAdded, sOscTrig;
        static int[] sOscBase;

        static int[] OscCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOscE) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceOppSuppressCards(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sOscSet; OscUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                OscUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.OpportunityManager == null) throw new McpException("oppsuppresscards_force: no active Sim with an opportunity manager");
                sOscHadOld = OptionsModel.GetOptionSetting("SupressOpportunityDialogs", out sOscOld);
                OptionsModel.SetOptionSetting("SupressOpportunityDialogs", 0u);
                sOscSet = true;
                FieldInfo od = typeof(Occupation).GetField("OwnerDescription", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                foreach (Occupation o in CareerManager.OccupationList)
                {
                    Career car = o as Career;
                    if (car == null || car.CareerEventList == null) continue;
                    foreach (Career.EventDaily e in car.CareerEventList)
                    {
                        Career.EventOpportunity eo = e as Career.EventOpportunity;
                        if (eo == null) continue;
                        Career c = (Career)FormatterServices.GetUninitializedObject(car.GetType());
                        od.SetValue(c, sim.SimDescription);
                        if (!eo.IsEligible(c)) continue;
                        sOscEv = eo; sOscCareer = c; break;
                    }
                    if (sOscEv != null) break;
                }
                if (sOscEv == null) throw new McpException("oppsuppresscards_force: no career opportunity event is eligible for the active Sim");
                OptionsModel.SetOptionSetting("SupressOpportunityDialogs", 1u);
                sOscSim = sim; sOscTrig = false; sOscBase = (int[])OscCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName; r["opportunity"] = sOscEv.Opportunity.ToString();
                return r;
            }
            if (sOscEv == null) throw new McpException("oppsuppresscards_force: run op setup first");
            if (op == "trigger")
            {
                sOscElig = sOscEv.IsEligible(sOscCareer);
                sOscAdded = sOscSim.OpportunityManager.AddOpportunityNow(sOscEv.Opportunity, true, true);
                sOscTrig = true;
                Dictionary<string, object> t = Util.Obj();
                t["eligible"] = sOscElig; t["added"] = sOscAdded;
                return t;
            }
            if (op != "read") throw new McpException("oppsuppresscards_force: op setup|trigger|read|undo");
            if (!sOscTrig) throw new McpException("oppsuppresscards_force: run op trigger before read");
            int[] k = OscCounters();
            int w = k[kOscW] - sOscBase[kOscW], o2 = k[kOscO] - sOscBase[kOscO], e2 = k[kOscE] - sOscBase[kOscE];
            bool? on = ModOn("oppsuppresscards");
            string verdict = e2 > 0 || sOscAdded ? "NOBUG" : sOscElig && w >= 1 && o2 == 0 ? "BROKEN" : !sOscElig && o2 >= 1 && w == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "oppsuppresscards force (switch " + (on == true ? "on" : "off") + "): eligible " + sOscElig + ", added " + sOscAdded
                + "; would " + w + ", out " + o2 + ", errors " + e2 + "; verdict: " + verdict;
            res["would_34624"] = w; res["out_34625"] = o2; res["errors_34626"] = e2;
            return res;
        }

        static void OscUndo()
        {
            try { if (sOscSet) OptionsModel.SetOptionSetting("SupressOpportunityDialogs", sOscHadOld ? sOscOld : 0u); }
            finally { sOscSet = false; sOscEv = null; sOscCareer = null; sOscSim = null; sOscTrig = false; sOscBase = null; }
        }
    }
}
