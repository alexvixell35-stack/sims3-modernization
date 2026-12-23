# 8401. Descendants in Oasis Landing (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DescendantFixes.cs`, checks in `DescendantFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `descwealthkeep` | on | 71030 / 71031 / 71032 | a look at the Time Almanac no longer cancels the move of the descendants to a better or worse home |
| `descalmanacsafe` | on | 71033 / 71034 / 71035 | a look at the Time Almanac takes no descendants off the list |
| `descoccultkeep` | on | 71036 / 71037 / 71038 | occult types pass to descendants also when the occult Sim stayed at home, and to members added later |
| `descemptyhome` | on | 71039 / 71040 / 71041 | descendants take an empty home of their class first; residents are moved out only when there is none |
| `descleaveoldhome` | on | 71042 / 71043 / 71044 | a home that the descendants moved out of is free again |
| `deschomebands` | on | 71045 / 71046 / 71047 | the classes of homes for descendants follow the borders that EA's tuning text names |

71048-71059 are spare.

## descwealthkeep

- Cause: the almanac uses the same method as a trip, and that method copies the current worth to "previous" each time; on arrival the family moves only when the two differ.
- When: You get rich, look into the almanac, then travel: both values are the new worth, and the descendants stay in their old home for good. Without the look they would have moved.
- Fix: after the almanac has its texts, the worth and size that the last trip wrote are put back, and the worth of the last "your descendants have changed" notice too. The next trip then compares the new worth with the one the family was housed by. A family that lost its move this way before moves with the next change of class.

## descalmanacsafe

- Cause: the almanac runs the clean-up of a trip: each family without an ancestor in the active household is put on the list of families to remove, and in the future the active household is only the travellers.
- When: One of a couple or of two siblings travels alone and opens the almanac in Oasis Landing. The descendants of those who stayed at home are marked, and the next trip kills them and makes strangers in their place. Friendships and marriages with them are lost.
- Fix: families that this look at the almanac took off the list go back on it, at home and in the future. A trip from home still does EA's full clean-up. New families that the almanac adds stay, as before.
- Until 12-23 the hook for `descwealthkeep` and `descalmanacsafe` never went in: a static field was read before the file that fills it had run. The check of both switches now also asks for the three fields.

## descoccultkeep

- Cause: FixupOccults marks the family as done before it looks for the ancestors, and it looks only among the Sims of the current world; a member added on a later trip is never rolled, and one missing member ends the step with an error that also skips the families after it.
- When: The human of a vampire and human couple makes the first trip. The roll is spent with no occult ancestor found, and no descendant will ever be a vampire, also when the vampire travels later.
- Fix: the type of an ancestor who is not in this world is read from the small record EA keeps of him; the roll is EA's (25 % per occult ancestor). Missing members are skipped, and a member added on a later trip gets one roll of his own. A family whose roll was already spent is not rolled again. The wings of a fairy whose fairy ancestor stayed at home are drawn at random.

## descemptyhome

- Cause: the list of homes holds empty and occupied ones, and the choice is by chance.
- When: The residents of the chosen home are put on the street and sent to a community lot, while empty homes of the same class stand next to it.
- Fix: as long as the class has an empty home, the occupied ones are taken out of the draw.

## descleaveoldhome

- Cause: UpdateHouseholdHomeLot moves the family in without moving it out: the old lot keeps the family as its household.
- When: Each change of the wealth class leaves an empty house in Oasis Landing that nobody else can move into and that later rounds skip as "a home of descendants". It is saved.
- Fix: after the move the old lot is freed with EA's own Lot.MoveOut, and the family keeps its new home. The same is done on arrival for lots that older saves still name.

## deschomebands

- Cause: the loop that sorts homes by cost reads entries 1 to 3 of kHouseholdWorthUiIndices; EA's text for that tuning names four classes with entries 0 to 2 as the borders ("2 = ultrapoor, 3 = poor, 5 = average, 9 = rich").
- When: A home counts as rich only from 2,360,000 on, so there are practically no rich homes, and rich and average descendants draw from the same list.
- Fix: while EA's loop runs, it sees entries 0 to 2 as the borders: 20,000 / 40,000 / 160,000 with the shipped tuning. The copy of that loop in `CloudedWorldTypes.cs` reads the same array inside the same call and follows; no change to that file was needed.

## Overlap

- **simler90's core mod already fixes two of these: players with that mod see no change from `descalmanacsafe` in the future world and from `descleaveoldhome` for new moves.** Its `BuildDescendantHouseholdSpecs` also counts ancestors who stayed at home, and its `UpdateHouseholdHomeLot` moves the family out first. Our fixes act only when a family was really lost or a lot was really left behind, so they stand down by themselves and stack with it. The repair of lots in older saves still runs. No code of that mod was used or copied.
- simler90 also replaces `CreateAndAddDescendant`. `descoccultkeep` compares the member list before and after it, so it works with either body.
- #1212 (`descwealthnotice`) changes only the notice, and works with or without this one, in any order: a look at the almanac leaves alone what the notice compares. `futuredescendantsize0` works on `ProcessDescendantHouseholds`. `wingcolorseed` (fix/fairyaura) also hooks `FixupOccults`; both call the original.
- fix/leadfix (empty pick guard) also hooks `UpdateHouseholdHomeLot`; both call the original.

## Looked at and left alone

- `deschomebands`, evidence against it, for the reviewer: `CalculateWealthType` skips entry 0 of its own four borders in the same way, and the text for that tuning names no classes. The text for the homes is explicit, so the homes follow it.
- `CalculateHouseholdWealthScore`, `CalculateHouseholdFamilyScore`: use the small record correctly. Clean.
- All other callers of `Lot.MoveIn`: they leave the old home first, or the household is new. `MovingSituation` and `Gangway`: the part that leaves is elsewhere, not followed.
- Families already marked for removal in an older save: they cannot be told from families that EA removes for a marriage or a birth.
- One visibly pregnant Sim keeps the whole family in the future (`TimePortal`, `TravelUtil`): this is EA's rule for travel, applied to all who go home together. Not a bug, not changed.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
