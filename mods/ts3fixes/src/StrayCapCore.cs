using System;

namespace Ts3Fixes
{
    // Game-independent rules of straycap (StrayCap.cs, docs/2051). Self-check: tools/selftest/straycap.
    // EA instantiates only pool members, so a pool that holds no more than its cap can never put more than the cap in the
    // world: every rule below starts with that test (Within) and then EA runs as it is, with no walk of ours.
    public static class StrayCapCore
    {
        // The cap of a type: EA's pool maximum (PetPoolConfig.Range[1], which NRaas Register overwrites with its
        // "Maximum ..." setting), 0 when the type's own off value is set (StrayPets.kMaxStraysInWorld <= 0 for strays,
        // UnicornPool.kChanceOfSpawningUnicorn <= 0 for the unicorn). No config: -1, no cap known, EA's behaviour.
        public static int Cap(bool hasConfig, int poolMax, bool off)
        {
            if (!hasConfig) return -1;
            if (off) return 0;
            return poolMax < 0 ? 0 : poolMax;
        }

        public static bool Within(int cap, int poolCount) { return cap < 0 || poolCount <= cap; }

        // One more member may be instantiated: active = the other members already instantiated (leaving ones too, they
        // are still in the world) or holding a role (deer, raccoons).
        public static bool MaySpawn(int cap, int poolCount, int active) { return Within(cap, poolCount) || active < cap; }

        // WildHorsePool.HerdBehaviorCallback calls SpawnWildHorse for every pool horse not in the world. One more horse
        // may come while the other horses out stay under the cap; one slot is held for the lead horse while it is out,
        // since only the lead moves the herd to another lot.
        public static bool HerdMay(int cap, int poolCount, int others, bool leadOut, bool isLead)
        {
            if (Within(cap, poolCount)) return true;
            return others + (leadOut && !isLead ? 1 : 0) < cap;
        }

        // How many more instantiated members to send home: those over the cap, minus those already leaving. reserve = 1
        // keeps a slot for a lead horse that is out (HerdMay lets only the lead into it), else a full herd never moves.
        public static int Excess(int cap, int poolCount, int instantiated, int leaving, int reserve)
        {
            if (Within(cap, poolCount)) return 0;
            return Math.Max(0, instantiated - leaving - Math.Max(0, cap - reserve));
        }

        // A deer or raccoon at role time. rank = the pool members holding a role before it, in pool order. One that is
        // in no pool (Register removed it from the pool and it kept its role) stays only while the pool's own role
        // holders leave room.
        public static bool RoleKeep(int cap, int poolCount, bool inPool, int rank, int poolActive)
        {
            if (cap < 0) return true;
            if (inPool) return Within(cap, poolCount) || rank < cap;
            return poolActive < cap;
        }

        // The once-per-load orphan sweep: an animal with a Sim, in the pet household, in no pool, not player scope, not a
        // deer or raccoon in a live role, not busy with a player Sim and not already leaving.
        public static bool Orphan(bool animal, bool petHousehold, bool inPool, bool player, bool liveRole, bool busy, bool leaving)
        {
            return animal && petHousehold && !inPool && !player && !liveRole && !busy && !leaving;
        }
    }
}
