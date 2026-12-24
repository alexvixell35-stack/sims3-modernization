# 12150. Fires at home and what a family does (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FamilyFire.cs`, checks in `FamilyFireChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Which objects count as burnt.** An hour after a tile catches fire EA goes through the objects on it: most of them turn black, small ones, rugs and leaf piles are removed. Pots on a stove are removed after 12 minutes. The fix notes the value of these objects just before, with everything that stands on them. What EA puts back later (public rooms, emergencies) stays out.

**Cars.** They are of the kind that never burns, so a car missing at the end was driven away.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `fireinsurecar` | on | 109800 / 109801 / 109802 | the fire insurance pays for what burnt, not for what was sold or driven away meanwhile |
| `fireownedlot` | on | 109803 / 109804 / 109805 | a fire in the family's second house is announced and insured like one at home |
| `firebravepanic` | on | 109806 / 109807 / 109808 | a brave Sim who goes to put out a burning Sim does not panic first |
| `firesafe` | on | 109809 / 109810 / 109811 | children and pets leave a burning house |
| `orphanroommate` | off | 109812 / 109813 / 109814 | a roommate does not count as the adult who looks after the children |

109815 counts the jumps to a safe place that `firesafe` left out because the pet or the place was in view. 109816-109829 are spare.

## fireinsurecar

- Cause: the insurance is worked out as the value of all objects on the lot when the fire starts, minus their value when the last flame is out. An object sold, or a car driven away, during the fire counts as burnt; an object bought or brought home during the fire hides a real loss.
- When: Somebody drives to work while the kitchen burns: the family gets half of the car's price and still has the car.
- Fix: before the last flame goes out, EA's remembered start value is set to the present value plus what burnt. EA then works out its own share and shows its own message. When both ways give the same sum nothing is changed. A window counts from the moment it is charred, which is also when its fire is put out early or, for a window inside the house, right at the start. A thing that a spell made whole again before the fire is out is not paid. A fire that was burning when the game was saved keeps EA's sum after the load, because what burnt before is not known. If the start value is left over from an older fire, it no longer pays anything either.

## fireownedlot

- Cause: the message, the change to normal speed and the insurance all ask for the household that lives on the lot. A second house has none, although EA lets fires start there for its owners.
- When: The family spends a day in a house they bought; the stove burns, no message comes, and nothing is paid.
- Fix: for a residential lot without a household that belongs to the family being played: EA's message and normal speed when the fire starts, and EA's share of what burnt, with EA's message, when it is out. The money goes to the family that owned the house when the fire started, also when another family is played by then. Leaf piles make no message, as at home. After a load in mid-fire only what burns from then on is paid. Businesses, community lots and emergencies are left as they are.

## firebravepanic

- Cause: when the order to put out the burning Sim was queued, EA sets the answer to "not helping" (flag = !PushExtinguishSim). The caller then starts the panic. The order to help is more urgent and breaks the panic off at once, so he loses its beginning and end, not more.
- When: A Brave Sim or a firefighter sees somebody burn: he starts to wave his arms, stops, and only then helps.
- Fix: once the order to help a burning Sim is queued, the reaction counts as help. No panic. A nearby flame is no longer queued for a moment either; EA drops that order by itself, because helping the Sim is more urgent. A witch or wizard with a wand still casts the ice blast first, as EA has it. If the order cannot be queued, EA's method runs.

## firesafe

- Cause: the reaction sends every Sim to 1.5 to 3 metres from the nearest flame, and children, who cannot fight a fire, then panic there until it is out or they burn. Dogs may stay and bark at the flames, cats hide under a bed or sofa of the burning house. EA's flight for pets ends with a jump to a safe place whenever the way fails or is broken off, in view too.
- When: A bedroom burns at night: the child runs to the bed and waves beside it.
- Fix: only for a fire indoors at the lot where the Sim is, and not for leaf piles, emergencies or a Sim who burns himself.
  - Children run out by the way EA has for visitors who watch a fire (in front of the front door, else to the mailbox), turn to the fire and stay there until it is out. A child who is outside already stays outside. Without a way out EA's reaction runs.
  - Dogs, cats and horses use EA's own flight action at once. A loyal dog tries to fetch somebody first, as before. The startled jump, the barking and the hiding under furniture are left out while they are in the burning house.
  - EA's flight ends with a jump to a safe place when the way fails. Now the way to the front door is tried first, and the jump happens only when neither the pet nor the place is in view. When the player or something more urgent breaks the flight off, there is no jump.

## orphanroommate

- Cause: after a death EA counts every teen or older in the household, and a roommate is a household member. So neither the social worker nor the babysitter is called.
- When: The last parent dies while a roommate lives in the house: the children stay with nobody but the roommate, whom the player cannot control.
- Fix: the family's roommates are left out of that count. EA's own code then calls the social worker, or the babysitter when a grown-up of the family is only away. Off by default because it changes how a game goes on: a player may prefer to keep the children with the roommate. It needs a restart to turn on.

## Overlap

- `FireManager.RegisterFire` and `UnregisterFire` are hooked on main; this branch does not touch them. `ReactToFire.DoHumanReactions` (`firesvcnull`), `PlanToNearestFire` (`fireclip`), `TryLoyalDogSaving` (the loyal dog fix) and `ShouldReactToFire` are hooked elsewhere and are still called as before.
- `Urnstone.CheckForAbandonedChildren` makes the same count of its own, roommates included. `fix/servicework1222` replaces that method, so it is not changed here; `orphanroommate` covers the Grim Reaper's count only.
- simler90's core mod changes none of the methods hooked here. It changes the Grim Reaper's method that calls the social worker, which gets the corrected count.

## Looked at and left alone

- A baby in a burning crib: everything that stands in an object goes with it when it is removed, but the three cribs of the game (cheap, expensive, Into the Future) only turn black, and the tile a baby or toddler is on never catches fire. Beds, high chairs, sofas, swings, box stalls and tents also only turn black. Not covered: Store and custom-content cribs or playpens that are set to be removed by fire, and about 200 catalogue entries that could not be read.
- Brave and Daredevil children, children with the Coward trait and children somebody has promised to protect keep EA's reaction (they fight the fire, faint, or are helped). Toddlers and babies cannot leave by themselves.
- Teens and adults who do not fight the fire still panic beside it, as EA has it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`firebravepanic` has no forced repro: read in EA's code, not forced in game. The order to help passes all of EA's tests for an action, with
two Sims of the town, and the old repro failed in its set-up in four runs. In the last one (`r41-big01`, 12-24) the arm with the switch off
showed the fault (order given, answer "not helping"); with the switch on EA did not give the order, and the log does not say which test
refused it. So the fix itself has never given a result in the game.

`firesafe` has no forced repro: read in EA's code, not forced in game. Both EA's reaction and the fix are a walk (to the flames, or out of
the house), and a child in a burning room may catch fire on the way. In the run of 12-23 the child was outside at the reading and EA's
reaction had not been asked (`would` 0), so that run says nothing about the fix.
