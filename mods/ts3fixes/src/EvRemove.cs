using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.EventSystem;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // evremoveskip (tuning kEvRemoveSkip, ON) and evthrowkeep (tuning kEvThrowKeep, off); docs/3100.
    //
    // [verified, decompiled EventTracker.ProcessEvent / RemoveListener(List, EventListener)] While ProcessEvent walks a
    // listener list, a removal from that list is only queued in mRemoveList and applied after the walk. The walk does
    // not look at the queue, so a listener that another listener's callback removed (its owner was cancelled, completed
    // or disposed) is still called for the event being sent. And the walk's `catch (Exception)` removes any listener
    // whose callback throws, for the rest of the session, with no log line.
    //
    // evremoveskip: a swap of the private RemoveListener(List, EventListener). When the list is being walked and the
    // listener is in it, the listener's place in the list is given to one shared no-op listener (the "tomb": its
    // DoesEventApply answers false) and EA's body then queues the tomb's removal in place of the listener's. The list
    // keeps its length and order, so EA's walk is untouched: every listener that was not removed is called exactly as
    // before, a removed one is no longer called, and after the walk EA's own queue takes the tomb out. Nothing is added
    // to the per-event path (no hook on ProcessEvent, DoesEventApply or SendEvent).
    //   Same as EA: a removal outside a walk; a listener that is not in the list (a queued add, a second removal).
    //   Different from EA by design: ContainsListener answers false for a removed listener at once (EA: after the walk).
    //
    // evthrowkeep (off, risk): the walk's catch calls RemoveListener with a listener that has no CompletionEvent and
    // outside the public RemoveListener (the hook on the public overload counts its depth); those two facts name the
    // catch. With the switch on the removal is refused for a listener's first kEtkMax - 1 throws (EA's "Keep" answer)
    // and one line names the listener; the kEtkMax-th throw removes it as EA does. Both switches are read at run time
    // once the hooks are armed (when either is on at load).
    //
    // Counters: evremoveskip [32200] would (removed by other code during a walk, runtime switch off), [32201] the same
    // tombed (on), [32202] calls EA would have made to a removed listener (the tomb was reached), [32203] errors,
    // [32204] removals by the walk itself tombed. evthrowkeep [32208] would (listener dropped after a throw, switch
    // off), [32209] kept, [32210] dropped at the cap, [32211] errors. Check: EvRemoveChecks.cs.
    public static partial class Fixes
    {
        const int kErsWould = 32200, kErsTombed = 32201, kErsSkipped = 32202, kErsErrors = 32203, kErsLoopTombed = 32204;
        const int kEtkWould = 32208, kEtkKept = 32209, kEtkDropped = 32210, kEtkErrors = 32211;
        internal const int kEtkMax = 3;
        static readonly int kSwEvRemoveSkip = SwSlot("evremoveskip"), kSwEvThrowKeep = SwSlot("evthrowkeep");
        static FieldInfo sErsActiveField;
        static EventTracker sErsTracker;
        static Stack<List<EventListener>> sErsActive;
        static int sErsDepth;                 // public RemoveListener calls in progress
        static bool sErsHooked, sErsSkipAtLoad;
        static ErsTomb sErsTomb;
        static Dictionary<EventListener, int> sEtkThrows;
        static int sEtkLines;

        static bool sErsIn;                   // both hooks are in; they pass everything on to EA until sErsHooked

        // From Apply: from ApplyTuned both were refused as "already compiled" in the logged load, so something calls them before that.
        // The tuning is not read yet, so the hooks go in always and ApplyEvRemove arms them.
        static void ApplyEvRemoveHooks()
        {
            bool pub = Patch(typeof(EventTracker), "RemoveListener", new Type[] { typeof(EventListener) }, typeof(ErsHook), "PubHook", "PubOrig");
            sErsIn = pub && Patch(typeof(EventTracker), "RemoveListener", new Type[] { typeof(List<EventListener>), typeof(EventListener) }, typeof(ErsHook), "ListHook", "ListOrig");
        }

        static void ApplyEvRemove()
        {
            sErsSkipAtLoad = ShortcutOn("evremoveskip");
            if (!sErsSkipAtLoad && !ShortcutOn("evthrowkeep")) return;   // the hooks stay EA's when both are off at load
            sErsActiveField = typeof(EventTracker).GetField("mActiveList", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (sErsActiveField == null || sErsActiveField.FieldType != typeof(Stack<List<EventListener>>))
            {
                AppliedLog().Add("evremoveskip / evthrowkeep: EventTracker.mActiveList not found, not patched");
                return;
            }
            sErsTomb = new ErsTomb();
            sEtkThrows = new Dictionary<EventListener, int>();
            sErsHooked = sErsIn;   // from here on the hooks act
        }

        // The no-op listener that holds a removed listener's place until EA's queue takes it out.
        public sealed class ErsTomb : EventListener
        {
            public ErsTomb() : base(EventTypeId.kEventNone) { }
            public override bool DoesEventApply(Event e) { PatchCounters()[kErsSkipped]++; return false; }
            public override ListenerAction ProcessEvent(Event e) { return ListenerAction.Keep; }
        }

        // Pure (also used by the check): what the hook does with one removal.
        //   0 EA's body with the listener, 1 nothing (the listener is kept), 2 tomb the listener, then EA's body with the tomb.
        internal static int ErsDecide(bool listActive, bool inList, bool external, bool completed, bool isTomb, bool skipOn, bool keepOn, int throwsSoFar)
        {
            if (!listActive || isTomb) return 0;
            if (!external && !completed && keepOn && throwsSoFar + 1 < kEtkMax) return 1;
            return inList && skipOn ? 2 : 0;
        }

        static Stack<List<EventListener>> ErsActive(EventTracker t)
        {
            if (!object.ReferenceEquals(t, sErsTracker))
            {
                sErsTracker = t;
                sErsActive = sErsActiveField.GetValue(t) as Stack<List<EventListener>>;
                sEtkThrows.Clear();   // a new world: no listener of the old tracker is left
            }
            return sErsActive;
        }

        static int ErsHandle(EventTracker tracker, List<EventListener> list, EventListener listener)
        {
            try
            {
                if (tracker == null || list == null || listener == null) return 0;
                Stack<List<EventListener>> active = ErsActive(tracker);
                if (active == null || active.Count == 0 || !active.Contains(list)) return 0;   // not in a walk: EA removes at once
                bool isTomb = listener is ErsTomb;
                bool external = sErsDepth > 0, completed = listener.CompletionEvent != null;
                bool fromCatch = !external && !completed && !isTomb;
                int[] c = PatchCounters();
                int thrown = 0;
                bool keepOn = false;
                if (fromCatch)
                {
                    keepOn = SwOn(kSwEvThrowKeep);
                    if (!keepOn) c[kEtkWould]++;
                    else { sEtkThrows.TryGetValue(listener, out thrown); }
                }
                bool skipOn = SwOn(kSwEvRemoveSkip);
                int idx = list.IndexOf(listener);
                int act = ErsDecide(true, idx >= 0, external, completed, isTomb, skipOn, keepOn, thrown);
                if (fromCatch && keepOn)
                {
                  try
                  {
                    if (act == 1) { sEtkThrows[listener] = thrown + 1; c[kEtkKept]++; EtkLine(listener, thrown + 1, true); }
                    else { sEtkThrows.Remove(listener); c[kEtkDropped]++; EtkLine(listener, thrown + 1, false); }
                  }
                  catch (ResetException) { throw; }
                  catch (Exception) { c[kEtkErrors]++; }
                }
                if (act == 2)
                {
                    list[idx] = sErsTomb;
                    c[external ? kErsTombed : kErsLoopTombed]++;
                }
                else if (act == 0 && external && idx >= 0 && !skipOn && !isTomb) c[kErsWould]++;
                return act;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kErsErrors]++; return 0; }
        }

        static void EtkLine(EventListener l, int n, bool kept)
        {
            if (sEtkLines >= 40) return;
            sEtkLines++;
            string who = l.GetType().Name;
            DelegateListener d = l as DelegateListener;
            if (d != null && d.Delegate != null && d.Delegate.Method != null)
                who = (d.Delegate.Method.DeclaringType != null ? d.Delegate.Method.DeclaringType.Name + "." : "") + d.Delegate.Method.Name;
            DiagLine("evthrowkeep: listener " + who + " on " + l.EventId + " threw (" + n + " of " + kEtkMax + "), " + (kept ? "kept" : "removed as EA does"));
        }

        // The hooks run in place of EventTracker's two RemoveListener overloads.
        public class ErsHook
        {
            public static void PubHook(EventListener toRemove)
            {
                sErsDepth++;
                try { PubOrig(toRemove); }
                finally { sErsDepth--; }
            }
            public static void PubOrig(EventListener toRemove) { } // receives EventTracker.RemoveListener(EventListener)'s body

            public void ListHook(List<EventListener> list, EventListener listener)
            {
                int act = sErsHooked ? ErsHandle((EventTracker)(object)this, list, listener) : 0;
                if (act == 1) return;
                ListOrig(list, act == 2 ? sErsTomb : listener);
            }
            public void ListOrig(List<EventListener> list, EventListener listener) { } // receives EventTracker.RemoveListener(List, EventListener)'s body
        }
    }
}
