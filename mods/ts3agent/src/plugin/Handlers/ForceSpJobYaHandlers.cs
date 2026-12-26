using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.StoryProgression;

namespace Ts3Agent
{
    // spjobya_force (repro spjobya-force, docs/4001): EA builds "Get Job (Adult)" and "Quit Job (Adult)" with the age Adult
    // only, so story progression never picks an NPC young adult for them (its demographic counts YoungAdult | Adult).
    //   {op: "setup"}   counts the NPC young adults each key could pick (unemployed / in a career, not the boss) and
    //                   remembers the counters. Nothing in the world changes.
    //   {op: "trigger"} builds each key with EA's own factory (GetJob+Factory / LeaveJob+Factory .CreateAction, the call
    //                   StoryProgressionService makes) up to 300 times, stopping at the first young adult picked; the actions
    //                   are only built (their Sim and career picked), never executed.
    //   {op: "read"}    line "spjobya force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = young adults could be picked, none was, would counter up; FIXED = a young adult was picked,
    //                   fixed counter up. NOBUG = no NPC young adult either key could pick.
    //   {op: "undo"}    nothing to undo (no state changed).
    public static partial class Handlers
    {
        static void RegisterForceSpJobYa() { Dispatcher.Register("spjobya_force", ForceSpJobYa); }

        static int[] sSjBase, sSjAfter;
        static int sSjJobless = -1, sSjEmployed, sSjBuilt, sSjYaGet, sSjYaQuit;
        const int kSjWould = 37610, kSjFixed = 37611, kSjErr = 37612, kSjYa = 37613;

        static int[] SjCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSjYa) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int SjTry(string outer, string key, int tries)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            Type t = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression." + outer);
            Type ft = t == null ? null : t.GetNestedType("Factory", all);
            FieldInfo idf = t == null ? null : t.GetField("mSimDescriptionId", all);
            if (ft == null || idf == null) throw new McpException("spjobya_force: " + outer + "+Factory or mSimDescriptionId not found");
            StoryActionFactory f = (StoryActionFactory)Activator.CreateInstance(ft, true);
            ActionTuning tun = new ActionTuning(key, 1f, -1);
            int ya = 0;
            for (int i = 0; i < tries && ya == 0; i++)
            {
                StoryAction act = f.CreateAction(new StoryProgressionService.StoryActionCreationParams(key), tun);
                sSjBuilt++;
                if (act == null) continue;
                ulong id = (ulong)idf.GetValue(act);
                SimDescription sd = id == 0 ? null : SimDescription.Find(id);
                if (sd != null && sd.YoungAdult) ya++;
            }
            return ya;
        }

        static object ForceSpJobYa(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sSjJobless = 0; sSjEmployed = 0;
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null || h.IsSpecialHousehold || h.IsActive || h == GameStates.TravelHousehold) continue;
                    foreach (SimDescription sd in h.SimDescriptions)
                    {
                        if (sd == null || !sd.YoungAdult || sd.CareerManager == null) continue;
                        if (sd.CareerManager.Occupation == null && !sd.IsServicePerson) sSjJobless++;
                        else if (sd.CareerManager.OccupationAsCareer != null && !sd.CareerManager.IsBoss) sSjEmployed++;
                    }
                }
                sSjBase = (int[])SjCounters().Clone(); sSjAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["npc_ya_unemployed"] = sSjJobless; r["npc_ya_in_career"] = sSjEmployed;
                return r;
            }
            if (op == "undo") { Dictionary<string, object> u = Util.Obj(); u["undone"] = false; return u; }
            if (sSjJobless < 0 || sSjBase == null) throw new McpException("spjobya_force: run op setup first");
            if (op == "trigger")
            {
                sSjBase = (int[])SjCounters().Clone();
                sSjBuilt = 0;
                sSjYaGet = SjTry("GetJob", "Get Job (Adult)", 300);
                sSjYaQuit = SjTry("LeaveJob", "Quit Job (Adult)", 300);
                sSjAfter = (int[])SjCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["built"] = sSjBuilt; t["ya_get"] = sSjYaGet; t["ya_quit"] = sSjYaQuit;
                return t;
            }
            if (op != "read") throw new McpException("spjobya_force: op setup|trigger|read|undo");
            if (sSjAfter == null) throw new McpException("spjobya_force: run op trigger before read");
            int would = sSjAfter[kSjWould] - sSjBase[kSjWould], fixd = sSjAfter[kSjFixed] - sSjBase[kSjFixed], err = sSjAfter[kSjErr] - sSjBase[kSjErr], yaC = sSjAfter[kSjYa] - sSjBase[kSjYa];
            int cands = sSjJobless + sSjEmployed, picked = sSjYaGet + sSjYaQuit;
            bool? on = ModOn("spjobya");
            string verdict = err > 0 || cands == 0 ? "NOBUG" : picked == 0 && would > 0 && fixd == 0 ? "BROKEN" : picked > 0 && fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "spjobya force (switch " + (on == true ? "on" : "off") + "): NPC young adults " + sSjJobless + " unemployed, " + sSjEmployed + " in a career; "
                + sSjBuilt + " Adult actions built, young adults picked: get job " + sSjYaGet + ", quit job " + sSjYaQuit + "; would " + would + ", fixed " + fixd
                + " (young adult " + yaC + "), errors " + err + "; verdict: " + verdict;
            res["would_37610"] = would; res["fixed_37611"] = fixd; res["errors_37612"] = err; res["ya_37613"] = yaC;
            return res;
        }
    }
}
