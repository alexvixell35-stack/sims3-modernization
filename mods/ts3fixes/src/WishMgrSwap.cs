using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishmgrswap (tuning kWishMgrSwap, ON by default: stability, restores EA intent; docs/2904). Three parts, one switch.
    //
    // [verified, decompiled DreamsAndPromisesManager / Sim / SimDescription / ActiveDreamNode]
    // 1. Swap. DreamsAndPromisesManager.CreateFromExportData does actor.SetDreamsAndPromisesManager(new ...) without
    //    Sim.NullDnPManager on the manager the Sim already has. It is reached from Sim.SetUpDnPManagerFromExport, which
    //    SimDescription.MergeTravelInformation and SimDescription.ImportContent call whenever CreatedSim != null; on the return home
    //    (GameStates EndVacation) that Sim object exists, or is instantiated just before the merge, and so already has a manager.
    //    The old manager keeps its 4 member listeners and every node listener: an old node's RunFeedbackFunction reads
    //    mOwner.DreamsAndPromisesManager (the NEW manager) and AddCompletedNode()s itself there.
    //    Fix: before EA's CreateFromExportData, a different manager the Sim already holds is dropped with EA's own
    //    Sim.NullDnPManager (ClearMemberListeners + ClearActiveNodeListeners), as EA's ResetDnP does before a new one.
    // 2. Double member listeners. The ctor (actor) registers mObjectDestroyedListener, mSimdescriptionDestroyedListener,
    //    mChildTakenBySocialWorkerListener and mRetestVisibleNodesListener; OnLoadFixup registers all four again into the same fields
    //    with no RemoveListener, so a manager built this session and then fixed up (PostWorldStartup runs OnLoadFixup on every
    //    LotManager.Actors manager) leaks the first four for good. Fix: before EA's OnLoadFixup, the listeners already in those
    //    fields are removed (EventTracker.RemoveListener, EA's ClearMemberListeners does the same); a loaded manager has none.
    // 3. Orphan completions. PartialUpdate runs OnCompletion, scoring and RemoveActiveNode for every mCompletedNodes entry without
    //    checking that the node belongs to this manager (mActiveNodes). Orphans (part 1's old nodes; EA's own one-off dreams that
    //    SocialNetworkingSkill creates with a live listener and never removes) can complete into a manager that does not own them.
    //    Fix: before EA's PartialUpdate, mCompletedNodes entries that are not in mActiveNodes are dropped (their listener is already
    //    gone: RunFeedbackFunction returned Remove). Edge (documented): an unpromised node that completed and timed out in the same
    //    full update (lead B11) is removed by EA before PartialUpdate; its children are no longer scored from the removed node.
    // All Sims. Save/load itself is not changed: no field is written or read differently, only listeners are removed.
    //
    // Counters: [30510] old managers dropped before a swap, [30511] managers whose stale member listeners were removed before
    // OnLoadFixup, [30512] orphan completed nodes dropped, [30513] would (any part with the runtime switch off), [30514] errors.
    public static partial class Fixes
    {
        const int kWmsDropped = 30510, kWmsLoadDup = 30511, kWmsOrphans = 30512, kWmsWould = 30513, kWmsErrors = 30514;
        static readonly FieldInfo[] sWmsMembers = {
            typeof(DreamsAndPromisesManager).GetField("mObjectDestroyedListener", kInstAll),
            typeof(DreamsAndPromisesManager).GetField("mSimdescriptionDestroyedListener", kInstAll),
            typeof(DreamsAndPromisesManager).GetField("mChildTakenBySocialWorkerListener", kInstAll),
            typeof(DreamsAndPromisesManager).GetField("mRetestVisibleNodesListener", kInstAll) };
        static readonly FieldInfo sWmsActive = typeof(DreamsAndPromisesManager).GetField("mActiveNodes", kInstAll);
        static readonly FieldInfo sWmsCompleted = typeof(DreamsAndPromisesManager).GetField("mCompletedNodes", kInstAll);

        static void ApplyWishMgrSwap()
        {
            if (!ShortcutOn("wishmgrswap")) return;
            Patch(typeof(DreamsAndPromisesManager), "CreateFromExportData", new Type[] { typeof(Sim), typeof(DnPExportData) }, typeof(WmsSwap), "SwapHook", "SwapOrig");
            bool members = true;
            foreach (FieldInfo f in sWmsMembers) if (f == null) members = false;
            if (members) Patch(typeof(DreamsAndPromisesManager), "OnLoadFixup", new Type[] { typeof(Dictionary<ulong, ulong>) }, typeof(WmsMgr), "LoadHook", "LoadOrig");
            else AppliedLog().Add("wishmgrswap: member listener fields not found, OnLoadFixup not patched");
            if (sWmsActive != null && sWmsCompleted != null) Patch(typeof(DreamsAndPromisesManager), "PartialUpdate", Type.EmptyTypes, typeof(WmsMgr), "PartialHook", "PartialOrig");
            else AppliedLog().Add("wishmgrswap: mActiveNodes / mCompletedNodes not found, PartialUpdate not patched");
        }

        // Pure (also used by the check): the completed entries that are not owned (not in the active list), each once, in order.
        internal static List<object> WmsOrphans(IList<object> completed, IList<object> active)
        {
            List<object> r = new List<object>();
            if (completed == null) return r;
            Dictionary<object, bool> own = new Dictionary<object, bool>();
            if (active != null) foreach (object a in active) if (a != null && !own.ContainsKey(a)) own[a] = true;
            foreach (object c in completed)
                if (c != null && !own.ContainsKey(c) && !r.Contains(c)) r.Add(c);
            return r;
        }

        // Part 1, before EA's CreateFromExportData.
        static void WmsBeforeSwap(Sim actor)
        {
            int[] c = PatchCounters();
            try
            {
                DreamsAndPromisesManager old = actor == null ? null : actor.DreamsAndPromisesManager;
                if (old == null) return;
                if (!ShortcutOn("wishmgrswap")) { c[kWmsWould]++; return; } // runtime switch off: EA leaves the old one listening
                actor.NullDnPManager(); // EA's: ClearMemberListeners + ClearActiveNodeListeners, then null
                c[kWmsDropped]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kWmsErrors]++; }
        }

        // Part 2, before EA's OnLoadFixup: listeners already in the member fields (a manager built this session).
        internal static int WmsStaleMembers(DreamsAndPromisesManager m, bool remove)
        {
            int n = 0;
            foreach (FieldInfo f in sWmsMembers)
            {
                EventListener l = f.GetValue(m) as EventListener;
                if (l == null) continue;
                n++;
                if (remove) { EventTracker.RemoveListener(l); f.SetValue(m, null); }
            }
            return n;
        }

        public static class WmsSwap
        {
            public static void SwapHook(Sim actor, DnPExportData data) { WmsBeforeSwap(actor); SwapOrig(actor, data); }
            public static void SwapOrig(Sim actor, DnPExportData data) { } // receives DreamsAndPromisesManager.CreateFromExportData
        }

        public class WmsMgr
        {
            public void LoadHook(Dictionary<ulong, ulong> refreshTrees)
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                int[] c = PatchCounters();
                try
                {
                    if (WmsStaleMembers(m, false) > 0)
                    {
                        if (!ShortcutOn("wishmgrswap")) c[kWmsWould]++;
                        else { WmsStaleMembers(m, true); c[kWmsLoadDup]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWmsErrors]++; }
                LoadOrig(refreshTrees);
            }
            public void LoadOrig(Dictionary<ulong, ulong> refreshTrees) { } // receives DreamsAndPromisesManager.OnLoadFixup

            public void PartialHook()
            {
                DreamsAndPromisesManager m = (DreamsAndPromisesManager)(object)this;
                int[] c = PatchCounters();
                try
                {
                    List<ActiveDreamNode> done = sWmsCompleted.GetValue(m) as List<ActiveDreamNode>;
                    List<ActiveNodeBase> act = sWmsActive.GetValue(m) as List<ActiveNodeBase>;
                    if (done != null && done.Count > 0 && act != null)
                    {
                        List<object> orphans = WmsOrphans(new List<object>(done.ToArray()), new List<object>(act.ToArray()));
                        if (orphans.Count > 0)
                        {
                            if (!ShortcutOn("wishmgrswap")) c[kWmsWould]++;
                            else
                            {
                                foreach (object o in orphans) done.Remove((ActiveDreamNode)o);
                                c[kWmsOrphans] += orphans.Count;
                            }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWmsErrors]++; }
                PartialOrig();
            }
            public void PartialOrig() { } // receives DreamsAndPromisesManager.PartialUpdate
        }

        // WishMgrSwapCheck run: decision rows for the orphan filter, plus the reflection handles.
        //   result  one line "wishmgrswap result (switch on|off): dropped 30510=, load dups 30511=, orphans 30512=, would 30513=, errors 30514="
        //           (also to ts3native.log for the queue's logRequire)
        public static object WishMgrSwapCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("wishmgrswap");
            string counters = "dropped 30510=" + c[kWmsDropped] + ", load dups 30511=" + c[kWmsLoadDup] + ", orphans 30512=" + c[kWmsOrphans]
                + ", would 30513=" + c[kWmsWould] + ", errors 30514=" + c[kWmsErrors];
            if (what == "result")
            {
                string line = "wishmgrswap result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wishmgrswap <run|result>";
            object a = new object(), b = new object(), x = new object();
            List<object> o1 = WmsOrphans(new object[] { a, x, b }, new object[] { a, b });
            List<object> o2 = WmsOrphans(new object[] { a, b }, new object[] { b, a });
            List<object> o3 = WmsOrphans(new object[] { x, x, null }, null);
            bool handles = sWmsActive != null && sWmsCompleted != null;
            foreach (FieldInfo f in sWmsMembers) if (f == null) handles = false;
            bool rows = o1.Count == 1 && o1[0] == x && o2.Count == 0 && o3.Count == 1 && WmsOrphans(null, null).Count == 0 && handles;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "wishmgrswap check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
