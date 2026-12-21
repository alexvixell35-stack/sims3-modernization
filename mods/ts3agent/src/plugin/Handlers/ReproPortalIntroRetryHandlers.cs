using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Agent
{
    // repro_portalintroretry {op: trigger | cleanup} (repro portalintroretry-forced, docs/2141). Needs Into the Future.
    //   trigger: the state of a household switch in progress: no Sim selected (PlumbBob's selected actor cleared), then EA's
    //     TimePortal.TrySpawnTimePortal runs as its intro alarm would run it; the selected Sim is put back right after, in the
    //     same call. Fails before touching anything when TimePortal.CanRunIntroSpawn is false (tutorial, travel world, too
    //     early in the game). A portal EA created out of world and left behind (the bug) is destroyed.
    //   cleanup: EA's ClearIntroAlarm drops the retry alarm, so the intro does not run later in the job.
    //   Answer: {"line":"repro_portalintroretry <op> can_run=.. alarm=.. leaked=.."}.
    //   The switches are flipped by the repro's `patches` steps, not here.
    public static partial class Handlers
    {
        static void RegisterReproPortalIntroRetry() { Dispatcher.Register("repro_portalintroretry", ReproPortalIntroRetry); }

        const BindingFlags kRpiAll = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static string RpiAlarm()
        {
            FieldInfo f = typeof(TimePortal).GetField("sRepeatUntilSpawnedAlarm", kRpiAll);
            object v = f == null ? null : f.GetValue(null);
            return v == null ? "?" : v.ToString();
        }

        static object ReproPortalIntroRetry(Args a)
        {
            RequireLive();
            string op = a.Str("op");
            Dictionary<string, object> r = Util.Obj();
            if (op == "cleanup")
            {
                MethodInfo clear = typeof(TimePortal).GetMethod("ClearIntroAlarm", kRpiAll, null, Type.EmptyTypes, null);
                if (clear != null) clear.Invoke(null, null);
                r["line"] = "repro_portalintroretry cleanup alarm=" + RpiAlarm();
                return r;
            }
            if (op != "trigger") throw new McpException("repro_portalintroretry: op trigger|cleanup");
            if (!TimePortal.CanRunIntroSpawn) throw new McpException("repro_portalintroretry: TimePortal.CanRunIntroSpawn is false here (no Into the Future, tutorial, travel world or too early)");
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kRpiAll);
            PlumbBob pb = PlumbBob.Singleton;
            if (sel == null || pb == null) throw new McpException("repro_portalintroretry: PlumbBob selected actor not reachable");
            List<TimePortal> before = new List<TimePortal>(Sims3.Gameplay.Queries.GetObjects<TimePortal>());
            Sim was = sel.GetValue(pb) as Sim;
            sel.SetValue(pb, null);
            try { TimePortal.TrySpawnTimePortal(); }  // EA's body (hooked by portalintroretry) with Sim.ActiveActor null
            finally { sel.SetValue(pb, was); }
            int leaked = 0;
            foreach (TimePortal p in Sims3.Gameplay.Queries.GetObjects<TimePortal>())
                if (!before.Contains(p) && !p.InWorld) { p.Destroy(); leaked++; }
            r["line"] = "repro_portalintroretry trigger can_run=True alarm=" + RpiAlarm() + " leaked=" + leaked + " active=" + (was != null ? was.FullName : "none");
            return r;
        }
    }
}
