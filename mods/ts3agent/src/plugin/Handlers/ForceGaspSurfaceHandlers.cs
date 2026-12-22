using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Scuba;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // gaspsurface_force (repro gaspsurface-force, docs/2159): a Sim in EA's ScubaDiving posture that is out of air
    // (GaspingForAir) gets EA's own "Return to surface" push and idles about 10 sim-minutes in EndScubaDive before it surfaces.
    //   {op: "setup"}   the active Sim must be in ScubaDiving posture (the repro's scuba_dive steps put it there); adds
    //                   GaspingForAir (Origin.FromScubaDiving, the buff EA's breathing chain adds) when missing; counters taken.
    //   {op: "trigger"} the Sim's queue cancelled (the dive activity; the posture stays ScubaDiving), then EA's own push shape
    //                   of BuffGaspingForAir's idle: EndScubaDive.Singleton.CreateInstance(sim, sim, UserDirected, not
    //                   autonomous, cancellable) with AddNext. The sim time of the push is kept.
    //   {op: "read"}    line "gaspsurface force (switch off|on): <sim>, surfaced <bool>, sim-min from push <x>; would <d>,
    //                   fixed <d>, errors <d>; verdict: BROKEN|FIXED|PENDING|NOBUG". PENDING while the Sim is still diving.
    //                   BROKEN = surfaced, would up, fixed 0; FIXED = surfaced, fixed up, would 0.
    //   {op: "undo"}    GaspingForAir removed when setup added it and EA's ScubaDiving.Reset did not already remove it.
    public static partial class Handlers
    {
        const int kGsfFixed = 28688, kGsfWould = 28689, kGsfErr = 28690;
        static Sim sGsfSim;
        static bool sGsfAdded;
        static long sGsfPushAt;
        static int[] sGsfBase;

        static void RegisterForceGaspSurface() { Dispatcher.Register("gaspsurface_force", ForceGaspSurface); }

        static int[] GsfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kGsfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without GaspSurface.cs counters)");
            return c;
        }

        static object ForceGaspSurface(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                bool removed = false;
                if (sGsfAdded && sGsfSim != null && !sGsfSim.HasBeenDestroyed && sGsfSim.BuffManager != null && sGsfSim.BuffManager.HasElement(BuffNames.GaspingForAir))
                {
                    sGsfSim.BuffManager.RemoveElement(BuffNames.GaspingForAir);
                    removed = true;
                }
                sGsfAdded = false; sGsfBase = null; sGsfPushAt = 0;
                u["buff_removed"] = removed;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || !sim.InWorld || sim.BuffManager == null) throw new McpException("gaspsurface_force: no active Sim in the world");
                if (!(sim.Posture is ScubaDiving)) throw new McpException("gaspsurface_force: the active Sim is not in ScubaDiving posture (run scuba_dive first); posture " + (sim.Posture == null ? "none" : sim.Posture.GetType().Name));
                sGsfSim = sim; sGsfAdded = false; sGsfPushAt = 0;
                if (!sim.BuffManager.HasElement(BuffNames.GaspingForAir))
                {
                    sim.BuffManager.AddElement(BuffNames.GaspingForAir, Origin.FromScubaDiving);
                    sGsfAdded = sim.BuffManager.HasElement(BuffNames.GaspingForAir);
                    if (!sGsfAdded) throw new McpException("gaspsurface_force: the game refused GaspingForAir");
                }
                sGsfBase = (int[])GsfCounters().Clone();
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["buff_added"] = sGsfAdded; r0["lot"] = sim.LotCurrent == null ? "?" : sim.LotCurrent.Name;
                return r0;
            }
            if (sGsfSim == null || sGsfSim.HasBeenDestroyed || sGsfBase == null) throw new McpException("gaspsurface_force: run op setup first");
            if (op == "trigger")
            {
                Type t = typeof(ScubaDiving).Assembly.GetType("Sims3.Gameplay.Scuba.EndScubaDive");
                FieldInfo f = t == null ? null : t.GetField("Singleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                InteractionDefinition def = f == null ? null : f.GetValue(null) as InteractionDefinition;
                if (def == null) throw new McpException("gaspsurface_force: EndScubaDive.Singleton not found");
                if (!(sGsfSim.Posture is ScubaDiving)) throw new McpException("gaspsurface_force: the Sim left ScubaDiving posture before the push");
                if (sGsfSim.InteractionQueue != null) sGsfSim.InteractionQueue.CancelAllInteractions();
                InteractionInstance ii = def.CreateInstance(sGsfSim, sGsfSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                bool added = sGsfSim.InteractionQueue.AddNext(ii);
                sGsfPushAt = SimClock.CurrentTicks;
                Dictionary<string, object> tr = Util.Obj();
                tr["pushed"] = added;
                return tr;
            }
            if (op != "read") throw new McpException("gaspsurface_force: op setup|trigger|read|undo");
            if (sGsfPushAt == 0) throw new McpException("gaspsurface_force: run op trigger before read");
            int[] c = GsfCounters();
            int would = c[kGsfWould] - sGsfBase[kGsfWould], fixd = c[kGsfFixed] - sGsfBase[kGsfFixed], err = c[kGsfErr] - sGsfBase[kGsfErr];
            bool surfaced = !(sGsfSim.Posture is ScubaDiving);
            float min = SimClock.ConvertFromTicks(SimClock.CurrentTicks - sGsfPushAt, TimeUnit.Minutes);
            bool? on = ModOn("gaspsurface");
            string verdict = !surfaced ? "PENDING" : err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "gaspsurface force (switch " + (on == false ? "off" : "on") + "): " + sGsfSim.FullName + ", surfaced " + surfaced
                + ", sim-min from push " + min.ToString("F1") + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["surfaced"] = surfaced; res["verdict"] = verdict;
            res["would_" + kGsfWould] = would; res["fixed_" + kGsfFixed] = fixd; res["errors_" + kGsfErr] = err;
            return res;
        }
    }
}
