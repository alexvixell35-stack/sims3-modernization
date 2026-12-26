# 4000. Story progression protection flags read as bit flags (spprotectflags, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `spprotectflags` (tuning `kSpProtectFlags`), default ON (EA bug fix).
Source `mods/ts3fixes/src/SpProtectFlags.cs`, check `Fixes.SpProtectFlagsCheck run|result` (`SpProtectFlagsChecks.cs`).

## The bug

- [verified, decompiled `Sims3.Gameplay.CAS.MiniSimDescription`] `ProtectionFlag` is a plain enum: None 0,
  PartialFromPlayer 1, FullFromOpportunities 2, FullFromOccupationJob 3. The mini keeps a list of them, and the
  `ProtectionFlags` getter returns the OR of that list.
- [verified] Every reader masks the value as if each kind were its own bit:
  - `StoryAction.IsFullProtected` tests `(flags & FullFromOccupationJob) != 0`, which is true for every non-zero value.
    So any Sim the player ever played (PartialFromPlayer) is fully protected from major actions. This is today's rule,
    and the fix keeps it (the player's Sims stay out of major story actions).
  - `GrimReaperSituation` (grave after a death), `KillSim` and `KillRoommate` (off-screen deaths), and the multipliers in
    `KillSim`, `KillRoommate`, `KillElderSim`, `KillServoBot`, `RemovePet`, `RemoveRoommate`, `MoveOutHousehold` and
    `EmigrateHousehold` test `(flags & PartialFromPlayer) == PartialFromPlayer` to mean "the player knows this Sim".
- [verified] `Role.ProtectSimFromStoryProgression` and `Job.AddToProtectedSimDescriptionList` add FullFromOccupationJob.
  Because 3 contains bit 1, a Sim protected only by a role or a job passes the "known to the player" test. When such an
  NPC dies, EA keeps the grave in a mausoleum as it does for the player's own Sims and friends, instead of removing it as
  it does for other strangers.

## Fix

A swap of `MiniSimDescription.get_ProtectionFlags`. EA's value is returned as is when it is 0, 1 or 2 (each means one
thing). When it is 3 and the list does not hold PartialFromPlayer (a role or job protection, maybe with an opportunity
one), the getter returns FullFromOpportunities (2).

- "Full" stays true for that Sim (`(2 & 3) != 0`), so story progression still leaves it alone.
- "Known to the player" becomes false, so the grave and the multipliers follow EA's rule for strangers.
- A list that holds PartialFromPlayer keeps EA's 3. The player's own Sims always hold it.
- `SaveCleanup`'s `!= None` test is unchanged.
- Cost: one compare per read; the list is looked at only when EA's value is 3. No EA tuning value changes.
- Third-party: no known mod replaces this getter. simler90's core mod reads the same value and gets the same answer.
- Unbounded worlds: per-Sim read, nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 37600 | would: a role/job-only 3 read with the runtime switch off (EA's value kept) |
| 37601 | fixed: 2 returned |
| 37602 | errors (EA's value kept) |

## Proof status

Forced repro `spprotectflags-force`, queue `tools/harness/queues/force-spprotectflags-1222.json`. The agent step
`spprotectflags_force` adds FullFromOccupationJob with EA's `AddProtection` to an NPC that has no protection, then reads
the getter once, off then on. Off must show value 3 and `would` 37600 counting up, on must show value 2 and `fixed`
37601, errors 37602 at 0. `SpProtectFlagsCheck run` checks every list shape (EA's value against the fixed one, for both
reader tests). Built from code, not yet run in game.
