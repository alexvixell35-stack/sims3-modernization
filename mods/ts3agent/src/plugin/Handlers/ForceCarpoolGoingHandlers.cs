using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Agent
{
    // carpoolgoingwork_force (repro carpoolgoingwork-force, docs/2072): Occupation.IsSimGoingToWork tests only the RUNNING interaction;
    // CarpoolManager.GetInCarpool (SetTakingSimToWork) walks to the car inside a nested GetInCarPassenger, so while walking the running
    // interaction is GetInCarPassenger and EA says "not going to work".
    //   {op: "setup"}   picks an NPC (not selectable, not in the active household) with an occupation that has a job lot. Remembers the counters.
    //   {op: "trigger"} for one synchronous call swaps the NPC's queue lists for the walk-to-carpool state: queue head = a GetInCarpool
    //                   instance with EA's SetTakingSimToWork, running stack top = a GetInCarPassenger instance (both made with EA's
    //                   CreateInstance, never started), calls EA's Occupation.IsSimGoingToWork, and puts the NPC's own lists back.
    //   {op: "read"}    line "carpoolgoingwork force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = EA said false (would counter up); FIXED = true from the head (fixed counter up).
    public static partial class Handlers
    {
        static void RegisterForceCarpoolGoing() { Dispatcher.Register("carpoolgoingwork_force", ForceCarpoolGoing); }

        const int kCgfWould = 24360, kCgfNpc = 24361, kCgfHh = 24362, kCgfErr = 24363;
        static Sim sCgfSim;
        static bool sCgfAnswer, sCgfDone;
        static int[] sCgfBase, sCgfEnd;

        static int[] CgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static FieldInfo CgfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (f == null) throw new McpException("carpoolgoingwork_force: field " + t.Name + "." + name + " not found");
            return f;
        }

        static object ForceCarpoolGoing(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            FieldInfo jobLot = CgfField(typeof(Occupation), "mCurrentJobLocation");
            if (op == "setup")
            {
                sCgfSim = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.InteractionQueue == null || s.SimDescription == null) continue;
                    if (s.Household != null && s.Household == Household.ActiveHousehold) continue;
                    Occupation o = s.Occupation;
                    if (o == null || o.OwnerSim != s || jobLot.GetValue(o) == null) continue;
                    sCgfSim = s;
                    break;
                }
                if (sCgfSim == null) throw new McpException("carpoolgoingwork_force: no NPC in the world with an occupation that has a job lot");
                sCgfDone = false;
                sCgfBase = (int[])CgfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sCgfSim.FullName; r["occupation"] = sCgfSim.Occupation.GetType().Name;
                return r;
            }
            if (sCgfSim == null || sCgfBase == null) throw new McpException("carpoolgoingwork_force: run op setup first");
            if (op == "trigger")
            {
                InteractionQueue q = sCgfSim.InteractionQueue;
                Occupation occ = sCgfSim.Occupation;
                if (occ == null) throw new McpException("carpoolgoingwork_force: the NPC lost its occupation");
                InteractionPriority pri = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                CarpoolManager.GetInCarpool outer = CarpoolManager.GetInCarpool.Singleton.CreateInstance(null, sCgfSim, pri, false, true) as CarpoolManager.GetInCarpool;
                InteractionInstance nested = GetInCarPassenger.Singleton.CreateInstance(null, sCgfSim, pri, false, true);
                if (outer == null || nested == null) throw new McpException("carpoolgoingwork_force: EA's CreateInstance gave null for GetInCarpool / GetInCarPassenger");
                outer.SetTakingSimToWork();
                FieldInfo listF = CgfField(typeof(InteractionQueue), "mInteractionList");
                FieldInfo runF = CgfField(typeof(InteractionQueue), "mRunningInteractions");
                object ownList = listF.GetValue(q), ownRun = runF.GetValue(q);
                List<InteractionInstance> list = new List<InteractionInstance>();
                list.Add(outer);
                Stack<InteractionInstance> run = new Stack<InteractionInstance>();
                run.Push(nested);
                sCgfBase = (int[])CgfCounters().Clone();
                listF.SetValue(q, list);
                runF.SetValue(q, run);
                try { sCgfAnswer = occ.IsSimGoingToWork(); }
                finally { listF.SetValue(q, ownList); runF.SetValue(q, ownRun); }
                sCgfEnd = (int[])CgfCounters().Clone();
                sCgfDone = true;
                Dictionary<string, object> t = Util.Obj();
                t["going"] = sCgfAnswer;
                return t;
            }
            if (op != "read") throw new McpException("carpoolgoingwork_force: op setup|trigger|read");
            if (!sCgfDone) throw new McpException("carpoolgoingwork_force: run op trigger before read");
            int would = sCgfEnd[kCgfWould] - sCgfBase[kCgfWould], npc = sCgfEnd[kCgfNpc] - sCgfBase[kCgfNpc];
            int hh = sCgfEnd[kCgfHh] - sCgfBase[kCgfHh], err = sCgfEnd[kCgfErr] - sCgfBase[kCgfErr];
            bool? on = ModOn("carpoolgoingwork");
            string verdict = err > 0 ? "NOBUG"
                : !sCgfAnswer && would > 0 ? "BROKEN"
                : sCgfAnswer && npc + hh > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "carpoolgoingwork force (switch " + (on == true ? "on" : "off") + "): " + sCgfSim.FullName
                + " head GetInCarpool (taking to work), running GetInCarPassenger; IsSimGoingToWork " + sCgfAnswer
                + "; would " + would + ", fixed " + (npc + hh) + ", errors " + err + "; verdict: " + verdict;
            res["would_24360"] = would; res["fixed_24361"] = npc; res["fixed_hh_24362"] = hh; res["errors_24363"] = err;
            return res;
        }
    }
}
