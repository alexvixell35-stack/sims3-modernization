using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // memorywaitflush / memoryonceback (docs/12538, both on by default: EA bug fixes). [read in decompiled LifeEventManager]
    // memorywaitflush [120485-120487]: a memory with a priority waits 3 sim minutes for a better one, a few wait for a delay.
    //   EA looks at both lists only when the next tracked event of that Sim comes, so page and notice can come much later.
    //   Fix: once per sim minute, in live mode, the played household's managers with something due get EA's own
    //   ProcessPendingLifeEvents(false), in a task of its own (it can open a dialog). On a trip or a move EA's ExportContent
    //   settles the contest itself, but it only queues the delayed memories, and the copy is written while they are still
    //   hidden: they are lost, and a "once" memory can never come again. Fix: they are made visible before the export.
    // memoryonceback [120488-120490]: outside live mode EA writes a hidden record for a memory and drops the page
    //   (ShouldEnqueueLifeEvent false). The record of a "once" memory then blocks it for good. Fix: the next live pass takes out
    //   the hidden "once" records made at that time. Kept as EA has them: records made while characters are imported, and
    //   losers of a contest (they still wait in EA's list at that pass).
    // Counters: would / fixed / errors each. Works with memorypicturefree (it swaps ProcessPendingLifeEvents; called by delegate).
    public static partial class Fixes
    {
        const int kMwFlush = 120485, kMwOnce = 120488, kMwRefusedMax = 32;
        const BindingFlags kMwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void MwForceFn(bool force);
        delegate void MwSeenFn(Sim actor);
        static readonly Type sMwEvent = typeof(LifeEventManager).GetNestedType("LifeEvent", kMwAll),
            sMwData = typeof(LifeEventManager).GetNestedType("LifeEventData", kMwAll), sMwDelayed = typeof(LifeEventManager).GetNestedType("DelayedEvent", kMwAll);
        static readonly FieldInfo sMwGroup = MwField("mLifeEventsBeingProcessed"), sMwLater = MwField("mLifeEventsBeingDelayed"),
            sMwLast = MwField("mTimeOfLastProcess"), sMwSpan = MwField("kGroupingTimeSpan"), sMwQueue = MwField("sDelayedEventQueue"),
            sMwAll = MwField("mLifeEvents"), sMwLookup = MwField("sLookup"), sMwOwner = MwField("mOwnerDescription");
        static readonly FieldInfo sMwStamp = sMwEvent != null ? sMwEvent.GetField("mTimestamp", kMwAll) : null, sMwVisible = sMwEvent != null ? sMwEvent.GetField("mIsVisible", kMwAll) : null,
            sMwTimeout = sMwData != null ? sMwData.GetField("mTimeout", kMwAll) : null, sMwDelayedEvent = sMwDelayed != null ? sMwDelayed.GetField("mLifeEvent", kMwAll) : null,
            sMwDelayedOwner = sMwDelayed != null ? sMwDelayed.GetField("mManager", kMwAll) : null;
        static readonly MethodInfo sMwProcess = typeof(LifeEventManager).GetMethod("ProcessPendingLifeEvents", kMwAll, null, new Type[] { typeof(bool) }, null),
            sMwMakeVisible = sMwEvent != null ? sMwEvent.GetMethod("MakeVisible", kMwAll, null, new Type[] { typeof(Sim) }, null) : null;
        static readonly Type sMwImport = typeof(LifeEventManager).Assembly.GetType("Sims3.Gameplay.WorldBuilderUtil.CharacterImportOnGameLoad");  // not public
        static readonly FieldInfo sMwImporting = sMwImport != null ? sMwImport.GetField("sbIsCharacterImportOnGameLoadInProgress", BindingFlags.Static | BindingFlags.NonPublic) : null;
        static readonly List<long> sMwRefused = new List<long>();  // sim times at which EA dropped a page
        static bool sMwReady, sMwBusy, sMwExporting;

        static FieldInfo MwField(string name) { return typeof(LifeEventManager).GetField(name, kMwAll); }

        // from ApplyTuned
        static void ApplyMemoryWait()
        {
            bool flush = ShortcutOn("memorywaitflush"), once = ShortcutOn("memoryonceback");
            if (!flush && !once) return;
            object[] need = { sMwGroup, sMwLater, sMwLast, sMwSpan, sMwQueue, sMwAll, sMwLookup, sMwOwner, sMwStamp, sMwVisible, sMwTimeout, sMwDelayedEvent, sMwDelayedOwner, sMwProcess, sMwMakeVisible, sMwImporting };
            if (Array.IndexOf(need, null) >= 0) { AppliedLog().Add("memorywaitflush, memoryonceback: not found: a member of LifeEventManager"); return; }
            if (flush) Patch(typeof(LifeEventManager), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(MwExportHook), "ExportHook", "ExportOrig");
            if (once) Patch(typeof(LifeEventManager), "ShouldEnqueueLifeEvent", Type.EmptyTypes, typeof(MwRefuseHook), "RefuseHook", "RefuseOrig");
            sMwReady = true;
        }

        // world load (Instantiator)
        public static void MemoryWaitWorldLoad()
        {
            sMwBusy = false; sMwExporting = false;
            sMwRefused.Clear();
            if (sMwReady && AlarmManager.Global != null)
                AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { MemoryWaitPass(null); }, 1f, TimeUnit.Minutes, "Ts3Fixes.MemoryWait", AlarmType.NeverPersisted, null);
        }

        // Pure: is a wait over? (EA's test: elapsed >= the wait)
        internal static bool MwDue(float elapsed, float wait) { return elapsed >= wait; }
        // Pure: may the hidden record go?
        internal static bool MwStale(bool visible, bool once, bool madeWhenRefused, bool waiting) { return !visible && once && madeWhenRefused && !waiting; }

        static float MwSince(object stamp) { return SimClock.ElapsedTime(TimeUnit.Minutes, (DateAndTime)stamp); }
        static object MwFirst(object pair) { return pair.GetType().GetField("First").GetValue(pair); }
        static bool MwWaits(object pairs, object e)
        {
            if (pairs != null) foreach (object p in (IEnumerable)pairs) if (MwFirst(p) == e) return true;
            return false;
        }

        static bool MwAnyDue(object m)
        {
            ICollection group = sMwGroup.GetValue(m) as ICollection, later = sMwLater.GetValue(m) as ICollection;
            if (group != null && group.Count > 0 && MwDue(MwSince(sMwLast.GetValue(m)), (float)sMwSpan.GetValue(null))) return true;
            if (later != null && later.Count > 0)
                foreach (object p in later) if (MwDue(MwSince(sMwStamp.GetValue(MwFirst(p))), (int)p.GetType().GetField("Second").GetValue(p))) return true;
            return false;
        }

        // One sim-minute pass (only = null). The forced repro gives one manager: only that one, settled at once instead of in a task.
        public static void MemoryWaitPass(LifeEventManager only)
        {
            try
            {
                if (sMwBusy || !sMwReady || !GameStates.IsLiveState || Household.ActiveHousehold == null) return;
                List<object> due = new List<object>();
                foreach (Sim s in Household.ActiveHousehold.AllActors)
                {
                    object m = s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.SimDescription.CreatedSim == s ? s.SimDescription.LifeEventManager : null;
                    if (m == null || only != null && m != (object)only) continue;
                    if (sMwRefused.Count > 0) MwTakeOut(m);
                    if (MwAnyDue(m)) due.Add(m);
                }
                if (only == null) sMwRefused.Clear(); else sMwRefused.Remove(SimClock.CurrentTicks);
                if (due.Count == 0) return;
                if (!ShortcutOn("memorywaitflush")) { PatchCounters()[kMwFlush] += due.Count; return; }
                sMwBusy = true;
                if (only != null) { MwSettleDue(due); return; }
                try { Simulator.AddObject(new OneShotFunctionTask(delegate { MwSettleDue(due); })); }
                catch (Exception) { sMwBusy = false; throw; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwFlush + 2]++; }
        }

        static void MwSettleDue(List<object> due)
        {
            try
            {
                foreach (object m in due)
                {
                    SimDescription d = sMwOwner.GetValue(m) as SimDescription;
                    if (d == null || d.CreatedSim == null || !MwAnyDue(m)) continue;  // without a body EA would lose the page
                    ((MwForceFn)Bind(typeof(MwForceFn), m, sMwProcess))(false);
                    PatchCounters()[kMwFlush + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwFlush + 2]++; }
            finally { sMwBusy = false; }
        }

        // Before an export: EA's forced settling, with a queue of our own to catch the delayed memories, shown at once.
        // They get the memory's own default picture. MakeVisible keeps EA's limit of 400.
        public static void MemoryWaitBeforeExport(LifeEventManager m)
        {
            SimDescription d = sMwOwner.GetValue(m) as SimDescription;
            ICollection later = sMwLater.GetValue(m) as ICollection;
            if (d == null || d.CreatedSim == null || later == null || later.Count == 0 || sMwExporting) return;
            if (!ShortcutOn("memorywaitflush")) { PatchCounters()[kMwFlush]++; return; }
            object queue = sMwQueue.GetValue(null), mine = Activator.CreateInstance(sMwQueue.FieldType);
            if (queue == null) return;
            MethodInfo add = sMwQueue.FieldType.GetMethod("Enqueue");
            sMwExporting = true;
            sMwQueue.SetValue(null, mine);
            try { ((MwForceFn)Bind(typeof(MwForceFn), m, sMwProcess))(true); }
            finally
            {
                if (sMwQueue.GetValue(null) == mine) sMwQueue.SetValue(null, queue);  // not after a shutdown in between
                sMwExporting = false;
            }
            foreach (object q in (IEnumerable)mine)
            {
                if (sMwDelayedOwner.GetValue(q) != (object)m) { add.Invoke(queue, new object[] { q }); continue; }  // came in while a dialog was open: another Sim's
                object e = sMwDelayedEvent.GetValue(q);
                if (!(bool)sMwVisible.GetValue(e)) ((MwSeenFn)Bind(typeof(MwSeenFn), e, sMwMakeVisible))(d.CreatedSim);
            }
            PatchCounters()[kMwFlush + 1]++;
        }

        static void MwTakeOut(object m)
        {
            try
            {
                IDictionary all = sMwAll.GetValue(m) as IDictionary, rows = sMwLookup.GetValue(null) as IDictionary;
                if (all == null || rows == null) return;
                object group = sMwGroup.GetValue(m), later = sMwLater.GetValue(m);
                bool on = ShortcutOn("memoryonceback");
                foreach (DictionaryEntry kv in all)
                {
                    object row = rows.Contains(kv.Key) ? rows[kv.Key] : null;
                    if (row == null || (int)sMwTimeout.GetValue(row) != -1) continue;
                    IList list = (IList)kv.Value;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        object e = list[i];
                        if (!MwStale((bool)sMwVisible.GetValue(e), true, sMwRefused.Contains(((DateAndTime)sMwStamp.GetValue(e)).Ticks), MwWaits(group, e) || MwWaits(later, e))) continue;
                        if (on) list.RemoveAt(i);
                        PatchCounters()[on ? kMwOnce + 1 : kMwOnce]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMwOnce + 2]++; }
        }

        // EA dropped a page now; public for the forced repro.
        public static void MemoryWaitRefused()
        {
            long now = SimClock.CurrentTicks;
            if (!sMwRefused.Contains(now) && sMwRefused.Count < kMwRefusedMax) sMwRefused.Add(now);
        }

        public class MwExportHook
        {
            public bool ExportHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                try { MemoryWaitBeforeExport((object)this as LifeEventManager); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwFlush + 2]++; }
                return ExportOrig(keys, ids, writer);
            }
            public bool ExportOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; } // receives LifeEventManager.ExportContent
        }

        public static class MwRefuseHook
        {
            public static bool RefuseHook()
            {
                bool may = RefuseOrig();
                try { if (!may && !(bool)sMwImporting.GetValue(null)) MemoryWaitRefused(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMwOnce + 2]++; }
                return may;
            }
            public static bool RefuseOrig() { return false; } // receives LifeEventManager.ShouldEnqueueLifeEvent
        }
    }
}
