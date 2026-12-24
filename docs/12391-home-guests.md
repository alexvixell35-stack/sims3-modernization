# 12391: guests at a house behave like guests

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/HomeGuests.cs`, checks `HomeGuestsChecks.cs`, repros
`ForceHomeGuestsHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `poolpartyswim` | on | 119311 / 119312 / 119313 | guests of a pool party get into its pool, and nobody scolds them |
| `visitequal` | on | 119314 / 119315 / 119316 | a visiting friend does on his own what EA does not scold him for |
| `visitlength` | on | 119317 / 119318 / 119319 | bad talks end a visit earlier, good ones lengthen the minimum stay |

119320-119350 are spare.

## poolpartyswim

- Cause: "Get In" at a pool carries `InappropriateForVisitor` 1.5. A stranger's or acquaintance's limit is lower, so
  `Autonomy.ComputeCheckScore` takes 1250 from the order; everything that speaks for it at a pool party gives about 110 to 135. If the guest
  gets in through a player's order, `SituationComponent.ProcessChecks` books bad manners and the host scolds him.
- Fix: for a guest of a `PoolParty` or `NpcPoolParty`, on the party's lot, this check does not count for the pool and its ladder.
- Unchanged: ordinary visits, other parties, skinny dipping (EA marks it a second time, for best friends). In winter EA's own score
  still keeps everybody out of an outdoor pool.

## visitequal

- Cause: the score bars an order when its value is equal to the guest's limit (`>=`); the scolding starts only above it (`>`).
- Fix: for a guest with limit 2 (friend) an order of value 2 is not barred. That is: treadmill, exercise machine, bench, chin-up bar, ballet
  barre, workout to TV or stereo, a loose book, his own tablet, reading to a toddler.
- Unchanged: bed, nap on the sofa (it is also marked 2.9), shower, fridge, coffee, computer. Limits 1 and 3 are left as they are: 3 would
  open booby traps.

## visitlength

- Cause: EA loads `VisitLength` (6 hours for every relationship) and `VisitLengthChange` (by mood of the talk, from +1 to -2 hours) and never
  reads them. Today only 3:00, distress, being thrown out or being left alone ends a visit, or that the guest finds nothing to do.
- Balance below zero: the guest goes home at 6 hours plus the balance, never before EA's 3-hour minimum. One awkward talk (-0.5) ends
  a visit at 5.5 hours. Balance above zero: the 3-hour minimum grows by it. No balance: as before, he does NOT leave at 6 hours.
- He goes with EA's own order (`Sim.MakeSimGoHome`), at the lowest priority, so after his current action. `GoHome.Run` calls
  `VisitSituation.OnSimLeavingLot` first, at any priority: that is EA's farewell message.
- He is not sent while he: talks; was asked to stay; has any order above free will; does something together with another Sim; lies in a
  bed or lounger (WooHoo goes order by order); sleeps; is at a party, in a group or on a date; works here; is a roommate, service or role
  Sim; has a small child with him; or while a Sim of the played household has an order aimed at him.
- The waiting order is looked at every Sim minute. If one of the first reasons comes up, or the balance is no longer below zero, the order
  is taken back, also when he is already walking but still on the lot. EA asks every half hour, so he may be sent again later.

**Ours, not EA's:** how a balance is applied; that a talk counts when the mood between guest and host becomes another one; the look every
Sim minute. The balance is not saved: after a load a visit starts without the talks before it. An order home that waits while the game is
saved stays in the save as EA's order and is not taken back after the load.

## With other mods

simler90's core (docs/data/mod-method-diff.csv) has no row for the five methods hooked here. He changes `GuestStartingInappropriateAction`,
which runs as he wrote it. The background scorer (`AutShadow`) runs the same swapped scoring body.

## Repros

Queue `homeguests-1223`. Each has an off arm, an on arm and a control in both arms.

| Repro | Shows | Does not show |
|---|---|---|
| `poolpartyswim-force` | score and bad manners at a pool party; control: ordinary visit stays barred. On arm: he gets the order and `read` says whether he is in the water | that guests choose the pool often |
| `visitequal-force` | treadmill score for a friend; control: stranger stays barred, EA does not scold the friend | the other orders of value 2 |
| `visitlength-force` | minimum stay after a friendly talk, order home at a balance of -1 hour (SIMULATED, written into our record: EA throws a guest out after the third rude talk; the guest's queue is empty for the one call that asks EA), taken back when asked to stay, given again; control: 7 hours without talks go on | real talks (the friendly mood is set directly), a talk that starts while the order waits, WooHoo |
