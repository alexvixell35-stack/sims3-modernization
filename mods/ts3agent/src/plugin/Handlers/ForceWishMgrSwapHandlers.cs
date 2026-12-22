using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;

namespace Ts3Agent
{
    // wishmgrswap_force (repro wishmgrswap-force, docs/2904): the three wish-manager leaks, each through EA's own call.
    //   {op: "setup"}   picks a selectable Sim with a wish manager (preferably not the active one, so the wish panel is not rebuilt
    //                   under the player).
    //   {op: "trigger"} 1. EA's DnPExportData(SimDescription) from the live manager, then EA's
    //                      DreamsAndPromisesManager.CreateFromExportData(sim, data) (the trip-return swap) while the Sim still has
    //                      its manager. Reads how many of the OLD manager's node listeners are still registered.
    //                   2. EA's OnLoadFixup(empty dictionary) on the new manager (ctor-built, so its 4 member listeners exist).
    //                      Reads whether the ctor's member listeners were left registered behind new ones.
    //                   3. An orphan: EA's CreateOneOffDream (fulfilment 0, not promised, listener removed) added with EA's
    //                      AddCompletedNode to the new manager, then EA's PartialUpdate.
    //                   Whatever leaked (switch off) is removed again right after it is counted, so the game is left clean.
    //   {op: "read"}    line "wishmgrswap force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" from the counter deltas.
    //                   BROKEN = all three seen and left (would >= 3, old listeners alive); FIXED = all three repaired.
    public static partial class Handlers
    {
        delegate void WmfPartialFn();
        static void RegisterForceWishMgrSwap() { Dispatcher.Register("wishmgrswap_force", ForceWishMgrSwap); }

        static Sim sWmfSim;
        static int[] sWmfBase, sWmfAfter;
        static int sWmfOldAlive = -1, sWmfOldNodes = -1, sWmfCtorLeft = -1;
        static string sWmfInfo = "";
        const int kWmfDropped = 30510, kWmfLoad = 30511, kWmfOrph = 30512, kWmfWould = 30513, kWmfErr = 30514;
        const BindingFlags kWmfInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly string[] kWmfMembers = { "mObjectDestroyedListener", "mSimdescriptionDestroyedListener", "mChildTakenBySocialWorkerListener", "mRetestVisibleNodesListener" };

        static int[] WmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kWmfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static EventListener[] WmfMembers(DreamsAndPromisesManager m)
        {
            EventListener[] r = new EventListener[kWmfMembers.Length];
            for (int i = 0; i < r.Length; i++)
            {
                FieldInfo f = typeof(DreamsAndPromisesManager).GetField(kWmfMembers[i], kWmfInst);
                if (f == null) throw new McpException("wishmgrswap_force: " + kWmfMembers[i] + " not found");
                r[i] = f.GetValue(m) as EventListener;
            }
            return r;
        }

