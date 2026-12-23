# 12288: an adopted pet for the Sim who ordered it, a roommate mark that stays, reactions to an empty tent

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/RoomiePets.cs`, checks `RoomiePetsChecks.cs`,
repros `ForceRoomiePetsHandlers.cs`. No tuning value changes, no numbers of our own in the fixes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `petadoptcaller` | on | 116253 / 116254 / 116255 | a pet ordered by phone or computer goes to the Sim who ordered it, when he is at home |
| `roommatemarkgone` | on | 116256 / 116257 / 116258 | a roommate who moved out or died is no longer shown as a roommate; old marks go at load |
| `woohooresetend` | on | 116259 / 116260 / 116261 | passers-by stop reacting to a tent, igloo or actor's trailer when a reset broke the WooHoo off |

116262-116282 are spare.

## petadoptcaller

- Cause: `SocialWorkerPetAdoptionSituation.AdoptPet.PostPetTeleportToLot` draws one of all teens or older of the family who are on the lot.
  The situation knows who ordered the pet (`mAdoptingOwner`), but that step doesn't ask.
- Today: a housemate greets the worker, talks to the pet and gets the notice and the adoption event.
- The parent mark (`HumanParentPetRel`) is a smaller case than the lead said. EA sets it only for a kitten, puppy or foal, and only when the
  drawn Sim has Animal Lover, or Cat Person (cat) or Dog Person (dog). With the fix, a caller without such a trait gets no mark, and neither
  does anybody else. Before, a housemate with the trait could get it by chance.
- Fix: `SocialWorkerSituation.IsAdultSimOnLot` answers "no" for everybody else while the caller himself passes EA's test. That test has no
  other user in this situation.
- EA's draw stays when the caller died (a playable ghost still counts), moved out, is away, is a child, or no longer exists as an object,
  for example after a trip. When the player has switched to another family before the worker sets out, EA ends the service. A switch while he
  is on his way stops nothing: the caller still lives there and gets the pet, when he is at home.
- Nothing is stored. Before the worker sets out the service keeps the caller, afterwards the situation does; EA saves both. Read in the code,
  no load was tried.
- The counter counts Sims left out of the draw, not adoptions.
- With `fix/complaints3-1223` (#1923): that one makes the worker who found no way by car start this step. Different methods, any order.

## roommatemarkgone

- Cause: `RoommateManager.RemoveRoommateInternal` clears the marks by walking the household the roommate is in. When he moved out or died, he
  is in none at that moment, and nothing is cleared.
- Today: the relationship panel calls him a roommate for good.
- Fix, first part: after EA's method has taken a Sim off the list, all his marks go. A Sim still on the list is not touched.
- Fix, second part: after a load, a mark goes when EA's saved list knows neither of the two. Only with University Life, only in the home
  world, and only when the save has a list. If the list isn't there yet when the fix looks, nothing happens.
- It never dismisses anybody and never changes the list. A roommate who is at work, at school or on another lot stays on the list, so his
  marks stay. `Household.RemoveTemporary` raises no event, so he stays on the list there too.
- simler90's core mod replaces `RemoveRoommateInternal` and has the same gap. The hook runs the installed body first, so it works with both
  by reading.
- Left as it is: EA also marks everybody a roommate meets while he is one. Those marks go only when he leaves. A roommate who leaves without
  a body stays on EA's list, and his marks stay.
- With `movekeeproommates` (docs/12287, `fix/gradbeds1223`): that one moves the time at which `StopAcceptingRoommates` sends the roommates
  away. EA's sending away still ends in `RemoveRoommateInternal`. Different methods, any order. A roommate added again is marked again by EA.

## woohooresetend

- Cause: tent and igloo end their broadcaster in `PostWooHooBehavior`, the trailer at the end of `Run`. Only the undisturbed act gets there. A
  reset runs `Cleanup`, which doesn't know the broadcaster.
- How long it goes on: for good. The shipped tuning has `TimeDuration` -1 for all three, which EA describes as "until manually deleted". The
  lot keeps it in the save. People within 8 m of tent or igloo react every 5 Sim minutes, within 15 m of the trailer every 20.
  It ends when the object goes, for tent and igloo also at the next WooHoo there that ends normally.
- Fix: `WooHoo.Cleanup` ends the broadcaster of the tent or igloo when the act of this very order had begun (EA's jealousy alarm was set, one
  line before the start). The trailer's order keeps its own broadcaster and ends it in `Cleanup`. An order that only waited changes nothing.
- Not healed: reactions already stuck in an old save.
- Not built: the dome of the dream pod. The lead was wrong: a Sim's reset also resets the pod, and `BedDreamPod.DoReset` takes the dome away.
- Not built, same family: `DollHouse.Play` and the academic business planner.

## Tests (built, not run)

| Repro | What it does | What it doesn't show |
|---|---|---|
| `petadoptcaller-force` | EA's hand-over step runs 20 times (our number) for a kitten made for the test; read are the Sim it picked and the parent mark. Control: a caller who lives elsewhere leaves EA's draw alone | car, greeting and talk: the step ends where the car would open, because there is none |
| `roommatemarkgone-force` | two NPCs in EA's list, one leaves his household; read is what the panel asks. Control: the other keeps place and mark | nobody dies or really moves |
| `woohooresetend-force` | EA's start and clean-up for a tent and a trailer order; read is the lot's list of running broadcasters. Control: an order that never began | no real reset, no act, no igloo |
| `roommatemark-save` | a leftover mark is saved and loaded with the switch off (still there) and on (gone); the real roommate stays | |

Queues `force-<switch>-1223` and `roommatemark-save-1223`.
