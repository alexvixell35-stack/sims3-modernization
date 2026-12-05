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

        // outfitwaitsavedcacheverify: how many ids of a full walk the cached set does not hold (must be 0).
        public static int Missed(IList<ulong> walk, IList<ulong> cached)
        {
            Dictionary<ulong, bool> have = new Dictionary<ulong, bool>();
            for (int i = 0; i < cached.Count; i++) have[cached[i]] = true;
            int missed = 0;
            for (int i = 0; i < walk.Count; i++) if (!have.ContainsKey(walk[i])) missed++;
            return missed;
        }

        // ---- hourlyspread ----
        // What the hourly alarm does: every pass now in the callback (off), a task that runs one pass a tick (on), or
        // nothing while the last hour's task is still going (it runs the same passes).
        public const int kInline = 0, kSpread = 1, kBusy = 2;
        public static int Start(bool spreadOn, bool running) { return !spreadOn ? kInline : running ? kBusy : kSpread; }

        // The tick (0 = the alarm's tick + 1) a pass runs on: its place in the list, so the order is the old one.
        public static int Tick(bool spread, int passIndex) { return spread ? passIndex : 0; }
    }
}
