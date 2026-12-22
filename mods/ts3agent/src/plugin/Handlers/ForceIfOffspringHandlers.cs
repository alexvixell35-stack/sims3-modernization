using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // ifoffspring_force (repro ifoffspring-force, docs/3402). Adds a global listener of its own on
    // kCreatedImaginaryFriendOffspring, then runs ts3fixes' after-birth step (Fixes.IfoSend, what the MakeBaby swap runs
    // when a parent is a real imaginary friend) for the active Sim and one other Sim, with the imaginary-friend test forced
    // true. No baby is made; the listener is removed again.
    //   Line "ifoffspring force (switch off|on): events seen N; would .., fixed .., errors ..; verdict: BROKEN|FIXED|NOBUG".
    //   BROKEN = 0 seen and would 34020 +1; FIXED = 2 seen (one per parent) and fixed 34021 +1.
    public static partial class Handlers
    {
        static void RegisterForceIfOffspring() { Dispatcher.Register("ifoffspring_force", ForceIfOffspring); }

        static int sIfoSeen;
        static ListenerAction IfoSeen(Event e) { sIfoSeen++; return ListenerAction.Keep; }

        static int[] IfoCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 34022) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return (int[])c.Clone();
        }

        static object ForceIfOffspring(Args a)
        {
            RequireLive();
            Sim p1 = Sim.ActiveActor, p2 = null;
            if (p1 == null) throw new McpException("ifoffspring_force: no active Sim");
            foreach (Sim s in Queries.GetObjects<Sim>()) if (s != p1 && s.SimDescription != null && s.SimDescription.TeenOrAbove) { p2 = s; break; }
            if (p2 == null) throw new McpException("ifoffspring_force: no second Sim in the world");
            MethodInfo send = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                if (fx != null && (send = fx.GetMethod("IfoSend", BindingFlags.Public | BindingFlags.Static)) != null) break;
            }
            if (send == null) throw new McpException("ifoffspring_force: Ts3Fixes.Fixes.IfoSend not found (older package)");
            EventListener l = null;
            int[] before = IfoCounters(), aft;
            sIfoSeen = 0;
            try
            {
                l = EventTracker.AddListener(EventTypeId.kCreatedImaginaryFriendOffspring, IfoSeen);
                send.Invoke(null, new object[] { p1, p2, true });
                aft = IfoCounters();
            }
            finally { if (l != null) EventTracker.RemoveListener(l); }
            int would = aft[34020] - before[34020], fixedN = aft[34021] - before[34021], err = aft[34022] - before[34022];
            bool? on = ModOn("ifoffspring");
            string verdict = err > 0 ? "NOBUG" : sIfoSeen == 0 && would == 1 && fixedN == 0 ? "BROKEN" : sIfoSeen == 2 && fixedN == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "ifoffspring force (switch " + (on == true ? "on" : "off") + "): events seen " + sIfoSeen
                + "; would " + would + ", fixed " + fixedN + ", errors " + err + "; verdict: " + verdict;
            res["would_34020"] = would; res["fixed_34021"] = fixedN; res["errors_34022"] = err;
            return res;
        }
    }
}
