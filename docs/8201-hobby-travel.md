# 8201. What a trip loses of a hobby (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyTravel.cs`, checks in `HobbyTravelChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ridingjumpkeep` | on | 69030 / 69031 / 69032 | a rider's jumping wins come back from a trip |
| `biographykeep` | on | 69033 / 69034 / 69035 | a biography stays in the luggage when its subject stays at home |
| `portraitkeep` | on | 69036 / 69037 / 69038 | a portrait still knows whom it shows after a trip |

69039-69049 are spare.

## ridingjumpkeep

- Cause: RidingSkill.ImportContent reads the jumping wins into the cross-country list, and the next key overwrites that list.
- When: mJumpCompetitionsWon stays at zero abroad, and MergeTravelData copies the zeros home. Players reported it: "Rider of Legends" (a win in all three disciplines) starts again after every trip.
- Fix: after EA's import the wins are read again from EA's own key and put in the right list. Wins that an earlier trip already lost cannot be brought back.

## biographykeep

- Cause: BookWrittenData.ImportContent refuses a biography whose subject it cannot find, and Inventory.ImportContent destroys what is refused.
- When: Abroad only the travellers are known. A biography of anyone else is gone on arrival, with no notice. The same goes for a book in a household from the bin, and for a subject with no Sim at the moment of the export (EA writes 0 for it).
- Fix: a complete biography that was refused only for its subject is accepted with no subject, which EA's readers already allow (a subject with no Sim). The subject is looked up again five sim-minutes later, in case he travels too, and his id is written again on the way home. That id is not kept over a save made abroad; the book is.

## portraitkeep

- Cause: ImageObject exports the painter but not mPortraitSubject.
- When: The wishes and challenges for "a portrait of X" and the memory of the picture no longer see a subject once the painting has travelled.
- Fix: the subject's id is exported under a key of its own (EA's reader skips unknown keys) and looked up on import, once more five sim-minutes later, and on the way home.

## Overlap

- `ridingjumpkeep`: simler90's core mod changes the same method, `RidingSkill.ImportContent` (docs/data/mod-method-diff.csv: constants or locals only, which fits the same repair). The two stack: our swap calls whatever body is installed and then only compares the wins with EA's key. A player with that mod sees no difference from this switch, and its counters stay at 0.
- The other methods are in no other ts3fixes switch and not in that table. #1420 (`tripmergefields`) works on the merge at home, not on these imports.

## Looked at and left alone

- The fishing journal's "most expensive fish" (price and name written under one key) and the plant's fertilizer days and water level (same shape): **not a bug**. The writer mixes the type of the value into the key (`PropertyStreamWriter.WriteInt32`, `WriteString`, `WriteFloat`), so an int and a string or float under one key do not meet.
- The fields that the merge at home drops (sculpting, jumping, bartending, collecting, racing, street art, celebrity journal): already in #1420.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
