using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repro of ts3fixes jobyieldgate / jobyieldgatehh (repro jobyieldgate-force, docs/520). Test set-up only.
    // jobyieldgate_force {op: "setup"}: picks an instantiated NPC (a non-active household, not selectable, not selected) and a
    //   household Sim (the active household) and snapshots the counters.
    // {op: "trigger"}: for each of the two, a fresh route (EA's SimRoutingComponent.CreateRouteAsAdult, as Sim.IsPointInLotSafelyRoutable
    //   builds it) plans PlanToPointFromPoint to a point 2-3 m away. That is ScriptCore.Route.PlanFromPoint, ts3fixes'
    //   PlanFromPointHook: outside IsPointInLotSafelyRoutable, routableasync (on) refuses its START in AsyncKindStart ([2737]),
    //   the refusal jobyieldgate acts on; EA's sync plan follows either way.
    // {op: "read"}: "line" = "jobyieldgate force (switch off|on): hh off|on, npc <name>: ...; household <name>: ...; verdict:
    //   BROKEN|FIXED|NOBUG" + the counter deltas since setup. BROKEN: refused and left to the native wait (would, no step-aside);
    //   FIXED: the NPC's refused plan stepped aside, and the household one too with hh on (left to the wait with hh off).
    public static partial class Handlers
    {
        static void RegisterForceJobYieldGate() { Dispatcher.Register("jobyieldgate_force", ForceJobYieldGate); }

        static readonly int[] kJygSlots = { 2737, 8190, 8191, 8192, 8193, 8194 };
        static Sim sJygNpc, sJygHh;
        static int[] sJygC0;
        static int[][] sJygDelta;  // [0] npc plan, [1] household plan: deltas of kJygSlots around that one plan
        static string sJygLine = "";
        static int sJygSeq;

        static int[] JygCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 8194) throw new McpException("jobyieldgate_force: ts3fixes counters 8190-8194 missing (ts3fixes without jobyieldgate loaded?)");
            return c;
        }

        static int[] JygSnap(int[] c)
        {
            int[] s = new int[kJygSlots.Length];
            for (int i = 0; i < s.Length; i++) s[i] = c[kJygSlots[i]];
            return s;
        }

        static bool JygUsable(Sim x)
        {
            return x != null && !x.HasBeenDestroyed && x.InWorld && x.SimDescription != null && x.SimDescription.IsHuman
                && x.SimRoutingComponent != null && x.Household != null;
        }

        static int[] JygPlan(Sim s)
        {
            int[] c = JygCounters();
            int[] before = JygSnap(c);
            Route route = s.SimRoutingComponent.CreateRouteAsAdult();
            if (route == null) throw new McpException("jobyieldgate_force trigger: no route for " + s.FullName);
            float a = (++sJygSeq % 8) * 0.785f;  // a fresh goal each time: no plan memo answers it
            Vector3 from = s.Position, to = from + new Vector3(2.5f * (float)Math.Cos(a), 0f, 2.5f * (float)Math.Sin(a));
            route.PlanToPointFromPoint(from, to);
            int[] after = JygSnap(c);
            for (int i = 0; i < after.Length; i++) after[i] -= before[i];
            return after;
        }

        static string JygFacts(string who, Sim s, int[] d, bool household)
        {
            // d: 2737 refused, 8190 npc tried, 8191 hh tried, 8192 hh left, 8193 would, 8194 errors
            return who + " " + s.FullName + ": refused +" + d[0] + ", would +" + d[4] + ", stepped aside +" + (household ? d[2] : d[1])
                + ", left to the wait +" + d[3] + ", errors +" + d[5];
        }

        static object ForceJobYieldGate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            int[] c = JygCounters();
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                sJygNpc = sJygHh = null;
                foreach (Sim x in new List<Sim>(LotManager.Actors))
                {
                    if (!JygUsable(x)) continue;
                    if (x.Household == Household.ActiveHousehold) { if (sJygHh == null) sJygHh = x; }
                    else if (!x.IsSelectable && x != PlumbBob.SelectedActor && sJygNpc == null) sJygNpc = x;
                }
                if (sJygNpc == null) throw new McpException("jobyieldgate_force setup: no instantiated human NPC (non-active household) in the world");
                if (sJygHh == null) throw new McpException("jobyieldgate_force setup: no instantiated human Sim of the active household");
                sJygC0 = JygSnap(c);
                sJygDelta = null;
                sJygLine = "";
                r["npc"] = sJygNpc.FullName;
                r["household"] = sJygHh.FullName;
                return r;
            }
            if (op == "trigger")
            {
                if (sJygC0 == null || !JygUsable(sJygNpc) || !JygUsable(sJygHh)) throw new McpException("jobyieldgate_force trigger: run setup first (or a picked Sim left the world)");
                sJygDelta = new int[][] { JygPlan(sJygNpc), JygPlan(sJygHh) };
                r["planned"] = 2;
                return r;
            }
            if (sJygDelta == null) throw new McpException("jobyieldgate_force read: no trigger since setup");
            bool on = ModOn("jobyieldgate") ?? false, hhOn = ModOn("jobyieldgatehh") ?? false;
            int[] n = sJygDelta[0], h = sJygDelta[1];
            string verdict;
            if (n[0] < 1 || h[0] < 1) verdict = "NOBUG";  // a plan that never reached the refusal proves nothing
            else if (n[5] + h[5] > 0) verdict = "ERROR";
            else if (!on) verdict = n[4] >= 1 && h[4] >= 1 && n[1] + h[2] == 0 ? "BROKEN" : "NOBUG";
            else if (n[1] >= 1 && (hhOn ? h[2] >= 1 : h[3] >= 1)) verdict = "FIXED";
            else verdict = "BROKEN";
            sJygLine = "jobyieldgate force (switch " + (on ? "on" : "off") + "): hh " + (hhOn ? "on" : "off") + ", "
                + JygFacts("npc", sJygNpc, n, false) + "; " + JygFacts("household", sJygHh, h, true) + "; verdict: " + verdict;
            int[] now = JygSnap(c);
            for (int i = 0; i < kJygSlots.Length; i++) r["d" + kJygSlots[i]] = now[i] - sJygC0[i];
            r["line"] = sJygLine;
            return r;
        }
    }
}
