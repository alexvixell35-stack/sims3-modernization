using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of tendskip / tendskiphh (TendSkip.cs, docs/895). Self-check: tools/selftest/tendskip.
    // A short memo of failed targets per Sim and scope: the scope is a run (the interaction instance that wraps the chores)
    // or any other key the caller picks. A later route of the same scope to a remembered target is skipped; another scope
    // or a route that reached the target forgets it.
    public sealed class TendSkipCore
    {
        public const int kGo = 1, kWould = 2, kExempt = 3;
        public const int kMaxRecs = 256;
        public const int kPerSim = 4;  // targets remembered per Sim and scope; the oldest goes first

        // hh is gated by the base switch: household and selected Sims only when both are on
        public static int Decide(bool on, bool hhOn, bool player)
        {
            if (!on) return kWould;
            if (player && !hhOn) return kExempt;
            return kGo;
        }

        sealed class Rec { public int Run; public int N; public readonly ulong[] Obj = new ulong[kPerSim]; }
        readonly Dictionary<ulong, Rec> mRecs = new Dictionary<ulong, Rec>();

        public int Count { get { return mRecs.Count; } }
        public void Clear() { mRecs.Clear(); mRuns.Clear(); }

        // The run key of an instance: a serial per live instance, held by a weak reference and compared by identity. Not
        // the instance's hash code: on this Mono that is its address, and a later instance of the same Sim allocated in the
        // freed slot would read as the same run (review 12-11 M4). 0 = no instance. A full table is dropped (every
        // run then reads as new: memos forgotten, never a wrong skip).
        sealed class RunRef { public System.WeakReference Inst; public int Serial; }
        readonly Dictionary<ulong, RunRef> mRuns = new Dictionary<ulong, RunRef>();
        int mNextRun;
        public int RunOf(ulong sim, object inst)
        {
            if (sim == 0 || inst == null) return 0;
            RunRef r;
            if (mRuns.TryGetValue(sim, out r) && object.ReferenceEquals(r.Inst.Target, inst)) return r.Serial;
            if (mRuns.Count >= kMaxRecs && !mRuns.ContainsKey(sim)) mRuns.Clear();
            if (++mNextRun <= 0) mNextRun = 1;
            r = new RunRef();
            r.Inst = new System.WeakReference(inst);
            r.Serial = mNextRun;
            mRuns[sim] = r;
            return r.Serial;
        }

        static int IndexOf(Rec r, ulong obj)
        {
            for (int i = 0; i < r.N; i++) if (r.Obj[i] == obj) return i;
            return -1;
        }

        // a final route failure of sim to obj inside run; false = not stored (no ids)
        public bool Failed(ulong sim, int run, ulong obj)
        {
            if (sim == 0 || run == 0 || obj == 0) return false;
            Rec r;
            if (!mRecs.TryGetValue(sim, out r))
            {
                if (mRecs.Count >= kMaxRecs) mRecs.Clear();  // bounded: scopes are short, a full table is stale
                r = new Rec();
                mRecs[sim] = r;
            }
            if (r.Run != run) { r.Run = run; r.N = 0; }
            if (IndexOf(r, obj) >= 0) return true;
            if (r.N == kPerSim)
            {
                for (int i = 1; i < kPerSim; i++) r.Obj[i - 1] = r.Obj[i];
                r.N--;
            }
            r.Obj[r.N++] = obj;
            return true;
        }

        // true: sim already failed to reach obj in this run. A record of another run is dropped here.
        public bool Skip(ulong sim, int run, ulong obj)
        {
            Rec r;
            if (sim == 0 || obj == 0 || !mRecs.TryGetValue(sim, out r)) return false;
            if (r.Run != run) { mRecs.Remove(sim); return false; }
            return IndexOf(r, obj) >= 0;
        }

        // the targets sim failed in this run (copied into `into`); the count
        public int Failures(ulong sim, int run, ulong[] into)
        {
            Rec r;
            if (sim == 0 || into == null || !mRecs.TryGetValue(sim, out r) || r.Run != run) return 0;
            int n = r.N < into.Length ? r.N : into.Length;
            for (int i = 0; i < n; i++) into[i] = r.Obj[i];
            return n;
        }

        // the route reached obj: a record for it is wrong now
        public void Reached(ulong sim, int run, ulong obj)
        {
            Rec r;
            if (sim == 0 || !mRecs.TryGetValue(sim, out r) || r.Run != run) return;
            int i = IndexOf(r, obj);
            if (i < 0) return;
            for (int k = i + 1; k < r.N; k++) r.Obj[k - 1] = r.Obj[k];
            r.N--;
            if (r.N == 0) mRecs.Remove(sim);
        }
    }

    // Game-independent rules of tendclip / tendcliphh (TendSkip.cs, docs/895 §2). Self-check: tools/selftest/tendskip.
    // A plant whose route failed: (1) the shared grace, then the same plan again; (2) the plan with only the objects that
    // block it ignored (at most kMaxIgnored; never Sims, walls, doors, stairs, cribs); walked only when it ends at a
    // tending spot (within kEndMax of the plant, on its level), on no Sim and in no crib; (3) otherwise EA's failed route.
    public static class TendClipCore
    {
        public const int kKeep = 0, kGrace = 1, kClip = 2;
        public const int kMaxIgnored = 3;
        public const float kEndMax = 1.6f;   // EA's tending ring starts at 0.7 m from the plant; a clip walk ends within this
        public const float kEndMaxDy = 1f;

        public static int Scope(bool human, bool player, bool on, bool hhOn) { return HhSharedCore.Scope(true, human, player, on, on && hhOn); }

        // an object the clip plan may ignore
        public static bool Ignorable(bool isSim, bool isTarget, bool isPortal, bool isCrib, bool inWorld, bool alreadyIgnored, int ignored)
        {
            return !isSim && !isTarget && !isPortal && !isCrib && inWorld && !alreadyIgnored && ignored < kMaxIgnored;
        }

        // the clip walk's end
        public static bool EndOk(float flatToPlant, float dy, bool simThere, bool crib) { return EndOk(flatToPlant, dy, simThere, crib, kEndMax); }

        // the clip walk's end: within endMax (flat) of the place, on its level, on no Sim, in no crib
        public static bool EndOk(float flat, float dy, bool simThere, bool crib, float endMax)
        {
            if (dy < 0f) dy = -dy;
            return flat >= 0f && flat <= endMax && dy <= kEndMaxDy && !simThere && !crib;
        }

        public static int Step(bool graceOk, bool clipPlanned, bool endOk)
        {
            if (graceOk) return kGrace;
            return clipPlanned && endOk ? kClip : kKeep;
        }

        // A failed plan's "destination portal locked" (RoutePlanResultType 18) read for the clip engine (docs/895 §2a,
        // §2b). The planner gives 18 both for a real lock (a door the Sim's door rule refuses: a player-set lock,
        // a hidden room; a privacy situation that holds for him) and, with no lock at all, when a lane end of a portal on
        // the way fails the native cell test because a footprint covers it (an object or another Sim standing there).
        // kNotPortal: not 18. kLocked: a door rule or a privacy lock holds for this Sim; never clipped. kLaneEnd: no lock
        // holds, so the 18 is an occupied lane end; the engine may ignore the object on it (the cell test skips the route's
        // ignored objects once its cached answer is cleared, GoalStepFailure), never a Sim, the door itself or a wall.
        public const int kNotPortal = 0, kLaneEnd = 1, kLocked = 2;
        public const int kPortalLocked = 18;

        public static int PortalLock(int resultType, bool doorLockedForSim, int privacyLocking)
        {
            if (resultType != kPortalLocked) return kNotPortal;
            return doorLockedForSim || privacyLocking > 0 ? kLocked : kLaneEnd;
        }

        // The room whose privacy situations count for a walk to a place in placeRoom of the lot read (LanePlanClipCore.PrivacyRoom,
        // docs/704 §7). [verified, decompiled] PrivacySituation.OnPortalPathPlan locks only a portal into its owner's room
        // (args.RoomTo); the plant route's valid rooms are the plant's room only (TcPlantRoute), so only that room's privacy can
        // be the 18's lock. A bathroom in use on the way is answered by the replan, which still asks EA's handler at every
        // portal (portals are never ignored). Room unknown: every room (the safe side, as before).
        public static int PrivacyRoom(int placeRoom) { return LanePlanClipCore.PrivacyRoom(placeRoom >= 0, true, placeRoom); }

        // Did the plan that ended with resultType fail in the native goal step, before any search? Then the lane-end
        // answers it cached are still in the routing world's search scratch (docs/895 §2b): the lane cell test keeps a
        // cell's class keyed only by its query flags, not by the route's ignore list, and only a search clears it. A plan
        // planned again right after with another object ignored reads the old answer, so it is preceded by a probe plan.
        // 10 = no destination (every goal rejected), 11-15 = the destination generators' own codes, 18 = destination portal
        // locked. 16 (no path) comes from the search itself, which clears the scratch.
        public static bool GoalStepFailure(int resultType)
        {
            return resultType == kPortalLocked || (resultType >= 10 && resultType <= 15);
        }
    }
}
