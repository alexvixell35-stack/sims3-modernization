using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // A definition class at namespace level (not nested), the shape a mod can ship: its full name has no '+'.
    public class SngProbeDefinition : SocialInteractionA.Definition
    {
        public SngProbeDefinition() : base("Chat", new string[0], null, false) { }
    }

    // shortnameguard_force (repro shortnameguard-force, docs/4401): EA's GuessShortInteractionNameFromType throws for a
    // definition class that is not nested.
    //   {op: "setup"}   builds a pair of SngProbeDefinition (top level) on the active Sim. Remembers the counters.
    //   {op: "trigger"} EA's own InteractionDefinitionUtilities.GuessShortInteractionNameFromType(pair) (internal; called by
    //                   reflection, the call GetInteractionName makes for an untuned pair). Counters around this one call.
    //   {op: "read"}    line "shortnameguard force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = it threw and the would counter rose; FIXED = it returned the type's short name.
    //   {op: "undo"}    clears the remembered state (setup changes nothing in the world).
    public static partial class Handlers
    {
        static void RegisterForceShortNameGuard() { Dispatcher.Register("shortnameguard_force", ForceShortNameGuard); }

        static InteractionObjectPair sSngPair;
        static int[] sSngBase, sSngAfter;
        static string sSngName, sSngThrew;
        const int kSngfFixed = 40010, kSngfErr = 40012, kSngfWould = 40013;

        static int[] SngCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSngfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static object ForceShortNameGuard(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim s = Sim.ActiveActor;
                if (s == null) throw new McpException("shortnameguard_force: no active Sim");
                sSngPair = new InteractionObjectPair(new SngProbeDefinition(), s);
                sSngBase = (int[])SngCounters().Clone(); sSngAfter = null; sSngName = sSngThrew = null;
                Dictionary<string, object> r = Util.Obj();
                r["type"] = typeof(SngProbeDefinition).FullName;
                return r;
            }
            if (op == "undo") { sSngPair = null; sSngAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sSngPair == null || sSngBase == null) throw new McpException("shortnameguard_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = typeof(InteractionDefinitionUtilities).GetMethod("GuessShortInteractionNameFromType", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("shortnameguard_force: GuessShortInteractionNameFromType not found");
                sSngBase = (int[])SngCounters().Clone();
                try { sSngName = m.Invoke(null, new object[] { sSngPair }) as string; }
                catch (TargetInvocationException e) { sSngThrew = e.InnerException != null ? e.InnerException.GetType().Name : e.GetType().Name; }
                sSngAfter = (int[])SngCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["name"] = sSngName; t["threw"] = sSngThrew;
                return t;
            }
            if (op != "read") throw new McpException("shortnameguard_force: op setup|trigger|read|undo");
            if (sSngAfter == null) throw new McpException("shortnameguard_force: run op trigger before read");
            int[] c = sSngAfter;
            int would = c[kSngfWould] - sSngBase[kSngfWould], fx = c[kSngfFixed] - sSngBase[kSngfFixed], err = c[kSngfErr] - sSngBase[kSngfErr];
            bool? on = ModOn("shortnameguard");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 && sSngThrew != null ? "BROKEN"
                : fx > 0 && would == 0 && sSngThrew == null && sSngName == "SngProbeDefinition" ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "shortnameguard force (switch " + (on == true ? "on" : "off") + "): " + typeof(SngProbeDefinition).FullName + " -> "
                + (sSngThrew != null ? "threw " + sSngThrew : "'" + sSngName + "'") + "; would " + would + ", named " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40013"] = would; res["fixed_40010"] = fx; res["errors_40012"] = err;
            return res;
        }
    }
}
