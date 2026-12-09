using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of tendskip / tendskiphh (TendSkip.cs, docs/895). Self-check: tools/selftest/tendskip.
    // A short memo of failed targets per Sim and scope: the scope is a run (the interaction instance that wraps the chores)
    // or any other key the caller picks (fridgeskip: the Put Away interaction; rakeskip: the sim hour). A later route of
    // the same scope to a remembered target is skipped; another scope or a route that reached the target forgets it.
    // Shared by tendskip (plants), fridgeskip (FridgeSkip.cs: fridges) and rakeskip (RakeSkip.cs: leaf tiles).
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

    // Game-independent rules of tendclip / tendcliphh (TendSkip.cs, docs/895 §5). Self-check: tools/selftest/tendskip.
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
        public static bool EndOk(float flatToPlant, float dy, bool simThere, bool crib)
        {
            if (dy < 0f) dy = -dy;
            return flatToPlant >= 0f && flatToPlant <= kEndMax && dy <= kEndMaxDy && !simThere && !crib;
        }

        public static int Step(bool graceOk, bool clipPlanned, bool endOk)
        {
            if (graceOk) return kGrace;
            return clipPlanned && endOk ? kClip : kKeep;
        }
    }
}
