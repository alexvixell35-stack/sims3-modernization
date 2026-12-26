using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;

namespace Ts3Agent
{
    // antitvorder_force (repro antitvorder-force, docs/3112): EA's Technophobe callback TraitListener.OnObjectDeletedForAntiTV
    // reads the disposed object's lot and the Sim's lot before it tests that the object is a TV, for every disposed object.
    //   {op: "setup"}   makes a bare TraitListener for the active Sim (EA's public constructor; it is not registered with
    //                   EventTracker, so nothing else in the game sees it).
    //   {op: "trigger"} calls OnObjectDeletedForAntiTV by reflection with a kEventObjectDisposed event whose target is
    //                   the active Sim (a GameObject that is not a TV; nothing is disposed), then, when the world has a
    //                   TV that is not on the Sim's lot, once with that TV (EA's body must run: neither counter moves).
    //   {op: "read"}    line "antitvorder force (switch off|on): non-TV <answer>, TV <answer>; would .., skipped .., errors ..;
    //                   verdict: BROKEN|FIXED|NOBUG". BROKEN = the non-TV call reached EA's body (would 32296 +1);
    //                   FIXED = it was answered Keep before EA's body (skipped 32297 +1). The TV call moves no counter.
    //   {op: "undo"}    drops the bare listener.
    public static partial class Handlers
    {
        static void RegisterForceAntiTvOrder() { Dispatcher.Register("antitvorder_force", ForceAntiTvOrder); }

        const int kAtvfWould = 32296, kAtvfSkipped = 32297, kAtvfErr = 32298;
        static Sim sAtvfSim;
        static TraitListener sAtvfListener;
        static int[] sAtvfBase, sAtvfMid, sAtvfAfter;
        static string sAtvfPlain, sAtvfTv;

        static int[] AtvfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kAtvfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static string AtvfCall(IGameObject target)
        {
            MethodInfo m = typeof(TraitListener).GetMethod("OnObjectDeletedForAntiTV", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(Event) }, null);
            if (m == null) throw new McpException("antitvorder_force: TraitListener.OnObjectDeletedForAntiTV not found");
            ProcessEventDelegate call = (ProcessEventDelegate)Delegate.CreateDelegate(typeof(ProcessEventDelegate), sAtvfListener, m);  // bind-ok: concrete; hooked, so Invoke would throw
            try { return "answer " + call(new Event(EventTypeId.kEventObjectDisposed, null, target)); }
            catch (Exception e) { return "threw " + e.GetType().Name; }
        }

        static object ForceAntiTvOrder(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sAtvfListener != null; AtvfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                AtvfUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null) throw new McpException("antitvorder_force: no active Sim");
                sAtvfSim = sim;
                sAtvfListener = new TraitListener(sim);
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sim.FullName;
                return r;
            }
            if (sAtvfSim == null || sAtvfListener == null || sAtvfSim.HasBeenDestroyed) throw new McpException("antitvorder_force: run op setup first");
            if (op == "trigger")
            {
                ITelevision tv = null;
                foreach (ITelevision t in Sims3.Gameplay.Queries.GetObjects<ITelevision>())
                {
                    GameObject g = t as GameObject;
                    if (g != null && !g.HasBeenDestroyed && g.LotCurrent != sAtvfSim.LotCurrent) { tv = t; break; }
                }
                sAtvfBase = (int[])AtvfCounters().Clone();
                sAtvfPlain = AtvfCall(sAtvfSim);
                sAtvfMid = (int[])AtvfCounters().Clone();
                sAtvfTv = tv == null ? "none (no TV off the Sim's lot)" : AtvfCall(tv as IGameObject);
                sAtvfAfter = (int[])AtvfCounters().Clone();
                Dictionary<string, object> t2 = Util.Obj();
                t2["non_tv"] = sAtvfPlain; t2["tv"] = sAtvfTv;
                return t2;
            }
            if (op != "read") throw new McpException("antitvorder_force: op setup|trigger|read|undo");
            if (sAtvfAfter == null) throw new McpException("antitvorder_force: run op trigger before read");
            int would = sAtvfMid[kAtvfWould] - sAtvfBase[kAtvfWould], skipped = sAtvfMid[kAtvfSkipped] - sAtvfBase[kAtvfSkipped];
            int err = sAtvfAfter[kAtvfErr] - sAtvfBase[kAtvfErr];
            int tvMoved = (sAtvfAfter[kAtvfWould] - sAtvfMid[kAtvfWould]) + (sAtvfAfter[kAtvfSkipped] - sAtvfMid[kAtvfSkipped]);
            bool keep = sAtvfPlain == "answer Keep";
            bool tvOk = tvMoved == 0 && (sAtvfTv.StartsWith("none") || sAtvfTv == "answer Keep");
            bool? on = ModOn("antitvorder");
            string verdict = err > 0 || !keep || !tvOk ? "NOBUG" : would == 1 && skipped == 0 ? "BROKEN" : skipped == 1 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "antitvorder force (switch " + (on == true ? "on" : "off") + "): Sim " + sAtvfSim.FullName + ", non-TV " + sAtvfPlain + ", TV " + sAtvfTv
                + "; would " + would + ", skipped " + skipped + ", errors " + err + "; verdict: " + verdict;
            res["would_32296"] = would; res["skipped_32297"] = skipped; res["errors_32298"] = err;
            return res;
        }

        static void AtvfUndo()
        {
            sAtvfSim = null; sAtvfListener = null; sAtvfBase = null; sAtvfMid = null; sAtvfAfter = null; sAtvfPlain = null; sAtvfTv = null;
        }
    }
}
