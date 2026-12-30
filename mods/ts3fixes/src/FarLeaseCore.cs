using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of farscenelease (F4 of the far-Sim liveness design, 2026-12-18: return to far when the camera
    // leaves) and farscenegroup (F5: groups and all ages); game side FarLease.cs and FarGroup.cs. No game types: offline selftest
    // tools/selftest/farlease. Real time in microseconds, distances in cm.
    public sealed class FarLeaseCore
    {
        // ---- F4 lease: unseen for 20 real s with no household-scope Sim within 80 m ends it (the Sim goes far); a lease that is
        // due but cannot be taken (not at a safe point) waits at most 30 real s, then it is dropped and the Sim stays EA's.
        public const long kCheckUs = 1000000, kUnseenUs = 20000000, kSafeWaitUs = 30000000;
        // the 80 m of the hold is FarSceneCore.kHhNearCm: F2's give-up uses the same hold (PR #3 question 6)
        public const int kHhNearCm = FarSceneCore.kHhNearCm, kMaxLeases = 16, kBackMax = 32;
        public const int kCapScene = 4, kCapGroup = 8;   // F2's 4 scene Sims; 8 once groups are on (design "Memory budget")
        public const int Keep = 0, End = 1, DGone = 2, DScope = 3, DRing = 4, DHh = 5, DExcl = 6, DClick = 7, DUnsafe = 8;
        // K: leases made (scene Sims, walkers), taken far, take refused, dropped (gone, household scope, parked by the ring, a
        // household Sim's interaction, a far exclusion such as a party or date, clicked or followed, no safe point in time),
        // due but waiting for a safe point, table full, picked again on return (pick rule 2), errors, leases now
        public const int Leased = 0, Walkers = 1, Taken = 2, TakeNo = 3, Gone = 4, Scope = 5, Ring = 6, Hh = 7, Excl = 8,
            Click = 9, Unsafe = 10, WaitSafe = 11, Full = 12, BackPick = 13, Errors = 14, Live = 15, kK = 16;
        public static readonly string[] kName = { "leased", "walkers", "taken", "takeno", "gone", "scope", "ring", "hh", "excl",
            "click", "unsafe", "waitsafe", "full", "backpick", "errors", "live" };
        public readonly long[] K = new long[kK];
        long mLastUs = long.MinValue;

        // the unseen clock and the safe-point clock of one lease
        public sealed class Clock { public long UnseenUs = -1, DueUs = -1; public void Reset() { UnseenUs = DueUs = -1; } }

        // asked before each round of checks that runs (never while held): true = none ran for kGapUs (pause, held, a long stall),
        // so the real-time clocks start again
        public const long kGapUs = 5000000;
        long mRanUs = long.MinValue;
        // mutant: ["a pause counts as unseen time", "us - mRanUs >= kGapUs", "false"]
        public bool Resumed(long us)
        {
            bool gap = mRanUs != long.MinValue && us - mRanUs >= kGapUs;
            mRanUs = us;
            return gap;
        }

        // once a real second; a clock that went back does not block
        // mutant: ["lease checked every frame", "us >= mLastUs && us - mLastUs < kCheckUs", "false"]
        public bool Due(long us)
        {
            if (mLastUs != long.MinValue && us >= mLastUs && us - mLastUs < kCheckUs) return false;
            mLastUs = us;
            return true;
        }

        // one check of one lease: the drops in order (scope first), then the unseen clock and the safe point
        // mutant: ["a household-scope Sim keeps its lease", "if (player) return DScope;", "if (false) return DScope;"]
        // mutant: ["a household interaction keeps the lease", "if (hhLinked) return DHh;", "if (false) return DHh;"]
        // mutant: ["a far exclusion keeps the lease", "if (excl) return DExcl;", "if (false) return DExcl;"]
        // mutant: ["a click keeps the lease", "if (clicked) return DClick;", "if (false) return DClick;"]
        // mutant: ["a household Sim near does not hold the clock", "seen || hhCm < kHhNearCm", "seen"]
        // mutant: ["seen does not restart the clock", "seen || hhCm < kHhNearCm", "hhCm < kHhNearCm"]
        // mutant: ["ends before 20 s", "us - c.UnseenUs < kUnseenUs", "false"]
        // mutant: ["takes at an unsafe point", "if (safe) { c.DueUs = -1; return End; }", "{ c.DueUs = -1; return End; }"]
        // mutant: ["waits for a safe point forever", "us - c.DueUs >= kSafeWaitUs ? DUnsafe : Keep", "Keep"]
        public static int Step(Clock c, bool gone, bool player, bool parked, bool hhLinked, bool excl, bool clicked, bool seen, int hhCm, bool safe, long us)
        {
            if (gone) return DGone;
            if (player) return DScope;
            if (parked) return DRing;
            if (hhLinked) return DHh;
            if (excl) return DExcl;
            if (clicked) return DClick;
            bool hold = seen || hhCm < kHhNearCm;
            if (hold) { c.UnseenUs = -1; c.DueUs = -1; return Keep; }
            if (c.UnseenUs < 0 || us < c.UnseenUs) { c.UnseenUs = us; c.DueUs = -1; return Keep; }
            if (us - c.UnseenUs < kUnseenUs) return Keep;
            if (safe) { c.DueUs = -1; return End; }
            if (c.DueUs < 0 || us < c.DueUs) { c.DueUs = us; return Keep; }
            return us - c.DueUs >= kSafeWaitUs ? DUnsafe : Keep;
        }

        // the counter of a drop or end
        public static int Counter(int step)
        {
            switch (step)
            {
                case DGone: return Gone;
                case DScope: return Scope;
                case DRing: return Ring;
                case DHh: return Hh;
                case DExcl: return Excl;
                case DClick: return Click;
                case DUnsafe: return Unsafe;
            }
            return -1;
        }

        // room for one more scene Sim: hidden and fading ones (F2's list), plus scene Sims still leased when F4 is on (a Sim left
        // behind uses the cap until its lease ends); cap 4, or 8 once groups are on. Both off: F2's own limit of 4 alone.
        // mutant: ["leased scene Sims never count", "scene + (leaseOn ? leased : 0)", "scene"]
        // mutant: ["the group cap without groups", "groupOn ? kCapGroup : kCapScene", "kCapGroup"]
        // mutant: ["one over the cap", "< (groupOn", "<= (groupOn"]
        public static bool Room(int scene, int leased, bool leaseOn, bool groupOn)
        {
            return scene + (leaseOn ? leased : 0) < (groupOn ? kCapGroup : kCapScene);
        }

        // ---- pick rule 2 on return: Sims taken far at a venue, newest first, at most kBackMax in all (memory only)
        public sealed class Back
        {
            readonly List<ulong> mLot = new List<ulong>(), mId = new List<ulong>();
            public int Count { get { return mId.Count; } }
            // mutant: ["the same Sim noted twice", "Forget(id);", ""]
            // mutant: ["the back list grows without a cap", "while (mId.Count > kBackMax)", "while (false)"]
            public void Note(ulong lot, ulong id)
            {
                Forget(id);
                mLot.Insert(0, lot); mId.Insert(0, id);
                while (mId.Count > kBackMax) { mLot.RemoveAt(mId.Count - 1); mId.RemoveAt(mId.Count - 1); }
            }
            public void Forget(ulong id) { for (int i = mId.Count - 1; i >= 0; i--) if (mId[i] == id) { mLot.RemoveAt(i); mId.RemoveAt(i); } }
            // mutant: ["another lot's Sim picked", "if (mLot[i] == lot)", "if (true)"]
            public List<ulong> Of(ulong lot)
            {
                List<ulong> r = new List<ulong>();
                for (int i = 0; i < mId.Count; i++) if (mLot[i] == lot) r.Add(mId[i]);
                return r;
            }
            public void Clear() { mLot.Clear(); mId.Clear(); }
        }

        public void Clear() { Array.Clear(K, 0, kK); mLastUs = long.MinValue; }

        // fixed names, read by the tour (tools/harness/queues/farsim-live-lease-group-1218.json)
        public string Line(string why, int live)
        {
            K[Live] = live;
            string l = "farscenelease: " + why;
            for (int i = 0; i < kK; i++) l += " " + kName[i] + "=" + K[i];
            return l;
        }
    }

    public sealed class FarGroupCore
    {
        // ---- F5: the lead's own relationships give the second and third Sim; built 2 m from the lead (1-4 m accepted [guess]),
        // asked within 6 real s of the lead's cast (it waits hidden for at most 10 s), one build at a time on the floor's budget
        public const int kMaxMembers = 2, kApartMinCm = 100, kApartMaxCm = 400, kApartM = 2, kHhClearCm = 300, kPlaceTries = 6;
        public const long kWaitUs = 6000000;
        public const int ABabyToddler = 0, AChild = 1, ATeen = 2, AAdult = 3, AElder = 4;
        public const int RFriend = 1, RHousehold = 2;
        public const int ROk = -1;
        // K: leads asked, members built, groups of 2 or more, candidates read, refused (household scope, age or kind: baby,
        // toddler, not human, occult, bot; role or service; a body, an odd description or not far; away or a home that would page
        // in; school: a child or teen the far model or EA's hours place at school; busy or already used), no hidden spot, no place
        // 1-4 m from the lead, waiting for the build budget, cap reached, lead gone or expired, children / teens / elders built,
        // must be 0: a child or teen built in school hours, a member of household scope; errors
        public const int Groups = 0, Members = 1, Groups2 = 2, Asked = 3, RScope = 4, RKind = 5, RRole = 6, RFar = 7, RAway = 8,
            RSchool = 9, RBusy = 10, NoSpot = 11, NoPlace = 12, Budget = 13, Full = 14, Expired = 15, Child = 16, Teen = 17,
            Elder = 18, SchoolCast = 19, Player = 20, Errors = 21, kK = 22;
        public static readonly string[] kName = { "groups", "members", "groups2", "asked", "rscope", "rkind", "rrole", "rfar", "raway",
            "rschool", "rbusy", "nospot", "noplace", "budget", "full", "expired", "child", "teen", "elder", "schoolCast", "player", "errors" };
        public readonly long[] K = new long[kK];

        // design F5: babies and toddlers never (they need a carer); children and teens only when nothing places them at school
        // mutant: ["a toddler may come", "age == ABabyToddler || !human", "!human"]
        // mutant: ["a child at school may come", "if (young && atSchool) return RSchool;", "if (false) return RSchool;"]
        // mutant: ["a household-scope member", "if (player) return RScope;", "if (false) return RScope;"]
        // mutant: ["a Sim with a body is built again", "if (hasBody || odd || !far) return RFar;", "if (odd || !far) return RFar;"]
        // mutant: ["a busy Sim comes", "if (busy || used) return RBusy;", "if (used) return RBusy;"]
        public static int Refuse(bool player, bool human, int age, bool occultOrBot, bool roleOrService, bool hasBody, bool odd, bool far,
            bool away, bool homePagesIn, bool atSchool, bool busy, bool used)
        {
            if (player) return RScope;
            if (age == ABabyToddler || !human || occultOrBot) return RKind;
            if (roleOrService) return RRole;
            if (hasBody || odd || !far) return RFar;
            if (away || homePagesIn) return RAway;
            bool young = age == AChild || age == ATeen;
            if (young && atSchool) return RSchool;
            if (busy || used) return RBusy;
            return ROk;
        }

        // the member spot: on the lead's lot, not the active household's home lot, 1-4 m from the lead, 3 m clear of every
        // household-scope Sim (nearest; int.MaxValue = none)
        // mutant: ["member beside a household Sim", "hhCm >= kHhClearCm", "true"]
        // mutant: ["member far from the lead", "leadCm <= kApartMaxCm", "true"]
        // mutant: ["member on the household's home lot", "&& !homeLot", ""]
        public static bool SpotOk(bool onLot, bool homeLot, int leadCm, int hhCm)
        {
            return onLot && !homeLot && leadCm >= kApartMinCm && leadCm <= kApartMaxCm && hhCm >= kHhClearCm;
        }

        // a pending group still asks: the lead is still F2's (hidden or fading), under 6 real s old, members left to build
        // mutant: ["a group waits forever", "ageUs < kWaitUs", "true"]
        // mutant: ["more than two members", "built < kMaxMembers", "true"]
        public static bool StillAsks(bool leadOurs, long ageUs, int built, bool candsLeft)
        {
            return leadOurs && ageUs >= 0 && ageUs < kWaitUs && built < kMaxMembers && candsLeft;
        }

        public sealed class Cand
        {
            public readonly ulong Id; public readonly int Rel, Liking;
            public Cand(ulong id, int rel, int liking) { Id = id; Rel = rel; Liking = liking; }
        }

        // members of the lead's own NPC household first, then friends by liking (highest first), then id; one entry per Sim
        // (household wins)
        // mutant: ["friends before the household", "b.Rel.CompareTo(a.Rel)", "a.Rel.CompareTo(b.Rel)"]
        // mutant: ["lowest liking first", "b.Liking.CompareTo(a.Liking)", "a.Liking.CompareTo(b.Liking)"]
        // mutant: ["a Sim listed twice", "if (seen.ContainsKey(x.Id)) continue;", ""]
        public static List<ulong> Order(List<Cand> c)
        {
            List<Cand> s = new List<Cand>(c);
            s.Sort(delegate(Cand a, Cand b)
            {
                int r = b.Rel.CompareTo(a.Rel);
                if (r != 0) return r;
                r = b.Liking.CompareTo(a.Liking);
                return r != 0 ? r : a.Id.CompareTo(b.Id);
            });
            List<ulong> o = new List<ulong>();
            Dictionary<ulong, bool> seen = new Dictionary<ulong, bool>();
            foreach (Cand x in s)
            {
                if (seen.ContainsKey(x.Id)) continue;
                seen[x.Id] = true;
                o.Add(x.Id);
            }
            return o;
        }

        public static int AgeCounter(int age) { return age == AChild ? Child : age == ATeen ? Teen : age == AElder ? Elder : -1; }

        public void Clear() { Array.Clear(K, 0, kK); }

        public string Line(string why, int pending)
        {
            string l = "farscenegroup: " + why + " pending=" + pending;
            for (int i = 0; i < kK; i++) l += " " + kName[i] + "=" + K[i];
            return l;
        }
    }
}
