using System;
using System.Collections.Generic;
using System.Globalization;

namespace Ts3Fixes
{
    // docs/370 §242 (docs/1056 H15: MEM-M2, MEM-M5, MEM-M6; lane T4, 2026-12-22; switch cloudedtokenprune, kCloudedTokenPrune, default
    // off). Pure bookkeeping for TokenPrune.cs, checked offline by tools/selftest/tokenprune. No EA type here.
    //
    // Token maps (CloudedRecloud.cs sRcTok*): every page-out seed writes a token for EVERY live outside object (RcSeed walks the whole
    // world), and a page-in reads a token as the live object first, the map's object only when none is live (RcResolve by-ref
    // fallback). So an out lot's page can name key K through the map only if its seed wrote K. The maps are emptied only when no
    // lot is out, which the in-play trigger never allows, so destroyed outside objects stay pinned for the session.
    // Rule (exact): seeds are numbered 1, 2, 3, ... (SeedLot, before RcSeed runs); a map entry is seen dead (HasBeenDestroyed, which
    // never turns back) at a pass while the counter reads D. A seed numbered above D ran after the object was dead: it skipped it
    // (RcSeed skips destroyed objects) and could not write it again (a dead object is never live). A later write of the same key
    // with another object changes the entry's object, which forgets the observation. So once every lot out now has a seed number
    // above D, no out page names that entry: dropping it changes no page-in. A lot without a number (seeded while the switch was
    // off) counts as 0 and blocks every drop while it is out.
    // Seen sets (CloudedCreate.cs sCdSeen, ModGuard.cs sMgCreator): ids of destroyed objects are dropped once a set holds kSeenFrom
    // entries, or at once after the set reported full; a destroyed id is never in a lot's vector or census again. "No proxy" is not
    // death: a paged-out object (our re-cloud drop destroys it) has none either and comes back with the same id at page-in, where a
    // dropped seen id would read as a new object (a false create hit). So an id goes only when proven destroyed (IdDead): EA's
    // Destroy took it outside our drops (RecordDestroy), no out lot names it (OutIds) and no live object holds the id.
    // Every loop has a cap (kCap entries examined per step, kCap per cleanup); one step per sim step, one pass a minute.
    // Household, selected and unknown-scope Sims: nothing here reads or changes a Sim. Tokens and seen sets are our own bookkeeping;
    // household lots are never re-clouded (CloudedCore.RecloudDecide refuses them), so no household page holds a token.
    public sealed class TokenPruneCore
    {
        // PLACEHOLDER: no counter slot reserved (names only, the laptops pick the slots). A slot < 0 is never written.
        public const int kSlotTbd = -1;
        public const int kSlotPruned = kSlotTbd;      // name: tokenPrunePruned, dead token entries dropped (sum)
        public const int kSlotDeadKept = kSlotTbd;    // name: tokenPruneDeadKept, dead entries an out lot may still name, last pass (gauge)
        public const int kSlotPasses = kSlotTbd;      // name: tokenPrunePasses, passes started
        public const int kSlotSeenFull = kSlotTbd;    // name: seenSetFull, adds refused by a full seen set (sCdSeen, sMgCreator)
        public const int kSlotSeenPruned = kSlotTbd;  // name: seenSetPruned, dead ids dropped from the seen sets (sum)
        public const int kSlotQuitClears = kSlotTbd;  // name: tokenPruneQuitClears, entries cleared at world quit (sum)

        public const int kMaps = 4;            // phases 0-3: token maps object, sim, lot, pruned (see TokenPrune.cs TkpMap)
        public const int kPhases = 6;          // phases 4-5: seen sets sCdSeen, sMgCreator
        public const int kCap = 2048;          // entries examined per step
        public const long kEveryUs = 60000000; // one pass a minute
        public const int kSeenFrom = 8192;     // a seen set is pruned from this size (cap 32768)
        public const int kGoneMax = 32768;     // destroyed seen-set ids remembered; a full record stops recording (fewer drops, never a wrong one)

        // mutant: ["placeholder slot written", "return slot >= 0;", "return true;"]
        public static bool SlotReal(int slot) { return slot >= 0; }

        // a dead entry seen at seed count `deadAt` can be dropped once every out lot was seeded after it
        // mutant: ["drop on the observation's own seed", "return deadAt < minOut;", "return deadAt <= minOut;"]
        public static bool Prunable(int deadAt, int minOut) { return deadAt < minOut; }

