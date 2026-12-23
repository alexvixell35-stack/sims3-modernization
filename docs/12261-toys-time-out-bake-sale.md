# 12261. Five small faults at toys, time-outs and bake sales (`catchguests`, `timeoutneeds`, `bakesalestay`, `toyfootprint`, `bakesalereturn`)

Date: 2026-12-23. Code: `mods/ts3fixes/src/YardPlay.cs`, checks `YardPlayChecks.cs`, repros `ForceYardPlayHandlers.cs`.
Read in the decompiled game code, built, **not run in game**. Counters 115493-115507: would / fixed / errors for each switch.
All five are on by default (EA bug fixes). No tuning value changes. One number is ours: the end of a fight is looked for once a sim-minute (section 5).

## 1. `catchguests` (115493-115495): a guest can be asked to play catch

- **Cause.** `PlayCatchPickUpBall.GetValidCatchCandidates` takes a partner of the same household, or on a community lot, or one who is
  *not* greeted on the lot. The seesaw offers the same social with the same list (`GetValidPlayCandidates`) and asks for one who *is* greeted.
  The menu and the Sim's own choice both use the list.
- **Player sees.** A friend comes over; "Play catch" is greyed out or lists only the family. Whoever still stands outside is offered.
- **Fix.** The seesaw's rule. EA's other tests (the social is possible, child or older, distance, what the toy allows) stay.
- **What goes away.** A visitor who has not been let in is no longer offered on a home lot, as at the seesaw. Community lots are unchanged.

## 2. `timeoutneeds` (115496-115498): no punishment for a starving child who leaves the time-out

- **Cause.** The time-out ends itself for a starving child with the exit reason `HigherPriorityNext`. `DoTimeOut.Run` then reads that reason
  as breaking the time-out when an adult is near: trouble points and a new scolding, which leads to the next time-out, which ends at once.
- **Fix.** `ApplyDeviantBehavior(BreakTimeOut)` does nothing when the child was called away and has an extreme need or there is a fire on the
  lot. That pair is EA's own: `HorseBeingLedPosture` drops the reins for the same two reasons (`InMotiveDistress`, `IsFireOnLot`).
- **Still punished.** A child whose time-out the player cancels, also when it is hungry, and a child called away for anything else.

## 3. `bakesalestay` (115499-115501): the player's Sim stays after buying nothing

- **Cause.** `BrowseOrPurchaseFromSim.Run` sends every buyer home who bought nothing. That clears a townsperson away; it also sends a Sim of
  the player home, who only looked at the table by himself.
- **Fix.** EA's order home is taken out of the queue in the same moment, for a Sim of the player only. It is told apart by its priority
  (`NonCriticalNPCBehavior`); an order home by the player stays. Townspeople still leave.
- **Not reachable for the player as shipped (found 12-23).** The shipped tuning of `PurchaseAutonomously` says `DisallowPlayerSim="True"`, and
  the game then refuses the order for every Sim of the player (`Tuning_DisallowPlayerSim`). The player's own order (`BakeSalePurchase`) always
  names an item, so it never ends in "bought nothing". The fix can act only where another mod changes that tuning. Read in code and tuning, not measured.

## 4. `toyfootprint` (115502-115504): peg box and xylophone free their floor

- **Cause.** `EnableFootprintAndPushSims` blocks the floor also when it answers "no" because a Sim could not be pushed away. The four orders at
  the two toys then give up, and their `Cleanup` frees the floor only after a start that worked. The peg box also loses the pegs it has just
  made. Other EA objects free the floor on the same answer (rotating wall door, diving well, sandbox).
- **Effect, read in the shipped object data.** The peg box has two areas for this, one on each side (about 0.7 x 0.8 to 0.9 tiles). Both are of
  the kind "for pathing", without the "discouraged" mark, and off at first. So a blocked side is closed for routes. The xylophone code uses the
  same two names; its own data was not found and not checked. The floor is freed by the next play that works, or when the toy is reset.
- **Not proven.** How often a push fails, and whether the toddler can still reach his place on the blocked side.
- **Fix.** Before EA's `Cleanup`: when the order never began, the side is blocked and nobody plays there, the floor is freed; the lost pegs are
  destroyed. A side that is in use is left alone, also when the user is the same Sim: the queue cleans up a second order that is cancelled while
  it waits, and his running order keeps its floor.

## 5. `bakesalereturn` (115505-115507): the winner goes back to the table

- **Cause.** After the quarrel over the money EA sends the seller back to the table when he gives in. When he fights, nobody does.
- **Posture check.** `ArgueWithBully` has no tuning in the shipped data (`[DoesntRequireTuning]`) and so no posture conditions. The queue then
  takes the standing transition of the seller's posture, which is `StopTending`: posture gone, table without seller. EA's own return order fits:
  `TendTable` is refused while the table has a seller. So the seller stands beside the table in both cases.
- **Fix.** When the seller won (EA has ordered the other Sim home), he gets EA's own `TendTable` order as soon as the fight is over. Not when he
  has any order by then that is not his own choice, when the table is gone or taken, or when he is on another lot. After a lost fight nothing
  is added: EA lets the winner take the money first, and a seller at the table would start the quarrel again.
- **Limits.** The end of the fight is looked for once a sim-minute (our number). The wait is not saved: after a load during the fight the
  seller stands around, as in EA's game.

## 6. Others at the same places

simler90's core has no row for the methods changed here (`docs/data/mod-method-diff.csv`; its two `Punishment` rows are other methods).
`bakesaleseller` (docs/225) changes who counts as the seller of a table and works with both bake sale switches.

Same call without freeing the floor, seen but not read to the end: `Treehouse`, `ChairBarStool`, `ChairDining`.

## 7. Repros

`<switch>-force`, queue `force-<switch>-1223`, agent step `<switch>_force`. Expected: off `BROKEN`, on `FIXED`, errors 0.

- `toyfootprint-force` sets the state of the failed start itself (floor blocked, pegs made, order not begun) and runs EA's clean-up. At the
  adult's side it also cleans up a second order of a Sim who plays there; that must leave the floor blocked in both arms.
- `bakesalereturn-force` sets the chances of fighting and winning to 1 and puts them back.
- Both bake sale repros use children at 16 h: the shipped tuning lets only children tend a table or steal from it. A refused order is named.
- `bakesalestay-force` cannot reach a verdict with the shipped tuning (section 3): it ends with "the game refuses the order at the table".
- `timeoutneeds-force` puts a child into the player's household first.
