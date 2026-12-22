using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.RabbitHoles;

namespace Ts3Agent
{
    // physed_force (repro physedsports-force, docs/3401). Adds a global listener of its own on kPlayCollegiateSports, then
    // runs ts3fixes' after-game step (Fixes.PesAfter, the code the InRabbitHole swap runs after EA's body returned true)
    // for the active Sim and a Stadium (any rabbit hole when the world has no stadium). Nothing is played; the listener is
    // removed again.
    //   Line "physedsports force (switch off|on): kPlayCollegiateSports seen N; would .., fixed .., errors ..;
    //   verdict: BROKEN|FIXED|NOBUG". BROKEN = 0 and would 34010 +1; FIXED = 1 and fixed 34011 +1.
    public static partial class Handlers
    {
        static void RegisterForcePhysEd() { Dispatcher.Register("physed_force", ForcePhysEd); }

        static int sPesSeen;
        static ListenerAction PesSeen(Event e) { sPesSeen++; return ListenerAction.Keep; }

        static int[] PesCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34012) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForcePhysEd(Args a)
        {
            RequireLive();
            Sim actor = Sim.ActiveActor;
            if (actor == null) throw new McpException("physed_force: no active Sim");
            GameObject target = null;
            foreach (Stadium s in Queries.GetObjects<Stadium>()) { target = s; break; }
            if (target == null) foreach (RabbitHole r in Queries.GetObjects<RabbitHole>()) { target = r; break; }
            MethodInfo after = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                if (fx != null && (after = fx.GetMethod("PesAfter", BindingFlags.Public | BindingFlags.Static)) != null) break;
            }
            if (after == null) throw new McpException("physed_force: Ts3Fixes.Fixes.PesAfter not found (older package)");
            EventListener l = null;
            int[] before = PesCounters(), aft;
            sPesSeen = 0;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kPlayCollegiateSports, PesSeen);
                after.Invoke(null, new object[] { actor, target, true });
                aft = PesCounters();
            }
            finally { if (l != null) EventTracker.RemoveListener(l); }
            int would = aft[34010] - before[34010], fixedN = aft[34011] - before[34011], err = aft[34012] - before[34012];
            bool? on = ModOn("physedsports");
            string verdict = err > 0 ? "NOBUG" : sPesSeen == 0 && would == 1 && fixedN == 0 ? "BROKEN" : sPesSeen == 1 && fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "physedsports force (switch " + (on == true ? "on" : "off") + "): kPlayCollegiateSports seen " + sPesSeen
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34010"] = would; res["fixed_34011"] = fixedN; res["errors_34012"] = err;
            return res;
        }
    }
}
