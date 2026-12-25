# 12455: five slips in the story of the townspeople

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/MoveInPartner.cs` (first two), `mods/ts3fixes/src/TownStory.cs`. All switches are ON. EA's story progression leaves the played household out, and so do these. No tuning value changes, nothing of ours is saved.

| Switch | EA | Now |
|---|---|---|
| `petsmovealong` | A Sim who lives alone with pets moves in with the partner; the pets stay in a house without a human. | The pets go along. |
| `childrenmovealong` | A parent moves in with the partner and leaves small children with a teen. With no teen the parent never moves. | The own children go along in both cases. |
| `storyweight` | "Pig Out" and "Diet" always change the weight by the whole maximum. | By a random share of it. |
| `noteenwedding` | The story engages teens, and marries them when they share a house. | It stops at Partner (going steady). |
| `roommatepick` | "RemoveRoommate" and "KillRoommate" take any human of the household. | No baby, toddler, child or pregnant Sim. |

## petsmovealong, childrenmovealong

`MoveInWithPartner.CanRemoveSimFromHousehold` decides who may leave. It counts humans only and takes a teen for a carer. `Execute` moves one Sim.

- Pets go along when no living human of teen age or older stays.
- Own children under age go along, teens too, when a small child would stay and no grown-up with it. A teen without small children in the house may stay alone, as in EA's code.
- A small child who is not the Sim's own (a brother, a grandchild) would stay without a grown-up: this Sim does not move.
- **No room:** the partner's household keeps EA's limits (8 Sims, 6 pets, 10 in all). If the family does not fit, this Sim does not move. EA's code then tries the other way round, so the partner may move in here. If that fails too, nobody moves and the pets keep their human. EA's own remedy for pets without a human is the social worker who takes them away; we did not use it here, because staying is the better end.
- The family leaves first, then EA's `Execute` runs, so EA closes the empty household itself. `moveinpartner` (docs/563) still chooses the mover.
- EA's forecast for the town's numbers (`UpdateDemographics`) still counts one mover. It only weighs the action.
- More single parents can move in with a partner than before: EA refuses them when there is no teen.
- simler90's core has its own rule here (no move when only pets or own children would stay). Neither switch is patched beside it; one line in the applied log.

## storyweight

`ChangeFitness` draws a share for the weight, throws it away and adds the whole `kMaxBodyShapeChange` (shipped 0.5, on a scale from -1 to 1). Fitness, one line above, uses its draw. The draw is made again after the action is built and before EA weighs it. On average a step is half as big, so the town reaches EA's weight targets more slowly. simler90's core has the same lost draw; the switch works beside it.

## noteenwedding

EA's "Propose Marriage" is for young adults, adults and elders only (`AGE x="Y,A,E" y="Y,A,E"` in the shipped social data). The story's steps ask no age. Now the step to Fiancee or Spouse is missing for a couple with a teen. Teens who are engaged already stay so and are not married by the story. `spcouplesplit` (docs/12002) hooks the same `Execute` for quarrels; the two work together. simler90's core has the same rule, so nothing is patched beside it.

## roommatepick

Reach is narrow: dorms in the University world and lots of the type "Apartment". When EA's pick is a child or younger, or pregnant, EA draws again, up to 20 draws (our number); then the action has nobody and EA drops it. Who else dies or leaves is still chance.

- #1269 (`killroommatebot`) asks EA's `KillSim.CanKillSim` for the Kill pick. That covers pregnant Sims there, not children, and not RemoveRoommate. Our redraw goes through its hook, so its rule holds.
- #1512 (protection flags) and #1514 (AddRoommate's limit) do not touch the pick.
- Not changed: RemoveRoommate may still take the only grown-up of a family.

## Counters

Would / fixed / errors: 120101-120103 `petsmovealong`, 120104-120106 `childrenmovealong`, 120107-120109 `storyweight`, 120110-120112 `noteenwedding`, 120113-120115 `roommatepick`. 120116: moves refused at Execute because the household had changed.

## Test

Queue `townstory-1225`: `townstory-pets`, `-children`, `-weight`, `-wedding`, `-roommate`, `-move-save`. SIMULATED: EA's own story actions are built, and for the first two and the wedding also run, for stand-in Sims in one command, which removes them again. `-pets`, `-children` and `-wedding` need a load without simler90's core. A moved family is made of EA's own `Household.Remove` and `Add` only, as in EA's move. `townstory-move-save` moves a stand-in parent with a small child, a dog and a cat into the partner's house by EA's story action, saves, loads and compares households, homes, couple, child and pets; it also needs a load without simler90's core. None of them has run in game yet.
