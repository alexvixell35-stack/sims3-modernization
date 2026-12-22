using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Agent
{
    // reactimmediate_force (repro reactimmediate-force, docs/3200): EA's two immediate-interaction type tests that never hold.
    //   {op: "bcast"} builds the Sink's own sponge-bath disgust broadcaster (Sink.kDisgustBroadcastParams, PushDisgusted +
    //                 UnPauseDisgusted, EA's StartDisgustEffect constructor) on a Sink of the world, reads RequiresScoring and
    //                 disposes it again. Line "reactimmediate force (switch off|on): RequiresScoring <bool>; would .., fixed ..,
    //                 errors ..; verdict: BROKEN|FIXED|NOBUG". BROKEN = scoring true and would 32800 +1; FIXED = false and
    //                 fixed 32801 +1.
    //   {op: "neat"}  the active Sim is marked Neat for the call (Autonomy.IsNeat, restored), a Sink is marked visually dirty
    //                 (its dirty state field only, restored: no material or event), and SpecialCaseTooltipTests is called by
    //                 reflection with PushDisgusted's definition (an immediate one). Line "neatimmediate force (switch off|on):
    //                 result <r>; would .., passed .., errors ..; verdict: ..". BROKEN = Special_Tooltip_Dirty and would 32803
    //                 +1; FIXED = Pass and passed 32804 +1.
    public static partial class Handlers
    {
        static void RegisterForceReactImmediate() { Dispatcher.Register("reactimmediate_force", ForceReactImmediate); }

        const BindingFlags kRifAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        static int[] RifCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 32805) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sink RifSink()
        {
            Sim a = Sim.ActiveActor;
            Sink best = null;
            foreach (Sink s in Sims3.Gameplay.Queries.GetObjects<Sink>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || s.Cleanable == null) continue;
                if (best == null || (a != null && s.LotCurrent == a.LotCurrent && best.LotCurrent != a.LotCurrent)) best = s;
            }
            if (best == null) throw new McpException("reactimmediate_force: no Sink in the world");
            return best;
        }

        static InteractionDefinition RifDef(string nested)
        {
            Type t = typeof(Sink).GetNestedType(nested, kRifAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kRifAll);
            InteractionDefinition d = f == null ? null : f.GetValue(null) as InteractionDefinition;
            if (d == null) throw new McpException("reactimmediate_force: Sink." + nested + ".Singleton not found");
            return d;
        }

        static object ForceReactImmediate(Args a)
        {
            RequireLive();
            string op = a.Str("op", "bcast");
            Sink sink = RifSink();
            Dictionary<string, object> r = Util.Obj();
            if (op == "bcast")
            {
                FieldInfo pf = typeof(Sink).GetField("kDisgustBroadcastParams", kRifAll);
                ReactionBroadcasterParams p = pf == null ? null : pf.GetValue(null) as ReactionBroadcasterParams;
                if (p == null) throw new McpException("reactimmediate_force: Sink.kDisgustBroadcastParams not found");
                int[] b0 = (int[])RifCounters().Clone();
                ReactionBroadcaster b = new ReactionBroadcaster(sink, p, RifDef("PushDisgusted"), RifDef("UnPauseDisgusted"));
                bool scoring = b.RequiresScoring;
                b.Dispose();
                int[] b1 = RifCounters();
                int would = b1[32800] - b0[32800], fix = b1[32801] - b0[32801], err = b1[32802] - b0[32802];
                bool? on = ModOn("reactimmediate");
                string v = err > 0 ? "NOBUG" : scoring && would == 1 && fix == 0 ? "BROKEN" : !scoring && fix == 1 && would == 0 ? "FIXED" : "NOBUG";
                r["line"] = "reactimmediate force (switch " + (on == true ? "on" : "off") + "): RequiresScoring " + scoring + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + v;
                r["would_32800"] = would; r["fixed_32801"] = fix; r["errors_32802"] = err;
                return r;
            }
            if (op != "neat") throw new McpException("reactimmediate_force: op bcast|neat");
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Autonomy == null) throw new McpException("reactimmediate_force: no active Sim");
            FieldInfo ds = typeof(CleanableComponent).GetField("mVisualDirtyState", kRifAll);
            MethodInfo sct = typeof(InteractionDefinitionUtilities).GetMethod("SpecialCaseTooltipTests", kRifAll);
            if (ds == null || sct == null) throw new McpException("reactimmediate_force: mVisualDirtyState or SpecialCaseTooltipTests not found");
            object dirty = null;
            foreach (object e in Enum.GetValues(ds.FieldType)) if (e.ToString() != "Clean") { dirty = e; break; }
            CleanableComponent cl = sink.Cleanable;
            object oldState = ds.GetValue(cl);
            bool oldNeat = sim.Autonomy.IsNeat;
            int[] n0 = (int[])RifCounters().Clone();
            string res;
            try
            {
                sim.Autonomy.IsNeat = true;
                ds.SetValue(cl, dirty);
                object[] args = { RifDef("PushDisgusted"), sim, sink, default(InteractionInstanceParameters), null };
                try { res = sct.Invoke(null, args).ToString(); }
                catch (TargetInvocationException e) { res = "threw " + (e.InnerException ?? e).GetType().Name; }
            }
            finally { ds.SetValue(cl, oldState); sim.Autonomy.IsNeat = oldNeat; }
            int[] n1 = RifCounters();
            int nw = n1[32803] - n0[32803], nf = n1[32804] - n0[32804], ne = n1[32805] - n0[32805];
            bool? non = ModOn("neatimmediate");
            string nv = ne > 0 ? "NOBUG" : res == "Special_Tooltip_Dirty" && nw == 1 && nf == 0 ? "BROKEN" : res == "Pass" && nf == 1 && nw == 0 ? "FIXED" : "NOBUG";
            r["line"] = "neatimmediate force (switch " + (non == true ? "on" : "off") + "): result " + res + "; would " + nw + ", passed " + nf + ", errors " + ne + "; verdict: " + nv;
            r["would_32803"] = nw; r["passed_32804"] = nf; r["errors_32805"] = ne;
            return r;
        }
    }
}