        // GameObject.Destroy hook, after EA's Destroy: a seen-set id is recorded as destroyed only when EA's Destroy ran outside our
        // page-out drop and freeze (inDrop: those objects come back with the same ids at page-in), the object reads destroyed, the id
        // is in a seen set and the record has room
        // mutant: ["drop destroys recorded", "return !inDrop && destroyed && inSet && count < kGoneMax;", "return destroyed && inSet && count < kGoneMax;"]
        // mutant: ["record cap ignored", "return !inDrop && destroyed && inSet && count < kGoneMax;", "return !inDrop && destroyed && inSet;"]
        // mutant: ["ids outside the sets recorded", "return !inDrop && destroyed && inSet && count < kGoneMax;", "return !inDrop && destroyed && count < kGoneMax;"]
        public static bool RecordDestroy(bool inDrop, bool destroyed, bool inSet, int count) { return !inDrop && destroyed && inSet && count < kGoneMax; }

        // the seen-set verdict: proven destroyed = recorded by RecordDestroy, named by no out lot (OutIds) and no live object under the id
        // mutant: ["paged-out id dropped", "return gone && !pagedOut && !live;", "return gone && !live;"]
        // mutant: ["no proxy is death (no record needed)", "return gone && !pagedOut && !live;", "return !pagedOut && !live;"]
        // mutant: ["live object dropped", "return gone && !pagedOut && !live;", "return gone && !pagedOut;"]
        public static bool IdDead(bool gone, bool pagedOut, bool live) { return gone && !pagedOut && !live; }

