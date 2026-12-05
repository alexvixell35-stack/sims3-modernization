using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the hourly sweep's cost switches (ErrorTrapSims.cs HourlyPasses, OutfitWaitSaved.cs;
    // docs/358 §17). Offline self-check: tools/selftest/hourly.
    public static class HourlyCore
    {
        // ---- outfitwaitsavedcache ----
        // The pass looks for AlarmOneShot tasks. [verified, decompiled] One is only made by AlarmManager.InvokeYieldingAlarm,
        // which puts it in that manager's mAlarmOneShotList until it ends; a task resumed from a save is in no list. So
        // after one walk of the script-object table per world load (the saved tasks), every later candidate is a walked id
        // or sits in a manager's list. Walk when the cache is off, when this load has had no walk yet, or when the list
        // field was not found.
        public static bool Walk(bool cacheOn, bool walkedThisLoad, bool listFieldOk) { return !cacheOn || !walkedThisLoad || !listFieldOk; }

        // outfitwaitsavedcacheverify: the ids of a full walk the cached set does not hold. Their count is information
        // only (docs/358 §17.8). [verified, disassembly: docs/51 V-631-10; the host's task lookup 0xD74240 reads only
        // the handle maps] Simulator.DestroyObject only queues the id, and the task stays in the script-object table
        // until the next script tick drains the queue. EA takes a finished or cancelled AlarmOneShot off its list
        // right after that destroy (AlarmOneShot.Simulate after OneShotFunction.Simulate's finally,
        // InternalRemoveAlarm, RemoveOneShotIfNeeded, Dispose), so for the rest of that tick the table holds an ended
        // task that is in no list.
        public static List<ulong> MissedIds(IList<ulong> walk, IList<ulong> cached)
        {
            Dictionary<ulong, bool> have = new Dictionary<ulong, bool>();
            for (int i = 0; i < cached.Count; i++) have[cached[i]] = true;
            List<ulong> missed = new List<ulong>();
            for (int i = 0; i < walk.Count; i++) if (!have.ContainsKey(walk[i])) missed.Add(walk[i]);
            return missed;
        }
        public static int Missed(IList<ulong> walk, IList<ulong> cached) { return MissedIds(walk, cached).Count; }

        // Ids outside the cached set on two verified passes in a row. An ended task is gone one tick after its destroy,
        // so such an id is a live task the cache does not reach (must be 0).
        public static int Stale(IList<ulong> missedBefore, IList<ulong> missedNow) { return missedNow.Count - Missed(missedNow, missedBefore); }

        // The misses that matter: an id the full rule would end and the cached pass does not, or a stale one. Either
        // makes the next pass walk.
        public static bool VerifyFault(int endMissed, int stale) { return endMissed > 0 || stale > 0; }

        // ---- hourlyspread ----
        // What the hourly alarm does: every pass now in the callback (off), a task that runs one pass a tick (on), or
        // nothing while the last hour's task is still going (it runs the same passes).
        public const int kInline = 0, kSpread = 1, kBusy = 2;
        public static int Start(bool spreadOn, bool running) { return !spreadOn ? kInline : running ? kBusy : kSpread; }

        // The tick (0 = the alarm's tick + 1) a pass runs on: its place in the list, so the order is the old one.
        public static int Tick(bool spread, int passIndex) { return spread ? passIndex : 0; }
    }
}
