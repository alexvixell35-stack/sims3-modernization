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
            // mutant: ["straycap: no config capped at 0", "if (!hasConfig) return -1;", "if (!hasConfig) return 0;"]
            // mutant: ["straycap: the off value ignored", "if (off) return 0;", "if (false) return 0;"]
            // mutant: ["straycap: a negative maximum kept", "return poolMax < 0 ? 0 : poolMax;", "return poolMax;"]
            if (!hasConfig) return -1;
            if (off) return 0;
            return poolMax < 0 ? 0 : poolMax;
        }

        // mutant: ["straycap: no cap known counts as over", "return cap < 0 || poolCount <= cap;", "return poolCount <= cap;"]
        // mutant: ["straycap: a pool at its cap checked", "return cap < 0 || poolCount <= cap;", "return cap < 0 || poolCount < cap;"]
        public static bool Within(int cap, int poolCount) { return cap < 0 || poolCount <= cap; }

        // One more member may be instantiated: active = the other members already instantiated (leaving ones too, they
        // are still in the world) or holding a role (deer, raccoons).
        // mutant: ["straycap: spawn while the pool has a member (EA)", "return Within(cap, poolCount) || active < cap;", "return active < poolCount;"]
        // mutant: ["straycap: one past the cap spawns", "return Within(cap, poolCount) || active < cap;", "return Within(cap, poolCount) || active <= cap;"]
        public static bool MaySpawn(int cap, int poolCount, int active) { return Within(cap, poolCount) || active < cap; }

        // WildHorsePool.HerdBehaviorCallback calls SpawnWildHorse for every pool horse not in the world. One more horse
        // may come while the other horses out stay under the cap; one slot is held for the lead horse while it is out,
        // since only the lead moves the herd to another lot.
        public static bool HerdMay(int cap, int poolCount, int others, bool leadOut, bool isLead)
        {
            if (Within(cap, poolCount)) return true;
            // mutant: ["straycap: no slot held for the lead horse", "return others + (leadOut && !isLead ? 1 : 0) < cap;", "return others < cap;"]
            // mutant: ["straycap: a herd horse past the cap", "return others + (leadOut && !isLead ? 1 : 0) < cap;", "return others + (leadOut && !isLead ? 1 : 0) <= cap;"]
            return others + (leadOut && !isLead ? 1 : 0) < cap;
        }

        // How many more instantiated members to send home: those over the cap, minus those already leaving. reserve = 1
        // keeps a slot for a lead horse that is out (HerdMay lets only the lead into it), else a full herd never moves.
        public static int Excess(int cap, int poolCount, int instantiated, int leaving, int reserve)
        {
            if (Within(cap, poolCount)) return 0;
            // mutant: ["straycap: trim keeps no slot for the lead", "Math.Max(0, cap - reserve)", "cap"]
            // mutant: ["straycap: leaving members sent home again", "instantiated - leaving - ", "instantiated - "]
            return Math.Max(0, instantiated - leaving - Math.Max(0, cap - reserve));
        }

        // A deer or raccoon at role time. rank = the pool members holding a role before it, in pool order. One that is
        // in no pool (Register removed it from the pool and it kept its role) stays only while the pool's own role
        // holders leave room.
        public static bool RoleKeep(int cap, int poolCount, bool inPool, int rank, int poolActive)
        {
            // mutant: ["straycap: no cap known ends roles", "if (cap < 0) return true;", "if (false) return true;"]
            // mutant: ["straycap: one role past the cap kept", "return Within(cap, poolCount) || rank < cap;", "return Within(cap, poolCount) || rank <= cap;"]
            // mutant: ["straycap: a role outside every pool always kept", "return poolActive < cap;", "return true;"]
            if (cap < 0) return true;
            if (inPool) return Within(cap, poolCount) || rank < cap;
            return poolActive < cap;
        }

        // The once-per-load orphan sweep: an animal with a Sim, in the pet household, in no pool, not player scope, not a
        // deer or raccoon in a live role, not busy with a player Sim and not already leaving.
        public static bool Orphan(bool animal, bool petHousehold, bool inPool, bool player, bool liveRole, bool busy, bool leaving)
        {
            // mutant: ["straycap: a player-scope animal swept", "&& !inPool && !player && !liveRole", "&& !inPool && !liveRole"]
            // mutant: ["straycap: an animal busy with a player Sim swept", "&& !liveRole && !busy && !leaving;", "&& !liveRole && !leaving;"]
            // mutant: ["straycap: a pool member swept", "return animal && petHousehold && !inPool && ", "return animal && petHousehold && "]
            // mutant: ["straycap: a deer or raccoon in a live role swept", "&& !player && !liveRole && !busy", "&& !player && !busy"]
            // mutant: ["straycap: a leaving animal swept again", "&& !busy && !leaving;", "&& !busy;"]
            return animal && petHousehold && !inPool && !player && !liveRole && !busy && !leaving;
        }
    }
}
