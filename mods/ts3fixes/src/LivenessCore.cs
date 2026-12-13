using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of the world-liveness fixes G1, G2, G3, G5 (docs/1002 §3, §6; game side: Liveness.cs).
    // No game types: offline selftest tools/selftest/liveness. Counts live in K (Liveness.cs mirrors them into counter slots 9200-9215, fixes-9200;
    // docs/registry.md) and are logged by Line().
    public sealed class LivenessCore
    {
        // K slots: floor checks, floor short (live + pending under target), floor wakes T4, floor wakes T3, floor pushes
        // queued, floor pushes refused, visit draws, visit wakes, visit pushes queued, visit pushes refused, party hosts woken,
        // party hosts left far (player or no record), club ids kept, club refusals (go-far / take), errors, player Sims
        // reached (must be 0).
        public const int FChecks = 0, FShort = 1, FWakeT4 = 2, FWakeT3 = 3, FPush = 4, FPushNo = 5, VDraws = 6, VWakes = 7,
            VPush = 8, VPushNo = 9, PHost = 10, PHostNo = 11, CIds = 12, CRefused = 13, Errors = 14, Player = 15, kK = 16;
        public static readonly string[] kName = { "checks", "short", "wakeT4", "wakeT3", "push", "pushNo", "vDraws", "vWakes",
            "vPush", "vPushNo", "host", "hostNo", "clubIds", "clubRefused", "errors", "player" };
        public readonly long[] K = new long[kK];

        // Candidate kinds in pick order (docs/1002 §3 G1): a far Sim whose model state is FarVenue, then a T4 record, then
        // any other parked (T3) Sim.
        public const int CVenue = 0, CT4 = 1, CT3 = 2;
        public const int kFrameGap = 3;          // docs/325: one instantiation per 3 sim frames
        public const int kVisitMinFirst = 300;   // 05:00: the model's VisitOk floor (FarSimShadow.cs FsInputs.VisitOk)
        public const int kVisitMinSpan = 1020;   // 05:00 .. 22:00
        public const int kVisitorGapDays = 3;    // docs/347 §2.5: at most one visit in 3 days per visitor

        public struct Cand
        {
            public ulong Id; public int Kind; public int DistCm;
            public Cand(ulong id, int kind, int distCm) { Id = id; Kind = kind; DistCm = distCm; }
        }

        // Floor target: the tunable count, capped by EA's own world-wide desired Sim count for this hour
        // (MetaAutonomyManager.GetTotalSimsRequired). Off (<= 0) or no EA demand: 0.
        public static int Target(int floor, float eaTotal)
        {
            if (floor <= 0 || eaTotal <= 0f) return 0;
            int ea = (int)Math.Ceiling(eaTotal);
            return floor < ea ? floor : ea;
        }

        // How many more Sims the floor wants now: target minus live minus woken ones still on their way.
        public int Need(int live, int target) { int n = target - live - mPending.Count; return n > 0 ? n : 0; }

        // docs/325 budget: one wake per kFrameGap sim frames.
        long mLastWake = long.MinValue / 2;
        public bool BudgetOk(long frame) { return frame - mLastWake >= kFrameGap; }
        public void Spent(long frame) { mLastWake = frame; }

        public static List<Cand> Order(List<Cand> c)
        {
            List<Cand> l = new List<Cand>(c);
            l.Sort(delegate(Cand a, Cand b)
            {
                if (a.Kind != b.Kind) return a.Kind.CompareTo(b.Kind);
                if (a.DistCm != b.DistCm) return a.DistCm.CompareTo(b.DistCm);
                return a.Id.CompareTo(b.Id);
            });
            return l;
        }

        // Woken by the floor and still on the way (counted toward the floor until near, gone or timed out).
        readonly Dictionary<ulong, long> mPending = new Dictionary<ulong, long>();
        public int Pending { get { return mPending.Count; } }
        public bool IsPending(ulong id) { return mPending.ContainsKey(id); }
        public void Woke(ulong id, long now) { mPending[id] = now; }
        public delegate bool Arrived(ulong id);
        public int Prune(long now, long maxTicks, Arrived arrived)
        {
            List<ulong> drop = new List<ulong>();
            foreach (KeyValuePair<ulong, long> e in mPending)
                if (now - e.Value >= maxTicks || arrived(e.Key)) drop.Add(e.Key);
            foreach (ulong id in drop) mPending.Remove(id);
            return drop.Count;
        }

        // G2: one draw per record and sim day; EA's visit weight in permille (FarSimShadow.cs FsVisitPm); minute of the visit.
        readonly Dictionary<ulong, int> mDrawn = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, long> mVisited = new Dictionary<ulong, long>();
        public bool DrawDue(ulong id, int day) { int d; if (mDrawn.TryGetValue(id, out d) && d == day) return false; mDrawn[id] = day; return true; }
        public static bool VisitHit(uint draw, int permille) { return permille > 0 && draw % 1000u < (uint)permille; }
        public static int VisitMinute(uint draw) { return kVisitMinFirst + (int)(draw % (uint)kVisitMinSpan); }
        // Wake now when the visit minute minus the lead has come and the visit minute has not passed.
        public static bool WakeNow(int minuteNow, int visitMinute, int leadMin) { return minuteNow >= visitMinute - leadMin && minuteNow < visitMinute; }
        public bool VisitorOk(ulong id, long now, long ticksPerDay)
        {
            long t;
            return !mVisited.TryGetValue(id, out t) || now - t >= kVisitorGapDays * ticksPerDay;
        }
        public void Visited(ulong id, long now) { mVisited[id] = now; }
        // a planned visit per record for today: id -> minute (only hits)
        readonly Dictionary<ulong, int> mPlan = new Dictionary<ulong, int>();
        public void Plan(ulong id, int minute) { mPlan[id] = minute; }
        public bool Planned(ulong id, out int minute) { return mPlan.TryGetValue(id, out minute); }
        public void Unplan(ulong id) { mPlan.Remove(id); }

        // G3: wake the chosen NPC party host when it is one of our far records with no Sim, unseen and inside the go-live
        // budget; never a player Sim. Refused: EA's path runs as before G3.
        public static bool HostWake(bool held, bool hasSim, bool player, bool unseen, bool budget) { return held && !hasSim && !player && unseen && budget; }

        // G3: a far host that EA's NpcParty.RemoveInvalidHosts dropped only because it has no Sim may go back on the list.
        // wakeNow = LgHost would wake it in this same call (record held, NPC, unseen, budget): a chosen host that cannot wake
        // cancels the party. pools < 0 = not known (home lot out). celebMax = EA's forced-party limit, 0 = no forced party.
        // mutant: ["back: cannot wake", "return wakeNow && !player", "return !player"]
        // mutant: ["back: player", "wakeNow && !player && !", "wakeNow && !"]
        // mutant: ["back: role or service", "!player && !roleOrService", "!player"]
        // mutant: ["back: dead", "&& eaBasic", ""]
        // mutant: ["back: pool party", "(!poolParty || pools > 0)", "true"]
        // mutant: ["back: pool not known", "pools > 0)", "pools != 0)"]
        // mutant: ["back: celebrity", "(celebMax == 0 || (celeb != 0 && celeb <= celebMax))", "true"]
        // mutant: ["back: celebrity edge", "celeb <= celebMax", "celeb < celebMax"]
        // mutant: ["back: not a celebrity", "celeb != 0 && celeb", "celeb"]
        public static bool HostBack(bool wakeNow, bool player, bool roleOrService, bool eaBasic, bool poolParty, int pools, uint celeb, uint celebMax)
        {
            return wakeNow && !player && !roleOrService && eaBasic
                && (!poolParty || pools > 0) && (celebMax == 0 || (celeb != 0 && celeb <= celebMax));
        }

        // G1 / G2 pick only idle far Sims: at home or at a venue in the far model.
        public static bool Idle(bool atHome, bool atVenue) { return atHome || atVenue; }

        // A T4 record with no far-model row (docs/1002 §6.1): idle from EA's own state. Placeholder on its home lot, teen
        // and up, no role or service, no occupation or school shift window open now.
        public static bool IdleEa(bool phOnHomeLot, bool teenUp, bool roleOrService, bool jobBusy, bool schoolBusy)
        {
            return phOnHomeLot && teenUp && !roleOrService && !jobBusy && !schoolBusy;
        }
        // One occupation (job or school): busy only with a schedule (EA's StartTime >= 0, DayLength > 0, Occupation.cs
        // base -1 = none) whose commute window (CloudedRhHouseholdCore.InWindow) is open now.
        public static bool ShiftBusy(bool has, float start, float dayLength, bool inWindow)
        {
            return has && start >= 0f && dayLength > 0f && inWindow;
        }

        // G5: Sims named in the PJSims Social Clubs data never go fully far (T4 / far take); T3 parking keeps the Sim object.
        readonly Dictionary<ulong, bool> mClub = new Dictionary<ulong, bool>();
        public int ClubCount { get { return mClub.Count; } }
        public void SetClub(IEnumerable<ulong> ids)
        {
            mClub.Clear();
            foreach (ulong id in ids) if (id != 0) mClub[id] = true;
            K[CIds] = mClub.Count;
        }
        public bool ClubKeep(ulong id) { return id != 0 && mClub.ContainsKey(id); }

        public void Clear() { mPending.Clear(); mDrawn.Clear(); mVisited.Clear(); mPlan.Clear(); mClub.Clear(); mLastWake = long.MinValue / 2; }

        // Literal pieces (same names and order as kName, LiveCensusCore.Line's shape) so queue preflight finds the line in the
        // build's strings.
        public string Line(string why)
        {
            return "liveness " + why + ": checks " + K[FChecks] + " short " + K[FShort] + " wakeT4 " + K[FWakeT4] + " wakeT3 " + K[FWakeT3]
                + " push " + K[FPush] + " pushNo " + K[FPushNo] + " vDraws " + K[VDraws] + " vWakes " + K[VWakes] + " vPush " + K[VPush]
                + " vPushNo " + K[VPushNo] + " host " + K[PHost] + " hostNo " + K[PHostNo] + " clubIds " + K[CIds]
                + " clubRefused " + K[CRefused] + " errors " + K[Errors] + " player " + K[Player] + " pending " + mPending.Count;
        }
    }
}
