using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;

namespace Ts3Agent
{
    // overtimetone_force (repro overtimetone-force, docs/2814): Career.RegularWorkDayEndAlarmHandler sets the live tone sum
    // PerformanceBonusPerHour to 0 even when the Sim is still at work (overtime).
    //   {op: "push"}    when nobody is at work, queues EA's work interaction for an NPC whose shift allows work now
    //                   ({op: "status"} answers at_work for the until poll).
    //   {op: "setup"}   picks a Sim with a Career who is at work now in WorkInRabbitHole (an NPC first; at 10:00 office
    //                   careers are at work).
    //   {op: "trigger"} adds `bonus` (default 5, the Work Hard modifier) to PerformanceBonusPerHour as a starting tone does,
    //                   calls EA's RegularWorkDayEndAlarmHandler (virtual, so the career's override runs and calls Career's),
    //                   reads the sum, then takes the bonus back off (the tone's own end) and puts the sum back to what it
    //                   was before the test. The counters are taken right before.
    //   {op: "read"}    line "overtimetone force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = sum 0 after the alarm (would up); FIXED = sum kept (fixed up).
    public static partial class Handlers
    {
        static void RegisterForceOvertimeTone() { Dispatcher.Register("overtimetone_force", ForceOvertimeTone); }

        static Sim sOtfSim;
        static float sOtfBefore, sOtfAfter, sOtfBonus;
        static int[] sOtfBase, sOtfAfterC;
        const int kOtfWould = 30240, kOtfFixed = 30241, kOtfErr = 30242;

        static int[] OtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kOtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool OtfOk(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null) return false;
            Career c = s.SimDescription.Occupation as Career;
            return c != null && !(c is School) && c.IsAtWork && s.CurrentInteraction is WorkInRabbitHole;
        }

        static object ForceOvertimeTone(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "push" || op == "status")
            {
                Dictionary<string, object> p = Util.Obj();
                Sim at = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (OtfOk(s) && !s.IsSelectable) { at = s; break; }
                p["at_work"] = at != null;
                if (at != null || op == "status") { p["sim"] = at == null ? "" : at.FullName; return p; }
                // nobody at work yet: queue EA's own work interaction (Career.CreateWorkInteractionInstance, what the go-to-work
                // alarm queues) for an NPC whose shift allows work now; the Sim routes there itself
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.IsSelectable || s.SimDescription == null || s.Household == Household.ActiveHousehold || s.InteractionQueue == null) continue;
                    Career c = s.SimDescription.Occupation as Career;
                    if (c == null || c is School || c.CurLevel == null || !c.IsAllowedToWork()) continue;
                    s.InteractionQueue.CancelAllInteractions();
                    if (s.InteractionQueue.Add(c.CreateWorkInteractionInstance())) { p["pushed"] = s.FullName; return p; }
                }
                throw new McpException("overtimetone_force: nobody at work and no NPC whose shift allows work now");
            }
            if (op == "setup")
            {
                if (!OtfOk(sOtfSim))
                {
                    sOtfSim = null;
                    for (int pass = 0; pass < 2 && sOtfSim == null; pass++)  // pass 0: NPCs only
                        foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        {
                            if (!OtfOk(s) || (pass == 0 && (s.IsSelectable || s.Household == Household.ActiveHousehold))) continue;
                            sOtfSim = s; break;
                        }
                }
                if (sOtfSim == null) throw new McpException("overtimetone_force: no Sim at work in WorkInRabbitHole now (run during work hours)");
                sOtfBase = (int[])OtfCounters().Clone();
                sOtfAfterC = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sOtfSim.FullName; r["career"] = sOtfSim.SimDescription.Occupation.GetType().Name; r["sum"] = ((Career)sOtfSim.SimDescription.Occupation).PerformanceBonusPerHour;
                return r;
            }
            if (sOtfSim == null || sOtfBase == null) throw new McpException("overtimetone_force: run op setup first");
            if (op == "trigger")
            {
                if (!OtfOk(sOtfSim)) throw new McpException("overtimetone_force: the Sim is no longer at work (run op setup again)");
                Career c = (Career)sOtfSim.SimDescription.Occupation;
                MethodInfo end = c.GetType().GetMethod("RegularWorkDayEndAlarmHandler", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);  // the career's own override: a delegate does no virtual call
                if (end == null) throw new McpException("overtimetone_force: Career.RegularWorkDayEndAlarmHandler not found");
                sOtfBonus = (float)a.Double("bonus", 5.0);
                float orig = c.PerformanceBonusPerHour;
                sOtfBase = (int[])OtfCounters().Clone();  // deltas of this synchronous call only
                try
                {
                    c.PerformanceBonusPerHour += sOtfBonus;  // a tone starts
                    sOtfBefore = c.PerformanceBonusPerHour;
                    ((Sims3.Gameplay.Function)Delegate.CreateDelegate(typeof(Sims3.Gameplay.Function), c, end))();  // bind-ok: concrete; hooked, so Invoke would throw
                    sOtfAfter = c.PerformanceBonusPerHour;
                }
                finally
                {
                    sOtfAfterC = (int[])OtfCounters().Clone();
                    c.PerformanceBonusPerHour = orig;  // the tone's end, and the test leaves no trace on the sum
                }
                Dictionary<string, object> t = Util.Obj();
                t["before"] = sOtfBefore; t["after"] = sOtfAfter; t["at_work"] = c.IsAtWork;
                return t;
            }
            if (op != "read") throw new McpException("overtimetone_force: op push|status|setup|trigger|read");
            if (sOtfAfterC == null) throw new McpException("overtimetone_force: run op trigger before read");
            int would = sOtfAfterC[kOtfWould] - sOtfBase[kOtfWould], fix = sOtfAfterC[kOtfFixed] - sOtfBase[kOtfFixed], err = sOtfAfterC[kOtfErr] - sOtfBase[kOtfErr];
            bool? on = ModOn("overtimetone");
            string verdict = err > 0 ? "NOBUG" : sOtfAfter == 0f && would == 1 && fix == 0 ? "BROKEN" : sOtfAfter == sOtfBefore && fix == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "overtimetone force (switch " + (on == true ? "on" : "off") + "): " + sOtfSim.FullName + " (" + sOtfSim.SimDescription.Occupation.GetType().Name
                + ") at work: tone sum " + sOtfBefore + " before the end-of-shift alarm, " + sOtfAfter + " after; zeroed " + would + ", kept " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_30240"] = would; res["fixed_30241"] = fix; res["errors_30242"] = err;
            return res;
        }
    }
}
