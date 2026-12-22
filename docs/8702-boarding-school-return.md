# 8702. Coming home from boarding school (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BoardingReturn.cs`, checks in `BoardingReturnChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `boardinggifts` | on | 74060 / 74061 / 74062 | the instruments and the camera a student earned at boarding school come home with him |
| `inventoryrefused` | on | 74063 / 74064 / 74065 | a stored item the Sim cannot carry any more goes to the family inventory |
| `boardingschoolleave` | on | 74066 / 74067 / 74068 | a teen who stays on at boarding school leaves the town school again |
| `scavengeragain` | on | 74069 / 74070 / 74071 | a child who left town and came back gets scavenger hunts again |

74072-74089 are spare.

## boardinggifts

- Cause: BoardingSchool.RemoveCommon puts the gifts into the inventory and then calls OnRemovedFromSchool, which empties that inventory before it puts the stored one back.
- When: Every student who learned guitar, bass, drums, piano or photography there: he comes home with the skill but never with the instrument or the camera.
- Fix: the gifts step aside while the inventory is swapped and are put back after it. One that does not fit goes to the family inventory.

## inventoryrefused

- Cause: Inventory.RestoreInventoryFromList destroys whatever the Sim cannot carry, and a teen cannot carry the bicycle of a child.
- When: A child goes to boarding school with a bicycle and comes home as a teen: the bicycle is gone, without a notice. The same loop gives back the belongings after a free vacation and a trip as a performer.
- Fix: such an item goes to the family inventory, which takes everything and is where the player can place it from. It is destroyed only when there is no family.

## boardingschoolleave

- Cause: BoardingSchool.RemoveCommon gives the teen the town school before it asks whether he stays on, and the "yes" does not take it back.
- When: Say yes to another term: the teen goes back to boarding school and is also a student of the town school, on the class lists and with a grade there, until he graduates.
- Fix: the town school is left with the call EA makes when the student is picked up the first time, just before he is sent away again. "No" and every other way home are unchanged.

## scavengeragain

- Cause: the hunt alarm belongs to the Sim object, but AddSimToManager looks only for the entry in its list, which stays when the object goes.
- When: A child comes home from boarding school (or is removed and made again in the same town in another way): no scavenger hunt is ever offered again until the game is loaded anew.
- Fix: when the entry is there but no alarm runs, EA's own ResetScavengerAlarm sets the next hunt, with EA's days and hours. After a load this is looked at ten sim-minutes later, when all alarms are back.

## Overlap

- `bsltwguard` swaps `BoardingSchool.RemoveCommon` and `boardingmovein` swaps `BoardingSchool.Remove`; `boardingschoolleave` only notes who is on the way home and calls through. `boardingschoolmoney`, `bsrefund` and the trait and phone call fixes work elsewhere in the class.
- docs/data/mod-method-diff.csv lists none of these methods for simler90's core mod.

## Looked at and left alone

- The other users of the stored list (`Passport`, `ParentsLeavingTownSituation`, `FreeVacationPickupSituation`) run through the same loop and are covered by `inventoryrefused`. None of them gives anything before the swap.
- Staying on stores the belongings again before the student leaves, so nothing is lost there.
- The hunt alarm of a family that is not played goes on and calls nobody: no phone takes the call. Left alone.
- Toys that are lost when the game is saved and loaded while the student is away: a separate lead of the inventory hunt.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
