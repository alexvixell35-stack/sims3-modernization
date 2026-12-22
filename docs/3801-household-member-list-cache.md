# 3801. Cached household member lists (hhmembercache, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhmembercache` (tuning `kHhMemberCache`), default ON (performance; the
lists are EA's for the members at the time of the read). Debug switch `hhmembercacheverify` (off). Source
`mods/ts3fixes/src/HhMemberCache.cs`, result line `Fixes.HhMemberCacheResult result`.

## What EA does

- [verified, decompiled `Household.Members`] `Household.Sims`, `AllActors` and `Pets` are `Members.SimList`, `ActorList`
  and `PetList`, each a call of `GetActorsOfType(type)`: a pruned copy of `mSimDescriptions` and/or `mPetSimDescriptions`
  (new List + AddRange), then a second new `List<Sim>` of the members whose `HasSameCASAGSFlags(type)` holds (from Age |
  Species) and whose `CreatedSim` is set.
- Call sites in the game: about 490 for `Sims`, 170 for `AllActors`, 110 for `Pets`. Hot ones seen: the caregiver monitor
  (`new List<Sim>(Household.Sims)` every 3 sim-minutes per monitored lot), `Autonomy.ConsiderBringingPetsInside`,
  `SendEventsOnFundsChanged`, the look-after motives. docs/618 #4 measured the allocation side (1.27 ms/s).

## Fix

- One cache entry per (household `Members`, type), up to 4 types per household: the result array plus what it was built
  from (the source members in order, each one's `CreatedSim` and Age | Species).
- A read compares those (field reads, no allocation); when they still match it returns a new `List<Sim>` copied from the
  array (callers may change their list, as with EA's). Any difference rebuilds with EA's own `GetActorsOfType`. So the
  result is EA's for the members as they are when read.
- Invalidation: the entry is dropped on every path that changes membership. All of them end in these methods [verified,
  decompiled]: `Members.Add` (`Household.Add` / `AddSilent` / `AddTemporary`: births, alien and plant babies, bound
  ghosts, adoption, move-ins, merges, roommates), `Members.Remove` / `RemoveAt` (`Household.Remove` / `RemoveTemporary` /
  `RemoveSim`: deaths that leave the household, move-outs, the social worker), `Members.Update` (species moved between the
  lists), `Members.PostLoadFixup`, `Household.OnMemberChanged` (a member's Sim made or destroyed; dropped before EA's event
  handlers read the lists) and `Household.ClearSilent`. A household switch changes no membership (the active household is
  not part of the key). The per-read comparison also catches a `CreatedSim` or age change made anywhere else (e.g. aging).
- Entries of households that are gone are pruned when the table grows past twice the household count.
- Debug verify mode `hhmembercacheverify`: every cache hit is also built by EA and compared element by element; a mismatch
  counts 36414, logs one line (first 20) and returns EA's list.
- Overlap: `simdescindex` (SimDescIndex.cs) also swaps `Members.Add` and `PostLoadFixup`; the swaps stack. NRaas Overwatch
  edits member lists through EA's methods, which invalidate.

Gain: per read EA makes 2 lists (with AddRange growth) and one flags test per member; a hit makes 1 list of exact size and
does reference compares. Exact per-call cost not measured (no game run here).

## Counters

| Slot | Meaning |
|------|---------|
| 36410 | would: a read the cache would have served, runtime switch off (EA's list returned) |
| 36411 | fixed: reads served from the cache |
| 36412 | errors |
| 36413 | rebuilds (EA's GetActorsOfType, entry stored) |
| 36414 | verify mismatches (hhmembercacheverify) |
| 36415 | invalidations |
| 36416 | verified reads (hhmembercacheverify) |
| 36417 | types not cached (5th type on one household) |

## Proof status

Forced repro `hhmembercache-force`, queue `tools/harness/queues/force-hhmembercache-1222.json`, verify mode on in both
arms: member lists read 20 times on the active household and an NPC household, one NPC member moved out with EA's
`RemoveSimKeepHousehold` and back with `Add`, every read compared with a list the step builds itself. Off must count would
36410, on fixed 36411 with invalidations, wrong lists 0, verify mismatches 0, errors 0. Built from code, not yet run in game.

Unbounded worlds: one small entry per household and type; nothing tied to world size.
