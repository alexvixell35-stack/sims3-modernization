using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // Game-independent rules of repickmemo / repickmemohh / rolerepush (RepickMemo.cs, docs/994). Self-check:
    // tools/selftest/repickmemo.
    //
    // Memo: one row per (Sim, interaction definition, target). K failures inside the window (from the first counted one)
    // start a block; while it lives, the same pick is refused. A row is dropped when:
    // - the pick succeeded (Ok),
    // - the target changed (the caller's stamp differs: moved, other room or lot, left the world, taken or freed by
    //   another Sim; Test drops the row and passes),
    // - the Sim got a player order (ClearSim),
    // - build/buy mode ended or the world quit (Clear),
    // - the block ended or the clock went back.
    // A failure during a block does not extend it. Bounded: kMax rows, ended rows pruned first, a full table of live
    // blocks is wiped (bounded memory beats a perfect memo).
    public sealed class RepickMemoCore
    {
        public const int kMax = 512;
        // Record results
        public const int kCounted = 0, kBlocked = 1, kNotRecorded = 2;
        // Test results
        public const int kPass = 0, kRefuse = 1, kChanged = 2;

        struct Key : IEquatable<Key>
        {
            public readonly ulong Sim, Target;
            public readonly object Def;
            public Key(ulong sim, object def, ulong target) { Sim = sim; Def = def; Target = target; }
            public bool Equals(Key o) { return Sim == o.Sim && Target == o.Target && ReferenceEquals(Def, o.Def); }
            public override bool Equals(object o) { return o is Key && Equals((Key)o); }
            public override int GetHashCode()
            {
                int d = Def != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Def) : 0;
                return unchecked((int)Sim ^ (int)(Sim >> 32) * 31 ^ (int)Target * 17 ^ (int)(Target >> 32) ^ d * 7);
            }
        }

        // First: tick of the first counted failure of the window; Until > 0: blocked over [BlockFrom, Until)
        sealed class Entry { public long First, BlockFrom, Until, Stamp; public int Fails; }

        readonly Dictionary<Key, Entry> mMemo = new Dictionary<Key, Entry>();
        int mBlocked;  // entries with Until > 0: the cheap "nothing to refuse" test of the hooks

        public int Count { get { return mMemo.Count; } }
        public int BlockedCount { get { return mBlocked; } }

        // stamp: the caller's picture of the target at the failure (a different picture later drops the row)
        public int Record(ulong sim, object def, ulong target, long stamp, long now, long windowTicks, long blockTicks, int k, out int fails)
        {
            fails = 0;
            if (sim == 0 || target == 0 || def == null || windowTicks <= 0 || blockTicks <= 0 || k < 1) return kNotRecorded;
            Key key = new Key(sim, def, target);
            Entry e;
            if (mMemo.TryGetValue(key, out e))
            {
                if (e.Until > 0)
                {
                    if (e.BlockFrom <= now && now < e.Until && e.Stamp == stamp) { fails = e.Fails; return kNotRecorded; }  // not extended
                    Unblock(e);  // ended, clock went back or target changed: start again
                    e.Fails = 0;
                }
                if (e.Fails == 0 || now < e.First || now - e.First >= windowTicks || e.Stamp != stamp) { e.Fails = 0; e.First = now; }
            }
            else
            {
                if (mMemo.Count >= kMax) Prune(now, windowTicks);
                e = new Entry();
                e.First = now;
                mMemo[key] = e;
            }
            e.Stamp = stamp;
            e.Fails++;
            fails = e.Fails;
            if (e.Fails < k) return kCounted;
            e.BlockFrom = now;
            e.Until = now + blockTicks;
            mBlocked++;
            return kBlocked;
        }

        // stamp: the target's picture now. kChanged: the row was dropped (the target changed), the pick passes.
        public int Test(ulong sim, object def, ulong target, long stamp, long now)
        {
            if (mBlocked == 0) return kPass;
            Key key = new Key(sim, def, target);
            Entry e;
            if (!mMemo.TryGetValue(key, out e) || e.Until == 0) return kPass;
            if (now < e.BlockFrom || now >= e.Until) { Unblock(e); mMemo.Remove(key); return kPass; }
            if (e.Stamp != stamp) { Unblock(e); mMemo.Remove(key); return kChanged; }
            return kRefuse;
        }

        // true when a blocked row exists (no stamp check): lets a hook skip reading the target's picture
        public bool IsBlocked(ulong sim, object def, ulong target)
        {
            if (mBlocked == 0) return false;
            Entry e;
            return mMemo.TryGetValue(new Key(sim, def, target), out e) && e.Until > 0;
        }

        // the pick succeeded: its row goes
        public bool Ok(ulong sim, object def, ulong target)
        {
            Key key = new Key(sim, def, target);
            Entry e;
            if (!mMemo.TryGetValue(key, out e)) return false;
            Unblock(e);
            mMemo.Remove(key);
            return true;
        }

        // a player order for the Sim: every row of that Sim goes; returns the rows dropped
        public int ClearSim(ulong sim)
        {
            if (mMemo.Count == 0) return 0;
            List<Key> drop = null;
            foreach (KeyValuePair<Key, Entry> kv in mMemo)
                if (kv.Key.Sim == sim) { if (drop == null) drop = new List<Key>(); drop.Add(kv.Key); }
            if (drop == null) return 0;
            for (int i = 0; i < drop.Count; i++) { Unblock(mMemo[drop[i]]); mMemo.Remove(drop[i]); }
            return drop.Count;
        }

        void Unblock(Entry e)
        {
            if (e.Until == 0) return;
            e.Until = 0;
            e.BlockFrom = 0;
            mBlocked--;
        }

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

        // ---- which failures count (RepickMemo.cs RpmDeQueue) ----
        public const int kSkip = 0, kOther = 1, kRoute = 2, kLeftToAfc = 3, kRolePush = 4;

        // A failed head interaction (DeQueue(false)). autonomous: InteractionFlags.Autonomous; fromSearch: its
        // AutonomySearchType is not None (autonomy scored it); cancelExternal: an ExitReason.CancelExternal bit (player
        // cancel, higher-priority push, script, posture); routeFailed: ExitReason.RouteFailed or the Sim's last plan failed
        // while it was the head; lockRecent: a DestinationPortalLocked plan of the Sim in the last minutes (a privacy door);
        // targetSim: the target is a Sim; targetWide: Terrain or Lot (one id for many places, owned by other switches);
        // household: household, selected or unknown scope; rolePush: pushed by the Sim's role (search type None, the Sim
        // has an assigned role); scored picks are kOther / kRoute / kLeftToAfc, role pushes kRolePush.
        public static int Classify(bool autonomous, bool hidden, bool fromSearch, bool cancelled, bool cancelExternal,
            bool routeFailed, bool lockRecent, bool targetSim, bool targetWide, bool household, bool rolePush)
        {
            if (cancelled || cancelExternal || targetWide || hidden) return kSkip;
            if (!fromSearch)
                return rolePush && routeFailed && !household && !lockRecent ? kRolePush : kSkip;  // script pushes are not picks
            if (!autonomous) return kSkip;
            if (!routeFailed) return kOther;  // in use, failed to start, null value, timed out, test or posture failed
            if (lockRecent && !targetSim) return kSkip;  // a privacy-locked door clears on its own (toilet, bath)
            if (!household && !(lockRecent && targetSim)) return kLeftToAfc;  // NPC route failures: autonomyfailcooldown's
            return kRoute;
        }

        // Search flags of a scoring call: only autonomy's own picks are ever refused (pie menus are UserDirected)
        public static bool AutonomousOffer(bool autonomousFlag, bool userDirectedFlag) { return autonomousFlag && !userDirectedFlag; }
    }
}