        static object ForceWishMgrSwap(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim pick = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.IsSelectable || s.DreamsAndPromisesManager == null || s.SimDescription == null) continue;
                    if (pick == null || (pick == Sim.ActiveActor && s != Sim.ActiveActor)) pick = s;
                }
                if (pick == null) throw new McpException("wishmgrswap_force: no selectable Sim with a wish manager");
                sWmfSim = pick; sWmfAfter = null; sWmfOldAlive = sWmfOldNodes = sWmfCtorLeft = -1;
                sWmfInfo = pick.FullName + (pick == Sim.ActiveActor ? " (active Sim)" : "");
                sWmfBase = (int[])WmfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sWmfInfo;
                return r;
            }
            if (sWmfSim == null || sWmfBase == null) throw new McpException("wishmgrswap_force: run op setup first");
            if (op == "trigger")
            {
                FieldInfo nodeListener = typeof(ActiveDreamNode).GetField("mEventListener", kWmfInst);
                MethodInfo partial = typeof(DreamsAndPromisesManager).GetMethod("PartialUpdate", kWmfInst, null, Type.EmptyTypes, null);
                if (nodeListener == null || partial == null) throw new McpException("wishmgrswap_force: ActiveDreamNode.mEventListener or PartialUpdate not found");
                sWmfBase = (int[])WmfCounters().Clone(); // deltas of this one synchronous call only
                // 1. the swap
                DreamsAndPromisesManager old = sWmfSim.DreamsAndPromisesManager;
                DnPExportData data = new DnPExportData(sWmfSim.SimDescription); // EA's
                List<ActiveDreamNode> oldNodes = new List<ActiveDreamNode>();
                foreach (ActiveNodeBase n in old.ActiveNodes) { ActiveDreamNode d = n as ActiveDreamNode; if (d != null) oldNodes.Add(d); }
                DreamsAndPromisesManager.CreateFromExportData(sWmfSim, data); // EA's (the fix runs before its body)
                sWmfOldNodes = oldNodes.Count; sWmfOldAlive = 0;
                foreach (ActiveDreamNode d in oldNodes) if (nodeListener.GetValue(d) != null) sWmfOldAlive++;
                if (old != sWmfSim.DreamsAndPromisesManager) { old.ClearMemberListeners(); foreach (ActiveDreamNode d in oldNodes) d.RemoveListenerFromTracker(); } // clean what leaked
                // 2. OnLoadFixup on a ctor-built manager
                DreamsAndPromisesManager mgr = sWmfSim.DreamsAndPromisesManager;
                if (mgr == null) throw new McpException("wishmgrswap_force: no manager after CreateFromExportData");
                EventListener[] ctor = WmfMembers(mgr);
                mgr.OnLoadFixup(new Dictionary<ulong, ulong>()); // EA's (the fix runs before its body)
                EventListener[] after = WmfMembers(mgr);
                sWmfCtorLeft = 0;
                for (int i = 0; i < ctor.Length; i++)
                    if (ctor[i] != null && !object.ReferenceEquals(ctor[i], after[i])) { sWmfCtorLeft++; EventTracker.RemoveListener(ctor[i]); } // RemoveListener is a no-op when the fix removed it already
                // 3. an orphan completed node
                uint prim = 0;
                foreach (ActiveNodeBase n in mgr.ActiveNodes)
                {
                    ActiveDreamNode d = n as ActiveDreamNode;
                    if (d != null && !d.IsTimerNode && d.NodeInstance != null && !d.IsMajorWish) { prim = d.NodeInstance.PrimitiveId; break; }
                }
                if (prim != 0)
                {
                    ActiveDreamNode orphan = DreamsAndPromisesManager.CreateOneOffDream(sWmfSim, prim, 0, 0f, ActiveNodeBase.NodeSubject.Create(), SocialNodeInstance.SocialAction.kErrorValue);
                    if (orphan != null)
                    {
                        orphan.RemoveListenerFromTracker();
                        mgr.AddCompletedNode(orphan); // EA's
                        ((WmfPartialFn)Delegate.CreateDelegate(typeof(WmfPartialFn), mgr, partial))();    // bind-ok: EA's concrete PartialUpdate (the fix runs before its body); Invoke on the hooked method threw TargetException (12-22 load)
                    }
                }
                sWmfAfter = (int[])WmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["old_nodes"] = sWmfOldNodes; t["old_listeners_alive"] = sWmfOldAlive; t["ctor_members_left"] = sWmfCtorLeft; t["orphan_primitive"] = prim;
                return t;
            }
            if (op != "read") throw new McpException("wishmgrswap_force: op setup|trigger|read");
            if (sWmfAfter == null) throw new McpException("wishmgrswap_force: run op trigger before read");
            int[] c = sWmfAfter;
            int would = c[kWmfWould] - sWmfBase[kWmfWould], dr = c[kWmfDropped] - sWmfBase[kWmfDropped], ld = c[kWmfLoad] - sWmfBase[kWmfLoad],
                orph = c[kWmfOrph] - sWmfBase[kWmfOrph], err = c[kWmfErr] - sWmfBase[kWmfErr];
            bool? on = ModOn("wishmgrswap");
            string verdict = err > 0 ? "NOBUG"
                : would >= 3 && dr == 0 && ld == 0 && orph == 0 && sWmfOldAlive > 0 ? "BROKEN"
                : dr > 0 && ld > 0 && orph > 0 && would == 0 && sWmfOldAlive == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wishmgrswap force (switch " + (on == true ? "on" : "off") + "): " + sWmfInfo + "; old manager node listeners alive " + sWmfOldAlive + "/" + sWmfOldNodes
                + ", ctor member listeners replaced " + sWmfCtorLeft + "; would " + would + ", dropped " + dr + ", load dups " + ld + ", orphans " + orph + ", errors " + err + "; verdict: " + verdict;
            res["would_30513"] = would; res["fixed_30510"] = dr; res["errors_30514"] = err;
            return res;
        }
    }
}
