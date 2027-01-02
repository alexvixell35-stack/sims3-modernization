# 12749. Wishes that cannot come true, and two that come true by themselves (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-20b, multi-20c). Source `mods/ts3fixes/src/TrueWishes.cs`, check `TrueWishesChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `visithomewish` | on | 124780-124782: wishes for a visit to a Sim without a home that were offered, and visits at an apartment door that did not count (off) / held back, and counted (on) / errors |
| `careerwish` | on | 124790-124792: career wishes fulfilled by university (off) / kept open (on) / errors |
| `parentwish` | on | 124800-124802: wishes for attention from a dead parent that were offered (off) / not offered (on) / errors |

124783-124789, 124793-124799 and 124803-124829 are spare.

## What happens

**"Visit the home of ..."** The test before the offer only asks whether both Sims live in the same house. A maid or another Sim without a home passes it, and there is no house to go to. An apartment neighbour passes it too, but a knock at his door does not count: `Door.RingNPCDoor` reports the door, and the wish only knows lots with the Sim's household on them. Apartment residents are kept on a list of their own.

**"Join a career" and "Change jobs".** Starting university is handed out like a job (`AcademicCareer`). "Go to work" leaves university out. These two do not, so a wish promised at home is fulfilled on arrival at university, without any job.

**"Get attention from Mom" and "Get attention from Dad".** A child gets these when it has such a parent. Nobody asks whether the parent is alive. The game's general test for the dead only looks at wishes that name a Sim, and these do not.

## The fix

- `visithomewish`: while the Sim has neither a house nor an apartment the wish is not offered. It does not wait in the background: it can come up again when the event that brings it up happens again and the Sim has moved in somewhere. A visit at a door counts when the apartment behind it belongs to that Sim or to the Sim's household. Sims from other towns are judged as before.
- `careerwish`: university fulfils neither wish. They stay open, and a real job fulfils them.
- `parentwish`: only a parent who is alive, or a ghost who can be played, counts. This is the rule the game has for wishes that name a Sim. With one dead and one living mother the wish is offered as before. An entry in the family tree whose Sim no longer exists is skipped; the game's own test fails on it.

A wish that is already promised is never taken away by the first and the third switch. The game tests promised wishes again every two hours and drops those whose test answers "throw away". That matters for `parentwish`, whose answer this is. The answer of `visithomewish` ("active but not visible") only takes back a wish that is not promised yet, so there it is a safety.

Not covered: an apartment resident for whom the building has no door of its own is still offered as a visit. Wishes that came true too early in an existing save stay as they are.

`futurejobs` (#2450) changes the offer of "Join a career", not what fulfils it. They work together in either order.

## Test

`visithomewish-force`, `careerwish-force` and `parentwish-force`, with test Sims that are deleted again. The wishes come from the game's own list, go through the game's whole test and judge, and are never given to a Sim. Simulated: for one step a door of the home lot belongs to the test neighbour, a test mother is dead, and one entry in the family tree has lost its Sim. The enrolment at university and the job afterwards are the game's own; only the test student's empty list of fellow students is created by the check, because the game fails on a missing one when a lone student leaves.

## Result (2027-01-02, run multi-20b and multi-20c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `visithomewish` | The wish to visit a Sim without a home is offered. A knock at an apartment neighbour's own door does not count | Not offered. The knock counts, at somebody else's door it does not. A promised wish stays |
| `careerwish` | Starting university fulfils "Join a career" and "Change jobs" | It fulfils neither. A real job afterwards fulfils both |
| `parentwish` | Attention from a dead mother is offered | Not offered. Still offered for a living one, for a ghost who can be played, and for a dead and a living one together |

Forced: the game's own wish functions are asked with made wishes, and the apartment is a door of the home lot with the mark of a neighbour. Not shown: a wish that comes up by itself, a walk to a real apartment.
