# 2150: a treehouse whose occupants were reset refuses everyone for good (treehouseslot)

2026-12-19. Static: decompiled game code, confirmed with ilspycmd. Built, not run in game.

Switches (default off): `treehouseslot`, and `treehouseslothh` for a treehouse on the active household's lot. Code:
`mods/ts3fixes/src/TreehouseSlot.cs`, rules in `TreehouseSlotCore.cs`, self-check `tools/selftest/treehouseslot`. Counters
`fixes-10850` (10860-10862).

## Bug [verified]

- `Treehouse.OnCreation` fills `mAvailableSlots` with 0..`kNumberOfOccupants`-1 (4). `Treehouse.GetIn` ends with
  `new TreehousePosture(...)`, whose constructor calls `container.RequestSlot()`: `mAvailableSlots[0]`, then `RemoveAt(0)`.
- The slot is given back only in `TreehousePosture.OnExitPosture` (`UnRequestSlot`). A Sim reset while inside goes through
  `Sim.OnReset`, which calls `Posture.OnReset` (the treehouse posture's own override disposes its state machine and returns
  null) and never `OnExitPosture`. The reset adds the treehouse to the reset list, and `Treehouse.DoReset` clears
  `mPartsInUse` and the allowed Sims but does not refill `mAvailableSlots`.
- The capacity test (`IsAvailable`: `UseCount < kNumberOfOccupants`) drops with the Sim, but the slot list does not. The list
  is a field of the treehouse, so it is saved with it. After enough resets inside, `RequestSlot` reads `[0]` of an empty
  list. That throws an `ArgumentOutOfRangeException` at the end of Get In for every later Sim, and the treehouse can never
  be entered again (until it is sold and bought again).

## Fix

A prefix on `Treehouse.RequestSlot` collects the slots held by live `TreehousePosture`s of this treehouse (its
`ActorsUsingMe`, each posture chain). When the free list and the held slots together are not exactly
0..`kNumberOfOccupants`-1, each once, the free list is rebuilt as the slots nobody holds, in ascending order. This is the
same order as EA's `OnCreation`, and the same refill shape EA uses in `ElevatorInterior`, which refills its slot list when it
runs empty. A consistent list is left as EA's, so slot order and choice are unchanged in normal play. EA's `RequestSlot`
then runs as is. On any error, EA's body runs untouched.

Counters: [10860] free lists rebuilt, [10861] inconsistent lists seen with the switch off (or the household lot with hh
off), [10862] errors.

## Repro

Four children climb into a treehouse and each is reset in turn (debug "Reset"). A fifth Get In: off throws
`ArgumentOutOfRangeException` (script error, the Sim is reset), on enters. A save made with Sims inside may leak the same
way (posture state is persisted; not checked).

Related lead, not fixed: `Treehouse.GetIn` marks the ladder in use before the "Get In" animation and frees it only on the
normal path (no Cleanup). A reset or a throw in mid-animation leaves the ladder busy, and later Get In and Get Out calls
wait until they are cancelled.

Overlap: none found in NRaas or simler90.
