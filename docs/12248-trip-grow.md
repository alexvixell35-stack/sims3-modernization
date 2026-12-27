# 12248. What a Sim loses who changed age on a trip (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripGrow.cs`, checks in `TripGrowChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

All three have one root. When a traveller's age differs from the age at home, EA's `GameStates.ImportTravellingHousehold` destroys the body that waited at home and merges the traveller into the description without a body. `PostTravelingFixUp` makes the new body later and gives it the inventory, the moodlets and the selection, nothing else. Aging runs in Oasis Landing, so any birthday there counts (also young adult to adult); on a holiday or at university it takes a birthday cake (at university also the Young Again potion).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tripgrowwish` | on | 115140 / 115141 / 115142 | promised wishes survive when a Sim changed age on a trip or joined the family there |
| `tripgrowpreg` | on | 115143 / 115144 / 115145 | a pregnancy survives when the Sim changed age on the trip |
| `tripgrowbed` | on | 115146 / 115147 / 115148 | the bed of a Sim who changed age on a trip is still his |

115149-115169 are spare.

## tripgrowwish

- Cause: the way home puts the wishes into the Sim's record, but unpacks them only when his body at home is still there. A Sim whose age changed gets a new body later, and in the home town a new body starts with an empty wish list and the stored one is thrown away.
- When: A birthday in Oasis Landing, where Sims age, or a birthday cake on a holiday or at university. All promised wishes are gone at home, also those from before the trip; brothers and sisters who did not age keep theirs.
- Fix: while the trip is ending, a Sim who gets a wish list for the first time and has stored wishes gets them back through EA's own `SetUpDnPManagerFromExport`, the call EA makes for every other traveller. The same way covers a Sim who joined the family abroad. If unpacking throws, EA makes its fresh list.

## tripgrowpreg

- Cause: a pregnancy that began on the trip is started again on the body at home. When the age changed there is no body at that moment, and the call throws. The exception ends the whole import, so the travellers after her count as dead.
- When: A birthday on the trip, then a pregnancy, then home at once. Rare.
- Fix: when there is no body and no pregnancy at home, the pregnancy of the trip is put on the Sim as it is instead of being started again. EA's own creation of the new body then goes on with it (`Pregnancy.Continue`), as it does for a pregnant Sim who arrives in a world. The two things EA's start also does and that need the body follow after it: no birthday during a pregnancy, and the mother's occult kind for the baby. EA's merge is not called in this case, so its exception is gone. If the hand-over itself fails, EA's merge runs as before.

## tripgrowbed

- Cause: a bed stores the body of its owner, not the person. The way home destroys the old body without telling the bed, so the bed belongs to a body that is gone.
- When: Any trip with a birthday. A single bed is then used by nobody on his own, until the player sends a Sim to it.
- Fix: after EA's last step, each bed, pet bowl and plant bowl that belongs to the destroyed body of a Sim who grew on this trip goes to the new body, and the Sim knows it as its bed again. Other dead owners are left alone. A bed that fails is counted as an error and does not stop the others or the way home.

## Overlap

- `tripimportguard` (#1419, docs/2748) wraps `MergePregnancyInformation` and catches what it throws, so that the other travellers come home. `tripgrowpreg` removes this one cause and keeps the pregnancy. The two hooks stack in either order: there is nothing left to catch here, and every other exception is still caught there.
- #1127 (docs/2052) and `genderprefkeep` (#1906, docs/12216) swap `SimDescription.MergeTravelInformation`, which this branch does not touch.
- The grave fixes (#1889, docs/12222) also wrap `PostTravelingFixUp`, for travellers who died. Here only those who grew are handled; the wraps stack in either order.
- `vacexport` (docs/210) also swaps `Sim.SetupSelectableSimManagers`, for parents on the free vacation. Whichever comes first makes the wish list, the other one then stands down.
- `tripregnancymerge` copies more fields after EA's `StartFromMerge`. That call is not made here, and the whole pregnancy comes along anyway.
- `bedownmove` (#1637, docs/6002) takes beds from owners who live elsewhere. It counts everyone in the lot's household as living there, so it keeps the dead body as owner. Both can run together.
- simler90's core mod replaces `ImportTravellingHousehold`, `PostTravelingFixUp` and `MergeTravelInformation` (by the method table; its bodies were not read). The table has no entry for `SetupSelectableSimManagers` or `MergePregnancyInformation`. The wrap of `PostTravelingFixUp` runs its body and acts only on what is left undone.
- NRaas Traveler brings travellers home with methods of its own. Whether these fixes reach that way was not checked.

## Looked at and left alone

- How long the bed stays locked without the fix: by the code of the save system, a reference to a Sim whose body is gone is written as a number that nothing answers to on load, so it becomes empty [inferred: part of it is native code]. A save and a load then ends the lock, but the Sim still does not own the bed. `tripgrow-saveoff` measures it.
- Charging stations store an owner too. Plumbots do not change age.
- The grounding of a teen who grows older on a trip sits on the body and is probably lost too [not checked].
- Occult kind of the father: EA's export leaves it out, for every pregnant traveller. Not touched.
- A traveller who died on the trip or moved out there is not in the family that comes home, so he is never among those who grew: his bed, wishes and pregnancy stay with EA's own handling of travellers who did not come back.
- A Sim who was already pregnant at home, had the baby on the trip and then grew older: EA clears the old pregnancy on the destroyed body. Whether that throws was not checked; not touched.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
The three call EA's own last step of the way home with a test Sim of our own in its list of those who grew. Her age itself is not
changed, and the export and import of the family are not part of it.

- `tripgrow-save`: What a Sim who grew on a trip brought home has to be there after a save and a load. Before and after the load: 2 promised wishes, pregnant, the bed is hers; no script error.
- `tripgrow-saveoff`: Measures how long the bed stays locked without the fix: what a save and a load make of an owner whose body is gone. "beds of a body that is gone": yes before the save; after the load yes = the lock lasts, no = a load ends it.
- `tripgrow-trip`: A real trip on which a Sim grows older and becomes pregnant. At home: adult, 2 promised wishes, pregnant, the bed is hers; no script error.
