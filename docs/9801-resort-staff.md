# 9801. The staff of a resort (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ResortStaffing.cs`, checks in `ResortStaffingChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `resortuniformheir` | on | 85030 / 85031 / 85032 | the successor of an employee with a uniform of his own gets the uniform of the resort |
| `resortuniformorder` | on | 85033 / 85034 / 85035 | "assign uniform" for one employee, from the desk, bar, stand or the finance window, also works on one who has a uniform of his own |
| `resortfirstclerk` | on | 85036 / 85037 / 85038 | the first employee of a new desk, bar or stand keeps the job |
| `resortcrewleave` | on | 85039 / 85040 / 85041 | a maintenance worker who is sent home leaves and is not put back to work on the way out |
| `resortstandowner` | on | 85042 / 85043 / 85044 | guests can buy at a food stand the owner runs himself, and the owner goes on with "Do it yourself" after each sale |
| `resortstandfood` | on | 85045 / 85046 / 85047 | a food stand that came with the world has its low quality menu |

85048-85059 are spare.

## resortuniformheir

- Cause: the mark "has a uniform of his own" is kept with the desk, bar or stand, not with the Sim. ResortWorker.SetWorker clears it, but ValidateWorkersInternal writes the name of the successor in directly.
- When: Design a uniform for the clerk; he ages out, dies or moves in with somebody. The new clerk works in the plain service outfit for good, and "assign uniform to all" skips him too.
- Fix: when the name for a job changes in ValidateWorkersInternal, the mark is cleared, as SetWorker does for one who is hired by hand. In an old save the mark is already wrong: "assign uniform" on the desk puts it right (`resortuniformorder`).

## resortuniformorder

- Cause: AssignResortUniform on the desk does nothing and says nothing for an employee with a uniform of his own, while the same order clicked on the Sim takes that uniform off and dresses him.
- When: Once a uniform was designed for an employee, only a click on the Sim himself can change it, and he is there only during his shift.
- Fix: the order from the object clears the mark first, as the order on the Sim does. "Assign uniform to all" still leaves uniforms of their own alone, as EA wrote it.

## resortfirstclerk

- Cause: a new object has no name for the job, so any free one of the pool is sent. Right after that ValidateWorkersInternal gives the job to a random one of those who are NOT at work.
- When: The new clerk walks to the desk, and at the next pass, 25 to 30 minutes later, he is sent home and another one comes.
- Fix: the one who has just been hired is written down as the holder of the job before EA draws a name.

## resortcrewleave

- Cause: ResortMaintenanceSituation.TimeUp stops its two alarms before the worker leaves; SetToLeave, used when he is dismissed, does not. The next check (30 to 60 minutes) finds him neither working nor idling and starts his work again.
- When: Dismiss a worker who needs a while to get off the lot: he turns round and goes on until his four hours are over.
- Fix: SetToLeave stops the alarms first, with EA's own RemoveTimers, as the end of the shift does.

## resortstandowner

- Cause: both tests of a sale ask for the hired clerk (ResortWorker.GetWorker), and "Do it yourself" has just sent him home. The front desk asks for the working owner first, and the bar keeps its own barman.
- When: The player's Sim stands behind his food stand for hours and not one guest comes.
- Fix: a sale takes the owner who works there as the seller, for both halves of EA's own sale. The sale ends "Do it yourself", so it is queued again behind the sale; not if the player cancelled it or gave the Sim something else to do (what EA marks `UserDirected`, by its flag or its priority level).
- Repair: "Do it yourself" never came back after a sale. EA's queue takes it off for the sale (`RemoveLowerPriorityInteractions`, reason `HigherPriorityNext`) and marks it cancelled, and that was read as a cancel by the player. So the owner served one guest and then stood idle. Now only a real cancel counts (1 Jan 2027, proven in game, run solo-1798v).
- Repair: a reaction of EA in the queue (to a SimBot, mummy, ghost or death; not autonomous either) counted as something else to do, and "Do it yourself" did not come back after the sale. Now only an order of the player ends it (1 Jan 2027, proven in game, run solo-1798v).

## resortstandfood

- Cause: ResortFoodStand.SaveWorldBuilderData leaves out the quality when it is low, the default; LoadWorldBuilderData starts from 0 and not from low, and no food belongs to quality 0. The desk reads its own values back from the right defaults.
- When: At such a stand the player's Sim pays a visit and gets no list, and a guest walks to it, talks to the clerk and leaves without food, until somebody sets the quality.
- Fix: a stand without a quality gets the low one, the default it was saved with, the first time its menu is asked for. Costs and points do not change (EA already counts "none" as low).

## Overlap

- simler90's core mod replaces none of these methods. It does replace the tests of the uniform and hiring menus and PlanResortUniform.Run (docs/data/mod-method-diff.csv); this branch hooks AssignResortUniform.Run, which it leaves alone.
- `ResortWorker.ValidateWorkersInternal` is also hooked by `resortstaffpass` (#1428, a map of households for the pass) and `resortstaffall` (#1434, skips repeats): the hooks chain. `resortstaffall` hires through EA's own FindAssignmentForObject, so a first employee is kept there too. The order matters: `resortstaffpass` walks the list itself and does not call the body it replaced, so the hook of this branch has to be the outermost. It is: `ApplyResortStaffing` comes after both in Fixes.cs, also in a tree with all three (checked in the merged tree 2026-12-22).
- `resortsparewait` (#1438) waits one pass for a leaving worker; `resortfirstclerk` removes one reason for such a change.
- `ResortFoodStand.GetAvailibleFoodGuids` is also hooked for vegetarians (docs/2044): chained, that one filters what this one makes available.

## Looked at and left alone

- Maintenance workers stuck on the way to an object (a report): no cause of its own found in the resort code. The trip to the lot is tried four times, then the service ends; on the lot he is an ordinary Sim who looks for the next job by himself, and the alarms end his shift. `resortcrewleave` and `resortcrewgaps` (docs/9800) remove two things that look like it: a worker who turns round on his way out, and one who is sent for work he may not do.
- The rest of the food stand: food is free at a resort by design; prices, ages, reviews (30 lines, all there) and the copy in blueprints are correct.
- The food stand's Buy leaves early after StandardEntry when the clerk has gone in that second: cleaned up at the end of the interaction, no effect found.
- A hand-picked employee who ages out is replaced without a word. No EA text for it.
- "Do it yourself" counts as a full shift from about half of it (EA's tuned value).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `resortstandowner-force` also has, with the switch on, op `marks` (EA's queue ends "Do it
yourself" for a sale; it comes back behind a reaction, not behind a click or the home button, nor after a cancel) and op `sale` (an owner of the played family at the
stand, a guest who buys with EA's own action, and the owner back at the stand afterwards).

Soak of 2026-12-22: `resortuniformheir` counted 2 errors right after the load. The cause is not known; since then each kind of error is
written to ts3native.log once, with its text.
