using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rule of objfailmemo (ObjFailMemo.cs, docs/650). Self-check: tools/selftest/objfailmemo.
    // A (Sim, object) pair collects route-plan failures with no path (RoutePlanResultType 16), no destination (10) or a
    // locked destination portal (18). Plans of one interaction instance count once (EA replans the same attempt several
    // times). K failures inside the window (from the first counted one) start a block of blockTicks; while it lives, the
    // pair's autonomous picks are refused. User-directed and pushed picks always pass. A caller may pass a Sim as exempt:
    // never recorded, never refused (the game side exempts nobody, docs/1024). A failure during a block does not extend
    // it; after the block, or after a successful route (Forget), the pair starts again from zero.
    public sealed class ObjFailMemoCore
    {
        public const int kMax = 512;
        public const int kNoDestination = 10, kNoPath = 16, kPortalLocked = 18;  // RoutePlanResultType values
        // Record results
        public const int kCounted = 0, kBlocked = 1, kExempt = 2, kNotRecorded = 3, kSameAttempt = 4;
        // Test results
        public const int kPass = 0, kRefuse = 1, kPassExempt = 2;

        struct Key : IEquatable<Key>
        {
            public readonly ulong Sim, Obj;
            public Key(ulong sim, ulong obj) { Sim = sim; Obj = obj; }
            public bool Equals(Key o) { return Sim == o.Sim && Obj == o.Obj; }
            public override bool Equals(object o) { return o is Key && Equals((Key)o); }
            public override int GetHashCode() { return unchecked((int)Sim ^ (int)(Sim >> 32) * 31 ^ (int)Obj * 17 ^ (int)(Obj >> 32)); }
        }

        // First: tick of the first counted failure of the current window; Until > 0: blocked over [BlockFrom, Until)
        sealed class Entry { public long First, BlockFrom, Until; public int Fails, LastAttempt; }

        readonly Dictionary<Key, Entry> mMemo = new Dictionary<Key, Entry>();
        int mBlocked;  // entries with Until > 0 (cheap "nothing to refuse" test for the autonomy hook)

        public int Count { get { return mMemo.Count; } }
        public int BlockedCount { get { return mBlocked; } }

        public static bool Fails(int result) { return result == kNoPath || result == kNoDestination || result == kPortalLocked; }

        // attempt: a key of the failing interaction instance (0 = unknown, always counted). Fails of the pair after the
        // call are returned in fails.
        public int Record(ulong sim, ulong obj, bool exempt, int result, int attempt, long now, long windowTicks, long blockTicks, int k, out int fails)
        {
            fails = 0;
            if (!Fails(result) || sim == 0 || obj == 0 || windowTicks <= 0 || blockTicks <= 0 || k < 1) return kNotRecorded;
            if (exempt) return kExempt;
            Key key = new Key(sim, obj);
            Entry e;
            if (mMemo.TryGetValue(key, out e))
            {
                if (e.Until > 0)
                {
                    if (e.BlockFrom <= now && now < e.Until) { fails = e.Fails; return kNotRecorded; }  // blocked: not extended
                    Unblock(e);  // block over (or the clock went back): start again
                    e.Fails = 0;
                }
                else if (e.Fails > 0 && attempt != 0 && attempt == e.LastAttempt && e.First <= now && now - e.First < windowTicks)
                { fails = e.Fails; return kSameAttempt; }
                if (e.Fails == 0 || now < e.First || now - e.First >= windowTicks) { e.Fails = 0; e.First = now; }
            }
            else
            {
                if (mMemo.Count >= kMax) Prune(now, windowTicks);
                e = new Entry();
                e.First = now;
                mMemo[key] = e;
            }
            e.Fails++;
            e.LastAttempt = attempt;
            fails = e.Fails;
            if (e.Fails < k) return kCounted;
            e.BlockFrom = now;
            e.Until = now + blockTicks;
            mBlocked++;
            return kBlocked;
        }

        public int Test(ulong sim, ulong obj, bool autonomous, bool exempt, long now)
        {
            if (!autonomous || mBlocked == 0) return kPass;
            Key key = new Key(sim, obj);
            Entry e;
            if (!mMemo.TryGetValue(key, out e) || e.Until == 0) return kPass;
            if (now < e.BlockFrom || now >= e.Until) { Unblock(e); mMemo.Remove(key); return kPass; }
            return exempt ? kPassExempt : kRefuse;
        }

        public void Forget(ulong sim, ulong obj)
        {
            Key key = new Key(sim, obj);
            Entry e;
            if (!mMemo.TryGetValue(key, out e)) return;
            Unblock(e);
            mMemo.Remove(key);
        }

        void Unblock(Entry e)
        {
            if (e.Until == 0) return;
            e.Until = 0;
            e.BlockFrom = 0;
            mBlocked--;
        }

        // drops ended blocks and stale windows; a full table of live blocks is wiped (bounded memory beats a perfect memo)
        void Prune(long now, long windowTicks)
        {
            List<Key> old = new List<Key>();
            foreach (KeyValuePair<Key, Entry> kv in mMemo)
            {
                Entry e = kv.Value;
                bool dead = e.Until > 0 ? (now < e.BlockFrom || now >= e.Until) : (now < e.First || now - e.First >= windowTicks);
                if (dead) old.Add(kv.Key);
            }
            for (int i = 0; i < old.Count; i++) { Unblock(mMemo[old[i]]); mMemo.Remove(old[i]); }
            if (mMemo.Count >= kMax) Clear();
        }

        public void Clear() { mMemo.Clear(); mBlocked = 0; }

        // a clouded lot paged in: its objects were created again under their old ids, so what a Sim failed on before the lot
        // left says nothing about them. Every pair of these objects goes (counts and blocks); returns the pairs dropped.
        public int ForgetObjects(Dictionary<ulong, bool> objs)
        {
            if (objs == null || objs.Count == 0 || mMemo.Count == 0) return 0;
            List<Key> gone = new List<Key>();
            foreach (KeyValuePair<Key, Entry> kv in mMemo) if (objs.ContainsKey(kv.Key.Obj)) gone.Add(kv.Key);
            for (int i = 0; i < gone.Count; i++) { Unblock(mMemo[gone[i]]); mMemo.Remove(gone[i]); }
            return gone.Count;
        }

        // objfailmemohh (docs/939 §3): a household Sim's failure counts only when it is structural: no path at all and no
        // blocker named (a Sim, an object or a locked portal in the way is transient and never counts)
        public static bool HhCounts(int result, bool blockerNone) { return result == kNoPath && blockerNone; }
    }
}
// mutants for gate-check --run-mutants (check: node tools/selftest/objfailmemo/run.ts && node tools/selftest/kids/run.ts)
// mutant: ["objfail: exempt Sim recorded","if (exempt) return kExempt;",""]
// mutant: ["objfail: exempt Sim refused","return exempt ? kPassExempt : kRefuse;","return kRefuse;"]
// mutant: ["objfail: user pick refused","if (!autonomous || mBlocked == 0) return kPass;","if (mBlocked == 0) return kPass;"]
// mutant: ["objfail: replans counted","attempt != 0 && attempt == e.LastAttempt","false"]
// mutant: ["objfail: unknown attempt is the same","attempt != 0 && attempt == e.LastAttempt","attempt == e.LastAttempt"]
// mutant: ["objfail: block extended","{ fails = e.Fails; return kNotRecorded; }","{ e.Until = now + blockTicks; fails = e.Fails; return kNotRecorded; }"]
// mutant: ["objfail: window never ends","now < e.First || now - e.First >= windowTicks) { e.Fails = 0;","now < e.First) { e.Fails = 0;"]
// mutant: ["objfail: block one failure late","if (e.Fails < k) return kCounted;","if (e.Fails <= k) return kCounted;"]
// mutant: ["objfail: block never ends","if (now < e.BlockFrom || now >= e.Until) { Unblock(e);","if (now < e.BlockFrom) { Unblock(e);"]
// mutant: ["objfail: locked portal ignored"," || result == kPortalLocked; }","; }"]
// mutant: ["objfail: full table keeps growing","if (mMemo.Count >= kMax) Clear();",""]
// mutant: ["objfail: page-in forgets nothing","if (objs.ContainsKey(kv.Key.Obj)) gone.Add(kv.Key);",""]
// mutant: ["objfail: page-in forgets all","if (objs.ContainsKey(kv.Key.Obj)) gone.Add(kv.Key);","gone.Add(kv.Key);"]
// mutant: ["objfail: forgotten block still counted","{ Unblock(mMemo[gone[i]]); mMemo.Remove(gone[i]); }","{ mMemo.Remove(gone[i]); }"]
// mutant: ["objfail: household failure with a blocker counts","return result == kNoPath && blockerNone;","return result == kNoPath;"]
