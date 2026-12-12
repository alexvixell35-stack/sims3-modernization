using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishupdatetaskhh (docs/924 §4 step 8, §5.17: M5, off the event stack). Default off. hh: a household Sim's wishes are
    // scored, picked and completed one simulator tick after the event, not inside it.
    //
    // EA [verified, decompiled core of the test game]: EventTracker.ProcessEvent ends with the drain of
    // DreamsAndPromisesManager.sNeedToUpdateList (unless EventTracker.sCurrentlyUpdatingDreamsAndPromisesManagers is set),
    // so DreamsAndPromisesManager.Update (ScoreChildren, SelectDreamsToDisplay, OnCompletion; it can yield) runs on the
    // task that sent the event. ProcessEvent is the only reader and writer of the flag and the only caller of Update; the
    // list is also read by SetToUpdate (adds once) and NeedsUpdate (Autonomy.Update asks for a full update when the
    // manager is listed after its two events, or 30 sim-minutes after the last full one).
    // Switch on (rules in WishUpdateTaskCore): the event holds the flag while EA's body runs, so EA's tail skips the
    // drain; at the end the listed managers move to a waiting list here (EA's list is empty between events, as after EA's
    // drain), and one LoopTask runs EA's loop over them on the next simulator tick: flag on, list[0].Update(),
    // Remove(list[0]), flag off. Update is called through its hook, so wishupdatelost and dnpupdateguard act as in EA's
    // drain. No new swap: the seam rides on EventCost's ProcessEvent hook (WutBegin / WutEnd).
    // Nothing is saved. A new EventTracker (another world) drops the waiting list. Switch off: the next event gives the
    // waiting managers back to EA's list and EA's tail drains them.
    // Counters 9260-9281 (kWutBase + n, names in sWutNames). Check: WishUpdateTaskCheck.
    // shortcut: a save made while the task is inside a yielding Update does not hold that stack (EA's drain is saved with
    // the Sim's task); upgrade if a run shows a wish half completed after such a load.
    public static partial class Fixes
    {
        const int kWutBase = 9260;
        static readonly int kSwWut = SwSlot("wishupdatetaskhh");
        static readonly string[] sWutNames = { "events that left managers for the task", "managers moved to the waiting list",
            "requests merged (manager already waiting)", "tasks started", "tasks run", "managers updated by the task",
            "re-requests kept in a task drain (wishupdatelost)", "max list length at a task drain", "Update exceptions in the task",
            "waiting managers handed to a running drain", "waiting managers given back to EA (switch off)", "masks void (switch off)",
            "flag restores (new world)", "events passed through (a drain was running)", "max waiting list length", "probes",
            "tasks lost, started again", "task drains lost (task destroyed in an Update)", "errors", "state drops (new EventTracker)",
            "listener calls a waiting re-arm missed (upper bound)", "re-arming wishes at task drains" };

        static readonly WishUpdateTaskCore.State sWut = new WishUpdateTaskCore.State();
        static readonly Sims3.Gameplay.Function sWutTaskF = WutTask;
        static readonly WishUpdateTaskCore.Update sWutStep = WutStep;
        static EventTracker sWutTracker;
        static ObjectGuid sWutTaskId;
        static object sWutProbeMgr;
        static int sWutProbeInline = -1, sWutProbeByTask;
        static long sWutProbeSent, sWutProbeRan;
        static bool sWutProbeOn;
        // Re-arm gap (log only, 9280-9281). EA's Update resets a completed repeatable wish with no repeat wait
        // (TimeBetweenRepeats <= 0) with a new listener inside the event's tail, so the next event can complete it again;
        // here that waits for the task. (event id, key) of each such waiting wish; 9280 counts the events in the gap.
        // shortcut: IsNotSpecialCaseNode and DoesEventApply are not asked, so 9280 is an upper bound; upgrade if it decides M5.
        static readonly List<KeyValuePair<ulong, ulong>> sWutGap = new List<KeyValuePair<ulong, ulong>>();

        static bool WutFlag() { return sW86Draining != null && (bool)sW86Draining.GetValue(null); }
        static void WutSetFlag(bool was, bool now) { if (was != now) sW86Draining.SetValue(null, now); }

        // EA's drain or the task's is running: the flag without this file's masks (wishupdatelost asks).
        static bool WutDrainRunning()
        {
            bool flag = (bool)sW86Draining.GetValue(null);
            return flag && WishUpdateTaskCore.DrainRunning(sWut, flag);
        }

        // A manager that must not be updated later (a check's test manager).
        static void WutForget(object mgr) { while (sWut.Pending.Remove(mgr)) { } }

        static void WutWorld()
        {
            EventTracker et = EventTracker.Instance;
            if (ReferenceEquals(et, sWutTracker)) return;
            sWutTracker = et;
            sWutGap.Clear();
            bool was = WutFlag(), flag = was;
            if (!WishUpdateTaskCore.Reset(sWut, ref flag)) return;
            int[] c = PatchCounters();
            c[kWutBase + 19]++;
            if (was != flag) { c[kWutBase + 12]++; WutSetFlag(was, flag); }
        }

        // EventCost's ProcessEvent hook, before EA's body. -1 = nothing to do at the end.
        static int WutBegin(Event e)
        {
            bool on = SwOn(kSwWut);
            if (!on && sWut.Mask == 0 && sWut.Pending.Count == 0 && !sWut.Draining) return -1;  // off: one switch read per event
            try
            {
                if (sW86Draining == null) return -1;
                WutWorld();
                if (on && sWutGap.Count > 0) PatchCounters()[kWutBase + 20] += WishUpdateTaskCore.GapHits(sWutGap, (ulong)e.Id, e.Key);
                bool was = WutFlag(), flag = was;
                if (sWut.Draining && Simulator.GetTask(sWutTaskId) == null && WishUpdateTaskCore.DrainLost(sWut, ref flag)) PatchCounters()[kWutBase + 17]++;
                int voided, back;
                int token = WishUpdateTaskCore.Begin(sWut, on, ref flag, DreamsAndPromisesManager.sNeedToUpdateList, out voided, out back);
                WutSetFlag(was, flag);
                if (token < 0 && !on && voided == 0 && back == 0) return -1;
                int[] c = PatchCounters();
                if (voided > 0) c[kWutBase + 11] += voided;
                if (back > 0) c[kWutBase + 10] += back;
                if (token < 0 && on) c[kWutBase + 13]++;
                return token;
            }
            catch (Exception) { PatchCounters()[kWutBase + 18]++; return -1; }
        }

        // EventCost's ProcessEvent hook, after EA's body (in a finally), for a token >= 0.
        static void WutEnd(int token)
        {
            try
            {
                bool was = WutFlag(), flag = was;
                int moved, merged;
                bool start = WishUpdateTaskCore.End(sWut, token, ref flag, DreamsAndPromisesManager.sNeedToUpdateList, out moved, out merged);
                WutSetFlag(was, flag);
                if (moved + merged > 0) WutGapScan();
                if (moved == 0 && merged == 0 && !start && !sWut.TaskPending) return;
                int[] c = PatchCounters();
                if (moved + merged > 0) c[kWutBase]++;
                c[kWutBase + 1] += moved;
                c[kWutBase + 2] += merged;
                if (sWut.Pending.Count > c[kWutBase + 14]) c[kWutBase + 14] = sWut.Pending.Count;
                // a task that was destroyed before it ran (it never yields before its first statement) is started again
                if (!start && sWut.TaskPending && sWut.Pending.Count > 0 && Simulator.GetTask(sWutTaskId) == null) { start = true; c[kWutBase + 16]++; }
                if (start) { sWutTaskId = Simulator.AddObject(new LoopTask(sWutTaskF)); c[kWutBase + 3]++; }
            }
            catch (Exception) { PatchCounters()[kWutBase + 18]++; }
        }

        static void WutGapScan()
        {
            sWutGap.Clear();
            if (sWeCompleted == null || sW86FListener == null) return;
            foreach (object m in sWut.Pending)
            {
                System.Collections.IList done = sWeCompleted.GetValue(m) as System.Collections.IList;
                if (done == null) continue;
                foreach (object o in done)
                {
                    ActiveDreamNode n = o as ActiveDreamNode;
                    if (n == null || !n.IsRepeatable || n.NodeInstance == null || n.NodeInstance.TimeBetweenRepeats > 0f
                        || (n.DebugCompleteFlags & ActiveDreamNode.DebugCompleteReasons.kStartNode) != 0) continue;
                    EventListener el = sW86FListener.GetValue(n) as EventListener;
                    if (el != null) sWutGap.Add(new KeyValuePair<ulong, ulong>((ulong)el.EventId, el.Key));
                }
            }
        }

        static void WutStep(object m)
        {
            if (sWutProbeMgr != null && ReferenceEquals(m, sWutProbeMgr)) { sWutProbeByTask++; sWutProbeRan = (long)Simulator.TicksElapsed(); }
            ((DreamsAndPromisesManager)m).Update();
        }

        // The one-shot task: EA's drain, on the simulator's stack and not on an event sender's.
        static void WutTask()
        {
            int[] c = PatchCounters();
            try
            {
                c[kWutBase + 4]++;
                WutWorld();
                List<DreamsAndPromisesManager> list = DreamsAndPromisesManager.sNeedToUpdateList;
                bool was = WutFlag(), flag = was;
                int token, handed;
                bool run = WishUpdateTaskCore.DrainBegin(sWut, ref flag, list, out token, out handed);
                WutSetFlag(was, flag);
                c[kWutBase + 9] += handed;
                c[kWutBase + 21] += sWutGap.Count; sWutGap.Clear();
                if (!run) return;
                if (list.Count > c[kWutBase + 7]) c[kWutBase + 7] = list.Count;
                int updated = 0, kept = c.Length > 3534 ? c[3534] : 0;
                try { WishUpdateTaskCore.Drain(list, sWutStep, ref updated); }
                catch (Exception) { c[kWutBase + 8]++; }  // EA: the sender of the event gets it; the manager stays first and the next drain tries again
                finally
                {
                    was = WutFlag(); flag = was;
                    if (WishUpdateTaskCore.DrainEnd(sWut, token, ref flag)) WutSetFlag(was, flag);
                    c[kWutBase + 5] += updated;
                    if (c.Length > 3534) c[kWutBase + 6] += c[3534] - kept;
                }
            }
            catch (Exception) { c[kWutBase + 18]++; }
        }

        // reflect_call Ts3Fixes.Fixes.WishUpdateTaskCheck <state|probe>: one line.
        //   state: the switch, the seam's state (masks, waiting managers, task), EA's flag and list, the last probe, counters.
        //   probe: a test manager of its own (EA's private constructor: no listeners, no nodes; its Update is EA's
        //     PartialUpdate over empty lists, as in WishUpdateLostCheck) asks for an update and one kEventNone is sent.
        //     Switch off: the event's own tail updates it, "verdict: EA". Switch on: not updated inside the event and
        //     waiting for the task, "verdict: PENDING"; the next probe call sends nothing and reports that probe: updated
        //     once by the task, "verdict: TASK" (with the simulator ticks between the event and the task), or still
        //     PENDING. Anything else "verdict: DIFF"; no selected Sim or a drain running: "verdict: NO CASE".
        public static object WishUpdateTaskCheck(string what)
        {
            if (what != "state" && what != "probe") return "wishupdatetaskhh <state|probe>";
            System.Text.StringBuilder b = new System.Text.StringBuilder("wishupdatetaskhh ");
            int[] c = PatchCounters();
            try
            {
                bool on = ShortcutOn("wishupdatetaskhh");
                b.Append(on ? "on" : "off").Append(sW86Draining == null ? " (flag field not found: EA's drain stays)" : "");
                if (what == "probe")
                {
                    bool waiting = sWutProbeMgr != null && sWut.Pending.Contains(sWutProbeMgr);
                    bool open = sWutProbeMgr != null && sWutProbeOn && on && sWutProbeInline >= 0;
                    bool ran = open;
                    if (!open)
                    {
                        // a new probe
                        if (sWutProbeMgr != null) { WutForget(sWutProbeMgr); while (DreamsAndPromisesManager.sNeedToUpdateList.Remove((DreamsAndPromisesManager)sWutProbeMgr)) { } }
                        sWutProbeMgr = null; sWutProbeInline = -1; sWutProbeByTask = 0; sWutProbeRan = 0;
                        Sim sim = W86CheckSim();
                        if (sim != null && sW86Draining != null && !WutDrainRunning())
                        {
                            c[kWutBase + 15]++;
                            DreamsAndPromisesManager m = W86TestManager(sim);
                            sWutProbeMgr = m; sWutProbeOn = on;
                            object prevMgr = sW86TestMgr; int prevN = sW86TestUpdates;
                            try
                            {
                                sW86TestMgr = m; sW86TestUpdates = 0;
                                m.SetToUpdate(false, false);
                                sWutProbeSent = (long)Simulator.TicksElapsed();
                                EventTracker.SendEvent(new Event(EventTypeId.kEventNone));
                                sWutProbeInline = sW86TestUpdates;
                            }
                            finally { sW86TestMgr = prevMgr; sW86TestUpdates = prevN; }
                            ran = true;
                            waiting = sWut.Pending.Contains(m);
                            if (!on) { while (DreamsAndPromisesManager.sNeedToUpdateList.Remove(m)) { } WutForget(m); sWutProbeMgr = null; }
                        }
                    }
                    string verdict = WishUpdateTaskCore.ProbeVerdict(ran, on, sWutProbeInline, sWutProbeByTask, waiting);
                    b.Append("; probe").Append(open ? " (the one sent before)" : "").Append(": updates inside the event ").Append(sWutProbeInline)
                        .Append(", by the task ").Append(sWutProbeByTask).Append(", waiting for the task ").Append(waiting);
                    if (sWutProbeByTask > 0) b.Append(", simulator ticks from the event to the task ").Append(sWutProbeRan - sWutProbeSent);
                    b.Append("; verdict: ").Append(verdict);
                    if (verdict == "TASK" || verdict == "DIFF") { if (sWutProbeMgr != null) WutForget(sWutProbeMgr); sWutProbeMgr = null; sWutProbeInline = -1; }
                }
                b.Append("; masks ").Append(sWut.Mask).Append(", waiting managers ").Append(sWut.Pending.Count).Append(", task on its way ").Append(sWut.TaskPending)
                    .Append(", task drain running ").Append(sWut.Draining).Append(", EA's flag ").Append(WutFlag()).Append(", EA's list ")
                    .Append(DreamsAndPromisesManager.sNeedToUpdateList.Count);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { c[kWutBase + 18]++; b.Append("; check failed: ").Append(ex.GetType().Name).Append("; verdict: DIFF"); }
            b.Append("; counters:");
            for (int i = 0; i < sWutNames.Length; i++)
                b.Append(' ').Append(kWutBase + i).Append(' ').Append(sWutNames[i]).Append('=').Append(c.Length > kWutBase + i ? c[kWutBase + i] : -1).Append(i + 1 < sWutNames.Length ? "," : "");
            return b.ToString();
        }
    }
}
