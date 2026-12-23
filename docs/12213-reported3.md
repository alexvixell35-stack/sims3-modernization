# 12213. Four faults players have reported and one side find (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Reported3.cs`, checks in `Reported3Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Players have reported four of the five faults. `tubbrokenfx` was found while comparing the effect names of all fountains and hot tubs.

**Two points are not proven until the game has run.**
- `digslope`: that the engine refuses a slope without the flag AllowOnSlopes is [inferred] from the name of the flag. The forced repro looks for a place on a lot where the search fails without the flag and works with it. If it finds none, it stops with "the engine does not refuse slopes here", and this switch has to go.
- `treeorphan`: the restart after the reset is certain in the script code. Whether the end of a waiting loop raises an exception inside it is decided by the engine and is not known. The repro uses a stand-in for the loop with the same wait and the same two catches, because the real loop needs the Store item. If no new loop starts with the switch off, this switch has to go.

That the missing list reaches the home town is inferred too: EA sets it to null just before the trip home from another world. The repro sets it to null by hand.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `digslope` | on | 112600 / 112601 / 112602 | a dig site on a slope of a lot can be dug |
| `tubbrokenfx` | on | 112603 / 112604 / 112605 | two Island Paradise hot tubs show the effect of a broken tub |
| `consignlistnull` | on | 112606 / 112607 / 112608 | a consignment shop whose list is missing after a load works again |
| `treeorphan` | on | 112609 / 112610 / 112611 | a Tree of Prosperity that is gone does not start its loop again |
| `oppskillmax` | on | 112612 / 112613 / 112614 | a "gain a level" step of an opportunity counts as met when the skill is at its top |

112615-112629 are spare.

## digslope

- Cause: on a lot, a Sim who is to dig looks for a standing spot at three distances. All three searches leave out the flag AllowOnSlopes, so on a slope they can all find nothing, and the Sim gives up with a route failure before he walks.
- When: A dig site on uneven ground of a lot, such as a tomb lot. Dig sites outside lots use another way to walk there and are not affected.
- Fix: only when all three of EA's searches have failed and the Sim has not walked yet, the same three searches run once more with AllowOnSlopes. The Sim then walks to that spot the way EA does it. On flat ground, and when the walk itself fails, nothing changes.

## tubbrokenfx

- Cause: the classes HotTubGrottoTIGranite and HotTubGrottoLightRim name the effect "ep3hottubgrottbroken". The effect is called "ep3hottubgrottobroken", so nothing is found and nothing is drawn.
- When: One of these two hot tubs breaks.
- Fix: the two classes give the name their base class uses. Any other name is passed on as it is.

## consignlistnull

- Cause: the consignment register and the potion shop register keep the goods of all Sims in one static list each. EA sets it to null just before the trip home from another world, and reads it later without a test. The bot shop register makes its list new when it is missing; these two do not.
- When: A trip home that leaves the list missing. Then the shop cannot be opened, and nothing can be consigned.
- Fix: after each load a list that is null is made new and empty, as EA does for the bot shop. A list that exists is not touched. Goods of a list that was lost do not come back.

## treeorphan

- Cause: the loop of the tree answers every exception, also the one that ends it, with a reset of the tree. The reset of a tree that has just been removed starts the loop and the fruit alarm again, for an object that no longer exists.
- When: A Tree of Prosperity (Store) is sold, moved to the inventory of the family or deleted while its loop waits.
- Fix: the reset of a tree that no longer exists only runs EA's own `Cleanup`, which ends the loop, the alarm and the effects. The reset of a tree that is still there is EA's.

## oppskillmax

- Cause: the step waits for the event "skill level gained". A Sim at the top level cannot gain one, and the opportunity has no test for this. EA's own wish "improve a skill" does have it and counts as met at the top level.
- When: A Sim with the skill at its top gets such an opportunity, for example the second martial arts step of the athletic career. It can only be cancelled.
- Fix: one game minute after such a step is set up, and after each load, the steps of the active household are looked at. When the skill of the step is at its top, the step gets the event it waits for, and only this step. So saves that are stuck already go on too. Rewards and the next opportunity are EA's.

## Overlap

- simler90's core mod has no change for the dig site, the hot tubs, the registers or the opportunity manager. It changes `Opportunity.CheckAllRequirements`, which is not used here.
- `feature/clouded-control-1213` and the vacation branch also touch `OpportunityManager.SetupOneListener`. Whoever is merged second has to look at that method.
- `fix/prosperitytree` (#1669) hooks other methods of the Tree of Prosperity. No method in common.

## Looked at and left alone

- Fountains without water: FountainTIAztec2x1 and FountainTIFish3x1 (Island Paradise), FountainCityHallEP6 (Showtime) and FountainEP11 (Into the Future) name no slot file in their model, and EA's code hangs the water on a slot. This is missing data and not something a script fix can add well. Only the Island Paradise fountains were reported; whether the other two lack water in the game is not known.
- A Tree of Prosperity that still stands and whose loop fails before its first wait starts again at once, over and over. Not covered.
- Consigned goods in a list whose object no longer exists are not cleared here; `fix/consigngoneowner` works on that area.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
