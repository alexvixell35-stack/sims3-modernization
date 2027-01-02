using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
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

        // The completed nodes that the manager does not own, each once, in order; null when there is none (the usual case: nothing is built then).
        // The node classes do not override Equals, so IndexOf asks for the same object.
        internal static List<ActiveDreamNode> WmsStray(List<ActiveDreamNode> done, List<ActiveNodeBase> act)
        {
            List<ActiveDreamNode> r = null;
            for (int i = 0; i < done.Count; i++)
            {
                ActiveDreamNode d = done[i];
                if (d == null || act.IndexOf(d) >= 0 || (r != null && r.Contains(d))) continue;
                if (r == null) r = new List<ActiveDreamNode>();
                r.Add(d);
            }
            return r;
        }

        // Only the check uses this: the same question answered with a dictionary of all active nodes, to compare WmsStray with.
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
                        List<ActiveDreamNode> orphans = WmsStray(done, act);
                        if (orphans != null)
                        {
                            if (!ShortcutOn("wishmgrswap")) c[kWmsWould]++;
                            else
                            {
                                foreach (ActiveDreamNode o in orphans) done.Remove(o);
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

        // WishMgrSwapCheck cost: WmsStray against the dictionary way on copies of the lists of the family member with the most wish nodes. Nothing of the Sim is changed.
        static string WmsCost()
        {
            Sim who = null;
            List<ActiveNodeBase> act = null;
            List<ActiveDreamNode> own = null;
            Household family = Household.ActiveHousehold;
            if (family == null) return "verdict: SKIP (no played family)";
            foreach (Sim s in family.Sims)
            {
                if (s.DreamsAndPromisesManager == null) continue;
                List<ActiveNodeBase> l = sWmsActive.GetValue(s.DreamsAndPromisesManager) as List<ActiveNodeBase>;
                if (l == null || (act != null && l.Count <= act.Count)) continue;
                List<ActiveDreamNode> n = new List<ActiveDreamNode>();
                foreach (ActiveNodeBase b in l) if (b is ActiveDreamNode) n.Add((ActiveDreamNode)b);
                if (n.Count < 3) continue;
                who = s; act = l; own = n;
            }
            if (who == null) return "verdict: SKIP (nobody in the family has 3 wish nodes)";
            // All but the last node are owned. The last one is completed twice and is owned by nobody.
            ActiveDreamNode first = own[0], last = own[own.Count - 1];
            List<ActiveNodeBase> active = new List<ActiveNodeBase>(act.ToArray());
            while (active.Remove(last)) { }
            List<ActiveDreamNode> clean = new List<ActiveDreamNode>(new ActiveDreamNode[] { own[1], first });
            List<ActiveDreamNode> mixed = new List<ActiveDreamNode>(new ActiveDreamNode[] { first, last, null, own[1], last });
            bool same = WmsSame(clean, active) && WmsSame(mixed, active) && WmsSame(mixed, new List<ActiveNodeBase>());
            int strays = WmsOrphans(mixed.ToArray(), active.ToArray()).Count;
            List<ActiveDreamNode> none = WmsStray(clean, active);
            const int kTimes = 300;
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            for (int i = 0; i < kTimes; i++) WmsOrphans(new List<object>(clean.ToArray()), new List<object>(active.ToArray()));
            uint before = w.GetElapsedTime();
            w.Restart();
            for (int i = 0; i < kTimes; i++) WmsStray(clean, active);
            uint now = w.GetElapsedTime();
            w.Dispose();
            return active.Count + " active nodes, 2 completed; time for " + kTimes + " updates " + before + " us before, " + now + " us now; not owned in the second list " + strays
                + ", same answer " + same + ", nothing built when all are owned " + (none == null) + "; verdict: " + (strays != 1 ? "UNEXPECTED" : same && none == null && now < before ? "FIXED" : "BROKEN");
        }

        static bool WmsSame(List<ActiveDreamNode> done, List<ActiveNodeBase> act)
        {
            List<object> a = WmsOrphans(done.ToArray(), act.ToArray());
            List<ActiveDreamNode> b = WmsStray(done, act);
            if (b == null) return a.Count == 0;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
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
            if (what == "cost") return "wishmgrswap cost (switch " + (on ? "on" : "off") + "): " + WmsCost();
            if (what != "run") return "wishmgrswap <run|cost|result>";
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
