# 12682. A flag for our own calls counts only for the Sim whose call it is (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2395d). Source `mods/ts3fixes/src/TaskFlags.cs`, check `TaskFlagsChecks.cs`. No tuning file changes, nothing new in a save. These are mistakes of our own fixes, not of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `flagpertask` | on | 122250-122252: another Sim's call would be turned away (off) / was not (on) / errors; 122253-122256 the same per place: slot, way out, stairs, leg |

## What happened

Four fixes make a call of their own that comes through their own hook again. A flag says "this is our own call, leave it alone". It was one flag for the whole town, but the calls wait, and other Sims act meanwhile.

| Flag | Fix | Held while |
|---|---|---|
| `sSlrBusy` | `slotretry` | a Sim walks his second try to a seat or an object |
| `sBuBusy` | `blockeduse`, the way out | a plan, a fade and a second plan |
| `sSnrBusy` | `stairadj` | the second plan |
| `sUfInLeg` | `unseenfbleave` | a townsperson walks the first visible part of a long way |

In that time a walk of any other Sim that failed got no second try. He shrugged and gave up, as in the game without the fix. For `sUfInLeg` the plans of all other Sims went without the help for unseen Sims.

The flag was cleared only by the action that set it. If that action ends with the world (quitting to the menu, travelling) without its clean-up code, the flag stays set until the game is closed. That part is read from the code; that the clean-up code does not run then was seen in an older fix (docs/939), not measured here.

## The fix

Each script task has its own mark. Just before the old flag is read it gets the answer for the running task. All marks and flags are cleared when the world is left. A flag that is set although no task has a mark is still believed.

For `slotretry` a task is marked only while one of the two new front methods is on its stack, because only they take the mark away again. So a mark cannot stay behind for a Sim who was saved in the middle of a walk.

The released bodies in which a Sim can be saved asleep stay word for word. `SlotsHook`, `PartsHook`, `SnrAfterPlan`, `UrxBegin`, `UbTrip` and `UblLand` have a short new method in front of them. `UfPlanBody` is not touched: its flag is set right in the depth count that `UfPlan` calls just before it. `UfLeave` and `BuAfterPlan` have a new body and keep the released one as `_v037`.

The fronts have different IL checksums (measured in the built file), so a later release can tell a Sim saved in one from a Sim saved in the other (docs/1021).

Frames (docs/130 §11): every walk to a slot list or to a seat is one frame deeper, also with the switch off. That is the price of the unchanged bodies. `SnrAfterPlan` adds one frame under the second plan of `stairadj` only, `UbTrip` and `UblLand` one frame during a boat trip or landing of an unseen Sim. An ordinary route plan gets none.

## Two small repairs with no switch of their own

- `unloaddesim` (off by default): things handed back to a Sim of a family you are not playing were destroyed, because the game's `Inventory.TryToAdd` does that for such Sims and still says it worked. They are now added with `TryToAddTemporary`.
- `lineswitch`: to see whether somebody already wants a free toilet, all Sims in town were walked once per free object, about 3 ms each time (docs/960). They are now walked once per search, and again after each route plan. The answer is the same.

## Not covered

`blockeduse`, `stairadj` and `unseenfbleave` are tested only by setting their flags by hand. A Sim who was saved during a walk to a slot or a seat goes on after loading without a mark, until that walk ends. If it fails and he gets a second try, that try counts for the whole town as before, or it can get another second try inside it. His next walk is normal again.

## Test

`flagpertask-force`. First the four flags are set as if another Sim's task had set them, read, and the world-quit step is called by hand (the world is not really left). The same step shows that a second try without a front leaves no mark. Then two Sims walk to a fridge each. Both fridges stand where nobody can walk to; each is put in a good place when its Sim's second try begins. The good places are on open ground and were tried with the fridge standing there. The second Sim starts while the first walks his second try. The answer is given only when both walks are over and both Sims are back where they stood.

## Result (2027-01-01, run solo-2395d)

Sunset Valley, simler90's core installed. No errors counted.

| Case | Off | On |
|---|---|---|
| A mark set by another Sim is taken for an own one (four marks) | 4 of 4 | 0 of 4 |
| A mark the Sim has set himself is recognised | 4 of 4 | 4 of 4 |
| Marks still set after the world was left | 4 | 0 |
| Two Sims whose first try fails, the first one walks his second try | The second gets no second try and does not arrive | The second gets his second try and arrives |
| 60 objects asked whether somebody has them (22 and 32 were taken) | | Same answers as before |

Three earlier runs stopped in the set-up of the walking case. Forced. Not seen in a natural run.
