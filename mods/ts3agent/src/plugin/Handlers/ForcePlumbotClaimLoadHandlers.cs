using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // plumbotclaimload_force (repro plumbotclaimload-force, docs/2195): after a save is loaded the kSimDied listener of a
    // claimed unique object (UniqueObject.mEventListener) is a saved field that this session's EventTracker does not hold.
    //   {op: "setup"}   a Pangu's Axe is created out of the world and claimed for an uncontrolled NPC with EA's own
    //                   UniqueObject.Claim (it registers the listener on that Sim). Then the listener is taken out of the
    //                   tracker with EA's EventTracker.RemoveListener while the field keeps it: the state a loaded save
    //                   leaves.
    //   {op: "trigger"} the fix's world-load-finished pass (Fixes.PlumbotClaimLoadCheck pass). EA has no load-time call
    //                   for this listener, which is the bug; the pass is what the fix runs when a world has loaded. With
    //                   the switch off it only counts. The counters are read right around the call.
    //   {op: "read"}    line "plumbotclaimload force (switch off|on): ...; verdict: BROKEN|FIXED|UNEXPECTED" + counter
    //                   deltas. BROKEN = the listener still dead and the would counter up; FIXED = registered, fixed up.
    //   {op: "undo"}    destroys the axe (EA's Destroy unregisters the listener) and puts the household's
    //                   unique-objects flags back.
    public static partial class Handlers
    {
        static void RegisterForcePlumbotClaimLoad() { Dispatcher.Register("plumbotclaimload_force", ForcePlumbotClaimLoad); }

        static UniqueObject sPcfObj;
        static Sim sPcfSim;
        static UniqueObjectKey sPcfFlags;
        static int[] sPcfBase, sPcfAfter;
        const int kPcfFixed = 29401, kPcfWould = 29402, kPcfErr = 29403;
        const BindingFlags kPcfAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] PcfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPcfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static EventListener PcfListener()
        {
            FieldInfo f = typeof(UniqueObject).GetField("mEventListener", kPcfAll);
            if (f == null) throw new McpException("plumbotclaimload_force: UniqueObject.mEventListener not found");
            return f.GetValue(sPcfObj) as EventListener;
        }

        static void PcfUndo()
        {
            if (sPcfObj != null && !sPcfObj.HasBeenDestroyed) sPcfObj.Destroy();
            if (sPcfSim != null && !sPcfSim.HasBeenDestroyed && sPcfSim.Household != null) sPcfSim.Household.UniqueObjectsObtained = sPcfFlags;
            sPcfObj = null;
        }

        static object ForcePlumbotClaimLoad(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo")
            {
                bool had = sPcfObj != null;
                PcfUndo();
                sPcfSim = null;
                r["undone"] = had;
                return r;
            }
            if (op == "setup")
            {
                PcfUndo(); // the other arm's axe
                if (sPcfSim == null || sPcfSim.HasBeenDestroyed || sPcfSim.Household == null) sPcfSim = TbNpc(delegate(Sim s) { return s.Household != null && s.SimDescription != null; });
                if (sPcfSim == null) throw new McpException("plumbotclaimload_force: no uncontrolled NPC with a household in the world");
                sPcfFlags = sPcfSim.Household.UniqueObjectsObtained;
                sPcfObj = GlobalFunctions.CreateObjectOutOfWorld("PanguAxe") as UniqueObject;
                if (sPcfObj == null) throw new McpException("plumbotclaimload_force: could not create a Pangu's Axe (World Adventures not installed?)");
                MethodInfo claim = typeof(UniqueObject).GetMethod("Claim", kPcfAll, null, new Type[] { typeof(Sim) }, null);
                if (claim == null) throw new McpException("plumbotclaimload_force: UniqueObject.Claim not found");
                claim.Invoke(sPcfObj, new object[] { sPcfSim });
                EventListener l = PcfListener();
                if (l == null || !EventTracker.ContainsListener(l)) throw new McpException("plumbotclaimload_force: EA's Claim registered no listener");
                EventTracker.RemoveListener(l); // the field keeps the object, the tracker does not: as after a load
                sPcfBase = (int[])PcfCounters().Clone();
                sPcfAfter = null;
                r["sim"] = sPcfSim.FullName;
                return r;
            }
            if (sPcfObj == null || sPcfObj.HasBeenDestroyed || sPcfBase == null) throw new McpException("plumbotclaimload_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo check = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type fx = asm.GetType("Ts3Fixes.Fixes", false);
                    check = fx == null ? null : fx.GetMethod("PlumbotClaimLoadCheck");
                    if (check != null) break;
                }
                if (check == null) throw new McpException("plumbotclaimload_force: ts3fixes with PlumbotClaimLoadCheck not loaded");
                sPcfBase = (int[])PcfCounters().Clone();
                r["pass"] = check.Invoke(null, new object[] { "pass" });
                sPcfAfter = (int[])PcfCounters().Clone();
                return r;
            }
            if (op != "read") throw new McpException("plumbotclaimload_force: op setup|trigger|read|undo");
            if (sPcfAfter == null) throw new McpException("plumbotclaimload_force: run op trigger before read");
            EventListener now = PcfListener();
            bool live = now != null && EventTracker.ContainsListener(now);
            int would = sPcfAfter[kPcfWould] - sPcfBase[kPcfWould], fixedN = sPcfAfter[kPcfFixed] - sPcfBase[kPcfFixed], err = sPcfAfter[kPcfErr] - sPcfBase[kPcfErr];
            bool? on = ModOn("plumbotclaimload");
            string verdict = err > 0 || now == null ? "UNEXPECTED" : !live && would >= 1 && fixedN == 0 ? "BROKEN" : live && fixedN >= 1 && would == 0 ? "FIXED" : "UNEXPECTED";
            r["line"] = "plumbotclaimload force (switch " + (on == true ? "on" : "off") + "): Pangu's Axe claimed by " + sPcfSim.FullName + ", after the world-load pass: claim listener "
                + (live ? "registered" : "dead") + "; left dead " + would + ", registered again " + fixedN + ", errors " + err + "; verdict: " + verdict;
            r["would_29402"] = would; r["fixed_29401"] = fixedN; r["errors_29403"] = err;
            return r;
        }
    }
}
