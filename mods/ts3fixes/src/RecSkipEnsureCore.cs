using System;

namespace Ts3Fixes
{
    // RecordSkip player path, pure half (tools/selftest/recskipensure): may a player change (buy, build, bulldoze) start now?
    // Fail closed: allowed only when every record of the lot is live and, if anything was paged in, had a tick to join.
    public static class RecSkipEnsureCore
    {
        // the game's mscorlib has no Func or parameterless Action
        public delegate int IntFn();
        public delegate long LongFn();
        public delegate bool BoolFn();
        public delegate void VoidFn();
        public const int Busy = -6;
        public const int NotReady = -3;   // the world's record file is not open yet: temporary, like Busy
        public const long TimeoutMs = 5000;
        // check for the mutants: --check "node tools/selftest/recskipensure/run.ts"
        // mutant: ["join wait ignores unjoined","w.Before = joined != null ? joined() : pagedIn();","w.Before = pagedIn();"]
        // mutant: ["waiter before-state ignored","w.Clean = joined == null || pagedIn() == joined();","w.Clean = true;"]
        // mutant: ["busy wait not rechecked","w.Clean = w.Joined == null || w.PagedIn() == w.Joined();",""]
        // mutant: ["waiter total not recorded","sWaitPaged = w.Clean ? w.PagedIn() : -1;",""]
        // mutant: ["second caller needs all joined"," || pagedIn() == sWaitPaged",""]
        // mutant: ["second caller ignores unjoined","(joined == null || pagedIn() == joined() || pagedIn() == sWaitPaged)","true"]
        // mutant: ["waiter lot not refreshed","|| outBefore > 0",""]
        // mutant: ["listed lot not refreshed","listed.Remove(lot) || ",""]
        // mutant: ["failure not flagged","Failed = rc != 0 && rc != Busy && rc != NotReady;",""]
        // mutant: ["not ready counts as failed"," && rc != NotReady;",";"]
        // mutant: ["owned lot is a target","!owned && ","true && "]
        // mutant: ["occupied lot is a target","|| !household","|| true"]
        // mutant: ["one failing lot refuses all","if (rc != 0) failed.Add(lot);","if (rc != 0) return rc;"]
        // mutant: ["failing lot not blocked","if (rc != 0) failed.Add(lot);",""]
        // mutant: ["busy lot taken as failed","if (rc == Busy || rc == NotReady) return rc;",""]
        // mutant: ["block not cleared","foreach (ulong lot in lots) sBlocked.Remove(lot);",""]
        // mutant: ["block survives a world change","epoch == sBlockedEpoch && ",""]
        // mutant: ["pass for any lot","sPassed.Contains(lot) && ",""]
        // mutant: ["pass survives a world change","epoch == sPassEpoch && ",""]
        // mutant: ["pass ignores records out"," && outOf(lot) == 0;",";"]
        // mutant: ["pass not cleared","{ sPassed.Remove(lot); }","{ }"]
        // Resort purchase (BecomeResortOwner): the target is picked inside EA's method, so every lot it could change is loaded first
        public static bool Target(bool owned, bool community, bool household, bool free) { return !owned && (free || community || !household); }

        // pages in each target; one that cannot load goes into failed and does not stop the others
        public static int Several(System.Collections.Generic.List<ulong> targets, LotFn page, System.Collections.Generic.List<ulong> failed)
        {
            foreach (ulong lot in targets)
            {
                if (failed.Contains(lot)) continue;
                int rc = page(lot);
                if (rc == Busy || rc == NotReady) return rc;
                if (rc != 0) failed.Add(lot);
            }
            return 0;
        }

        // lots this purchase must neither convert nor buy; the epoch drops what a task that died with its world left behind
        static readonly System.Collections.Generic.List<ulong> sBlocked = new System.Collections.Generic.List<ulong>();
        static int sBlockedEpoch;
        public static void Block(System.Collections.Generic.List<ulong> lots, int epoch)
        {
            if (epoch != sBlockedEpoch) { sBlocked.Clear(); sBlockedEpoch = epoch; }
            sBlocked.AddRange(lots);
        }
        public static void Unblock(System.Collections.Generic.List<ulong> lots) { foreach (ulong lot in lots) sBlocked.Remove(lot); }
        public static bool Blocked(ulong lot, int epoch) { return epoch == sBlockedEpoch && sBlocked.Contains(lot); }

        // lots a gate already cleared for an action whose EA code reaches a second gate (evict, then bulldoze): the second one
        // must not refuse after the eviction. Only while nothing of the lot is out again, in the same world
        static readonly System.Collections.Generic.List<ulong> sPassed = new System.Collections.Generic.List<ulong>();
        static int sPassEpoch;
        public static void Pass(ulong lot, int epoch)
        {
            if (epoch != sPassEpoch) { sPassed.Clear(); sPassEpoch = epoch; }
            sPassed.Add(lot);
        }
        public static void Unpass(ulong lot) { sPassed.Remove(lot); }
        public static bool Passed(ulong lot, int epoch, LotFn outOf) { return epoch == sPassEpoch && sPassed.Contains(lot) && outOf(lot) == 0; }

        static ulong sWaitLot;      // the lot it waits on, 0 = all
        static int sWaitPaged;      // page-in total the waiter owns; -1 = something else was not joined before its step
        static long sWaitAt = -1;   // a wait in progress; a stamp older than twice the timeout belonged to a task that died with its world

        public static bool Waiting(long now) { return sWaitAt >= 0 && now - sWaitAt < 2 * TimeoutMs; }

        // the last End was refused because the records cannot page in, not because it is busy or still joining
        public static bool Failed;

