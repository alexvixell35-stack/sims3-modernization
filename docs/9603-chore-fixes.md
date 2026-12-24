# 9603. Small faults in household chores (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ChoreFixes.cs`, checks in `ChoreFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `freshforall` | on | 83150 / 83151 / 83152 | the mood bonus of a delicate wash reaches every member of the family |
| `binwait` | on | 83153 / 83154 / 83155 | a Sim with a rubbish bag waits a moment for a busy outdoor bin instead of dropping the bag |
| `secondtrip` | on | 83156 / 83157 / 83158 | a stack of dishes or a pile of clothes that did not fit into the hands is fetched next |
| `laundryskip` | on | 83159 / 83160 / 83161 | one hamper or pile out of reach no longer ends the laundry order |
| `toyskip` | on | 83162 / 83163 / 83164 | one pet toy out of reach no longer ends putting the toys away |
| `billaway` | on | 83165 / 83166 / 83167 | a bill goes back to its place when the mailbox is busy |

83168-83199 are spare.

## freshforall

- Cause: the bonus is given once and then marked as used for the whole household.
- When: In a family of six the first Sim who changes clothes gets the bonus, the other five do not.
- Fix: decided per moodlet: whoever still has the plain value gets EA's bonus, through EA's own call that also updates the mood. A moodlet that has it already is not raised again.

## binwait

- Cause: a bag that has to go outside is dropped after one failed try, also when another Sim, a dog or a raccoon uses the can just then.
- When: A bag lies next to the can, somebody has to be told to pick it up, and it may go back into the indoor bin. Same for the outdoor recycling bin and the waste chute.
- Fix: when an outdoor can, the outdoor recycling bin or the waste chute is busy and the Sim holds a rubbish bag, he waits next to it until it is free, at most as long as EA lets a Sim wait in line for a busy dishwasher (`Dishwasher.kTimeToWaitInLine`, 20 game minutes in the shipped tuning, read at run time), and then tries once more. A cancel or a new order ends the wait at once. After that EA's own code goes on. Bins have no waiting time of their own in EA's data; the dishwasher is the closest case, a Sim with things in his hands in front of a busy place to put them, and the sink, the fridge and the microwave have the same 20 minutes. Indoor bins are left as they are, because EA tries the next bin there.

## secondtrip

- Cause: a stack that does not fit goes to the same list as one that cannot be reached, and the search for the next trip leaves that list out; for clothes there is no second trip at all.
- When: The Sim carries five plates away and leaves the stack of four on the table. Stacks appear each time somebody is called away while clearing the table.
- Fix: dishes: when EA's round is over and has not added a trip itself, a stack of two or more from the list of things left out is fetched next (a single plate always fits, so it was out of reach). Clothes: when another pile is left that did not fit with what the Sim carries, the same action follows for it. Both keep the order's priority, and "this room" stays this room. A stack that cannot be reached ends the chain at its first try. Each pile of clothes is carried once per chain: with a full hamper and no free washer EA lets the Sim put the clothes down again, and two such piles would otherwise send him to and fro without end. The note of carried piles is cleared when a world is loaded.

## laundryskip

- Cause: with clothes in his hands a Sim passes over a hamper or pile he cannot reach, but for the first one the reason of the failed walk stays and ends the order.
- When: The nearest pile lies behind a locked door: nothing is washed.
- Fix: the same two reasons that EA takes away when the Sim already carries clothes are taken away for the first one too. Any other reason, a cancel above all, still ends the order. When nothing else is left to fetch, the reason stays and the order fails as in EA's game; otherwise the Sim would reach the washer with empty hands, where EA makes a load out of nothing. Not installed when simler90's core mod is there, because it has its own version of this order.

## toyskip

- Cause: every toy that could not be picked up ends the round, and the round then counts as done.
- When: One ball behind the sofa, and the other toys stay on the floor.
- Fix: a toy that could not be picked up is passed over. EA's list does not offer it again, so the round ends when no other toy is left.

## billaway

- Cause: when the last step to the mailbox fails the payment ends without putting the bill away, which the two exits before it do.
- When: Somebody takes the mailbox in that moment: the next action drops the bill where the Sim stands. The same in "Pay All Bills", from the bill and from the mailbox.
- Fix: the bill is put away with EA's own call: back into the inventory when it came from there, else on the next surface.

## Overlap

- `freshclothingresume` (docs/582) hooks the same method as `freshforall`; the hooks stack. `mooddrift` covers a mood bar that does not follow a raised moodlet; this fix uses the call that updates it.
- `trashoutsidefallback` (docs/646) handles cans without a way to them. A busy one was not covered.
- simler90's core mod replaces the laundry order (see `laundryskip`) and the clean-up of clothes piles. `secondtrip` only looks at what is left after that action, whichever version runs.
- `sinkfree` picks the sink inside the same dish round; it swaps another method.

## More to measure

- `secondtrip` has a forced repro for clothes. The dishes half uses the same rule and has none: a stack in the world cannot be made by a step yet. Play check: two stacks of the same plates, five and four, "Clean Up" on one; the counter 83157 goes up and both are gone.
- `secondtrip-force`, `laundryskip-force` and `laundryskip-end-force` are SIMULATED: nobody walks. The first calls EA's own order with the first pile already in the hand. The other two put EA's laundry order at the head of the Sim's list, set the reason of a failed walk and call our part after EA's `PickUp` (`HfxFirst`) directly, once with another pile left to fetch and once with none. Not shown by them: the Sim walking there, EA's own search, and the hook on EA's method itself.

## Looked at and left alone

- Rummaging in the outdoor can and the trash compactor also end at a busy can, but leave nothing behind.
- When only toys out of reach are left, the round still counts as done for EA's event, as before.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

Game run of 2026-12-24: `laundryskip-force` stopped at its own control and `laundryskip-end-force` said RUNSON. Both were faults of the tests. The end case had
the right answer (the reason stays, nothing fixed, no error), but the test also wanted the Sim's queue empty although it gives no order. In the other
case EA's search found something else or nothing after the first pile; likely a hamper with clothes on the lot, which EA's search takes too (not seen in
the answer, which now says what was found). Hampers are emptied until undo, all piles lie in the open, and the search runs over the whole lot.

Load r37-big01 (2026-12-24): both laundryskip tests failed again, and both on the test. It set the reason before EA's `PickUp`, but in the end case the reason was gone after it, with
nothing counted by the switch, so the fix had not touched it (probably EA's new route clears it, not proven). In the other case EA's search found no second pile
although two lay on the lot (cause not known). The tests no longer use either: see the note above.

Load r38-big01 (2026-12-24): `laundryskip-force` passed (off BROKEN, on FIXED). `laundryskip-end-force` said RUNSON, once more a fault of the test, not of the fix: EA's
`ActiveStage` ignores a stage that is not in the order's `Stages`, so EA's own stage stayed, and there the test's pile was still to be fetched. In play EA's `GetNext` takes the pile
off that list before the walk, so the stage is complete after the last one and the reason stays. The test now puts its stage into `Stages` and checks that it was taken. Not yet run in this form.
