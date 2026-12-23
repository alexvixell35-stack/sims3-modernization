# 12214. Wishes across a household switch (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WishSwitchKeep.cs`, checks in `WishSwitchKeepChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What is kept and where.** The record is EA's own one for trips (`SimDescription.DnPExportData`). EA saves that field with every Sim. At home EA reads it for nobody: it is emptied when the Sim is played again. So a game without this mod loads the save, ignores the record and starts the count at 0, as it does today. Nothing of ours goes into a save. In it are only the lifetime wish (its count, the list of what already counted and its timers) and, with the second switch, the promised wishes.

**What cannot be restored.** Counts that were lost before this fix are not in the save any more. They start at 0 once, and are kept from then on. What a Sim does while the household is not played is still not counted, because no wish listens then.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `wishswitchkeep` | on | 113300 / 113301 / 113302 | the lifetime wish keeps its count when another household is played |
| `wishswitchpromises` | off | 113303 / 113304 / 113305 | the other promised wishes come back too |

113306-113329 are spare.

## wishswitchkeep

- Cause: when a household is left, the wish manager of each of its Sims is thrown away without being saved anywhere. When the household is played again a new one is made, and the lifetime wish in it starts at 0 with an empty list of what already counted.
- When: Every switch to another household and back. It hurts the lifetime wishes that count for themselves (horse races, animals, beaches, collections, masterpieces, parties, tips and so on); those that read a skill, a job level or money are not affected. Players have reported it.
- Fix: just before EA throws the manager away, the lifetime wish is written into that record with EA's own export. EA then makes its new manager as always, and the new node of the same lifetime wish gets the count and the list back. If the wish was changed or completed in the meantime, nothing is given back. Nothing is written during a trip, for a passport Sim or for parents on their free vacation, because EA uses the record itself there.

## wishswitchpromises

- Cause: the promised wishes are thrown away with the same manager.
- When: Every switch to another household and back.
- Fix: the promised wishes go into the same record and come back into their slots with the steps of EA's own trip return. EA's test is asked first, so a wish that makes no sense any more stays away. Wishes about an object are left out, because the object may be gone before the Sim is played again. OFF because it changes what a player finds after a switch, and because old promises can come back at a time when they are no longer wanted.

## Overlap

- simler90's core mod replaces none of the methods used here, so its players have the same fault and get the same fix.
- NRaas (Master Controller, Selector, Portrait Panel, Mover, StoryProgression) has a setting that keeps the wish manager of a household that is left. Then the Sim still has its manager when it is played again, EA makes no new one, and this fix does nothing.
- NRaas Overwatch empties the record of every resident after a load. The records are therefore noted at the load and put back one game hour later, only for Sims without a manager.
- `wishkeepswitchhh` (docs/2906, off) keeps the promised wishes in memory until the game is closed. With both on, a slot that is filled already is left alone.
- `wishtravellist` (docs/2900) gives the "already counted" list back after a trip. This fix copies the list itself and does not need it.
- `vacexport` (docs/210) fills the same record for the parents' free vacation. Those Sims are left out here.

## Looked at and left alone

- A household that is put into the library while it is not played loses the record: EA writes it only for Sims with a manager. As today.
- Opportunities, career events and the map tags of the household that is left are dropped by the same EA method. That is not touched.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
