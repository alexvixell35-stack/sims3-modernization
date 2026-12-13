using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // docs/389 N2: the rules of the journal-driven world-builder data-object note, no game types (offline selftest:
    // tools/selftest/cloudedlotjournal). CbRunChecks notes every frame, while a page-in waits for its replay, the data objects now
    // in the world (CbWbdNote: one world query Queries.GetObjects<WorldBuilderDataObject>, N_world objects). The set only grows by
    // a create (ts3native's create ring, object event 4, fires for every object the object service adds [verified]) and a note
    // only adds, so a frame needs the query only while a create may be a data object that the last query did not see yet
    // ("maybe"). A typed query returns script objects, so a create with no proxy yet (GetProxyPreInit null) cannot be in it
    // [inferred]: it stays a maybe, re-read each frame, and forces the query only once its proxy is a data object.
    // Exact fallbacks (query as before): ring off or older ts3native, the first note of a window and a ring overflow (baselines:
    // they read the most recent cap records as maybes, a data object made just before and not visible yet included), a record
    // overwritten while read, more than kMaybeMax maybes, a miss. Live check of the premise: every kVerifyEvery skipped frames
    // one more query; a data object it adds that no maybe announced is a miss, and the rest of the world queries every frame
    // (today's behaviour), with one log line.
    public class LotJournalCore
    {
        public const int kVerifyEvery = 64;   // skipped frames between two check queries
        public const int kMaybeMax = 4096;    // more pending maybes: query (each is re-read once a frame)
        public const int kNullAge = 600;      // frames a no-proxy maybe stays (a page-in check waits at most 600 passes), then dropped
        public const int kNotData = 0, kNoProxy = 1, kData = 2;
        public delegate ulong IdAt(int seq);   // the game's mscorlib has no Func
        public delegate int KindOf(ulong id);

        public int Seq = -1;                  // records read up to; -1 = the next note is a baseline
        public bool Baseline = true;          // this note queries with no journal answer before it (no miss check)
        public bool Miss;                     // premise broken this world: query every frame
        public readonly List<ulong> Maybe = new List<ulong>();
        readonly List<int> mAge = new List<int>();
        int mSkipRun;
        // R2 cost counters (per summary line; the caller clears them)
        public int Frames, Skipped, Queries, Checks, Creates, Maybes, Misses;

        public void Reset() { Seq = -1; Baseline = true; Miss = false; Maybe.Clear(); mAge.Clear(); mSkipRun = 0; }

        // reads records [Seq, head) into the maybe list; kind(id) is kNotData / kNoProxy / kData. False = the ring cannot answer
        // (query). A baseline (window start, ring overflow) reads the most recent cap records
        public bool Read(int head, int cap, IdAt idAt, KindOf kind)
        {
            if (Miss || head < 0) { Baseline = true; return false; }
            if (Seq < 0 || head - Seq > cap) { Seq = Math.Max(0, head - cap); Baseline = true; }
            for (; Seq < head; Seq++)
            {
                ulong id = idAt(Seq);
                if (id == 0) { if (Baseline) continue; Seq = -1; Baseline = true; return false; }   // overwritten while read
                Creates++;
                if (kind(id) != kNotData) { Maybe.Add(id); mAge.Add(0); Maybes++; }
            }
            return !Baseline && Maybe.Count <= kMaybeMax;
        }

        // true = this frame queries the world. Re-reads each maybe: not a data object = gone; no proxy = waits (kNullAge frames);
        // a data object = query (it may be visible now)
        public bool NeedQuery(bool readOk, KindOf kind)
        {
            Frames++;
            bool data = false;
            for (int i = Maybe.Count - 1; i >= 0; i--)
            {
                int k = kind(Maybe[i]);
                if (k == kData) { data = true; continue; }
                if (k == kNoProxy && ++mAge[i] < kNullAge) continue;
                Maybe.RemoveAt(i); mAge.RemoveAt(i);
            }
            if (readOk && !data && ++mSkipRun < kVerifyEvery) { Skipped++; return false; }
            if (readOk && !data) Checks++;
            mSkipRun = 0;
            Queries++;
            return true;
        }

        // the query found id: true when a maybe announced it (it leaves the list: a data object stays visible until destroyed)
        public bool Seen(ulong id)
        {
            int i = Maybe.IndexOf(id);
            if (i < 0) return false;
            Maybe.RemoveAt(i); mAge.RemoveAt(i);
            return true;
        }

        // the query added an id to ours: a miss when no maybe announced it and the journal answered for this note
        public bool Added(bool announced)
        {
            if (Baseline || announced) return false;
            Misses++; Miss = true;
            return true;
        }

        // after the query: the read point moves to head (a miss: every next note queries)
        public void After(int head)
        {
            Seq = Miss ? -1 : head;
            Baseline = Miss;
        }
    }
}
