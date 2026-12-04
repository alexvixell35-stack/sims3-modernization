using System.Collections.Generic;

namespace Ts3Fixes
{
    // One-instance guard (FS-5 of docs/340 §6.3; rule docs/324 §5.5, docs/355 §4 line 1): the decision, without game types,
    // checked offline by tools/selftest/farinst. Per SimDescriptionId a build state: none, building (a caller is inside EA's
    // SimDescription.Instantiate body), live (EA's CreatedSim is set). Live is EA's own field, not a copy, so a stale Sim's
    // dispose cannot clear it here (that side is docs/612 simdisposelink). One table row per build in progress, written by the
    // choke point only and dropped by its builder.
    public sealed class FarInstCore
    {
        // Pass: EA's path (the Sim exists; EA's first line returns it). Exempt: household / selected / unknown scope at the
        // choke point, EA's path. Live: the description's Sim, no build. Wait: another task is building it; wait for that Sim.
        // Build: this call builds (the choke point marks it). Beside: switch off and another build is in progress; EA's path,
        // counted. Refuse: the queue was sent a household / selected / unknown-scope description; nothing is built. NoWait:
        // another build is in progress but this call cannot wait for it (same task, a context that cannot yield, or the wait
        // cap); EA's path, counted.
        public const int kPass = 0, kExempt = 1, kLive = 2, kWait = 3, kBuild = 4, kBeside = 5, kRefuse = 6, kNoWait = 7;

        readonly Dictionary<ulong, long> mBuilding = new Dictionary<ulong, long>();  // SimDescriptionId -> builder's task

        public int Count { get { return mBuilding.Count; } }
        public bool Building(ulong id) { return mBuilding.ContainsKey(id); }

        // queue: the far queue's build call (FS-11), which never starts a build beside one in progress, so a deferred age-up's
        // own instantiate always goes first and the queue's op becomes a no-op promotion. The table is kept with the switch
        // off too (no wait, no other change), so the off arm can count the case it would have blocked.
        public int Decide(ulong id, long task, bool on, bool player, bool live, bool canWait, bool queue)
        {
            if (player) return queue ? kRefuse : kExempt;
            if (live) return queue ? kLive : kPass;
            long owner;
            if (!mBuilding.TryGetValue(id, out owner)) return kBuild;
            if (!on) return kBeside;
            return owner != task && canWait ? kWait : kNoWait;
        }

        // After a wait: the first build's Sim; still building at the cap: the row is taken as stale (a builder killed without
        // its finally), dropped, and this call takes EA's path unmarked; the first build failed: this caller builds (no yield
        // between the wait and the mark, so no third caller gets in).
        public int AfterWait(ulong id, bool live)
        {
            if (live) return kLive;
            if (mBuilding.Remove(id)) return kNoWait;
            return kBuild;
        }

        public void Begin(ulong id, long task) { mBuilding[id] = task; }

        // Only the builder's own row is dropped (after a capped wait a later builder may own the id's row).
        public void End(ulong id, long task)
        {
            long owner;
            if (mBuilding.TryGetValue(id, out owner) && owner == task) mBuilding.Remove(id);
        }

        public void Clear() { mBuilding.Clear(); }
    }
}
