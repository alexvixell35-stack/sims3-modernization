using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of tendskip / tendskiphh (TendSkip.cs, docs/895). Self-check: tools/selftest/tendskip.
    // A short memo of failed targets per Sim and scope: the scope is a run (the interaction instance that wraps the chores)
    // or any other key the caller picks (rakeskip: the sim hour). A later route of the same scope to a remembered target is skipped; another scope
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
        public void Clear() { mRecs.Clear(); }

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

        // rakeskip: one leaf tile as a memo key (lot, tile x/z, level); never 0
        public static ulong TileKey(ulong lotId, int x, int z, int level)
        {
            unchecked
            {
                ulong k = lotId * 1000003UL;
                k ^= ((ulong)(uint)x << 32) | ((ulong)(ushort)z << 8) | (byte)(sbyte)level;
                return k == 0 ? 1UL : k;
            }
        }

        // rakeskip: the scope of a memo entry is the sim hour (1-based, so never 0): a failed tile is left alone for the
        // rest of that hour (0-60 sim minutes), then tried again
        public static int HourScope(long ticks, long ticksPerHour)
        {
            if (ticksPerHour <= 0 || ticks < 0) return 1;
            return (int)((ticks / ticksPerHour) % 1000000L) + 1;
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

    // Game-independent rules of choreclip / chorecliphh (ChoreClip.cs, docs/895 §9). Self-check: tools/selftest/tendskip.
    // The clip engine of tendclip for the other chores whose route is a ring or a jig, not an object's routing slot (those
    // are blockeduse's): a failed plan waits the shared grace and is planned again, then planned with only the objects that
    // block it ignored (TendClipCore.Ignorable, at most 3) and walked only when it ends where the chore is done from.
    public static class ChoreClipCore
    {
        public const int kNone = 0, kFloor = 1, kSmall = 2, kRake = 3, kFirePit = 4;
        public const int kKinds = 5;

        public static int Scope(bool kind, bool human, bool player, bool on, bool hhOn) { return HhSharedCore.Scope(kind, human, player, on, on && hhOn); }

        // The kind of a failed plan. slotRoute: the plan went to routing slots; rakeJig: a rake's route to its own jig's
        // slot; fire / floor / small / plant: reachuse's kinds of the running interaction; toy: a toy-box toy as target;
        // firePit: a fire pit as target.
        //   floor    mop a puddle or a burnt tile (Terrain.Mopping: a ring from 1 m)
        //   small    pick up or clean away a thing on the floor (trash, ash, newspaper, dishes, toys: a ring from 0.5 m)
        //   rake     rake a leaf tile (LeafPile.Rake: the slot of the jig the rake placed on the tile)
        //   firepit  any fire pit chore (FirePit.RouteToFireplace: a ring at 1.1 m)
        // Not: plants (tendclip's), fires (reachuse's 4 m reach), other routing slots (blockeduse's).
        // A failed plan choreclip takes: reachuse's kinds (no destination, places all obstructed, no path, a Sim on the
        // place) and an 18 that is an occupied lane end (TendClipCore.PortalLock kLaneEnd); a locked 18 stays EA's.
        public static bool PlanKind(int resultType, int portalLock)
        {
            return ReachUseCore.PlanKind(resultType) || (resultType == TendClipCore.kPortalLocked && portalLock == TendClipCore.kLaneEnd);
        }

        public static int Kind(bool slotRoute, bool rakeJig, bool fire, bool floor, bool small, bool plant, bool toy, bool firePit)
        {
            if (rakeJig) return slotRoute ? kRake : kNone;
            if (slotRoute || fire || plant) return kNone;
            if (floor) return kFloor;
            if (small || toy) return kSmall;
            return firePit ? kFirePit : kNone;
        }

        // Farthest a clip walk may end from where the chore is done (flat, metres). Ring kinds: EA's ring starts at
        // 0.5-1.1 m, so 1.6 m is the ring plus a step, as tendclip. The rake: its jig's slot itself.
        public static float EndMax(int kind)
        {
            switch (kind)
            {
                case kFloor: case kSmall: case kFirePit: return 1.6f;
                case kRake: return 0.5f;
                default: return 0f;
            }
        }

        public static string Name(int kind)
        {
            switch (kind)
            {
                case kFloor: return "floor";
                case kSmall: return "small";
                case kRake: return "rake";
                case kFirePit: return "firepit";
                default: return "none";
            }
        }

        // the clip walk's end: within endMax (flat) of the place, on its level, on no Sim, in no crib
        public static bool EndOk(float flat, float dy, bool simThere, bool crib, float endMax) { return TendClipCore.EndOk(flat, dy, simThere, crib, endMax); }
    }
}
// mutant: ["household skipped without the hh switch","if (player && !hhOn) return kExempt;",""]
// mutant: ["off still acts","if (!on) return kWould;",""]
// mutant: ["memo outlives its run","if (r.Run != run) { mRecs.Remove(sim); return false; }",""]
// mutant: ["reached plant still skipped","if (r.N == 0) mRecs.Remove(sim);","if (r.N == 0) { r.N = 1; }"]
// mutant: ["clip walk ignores a Sim","return !isSim && !isTarget && !isPortal","return !isTarget && !isPortal"]
// mutant: ["real lock clipped","return doorLockedForSim || privacyLocking > 0 ? kLocked : kLaneEnd;","return privacyLocking > 0 ? kLocked : kLaneEnd;"]
// mutant: ["clip walk ends on a Sim","dy <= kEndMaxDy && !simThere && !crib;","dy <= kEndMaxDy && !crib;"]
