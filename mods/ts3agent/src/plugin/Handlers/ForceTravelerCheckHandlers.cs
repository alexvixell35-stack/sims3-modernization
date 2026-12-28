using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.TimeTravel;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro for docs/12573 (the memory "Met the Time Traveller").
    // travelercheck_force: run = EA's test of that memory with the selected Sim as actor and every Sim in town as the other one, ten rounds,
    //   answers compared with the rule and the time read; control = the same with one townsperson set as the time traveller (put back).
    // Lines: "travelercheck force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG", "travelercheck control, switch off|on: ...; verdict: OK|WRONG".
    public static partial class Handlers
    {
        delegate FeedbackResult FtvTest(Event e, ActiveDreamNode node);  // DreamsAndPromisesDelegateFunctions.IsTimeTravellerFeedbackFunction
        const BindingFlags kFtvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static void RegisterForceTravelerCheck() { Dispatcher.Register("travelercheck_force", ForceTravelercheck); }

        static object ForceTravelercheck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "run");
            if (op != "run" && op != "control") throw new McpException("op: run | control");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120617) throw new McpException("setup: ts3fixes counters missing or too short");
            Sim me = PlumbBob.SelectedActor;
            CauseEffectService service = CauseEffectService.GetInstance();
            if (me == null || me.LifeEventManager == null || service == null) throw new McpException("setup: no selected Sim, no memories, or no time travel service (Into the Future)");
            IDictionary all = (IDictionary)typeof(LifeEventManager).GetField("sLookup", kFtvAll).GetValue(null);
            uint id = 203587370u;  // Met the Time Traveller (Memory)
            if (!all.Contains(id)) throw new McpException("setup: the memory is not in the table");
            object node = typeof(LifeEventManager).GetMethod("GetActiveNode", kFtvAll).Invoke(me.LifeEventManager, new object[] { all[id], ActiveNodeBase.NodeSubject.Create() });  // not a hooked method
            FtvTest test = (FtvTest)Delegate.CreateDelegate(typeof(FtvTest), typeof(DreamsAndPromisesDelegateFunctions).GetMethod("IsTimeTravellerFeedbackFunction", kFtvAll));  // bind-ok: typed delegate, not a hooked method
            List<Sim> town = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != me && s.SimDescription != null && s.LotCurrent != null) town.Add(s);
            if (town.Count < 20) throw new McpException("setup: fewer than 20 Sims in town");
            bool on = ModOn("travelercheck") == true, control = op == "control";
            ulong was = service.GetTimeTravelerSimID();
            if (was != 0UL) throw new McpException("setup: the time traveller has been here already (needs a new town)");
            MethodInfo set = typeof(CauseEffectService).GetMethod("SetTimeTravelerSimID", kFtvAll);
            int would = c[120615], fix = c[120616], err = c[120617], yes = 0, wrong = 0, asked = 0;
            float us;
            try
            {
                if (control)
                {
                    Sim t = null;
                    foreach (Sim s in town) if (!s.LotCurrent.IsWorldLot) { t = s; break; }
                    if (t == null) throw new McpException("setup: nobody is on a lot");
                    set.Invoke(service, new object[] { t.SimDescription.SimDescriptionId });  // not a hooked method
                }
                Event[] ev = new Event[town.Count];
                bool[] ea = new bool[town.Count], got = new bool[town.Count];
                for (int i = 0; i < ev.Length; i++)
                {
                    ev[i] = new Event(EventTypeId.kSocialInteraction, me, town[i]);
                    ea[i] = service.IsTimeTravelerInUse() && service.GetTimeTravelerSimID() == town[i].SimDescription.SimDescriptionId;
                }
                StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
                w.Start();
                for (int k = 0; k < 10; k++) for (int i = 0; i < ev.Length; i++) got[i] = test(ev[i], (ActiveDreamNode)node).Result;
                us = w.GetElapsedTimeFloat();
                w.Dispose();
                for (int i = 0; i < ev.Length; i++) { asked++; if (got[i]) yes++; if (got[i] != ea[i]) wrong++; }
            }
            finally { set.Invoke(service, new object[] { was }); }
            // the ea[] row above asked once per Sim, the ten rounds ten times more
            would = c[120615] - would; fix = c[120616] - fix; err = c[120617] - err;
            string tail = (control ? "one Sim is the time traveller, " : "") + "answers unlike EA's " + wrong + ", yes " + yes + "; asked " + asked + " Sims, " + (us / (10f * asked)).ToString("0.0") + " us each; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: ";
            bool same = wrong == 0 && err == 0 && yes == (control ? 1 : 0) && (!control || would + fix == 0);
            string line = control
                ? "travelercheck control, switch " + (on ? "on" : "off") + ": " + tail + (same ? "OK" : "WRONG")
                : "travelercheck force (switch " + (on ? "on" : "off") + "): " + tail + (!same ? "NOBUG" : !on && would == 11 * asked && fix == 0 ? "BROKEN" : on && fix == 11 * asked && would == 0 ? "FIXED" : "NOBUG");
            Dictionary<string, object> r = Util.Obj();
            r["line"] = line;
            string hook = "";
            IEnumerable applied = AppDomain.CurrentDomain.GetData("ts3fixes.applied") as IEnumerable;
            if (applied != null) foreach (object o in applied) { string s = o as string; if (s != null && s.IndexOf("IsTimeTravelerInUse", StringComparison.Ordinal) >= 0) hook += s + " | "; }
            r["hook"] = hook == "" ? "no line in the hook log" : hook;
            r["traveller"] = was.ToString();
            return r;
        }
    }
}
