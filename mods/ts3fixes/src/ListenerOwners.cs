using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/990 §5d: the dead-listener owners from the run-end invariants scan (docs/918 §6), all default off. Pure decisions
    // in ListenerOwnersCore.cs (offline: tools/selftest/listenerowners).
    //
    // occultlistendup / occultlistenduphh [verified, decompiled OccultFairy / OccultWerewolf.SetupSimHandlers,
    //   OccultRobot.SetupInstantiatedSim]: each instantiation of the Sim adds a new kMoonRise (kLeftConversation for a
    //   Plumbot) listener into the occult's field without removing the one already there (OnRemoval is the only remove).
    //   The occult outlives the Sim object, so every later instantiation leaves one more listener: each runs the handler
    //   again with the occult's current Sim (moon buffs, werewolf moon reactions, Plumbot face alarm), and between
    //   instantiations they hold the destroyed Sim. Fix: before EA's setup, the earlier listener is removed (EA's
    //   EventTracker.RemoveListener) and the field cleared; EA then adds the one listener it means to have.
    //   Household-visible (duplicate reactions stop), so NPCs with occultlistendup, household Sims only with the hh switch.
    //   Counters [5851] earlier listeners removed, [5852] errors.
    // occtasklistenhh [verified, decompiled Occupation.OnSimCompletedOccupationTask]: on an event that is not a task of a Sim
    //   with an occupation, the handler sets mTaskEventListener = null but returns ListenerAction.Keep, so the listener stays
    //   registered while RegisterForTaskEvents (add only when the field is null) adds another one: the listeners pile up and
    //   each later task event is handled once per listener. EA registers it only for a selectable owner, so this is
    //   household-only and has only the hh switch. Fix: when EA nulled the field and kept the listener, the field is put
    //   back. Counters [5853] fields restored, [5854] errors.
    // medicallotlisten / medicallotlistenhh [verified, decompiled Medical.SetupListener]: the emergency lot listener is
    //   keyed to OwnerDescription.CreatedSim and added only when mNewLotListener is null. Sim.Dispose drops the tracker's
    //   entry (RemoveSimReferences) but the field keeps the old listener, so the owner's next Sim object never gets one (no
    //   medical emergencies for the rest of the session) and the field holds the destroyed Sim. Fix: before EA's
    //   SetupListener, a stored listener of a gone or other Sim is removed (EA's RemoveLotListeners), so EA adds one for the
    //   current Sim. Counters [5855] stale listeners replaced, [5856] errors.
    // deadlistenerowner (errortrapsims' hourly alarm, own switch): removes tracker listeners whose delegate target is a
    //   destroyed game object (SnowAngel.OnSnowLevelChanged in docs/918), kEventObjectDisposed listeners whose own object
    //   is destroyed (the event they wait for is over), and runs EA's AlarmManager.OnDispose for destroyed combo rabbit-hole
    //   parts that still own alarms (docs/918 dead_alarm Combo*). A destroyed object is gone for good, so play does not
    //   change. Counters [5857] listeners of destroyed targets, [5858] kEventObjectDisposed listeners, [5859] combo owners.
    // ours: SteadyGigHook (steadygigmiss) and PlumbotFaceHook (plumbotfacelistener) now return ListenerAction.Remove when
    //   the listener's owner is gone for good (career's description disposed; Plumbot occult with no Sim and a disposed
    //   description) [5862 dropped]. would (switch off, EA's code ran; same read-only checks as the on path): [26123] occult
    //   listener left for a re-instantiation, [26124] Occupation task field nulled with the listener kept, [26125] stale
    //   medical lot listener kept. Check: ListenerOwnersCheck.
    public static partial class Fixes
    {
        static readonly FieldInfo sLoFairyL = typeof(OccultFairy).GetField("mEventLunarCycleEvent", kInstAll);
        static readonly FieldInfo sLoFairySim = typeof(OccultFairy).GetField("mOwningSim", kInstAll);
        static readonly FieldInfo sLoWolfL = typeof(OccultWerewolf).GetField("mEventLunarCycleEvent", kInstAll);
        static readonly FieldInfo sLoWolfSim = typeof(OccultWerewolf).GetField("mOwningSim", kInstAll);
        static readonly FieldInfo sLoBotL = typeof(OccultRobot).GetField("mLeaveConversationListener", kInstAll);
        static readonly FieldInfo sLoTaskL = typeof(Occupation).GetField("mTaskEventListener", kInstAll);
        static readonly FieldInfo sLoMedL = typeof(Medical).GetField("mNewLotListener", kInstAll);
        static readonly MethodInfo sLoMedRemove = typeof(Medical).GetMethod("RemoveLotListeners", kInstAll, null, Type.EmptyTypes, null);

        static void ApplyListenerOwners()
        {
            string miss = (sLoFairyL == null || sLoFairySim == null ? "OccultFairy " : "") + (sLoWolfL == null || sLoWolfSim == null ? "OccultWerewolf " : "")
                + (sLoBotL == null ? "OccultRobot " : "") + (sLoTaskL == null ? "Occupation.mTaskEventListener " : "") + (sLoMedL == null || sLoMedRemove == null ? "Medical " : "");
            if (miss.Length > 0) AppliedLog().Add("listener owners (docs/990 5d): not found, those parts not patched: " + miss.Trim());
            if (sLoFairyL != null && sLoFairySim != null) Patch(typeof(OccultFairy), "SetupSimHandlers", Type.EmptyTypes, typeof(LoFairyHook), "SetupHook", "SetupOrig");
            if (sLoWolfL != null && sLoWolfSim != null) Patch(typeof(OccultWerewolf), "SetupSimHandlers", Type.EmptyTypes, typeof(LoWolfHook), "SetupHook", "SetupOrig");
            if (sLoBotL != null) Patch(typeof(OccultRobot), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(LoBotHook), "SetupHook", "SetupOrig");
            if (sLoTaskL != null) Patch(typeof(Occupation), "OnSimCompletedOccupationTask", new Type[] { typeof(Event) }, typeof(LoTaskHook), "TaskHook", "TaskOrig");
            if (sLoMedL != null && sLoMedRemove != null) Patch(typeof(Medical), "SetupListener", new Type[] { typeof(int) }, typeof(LoMedHook), "SetupHook", "SetupOrig");
        }

        // Household scope of a Sim; no Sim = unknown scope = household (CLAUDE.md).
        static bool LoHousehold(Sim s) { return s == null || HouseholdExempt(s); }

        // occultlistendup: remove the earlier listener in field f of occult o before EA's setup adds a new one.
        static void LoDropOld(object o, FieldInfo f, Sim owner)
        {
            try
            {
                EventListener old = f.GetValue(o) as EventListener;
                bool hh = LoHousehold(owner);
                if (old != null && !ListenerOwnersCore.Gate(ShortcutOn("occultlistendup"), ShortcutOn("occultlistenduphh"), hh)) PatchCounters()[26123]++;  // would: EA adds a second listener
                if (!ListenerOwnersCore.DropOld(ShortcutOn("occultlistendup"), ShortcutOn("occultlistenduphh"), hh, old != null)) return;
                EventTracker.RemoveListener(old);
                f.SetValue(o, null);
                PatchCounters()[5851]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[5852]++; }
        }

        public class LoFairyHook
        {
            public void SetupHook() { LoDropOld(this, sLoFairyL, sLoFairySim.GetValue(this) as Sim); SetupOrig(); }
            public void SetupOrig() { } // receives OccultFairy.SetupSimHandlers
        }

        public class LoWolfHook
        {
            public void SetupHook() { LoDropOld(this, sLoWolfL, sLoWolfSim.GetValue(this) as Sim); SetupOrig(); }
            public void SetupOrig() { } // receives OccultWerewolf.SetupSimHandlers
        }

        public class LoBotHook
        {
            public void SetupHook(Sim owningSim) { LoDropOld(this, sLoBotL, owningSim); SetupOrig(owningSim); }
            public void SetupOrig(Sim owningSim) { } // receives OccultRobot.SetupInstantiatedSim
        }

        public class LoTaskHook
        {
            public ListenerAction TaskHook(Event e)
            {
                object before = null;
                try { before = sLoTaskL.GetValue(this); } catch (Exception) { }
                ListenerAction r = TaskOrig(e);
                try
                {
                    bool now = sLoTaskL.GetValue(this) == null;
                    if (ListenerOwnersCore.RestoreTaskField(true, before != null, now, r == ListenerAction.Keep) && !ShortcutOn("occtasklistenhh")) PatchCounters()[26124]++;  // would: field nulled, listener kept
                    else if (ListenerOwnersCore.RestoreTaskField(ShortcutOn("occtasklistenhh"), before != null, now, r == ListenerAction.Keep))
                    {
                        sLoTaskL.SetValue(this, before);
                        PatchCounters()[5853]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5854]++; }
                return r;
            }
            public ListenerAction TaskOrig(Event e) { return ListenerAction.Keep; } // receives Occupation.OnSimCompletedOccupationTask
        }

        public class LoMedHook
        {
            public void SetupHook(int level)
            {
                try
                {
                    EventListener l = sLoMedL.GetValue(this) as EventListener;
                    if (l != null)
                    {
                        Occupation occ = (Occupation)(object)this;
                        Sim cur = occ.OwnerDescription == null ? null : occ.OwnerDescription.CreatedSim;
                        Sim ls = (l.ScriptObject as Sim) ?? (l.TargetObject as Sim);
                        bool stale = ListenerOwnersCore.MedicalStale(true, ls == null || ls.HasBeenDestroyed, ls == cur && cur != null);
                        if (stale && !ListenerOwnersCore.Gate(ShortcutOn("medicallotlisten"), ShortcutOn("medicallotlistenhh"), LoHousehold(cur))) PatchCounters()[26125]++;  // would: EA keeps the stale listener
                        else if (stale)
                        {
                            sLoMedRemove.Invoke(this, null);
                            PatchCounters()[5855]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[5856]++; }
                SetupOrig(level);
            }
            public void SetupOrig(int level) { } // receives Medical.SetupListener
        }

        // ---- deadlistenerowner (hourly pass) ----
        static FieldInfo sDloListeners, sDloTimers, sDloOwner;
        static bool sDloTried, sDloThrew;

        static bool DloFind()
        {
            if (sDloTried) return sDloListeners != null;
            sDloTried = true;
            FieldInfo f = typeof(EventTracker).GetField("mListeners", kInstAll);
            sDloListeners = f != null && typeof(IDictionary).IsAssignableFrom(f.FieldType) ? f : null;
            sDloTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
            Type timer = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
            sDloOwner = timer == null ? null : timer.GetField("ObjectRef", kInstAll);
            AppliedLog().Add("deadlistenerowner: " + (sDloListeners != null ? "ok" : "EventTracker differs, off") + (sDloOwner != null && sDloTimers != null ? "" : "; AlarmManager differs, combo alarms skipped"));
            return sDloListeners != null;
        }

        static bool DloGone(object o)
        {
            GameObject g = o as GameObject;
            return g != null && g.HasBeenDestroyed;
        }

        static void DeadListenerOwnerPass()
        {
            try
            {
                if (!ShortcutOn("deadlistenerowner") || !DloFind()) return;
                int[] c = PatchCounters();
                EventTracker et = EventTracker.Instance;
                IDictionary byEvent = et == null ? null : sDloListeners.GetValue(et) as IDictionary;
                List<EventListener> dropTarget = new List<EventListener>(), dropDisposed = new List<EventListener>();
                object disposedKey = unchecked((ulong)(long)EventTypeId.kEventObjectDisposed);
                if (byEvent != null)
                    foreach (DictionaryEntry ev in byEvent)
                    {
                        IDictionary d = ev.Value as IDictionary;
                        if (d == null) continue;
                        bool disposedEvent = ev.Key.Equals(disposedKey);
                        foreach (object list in d.Values)
                        {
                            IList ls = list as IList;
                            if (ls == null) continue;
                            foreach (object o in ls)
                            {
                                EventListener l = o as EventListener;
                                if (l == null) continue;
                                DelegateListener dl = l as DelegateListener;
                                if (dl != null && dl.Delegate != null && DloGone(dl.Delegate.Target)) dropTarget.Add(l);
                                else if (disposedEvent && (DloGone(l.TargetObject) || DloGone(l.ScriptObject))) dropDisposed.Add(l);
                            }
                        }
                    }
                foreach (EventListener l in dropTarget) { EventTracker.RemoveListener(l); c[5857]++; }  // after the walk
                foreach (EventListener l in dropDisposed) { EventTracker.RemoveListener(l); c[5858]++; }
                if (sDloTimers == null || sDloOwner == null) return;
                List<AlarmManager> mgrs = new List<AlarmManager>();
                if (AlarmManager.Global != null) mgrs.Add(AlarmManager.Global);
                foreach (Lot lot in LotManager.AllLots) if (lot != null && lot.AlarmManager != null && !mgrs.Contains(lot.AlarmManager)) mgrs.Add(lot.AlarmManager);
                foreach (AlarmManager m in mgrs)
                {
                    IDictionary timers = sDloTimers.GetValue(m) as IDictionary;
                    if (timers == null) continue;
                    List<IAlarmOwner> owners = new List<IAlarmOwner>();
                    foreach (object list in timers.Values)
                    {
                        IEnumerable l = list as IEnumerable;
                        if (l == null) continue;
                        foreach (object t in l)
                        {
                            IAlarmOwner ow = t == null ? null : sDloOwner.GetValue(t) as IAlarmOwner;
                            if (ow != null && DloGone(ow) && ow.GetType().Name.StartsWith("Combo") && !owners.Contains(ow)) owners.Add(ow);
                        }
                    }
                    foreach (IAlarmOwner ow in owners) { m.OnDispose(ow); c[5859]++; }  // EA's own per-owner clean-up
                }
            }
            catch (Exception e)
            {
                PassThrewOnce(ref sDloThrew, "deadlistenerowner", e);
            }
        }

        // ListenerOwnersCheck run: the pure rules (offline copy in tools/selftest/listenerowners). pass: the hourly pass now.
        // result (default): counters and switches.
        public static object ListenerOwnersCheck(string what)
        {
            if (what == "pass") DeadListenerOwnerPass();
            if (what == "run")
            {
                bool ok = ListenerOwnersCore.DropOld(true, false, false, true) && !ListenerOwnersCore.DropOld(true, false, true, true)
                    && ListenerOwnersCore.RestoreTaskField(true, true, true, true) && !ListenerOwnersCore.RestoreTaskField(true, true, false, true)
                    && ListenerOwnersCore.MedicalStale(true, true, false) && !ListenerOwnersCore.MedicalStale(true, false, true)
                    && ListenerOwnersCore.OwnerGoneForGood(true, true) && !ListenerOwnersCore.OwnerGoneForGood(false, true);
                return "ListenerOwnersCheck run: rules " + (ok ? "ok" : "WRONG");
            }
            int[] c = PatchCounters();
            return "ListenerOwnersCheck: occult dup removed " + c[5851] + " (err " + c[5852] + "), task field restored " + c[5853] + " (err " + c[5854]
                + "), medical stale replaced " + c[5855] + " (err " + c[5856] + "), dead-target listeners " + c[5857] + ", disposed-object listeners " + c[5858]
                + ", combo alarm owners " + c[5859] + ", would: occult dup " + c[26123] + ", task field " + c[26124] + ", medical stale " + c[26125] + ", trait re-added " + c[5860] + " (hh skipped " + c[5861] + "), our hooks dropped " + c[5862];
        }
    }
}
