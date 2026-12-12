using System;
using System.Collections;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // wishupdatetaskhh (docs/924 §5.17, M5): the game-independent rules of WishUpdateTask.cs. Offline self-check:
    // tools/selftest/wishengine/WishUpdateTaskTest.cs.
    //
    // EA [verified, decompiled core of the test game]: every EventTracker.ProcessEvent ends with a drain of the static
    // list of wish managers that asked for an update, unless the static "updating" flag is set: flag on, then
    // list[0].Update() and Remove(list[0]) until the list is empty, flag off (in a finally). ProcessEvent is the only
    // reader and writer of the flag and the only caller of Update.
    //
    // The seam: an event that starts while no drain runs sets the flag itself (a mask), so EA's tail skips its drain. When
    // the event ends, the mask is released and the listed managers move to Pending, so EA's list reads empty between
    // events, as after EA's own drain (DreamsAndPromisesManager.NeedsUpdate, read by Autonomy.Update, looks into the
    // list). One task then puts Pending back at the front of EA's list and runs EA's loop over it with the flag on.
    // "flag" is always the value of EA's field, read by the caller before the call and written back after it.
    internal static class WishUpdateTaskCore
    {
        internal sealed class State
        {
            public int Mask;          // events in flight that hold the flag as a mask
            public int Gen;           // goes up when the masks are declared void (switch off, new world)
            public int DrainGen;      // goes up with every task drain, and when one is declared lost
            public bool Draining;     // the task's drain runs (it can yield inside an Update)
            public bool TaskPending;  // a task is on its way
            public readonly List<object> Pending = new List<object>();  // managers waiting for the task, oldest first
        }

        // The value EA's flag must have for what this state holds.
        internal static bool Flag(State s) { return s.Draining || s.Mask > 0; }

        // A drain is running: the task's, or EA's own (flag on with no mask). Listed managers belong to it.
        internal static bool DrainRunning(State s, bool flag) { return s.Draining || (flag && s.Mask == 0); }

        // Pending back into EA's list. No drain running: at the front, in order (they were asked for first). A drain
        // running: at the end, because that drain removes "the first entry" after each Update.
        internal static int GiveBack(State s, bool drainRunning, IList list)
        {
            int n = 0, at = 0;
            foreach (object m in s.Pending)
            {
                if (list.Contains(m)) continue;
                if (drainRunning) list.Add(m); else list.Insert(at++, m);
                n++;
            }
            s.Pending.Clear();
            return n;
        }

        // Start of ProcessEvent. Answer: -1 = EA's body runs untouched (its tail decides), otherwise the token for End.
        // voided: masks dropped because the switch went off. back: managers given back to EA's list for EA's tail.
        internal static int Begin(State s, bool on, ref bool flag, IList list, out int voided, out int back)
        {
            voided = 0; back = 0;
            if (!on)
            {
                // Off with masks in flight (or left by a task that was destroyed in a listener): they are void, so this
                // event's tail drains as EA's. Their End sees another Gen and does nothing.
                if (s.Mask > 0) { voided = s.Mask; s.Mask = 0; s.Gen++; flag = s.Draining; }
                if (s.Pending.Count > 0) back = GiveBack(s, DrainRunning(s, flag), list);
                return -1;
            }
            if (DrainRunning(s, flag)) return -1;  // inside a drain no event drains, as EA: the running drain takes the list
            s.Mask++;
            flag = true;
            return s.Gen;
        }

        // End of ProcessEvent (in a finally). true = start the task. moved / merged: managers that went to Pending, and
        // those that were waiting there already (one Update serves both requests).
        internal static bool End(State s, int token, ref bool flag, IList list, out int moved, out int merged)
        {
            moved = 0; merged = 0;
            if (token < 0 || token != s.Gen) return false;
            if (s.Mask > 0) s.Mask--;
            flag = Flag(s);
            if (s.Draining) return false;  // the task's drain started while this event was in flight: the list is its
            foreach (object m in list)
            {
                if (s.Pending.Contains(m)) merged++; else { s.Pending.Add(m); moved++; }
            }
            list.Clear();
            if (s.Pending.Count == 0 || s.TaskPending) return false;
            s.TaskPending = true;
            return true;
        }

        // The task starts. true = run Drain, then DrainEnd(token). false = nothing waits, or a drain is running and got
        // the managers (handed).
        internal static bool DrainBegin(State s, ref bool flag, IList list, out int token, out int handed)
        {
            token = s.DrainGen; handed = 0;
            s.TaskPending = false;
            if (s.Pending.Count == 0) return false;
            bool running = DrainRunning(s, flag);
            int n = GiveBack(s, running, list);
            if (running) { handed = n; return false; }
            s.Draining = true;
            token = ++s.DrainGen;
            flag = true;
            return true;
        }

        internal delegate void Update(object manager);

        // EA's loop, statement for statement. An exception from Update leaves that manager first in the list, as EA.
        internal static void Drain(IList list, Update update, ref int updated)
        {
            while (list.Count > 0)
            {
                object m = list[0];
                update(m);
                updated++;
                list.Remove(list[0]);
            }
        }

        // The task's drain is over (in a finally). false = the state was reset meanwhile: leave the flag alone.
        internal static bool DrainEnd(State s, int token, ref bool flag)
        {
            if (token != s.DrainGen || !s.Draining) return false;
            s.Draining = false;
            flag = Flag(s);
            return true;
        }

        // The task was destroyed inside a yielding Update (its finally never ran): the drain is over, and the manager it
        // was in stays first in EA's list, as after an exception.
        internal static bool DrainLost(State s, ref bool flag)
        {
            if (!s.Draining) return false;
            s.Draining = false;
            s.DrainGen++;
            flag = Flag(s);
            return true;
        }

        // A new world: the waiting managers belong to the old one, and tasks that held a mask or the drain are gone.
        // true = there was something to drop. flag is cleared only when this state had set it.
        internal static bool Reset(State s, ref bool flag)
        {
            bool held = s.Mask > 0 || s.Draining;
            bool any = held || s.Pending.Count > 0 || s.TaskPending;
            if (held) flag = false;
            s.Mask = 0; s.Draining = false; s.TaskPending = false;
            s.Pending.Clear();
            s.Gen++;
            s.DrainGen++;
            return any;
        }

        // The re-arm gap (counter 9280, log only): listener calls EA would make to the waiting wishes' new listeners. gap
        // holds (event id, listener key) of each waiting re-arm; a key-0 listener hears every key, as in ProcessEvent.
        internal static int GapHits(List<KeyValuePair<ulong, ulong>> gap, ulong id, ulong key)
        {
            int n = 0;
            foreach (KeyValuePair<ulong, ulong> g in gap) if (g.Key == id && (g.Value == 0 || g.Value == key)) n++;
            return n;
        }

        // The probe's verdict (WishUpdateTaskCheck). inline: Updates of the test manager inside the probe's event; byTask:
        // Updates of it by the task; waiting: it is in Pending.
        internal static string ProbeVerdict(bool ran, bool on, int inline, int byTask, bool waiting)
        {
            if (!ran) return "NO CASE";
            if (!on) return inline == 1 && byTask == 0 && !waiting ? "EA" : "DIFF";
            if (inline != 0) return "DIFF";
            if (byTask == 1 && !waiting) return "TASK";
            return byTask == 0 && waiting ? "PENDING" : "DIFF";
        }
    }
}
