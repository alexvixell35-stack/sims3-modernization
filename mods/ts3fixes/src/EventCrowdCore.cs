using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the festival crowd (docs/handoff/event-crowds-1212.md section 5; game side: EventCrowd.cs).
    // No game types: offline selftest tools/selftest/eventcrowd. Counts live in K (EventCrowd.cs mirrors them into counter
    // slots 9308-9323, fixes-9308). Slot 8 counts candidates left out because their home is out as a vehicle proxy (once per
    // candidate list, so it grows while such a Sim stays a candidate); slot 9 is kept for the fiance work and stays 0 here.
    // mutant: ["proxy home taken", "return hasHome && homeOut && vehicleProxy;", "return false;"]
    // mutant: ["any out home skipped", "return hasHome && homeOut && vehicleProxy;", "return hasHome && homeOut;"]
    // mutant: ["loaded proxy home skipped", "return hasHome && homeOut && vehicleProxy;", "return hasHome && vehicleProxy;"]
    // mutant: ["open hour ignored", "if (openNow && want > 0f) w = want;", "if (want > 0f) w = want;"]
    // mutant: ["next hour not used before opening", "else if (openNext) w = wantNext;", ""]
    // mutant: ["small town not scaled", "w *= residents / eaTotal;", ""]
    // mutant: ["on the way not counted", "int n = target - onLot - onWay;", "int n = target - onLot;"]
    // mutant: ["live cap off by one", "ownLive >= kMaxLive", "ownLive > kMaxLive"]
    // mutant: ["no live cap", "|| ownLive >= kMaxLive", ""]
    // mutant: ["rate not limited", "nowUs - mLastUs < kGapUs", "nowUs < mLastUs"]
    // mutant: ["source order ignored", "if (a.Src != b.Src) return a.Src.CompareTo(b.Src);", ""]
    // mutant: ["nearest first reversed", "return a.DistCm.CompareTo(b.DistCm);", "return b.DistCm.CompareTo(a.DistCm);"]
    // mutant: ["player taken", "return !player && !odd && !away && idle", "return !odd && !away && idle"]
    // mutant: ["role or service taken", "return !player && !odd && !away && idle", "return !player && !away && idle"]
    // mutant: ["travelling Sim taken", "return !player && !odd && !away && idle", "return !player && !odd && idle"]
    // mutant: ["busy Sim taken", "return !player && !odd && !away && idle", "return !player && !odd && !away"]
    // mutant: ["kept after the event", "if (!eventOn) return false;", ""]
    // mutant: ["on the way kept for ever", "now - o.At < maxTicks", "true"]
    // mutant: ["on the lot not kept", "return onLot || ", "return "]
    // mutant: ["parked again stays ours", "if (gone(e.Key, e.Value.Live) ||", "if (gone(e.Key, false) ||"]
    // mutant: ["release that never came stays ours", "|| (!e.Value.Live && now - e.Value.At >= maxTicks)", ""]
    // mutant: ["other lot counted", "if (e.Value.Lot != lot || ", "if ("]
    // mutant: ["arrived counted twice", "|| settled(e.Key)) continue;", ") continue;"]
    // mutant: ["log before the opening", "if (!open) return false;", ""]
    // mutant: ["log twice", "if (logged) return false;", ""]
    // mutant: ["log waits for a full lot", "return need <= 0 || nowUs - openUs >= kLogUs;", "return need <= 0;"]
    // mutant: ["refusals never stop the fill", "return refusedInRow < kMaxRefused;", "return true;"]
    public sealed class EventCrowdCore
    {
        public const int EChecks = 0, EShort = 1, EFar = 2, ERemoved = 3, ENoSpot = 4, EPush = 5, EPushNo = 6, EKept = 7, EProxyHome = 8,
            EEvents = 10, EAtOpen = 11, EParked = 12, ELive = 13, Errors = 14, Player = 15, kK = 16;
        public readonly long[] K = new long[kK];

        // Sources in pick order: a far Sim with its placeholder, a Sim an unload removed (take or stub), a parked Sim,
        // a townie without a home or a body.
        public const int SFar = 0, SRemoved = 1, SParked = 2, SHomeless = 3;
        public const int kMaxLive = 20;              // EA's highest venue cap (MetaAutonomyTuning)
        public const long kGapUs = 1000000L;         // at most one Sim per real second
        public const long kLogUs = 60000000L;        // the event line at the latest this long after the opening was seen
        public const long kNoSpotUs = 10000000L;     // no hidden spot near the lot for this long: at the Sim's own place
        public const int kMaxRefused = 5;            // pushes EA refused in a row: no more Sims for this event

        // EA's number for the lot now (want), or in one hour while it is still closed; scaled as Autonomy.GetDesiredNumSimsForMetaObject
        // scales it, with the Sims the far model and the unload hold counted as residents.
        public static int Target(bool openNow, float want, bool openNext, float wantNext, int residents, float eaTotal)
        {
            float w = 0f;
            if (openNow && want > 0f) w = want;
            else if (openNext) w = wantNext;
            if (w <= 0f) return 0;
            if (eaTotal > 0f && residents < eaTotal) w *= residents / eaTotal;
            return (int)Math.Ceiling(w - 0.001f);
        }

        public static int Need(int target, int onLot, int onWay) { int n = target - onLot - onWay; return n > 0 ? n : 0; }

        long mLastUs = -kGapUs;
        public bool MayBring(long nowUs, int ownLive) { return !(nowUs - mLastUs < kGapUs || ownLive >= kMaxLive); }
        public void Brought(long nowUs) { mLastUs = nowUs; }
        public static bool PushesOk(int refusedInRow) { return refusedInRow < kMaxRefused; }

        // player = household, selected or unknown scope; odd = role, service, dead, not human, under teen
        public static bool MayTake(bool player, bool odd, bool away, bool idle) { return !player && !odd && !away && idle; }

        // K4 (docs/51 sec. 852): a household the player evicted stays a household with no home, its members keep it and it stays on
        // EA's household list [verified, EA 1.69 and Steam 1.67 IL: EditTownModel.EvictHousehold, Bin.StoreHousehold,
        // Bin.RemoveHouseholdFromWorld]. It is in the game bin; a homeless townie household is not. A member is never brought.
        // mutant: ["evicted member brought", "return hasHousehold && !hasHome && inBin;", "return false;"]
        // mutant: ["every homeless townie refused", "return hasHousehold && !hasHome && inBin;", "return hasHousehold && !hasHome;"]
        // mutant: ["a housed Sim refused over a bin row", "return hasHousehold && !hasHome && inBin;", "return hasHousehold && inBin;"]
        public static bool Evicted(bool hasHousehold, bool hasHome, bool inBin) { return hasHousehold && !hasHome && inBin; }

        // Making this Sim would page its home in (CloudedProxy.cs CbProxyHome): the home is out and stands as a vehicle proxy.
        public static bool HomePagesIn(bool hasHome, bool homeOut, bool vehicleProxy) { return hasHome && homeOut && vehicleProxy; }

        public struct Cand
        {
            public ulong Id; public int Src; public int DistCm;
            public Cand(ulong id, int src, int distCm) { Id = id; Src = src; DistCm = distCm; }
        }
        public static void Order(List<Cand> l)
        {
            l.Sort(delegate(Cand a, Cand b)
            {
                if (a.Src != b.Src) return a.Src.CompareTo(b.Src);
                if (a.DistCm != b.DistCm) return a.DistCm.CompareTo(b.DistCm);
                return a.Id.CompareTo(b.Id);
            });
        }

        // The Sims brought for an event. Live false: a parked Sim whose release has not run yet.
        public sealed class Own { public ulong Lot; public long At; public bool Live; }
        readonly Dictionary<ulong, Own> mOwn = new Dictionary<ulong, Own>();
        public int Count { get { return mOwn.Count; } }
        public bool Has(ulong id) { return mOwn.ContainsKey(id); }
        public Own Get(ulong id) { Own o; return mOwn.TryGetValue(id, out o) ? o : null; }
        public void Add(ulong id, ulong lot, long now, bool live) { Own o = new Own(); o.Lot = lot; o.At = now; o.Live = live; mOwn[id] = o; }
        public void Remove(ulong id) { mOwn.Remove(id); }

        // gone(id, live): the Sim has no body, or (live) it is parked again
        public delegate bool GoneTest(ulong id, bool live);
        public void Prune(long now, long maxTicks, GoneTest gone)
        {
            List<ulong> drop = new List<ulong>();
            foreach (KeyValuePair<ulong, Own> e in mOwn)
                if (gone(e.Key, e.Value.Live) || (!e.Value.Live && now - e.Value.At >= maxTicks)) drop.Add(e.Key);
            foreach (ulong id in drop) mOwn.Remove(id);
        }

        // Ours and still on the way to this lot; settled = EA already counts it (on the lot or in the lot's reference list).
        public delegate bool IdTest(ulong id);
        public int OnWay(ulong lot, long now, long maxTicks, IdTest settled)
        {
            int n = 0;
            foreach (KeyValuePair<ulong, Own> e in mOwn)
            {
                if (e.Value.Lot != lot || now - e.Value.At >= maxTicks || settled(e.Key)) continue;
                n++;
            }
            return n;
        }

        // Must this Sim stay live: ours, the event runs, and it is on the lot or not longer than maxTicks on the way.
        public static bool Keep(Own o, bool eventOn, bool onLot, long now, long maxTicks)
        {
            if (o == null) return false;
            if (!eventOn) return false;
            return onLot || now - o.At < maxTicks;
        }

        // One line per event: once it is open and full, or kLogUs after the opening was seen.
        public static bool LogDue(bool logged, bool open, int need, long openUs, long nowUs)
        {
            if (logged) return false;
            if (!open) return false;
            return need <= 0 || nowUs - openUs >= kLogUs;
        }

        public void Clear() { mOwn.Clear(); mLastUs = -kGapUs; }
    }
}
