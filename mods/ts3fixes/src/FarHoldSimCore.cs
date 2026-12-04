using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-8 of docs/340 §6.3 (docs/355 §8.2): the far-Sim hold without take mode. No EA types: compiled into
    // tools/selftest/farholdsim. Owner review (issue #841): no park may freeze a far Sim's timers. So a held Sim's timers
    // never leave EA's queue; the hold is a row in FarHoldCore's Sim set, and the Sim leaves the park (row released, FS-7
    // unpark) in the same AlarmManager.Simulate call, before EA fires the first of its alarms that came due. EA then
    // fires it on time, in its own order, and saves it as its own.
    //
    // The walk (docs/346 §3.2 step 4, read only): EA's alarm queue is a 0-based binary min-heap on the due tick (children
    // 2i+1, 2i+2) [verified, decompiled Sims3.Collections.PriorityQueue.RemoveAt], and Simulate fires a head while its due
    // tick is earlier than now [verified, decompiled AlarmManager.Simulate]. So the timers one Simulate call can fire are
    // exactly the nodes with key < now, a connected subtree from the root; the walk stops on every path at the first node
    // that is not due. A re-timed alarm is a clone queued at the new tick, the old one is marked cleared
    // [verified, decompiled SetNewAlarmTime]: the walk follows the queue, so it wakes for the new tick only (the game
    // side answers 0 for a cleared timer).
    public static class FarHoldSimCore
    {
        // The queue as the game side reads it. Owner(i): the id of the held or parked Sim that owns node i's timer
        // (a Sim owner, or a description owner whose Sim is held: career, school and ageing day alarms), 0 for any other
        // owner and for a cleared timer.
        public interface IHeap
        {
            int Count { get; }
            long Key(int i);
            ulong Owner(int i);
        }

        public static int Visited;
        static readonly List<int> sStack = new List<int>();

        // Adds each Sim id that must leave the park before this Simulate call to into, once, in walk order. Returns how
        // many it added.
        public static int Due(IHeap h, long now, List<ulong> into)
        {
            int n = h.Count, added = 0;
            if (n == 0 || h.Key(0) >= now) return 0;
            sStack.Clear();
            sStack.Add(0);
            while (sStack.Count != 0)
            {
                int i = sStack[sStack.Count - 1];
                sStack.RemoveAt(sStack.Count - 1);
                if (i >= n || h.Key(i) >= now) continue;
                Visited++;
                ulong id = h.Owner(i);
                if (id != 0 && !into.Contains(id)) { into.Add(id); added++; }
                sStack.Add(2 * i + 2);
                sStack.Add(2 * i + 1);
            }
            return added;
        }

        public const int AOk = 0, APlayer = 1, AOff = 2, AConflict = 3;

        // FarHoldSim's answer. ready: Hook A is patched and the queue members were found. player: household, selected or
        // unknown scope (IsPlayerSim; also a Sim that is not found). [Experimental] HouseholdToo is not read: a hold is a
        // skip (docs/346 §3.6).
        public static int Accept(bool ready, bool on, bool shadow, bool player, ulong id, int owner)
        {
            if (!ready || !on || shadow) return AOff;
            if (player) return APlayer;
            return FarHoldCore.HoldSim(id, owner) ? AOk : AConflict;
        }
    }
}