        // "X16:class" census line (RecloudCore.CensusLine) -> its object id
        // mutant: ["census id misread", "if (line == null || line.Length < 17 || line[16] != ':') return false;", "if (line == null || line.Length < 16) return false;"]
        public static bool CensusId(string line, out ulong id)
        {
            id = 0;
            if (line == null || line.Length < 17 || line[16] != ':') return false;
            return ulong.TryParse(line.Substring(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
        }

        // Ids the out lots name (re-clouded lots, CloudedRecloud.cs sRcLots: the drop's ids and the census at page-out). Synced before each
        // seen-set step: a lot whose record is new or replaced adds its ids; a lot that paged in keeps its ids until the next pass clears
        // the index (more ids kept for a minute, never fewer).
        public sealed class OutIds
        {
            readonly Dictionary<ulong, object> mLots = new Dictionary<ulong, object>();   // lot -> the record its ids came from
            readonly Dictionary<ulong, bool> mIds = new Dictionary<ulong, bool>();
            public int Count { get { return mIds.Count; } }
            public bool Has(ulong id) { return mIds.ContainsKey(id); }
            public void Clear() { mLots.Clear(); mIds.Clear(); }
            // mutant: ["a lot's new record skipped", "if (mLots.TryGetValue(kv.Key, out was) && ReferenceEquals(was, kv.Value)) continue;", "if (mLots.TryGetValue(kv.Key, out was)) continue;"]
            // mutant: ["drop ids left out", "if (d != null) foreach (ulong id in d) mIds[id] = true;", ""]
            // mutant: ["census ids left out", "if (c != null) foreach (string ln in c) { ulong id; if (CensusId(ln, out id)) mIds[id] = true; }", ""]
            public void Sync<T>(Dictionary<ulong, T> lots, Converter<T, List<ulong>> dropped, Converter<T, List<string>> census) where T : class
            {
                if (lots == null) return;
                foreach (KeyValuePair<ulong, T> kv in lots)
                {
                    object was;
                    if (kv.Value == null) continue;
                    if (mLots.TryGetValue(kv.Key, out was) && ReferenceEquals(was, kv.Value)) continue;
                    mLots[kv.Key] = kv.Value;
                    List<ulong> d = dropped(kv.Value);
                    if (d != null) foreach (ulong id in d) mIds[id] = true;
                    List<string> c = census(kv.Value);
                    if (c != null) foreach (string ln in c) { ulong id; if (CensusId(ln, out id)) mIds[id] = true; }
                }
            }
        }
        public readonly OutIds Out = new OutIds();

        sealed class Seen { public int At; public object Obj; }

        int mSeeds, mPhase, mCursor;
        bool mActive, mSeenAsk;
        long mNextUs;
        readonly Dictionary<ulong, int> mLotSeed = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, Seen>[] mDead = new Dictionary<ulong, Seen>[kMaps];
        readonly object[] mFor = new object[kMaps];   // the map instance each dead table belongs to
        readonly List<ulong> mDrop = new List<ulong>();
        public long Pruned, Passes, SeenFull, SeenPruned, QuitCleared;
        public int DeadKept, LastDeadKept;

        public TokenPruneCore() { for (int i = 0; i < kMaps; i++) mDead[i] = new Dictionary<ulong, Seen>(); }

        public int Seeds { get { return mSeeds; } }
        public int Phase { get { return mPhase; } }
        public bool Active { get { return mActive; } }
        public int DeadTracked(int map) { return mDead[map].Count; }

        // RcOutBody, right before RcSeed: the lot's page names what this seed writes
        // mutant: ["seed count not raised", "mSeeds++; mLotSeed[lot] = mSeeds;", "mLotSeed[lot] = mSeeds;"]
        public void SeedLot(ulong lot) { mSeeds++; mLotSeed[lot] = mSeeds; }

        // the lowest seed number of the lots out now (0 for a lot seeded without one); no lot out = int.MaxValue
        // mutant: ["unknown lot ignored", "if (!mLotSeed.TryGetValue(lot, out e)) return 0;", "if (!mLotSeed.TryGetValue(lot, out e)) continue;"]
        // mutant: ["max instead of min", "if (e < min) min = e;", "if (e > min || min == int.MaxValue) min = e;"]
        public int MinOut(IEnumerable<ulong> outLots)
        {
            int min = int.MaxValue;
            if (outLots == null) return min;
            foreach (ulong lot in outLots)
            {
                int e;
                if (!mLotSeed.TryGetValue(lot, out e)) return 0;
                if (e < min) min = e;
            }
            return min;
        }

        // a pass runs now: one is in progress, or the minute is up (starts one)
        // mutant: ["passes back to back", "if (nowUs < mNextUs) return false;", ""]
        // mutant: ["out ids kept across passes", "Out.Clear();   // lots that paged in", "// lots that paged in"]
        public bool Due(long nowUs)
        {
            if (mActive) return true;
            if (nowUs < mNextUs) return false;
            mActive = true; mPhase = 0; mCursor = 0; DeadKept = 0; Passes++;
            Out.Clear();   // lots that paged in since the last pass stop protecting their ids
            return true;
        }

        // the set that reported full is pruned at the next step, whatever its size
        public void AskSeen() { mSeenAsk = true; }
        public bool SeenWanted(int count) { return mSeenAsk || count >= kSeenFrom; }

        void Next(long nowUs)
        {
            mPhase++; mCursor = 0;
            if (mPhase < kPhases) return;
            mActive = false; mPhase = 0; mSeenAsk = false; mNextUs = nowUs + kEveryUs; LastDeadKept = DeadKept;
        }

        // the current phase has nothing to do (map absent, set below its size, switch parts off)
        public void Skip(long nowUs) { if (mActive) Next(nowUs); }

        // One capped step of a token map (phase 0-3 = map index). Examines up to `cap` entries from the cursor; drops dead entries that
        // no out lot can name; remembers newly dead ones with the seed count now. Returns the entries dropped.
        // mutant: ["live entry dropped", "if (v == null || !dead(v))", "if (v == null)"]
        // mutant: ["first sight dropped", "if (!known) { Seen x = new Seen(); x.At = mSeeds; x.Obj = v; d[kv.Key] = x; DeadKept++; continue; }", "if (!known) { mDrop.Add(kv.Key); continue; }"]
        // mutant: ["rule ignored", "if (Prunable(was.At, minOut)) mDrop.Add(kv.Key); else DeadKept++;", "mDrop.Add(kv.Key);"]
        // mutant: ["other object's sighting kept", "bool known = d.TryGetValue(kv.Key, out was) && ReferenceEquals(was.Obj, v);", "bool known = d.TryGetValue(kv.Key, out was);"]
        // mutant: ["cap ignored", "if (examined >= cap) { more = true; break; }", ""]
        public int StepMap(Dictionary<ulong, object> m, Predicate<object> dead, int minOut, int cap, long nowUs)
        {
            int map = mPhase;
            if (!mActive || map >= kMaps) return 0;
            Dictionary<ulong, Seen> d = mDead[map];
            if (m == null) { d.Clear(); mFor[map] = null; Next(nowUs); return 0; }
            if (!ReferenceEquals(mFor[map], m)) { d.Clear(); mFor[map] = m; mCursor = 0; }
            int skip = mCursor, at = 0, examined = 0;
            bool more = false;
            mDrop.Clear();
            foreach (KeyValuePair<ulong, object> kv in m)
            {
                if (at++ < skip) continue;
                if (examined >= cap) { more = true; break; }
                examined++;
                object v = kv.Value;
                Seen was;
                if (v == null || !dead(v)) { if (d.Count > 0) d.Remove(kv.Key); continue; }
                bool known = d.TryGetValue(kv.Key, out was) && ReferenceEquals(was.Obj, v);
                if (!known) { Seen x = new Seen(); x.At = mSeeds; x.Obj = v; d[kv.Key] = x; DeadKept++; continue; }
                if (Prunable(was.At, minOut)) mDrop.Add(kv.Key); else DeadKept++;
            }
            foreach (ulong k in mDrop) { m.Remove(k); d.Remove(k); }
            int dropped = mDrop.Count;
            Pruned += dropped;
            mDrop.Clear();
            if (more) { mCursor = skip + examined - dropped; return dropped; }
            CleanStale(d, m, cap);
            Next(nowUs);
            return dropped;
        }

        // end of a map's pass: sightings whose key left the map, or whose object the map no longer holds (capped)
        // mutant: ["stale sighting kept", "if (!m.TryGetValue(kv.Key, out v) || !ReferenceEquals(v, kv.Value.Obj)) mDrop.Add(kv.Key);", ""]
        void CleanStale(Dictionary<ulong, Seen> d, Dictionary<ulong, object> m, int cap)
        {
            int n = 0;
            mDrop.Clear();
            foreach (KeyValuePair<ulong, Seen> kv in d)
            {
                if (n++ >= cap) break;
                object v;
                if (!m.TryGetValue(kv.Key, out v) || !ReferenceEquals(v, kv.Value.Obj)) mDrop.Add(kv.Key);
            }
            foreach (ulong k in mDrop) d.Remove(k);
            mDrop.Clear();
        }

        // One capped step of a seen set (phase 4-5): drops ids `dead` answers true for (TokenPrune.cs: IdDead). Returns the ids dropped.
        // mutant: ["live id dropped", "if (dead(kv.Key)) drop.Add(kv.Key);", "drop.Add(kv.Key);"]
        // mutant: ["seen cap ignored", "if (examined >= cap) { more = true; break; }", ""]
        public int StepSeen<K, V>(Dictionary<K, V> set, Predicate<K> dead, List<K> drop, int cap, long nowUs)
        {
            if (!mActive || mPhase < kMaps) return 0;
            if (set == null || !SeenWanted(set.Count)) { Next(nowUs); return 0; }
            int skip = mCursor, at = 0, examined = 0;
            bool more = false;
            drop.Clear();
            foreach (KeyValuePair<K, V> kv in set)
            {
                if (at++ < skip) continue;
                if (examined >= cap) { more = true; break; }
                examined++;
                if (dead(kv.Key)) drop.Add(kv.Key);
            }
            foreach (K k in drop) set.Remove(k);
            int dropped = drop.Count;
            drop.Clear();
            SeenPruned += dropped;
            if (more) mCursor = skip + examined - dropped; else Next(nowUs);
            return dropped;
        }

        // world quit (switch on or off): our own state ends with its world; the sightings hold object references
        // mutant: ["sightings kept at quit", "for (int i = 0; i < kMaps; i++) { mDead[i].Clear(); mFor[i] = null; }", ""]
        // mutant: ["lot seeds kept at quit", "mLotSeed.Clear();", ""]
        public void Quit()
        {
            for (int i = 0; i < kMaps; i++) { mDead[i].Clear(); mFor[i] = null; }
            mLotSeed.Clear(); mDrop.Clear(); Out.Clear();
            mActive = false; mSeenAsk = false; mPhase = mCursor = 0; mNextUs = 0; mSeeds = 0;
        }

        // the once-a-world summary line (and the 10 min line)
        public string Line(string when, int tokens)
        {
            return "tokenprune: " + when + " passes=" + Passes + " pruned=" + Pruned + " deadkept=" + LastDeadKept + " tokens=" + tokens
                + " seeds=" + mSeeds + " seenfull=" + SeenFull + " seenpruned=" + SeenPruned + " quitcleared=" + QuitCleared;
        }
    }
}