        // Lots whose cached values an allowed gate refreshes itself: the drain's refresh skips while a gate waits or the drain's
        // own page-ins have not joined, and EA reads the values right after the answer (PurchaseVenue prices the lot).
        // Only after an allow: the gated lot (0 = every listed lot with nothing out) has its objects joined then
        public delegate int LotFn(ulong lot);
        public static System.Collections.Generic.List<ulong> Gated(ulong lot, int outBefore, System.Collections.Generic.List<ulong> listed, LotFn outOf)
        {
            System.Collections.Generic.List<ulong> r = new System.Collections.Generic.List<ulong>();
            if (lot != 0) { if (listed.Remove(lot) || outBefore > 0) r.Add(lot); }
            else for (int i = listed.Count - 1; i >= 0; i--) if (outOf(listed[i]) == 0) { r.Add(listed[i]); listed.RemoveAt(i); }
            return r;
        }

        // A gate that may wait. The caller sleeps, not this class, and holds only the token: a save writes the sleeping stack, so
        // nothing of ours that cannot be saved may be on it (docs/1016 19.2). Delegates stay in this table.
        sealed class Wait
        {
            public IntFn Step, PagedIn, Joined; public BoolFn CanYield, Cancelled; public LongFn Clock;
            public ulong Lot; public long Start, Seen; public int Before;
            public bool Clean, JoinTick, Done, Allow, Failed;
        }
        static readonly System.Collections.Generic.Dictionary<long, Wait> sWaits = new System.Collections.Generic.Dictionary<long, Wait>();
        static long sToken = System.DateTime.UtcNow.Ticks;   // never reused: a token in a save from another process is older than this
        static long sWaitOwner;
        public static int Count { get { return sWaits.Count; } }

        // world quit and load: every waiting gate of the old world is refused
        public static void Clear() { sWaits.Clear(); sWaitAt = -1; }

        static Wait Find(long token, ulong lot) { Wait w; return sWaits.TryGetValue(token, out w) && w.Lot == lot ? w : null; }
        public static bool Has(long token, ulong lot) { return Find(token, lot) != null; }
        // true = the caller sleeps once, then calls Slept
        public static bool Pending(long token, ulong lot) { Wait w = Find(token, lot); return w != null && !w.Done; }

        // joined: page-in total that has had its tick (the drain takes records off before their objects join)
        // step: pages in, returns records still out (0 = complete), Busy or another negative; pagedIn: running total of page-ins
        public static long Begin(IntFn step, IntFn pagedIn, BoolFn canYield, LongFn clockMs, BoolFn cancelled, ulong lot = 0, IntFn peek = null, IntFn joined = null)
        {
            long token = ++sToken;
            Wait w = new Wait { Step = step, PagedIn = pagedIn, Joined = joined, CanYield = canYield, Cancelled = cancelled, Clock = clockMs, Lot = lot };
            try
            {
                w.Start = w.Seen = clockMs();
                // a destroyed Sim's gate is never resumed: what was not stepped for twice the timeout goes
                System.Collections.Generic.List<long> dead = new System.Collections.Generic.List<long>();
                foreach (System.Collections.Generic.KeyValuePair<long, Wait> e in sWaits) if (w.Start - e.Value.Seen >= 2 * TimeoutMs) dead.Add(e.Key);
                foreach (long t in dead) sWaits.Remove(t);
                sWaits[token] = w;
                if (Waiting(w.Start))   // while one waits: a repeat is blocked, another lot that is complete passes
                {
                    w.Done = true;
                    w.Allow = lot != 0 && sWaitLot != 0 && lot != sWaitLot && peek() == 0
                        && (joined == null || pagedIn() == joined() || pagedIn() == sWaitPaged);
                    return token;
                }
                w.Before = joined != null ? joined() : pagedIn();
                w.Clean = joined == null || pagedIn() == joined();
                Advance(token, w, step());
            }
            catch (Exception) { sWaits[token] = w; w.Failed = true; Finish(token, w, false); }
            return token;
        }

        static void Advance(long token, Wait w, int rc)
        {
            if (!(rc == Busy && w.CanYield() && w.Clock() - w.Start < TimeoutMs))
            {
                w.Failed = rc != 0 && rc != Busy && rc != NotReady;
                if (rc != 0) { Finish(token, w, false); return; }
                if (w.PagedIn() == w.Before) { Finish(token, w, true); return; }
                if (!w.CanYield()) { Finish(token, w, false); return; }   // the created objects join a tick later: the player tries again
                w.JoinTick = true;
            }
            sWaitOwner = token; sWaitAt = w.Start; sWaitLot = w.Lot; sWaitPaged = w.Clean ? w.PagedIn() : -1;
        }

        static void Finish(long token, Wait w, bool allow)
        {
            w.Done = true; w.Allow = allow;
            if (sWaitOwner == token) sWaitAt = -1;
        }

        // after the caller's sleep
        public static void Slept(long token, ulong lot)
        {
            Wait w = Find(token, lot);
            if (w == null || w.Done) return;
            try
            {
                w.Seen = w.Clock();
                if (w.Cancelled()) { Finish(token, w, false); return; }
                if (w.JoinTick) { Finish(token, w, true); return; }
                w.Clean = w.Joined == null || w.PagedIn() == w.Joined();
                Advance(token, w, w.Step());
            }
            catch (Exception) { w.Failed = true; Finish(token, w, false); }
        }

        // the answer, and the entry goes. No entry (world quit, a load, another process): refused
        public static bool End(long token, ulong lot)
        {
            Failed = false;
            Wait w = Find(token, lot);
            if (w == null) return false;
            if (!w.Done) Finish(token, w, false);
            sWaits.Remove(token);
            Failed = w.Failed;
            return w.Allow;
        }
    }
}
