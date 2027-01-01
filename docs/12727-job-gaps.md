# 12727. Four tests of the game that forget a case (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-05a and multi-03a). Source `mods/ts3fixes/src/JobGaps.cs` (checks: `JobGapsChecks.cs`). No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `bathroomcounts` | on | 123970-123972: questions answered no (off) / answered yes (on) / errors. Every look of the mouse counts |
| `noboybeard` | on | 123980-123982: beard jobs allowed for a child (off) / refused (on) / errors |
| `fishbowldrag` | on | 123990-123992: fish not counted (off) / counted (on) / errors |
| `dipreason` | on | 124000-124002: entries offered in vain and orders lost (off) / greyed out and carried out (on) / errors |

## What happens

- **An architect's bathroom.** `Renovation.Requirement.CouldBeSatisfiedBy` asks whether a new thing is a toilet, a sink or a shower by its class. `AllInOneBathroom` and `SonicShower` are plain objects, so the answer is always no. The job Bathroom Redesign always asks for all three: with the all-in-one bathroom the report says that they are missing and takes 1000 points for each, and the client is unhappy. `Renovation.IsLotInValidState` asks once more for a toilet and a shower or tub on the finished lot, again by class: when the new things replaced the only ones, the job cannot be handed in at all.
- **A stylist's job for a new beard.** `Stylist.IsJobValidForSim` asks the sex but not the age. On a day without school a boy can be the client. Create-a-Sim hides the beard button for children, so the job can only end as incomplete: no reward and 5 relationship points less.
- **A fish dragged into a fish bowl.** `FishBowlBase.OnHandToolDragDrop` tells the wishes about it only when the fish comes out of a Sim's pocket. Out of the fridge, a chest or from the floor it does not count. The bowl's own orders always count.
- **Join Skinny Dipping.** The menu test looks at the outfit of the Sim in the pool, not at the one who is to join. It then pushes Skinny Dip as if it were the Sim's own idea. A pregnant Sim, or one near a child, gets an order that vanishes. So does a tired Sim or one afraid of water, although the plain order Skinny Dip on the water works for them.

## The fix

- `bathroomcounts`: where the game says no, the all-in-one bathroom counts as toilet, sink, shower and "shower or tub", the Sonic Shower as shower and "shower or tub". The colour under the mouse and the other architect jobs ask the same question. The look at the finished lot counts them too; a fridge and enough beds are still needed. A thing that was put down before the fix was never counted, so selling it or putting it away takes nothing off the count.
- `noboybeard`: no beard job for a Sim younger than teen. All other jobs stay.
- `fishbowldrag`: when the fish was in nobody's pocket, the selected Sim gets the credit, once, if the bowl is on the Sim's home lot.
- `dipreason`: where the game's Join says yes, its own test for Skinny Dip is asked for the Sim who joins. If it says no, the entry is grey with that reason, or not shown when the game has none. An order of the player that the game would lose is given as the order that the player has for it: Skinny Dip on the water of that pool. The order that Join pushes is reserved by the game's tuning for Sims who go by themselves, and never for a tired one. That also goes for Ask to Join, but a guest who is tired, or not let in there, still stays out: a tired swimmer can drown.

## Saves with a running job, and what is not covered

- A beard job for a boy that is already offered in a save can no longer be started. One that is already running stays as it is.
- Makeup jobs for girls.
- A job that is already running in a save: an all-in-one bathroom or Sonic Shower put down before the fix still shows as missing in the list. Sell it and buy it again, then it counts. One that came out of the family inventory can also go back there and be placed again; the game refuses that for things bought in the job.
- Ask to Join in the menu: it is still offered when a child is near, and then nothing happens.
- A bathtub job: the all-in-one bathroom is no bathtub. The game's own jobs ask for "shower or tub".

## Test

`bathroomcounts-force`, `noboybeard-force`, `fishbowldrag-force` and `dipreason-force`, with test Sims and things that are taken away again; no hour of the day is needed. The first two ask the game's own question. In the first the two new things are made with the game's class on the looks of a fish bowl, so that no pack is needed. They, two fridges and a toilet then stand on two empty lots, and the game's look at a finished lot is asked for a job that nobody took; its count of toilets is read while things are sold and placed on paper. In the third the game's hand tool really holds the fish, only the mouse is missing. In the fourth the swimmer's place and outfit and the joiner's state are set by hand, and the orders are only read from the queue: nobody walks to the pool.

## Result (2027-01-01, run multi-05a, the first three multi-03a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `bathroomcounts` | The all-in-one bathroom and the Sonic Shower count as nothing | They count as toilet, sink and shower, and as shower |
| `noboybeard` | The beard job is offered for a boy | Not for a boy. For a teen and a man it is, and a boy can still get a new hairstyle |
| `fishbowldrag` | Counts from the pocket, but not from the fridge or the floor | Counts once from each |
| `dipreason` | Offered to a pregnant Sim. A tired Sim or one afraid of water gets no order | Grey with the reason for the pregnant one. The tired one and the one afraid of water go on your order. As an invited guest the tired one stays out |

Forced: the game's own code was called. No whole job was played.

**Repaired since the first version:** the fix itself refused a tired Sim's order. It now gives the plain Skinny Dip order, and this run is with the repaired version.
