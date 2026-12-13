namespace Ts3Fixes
{
    // CloudedCreate.cs (root creation detector) decisions, pure (test audit 12-08 gap 7; tools/selftest/cloudinggates area CREATE).
    // The detector never destroys, moves or defers an object: these only pick what is reported and which lot pages in.
    public static class CloudedCreateCore
    {
        public const int kIgnore = 0, kOwn = 1, kDrop = 2, kQueue = 3;
        // CdSaw: detector off, an invalid guid or no born lot = ignored; one of our own ops (page-in, checks, harness) = remembered
        // as ours (the vector check skips it); a full pending list drops it (counted); else it waits for its placement
        public static int Saw(bool on, bool valid, int bornCount, bool ownOp, int pending, int max)
        {
            if (!on || !valid || bornCount <= 0) return kIgnore;
            if (ownOp) return kOwn;
            return pending >= max ? kDrop : kQueue;
        }
        // CdVector: a lot's script objects are listed once as the baseline, then only when its native count rose
        public static bool VectorLook(bool baseline, int prev, int count) { return baseline || (prev >= 0 && count > prev); }
        // a fresh object on a rise: not in the last look and not ours / already reported
        public static bool Fresh(bool baseline, bool wasListed, bool seen) { return !baseline && !wasListed && !seen; }
        // CdPageOne: a queued lot pages in only while still clouded and not backed off
        public static bool PageOne(bool clouded, bool backedOff) { return clouded && !backedOff; }
        // docs/370 §196: no silent loss. A create the detector could not judge (pending list full, or never placed by maxAge) is
        // counted per lot (the lot at its position, 0 = none known) and logged as `clouded-create: dropped lot= n=` at every summary.
        // shortcut: at most kDropLots distinct lots are kept (a few KB), the rest share lot 0xFFFFFFFFFFFFFFFF; raise it if that bucket shows up.
        public const int kDropLots = 256;
        public static readonly ulong kDropOther = ulong.MaxValue;
        public static void DropNote(System.Collections.Generic.Dictionary<ulong, int> d, ulong lot)
        {
            if (!d.ContainsKey(lot) && d.Count >= kDropLots) lot = kDropOther;
            int n; d.TryGetValue(lot, out n); d[lot] = n + 1;
        }
        public static string DropLine(ulong lot, int n) { return "clouded-create: dropped lot=0x" + lot.ToString("X16") + " n=" + n; }
    }
}
