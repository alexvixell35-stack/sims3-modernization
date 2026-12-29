# 2991: a drink served unseen was paid twice (`unseenservice`)

2026-12-29. Bug of ours, in every build with `unseenservice` on (docs/628, default on). File
`mods/ts3fixes/src/UnseenService88.cs`. No new switch.

## What happens

`unseenservice` completes an order at a Late Night bar at once when nobody can see the customer and the bartender. At the end it runs
the order's own `RunBehavior`: pay, credit the bartender, pick the drink up. It called that method with `MethodInfo.Invoke`.

The game's script engine cannot put a task to sleep that has such a call on its stack. `CarrySystem.PickUpWithoutRouting` waits for
an animation, so it throws `NotSupportedException` ("Attempting to yield in a non-yielding context!"). By then the customer has paid
and the bartender has the tip and the skill points. Our error path removes the glass and leaves the order to EA's code, which serves
it again, in full view of nobody, and charges it again.

The engine's log line names the chain: `yieldrefuse: EA yield refused ... BarAdvanced+OrderDrink.RunBehavior`. It stands in the log
of each longer Bridgeport run on a build of main.

## What the fix does

Both bodies of the order (`RunOrderBehavior`, `RunBehavior`) run through a delegate, which the engine can put to sleep. The delegate has
an EA type (`SyncLoopCallbackFunction`): a save can meet this frame asleep, and a class of ours there would spoil the Sim's record.

`SvcRunOrderOf` is gone, `BodyOn` (DelegateBind.cs) does the same now. It did not work before: it compared `GetBaseDefinition()` of the
override with the base method, and in the game's Mono the two are never the same object, so every call threw. The first test run of this
fix failed on it (59 errors, nothing served). It now takes an override by its missing `NewSlot` flag. The other caller on main is
`wildlotskip` (default off), whose animal pick always fell back to EA's lot because of this; its new behaviour was not tested.

## Effect on saves

None.

## Test

`unseenservicepay-play`: two evenings in Bridgeport at ultra speed, then the counters of `unseenservice`.

Bridgeport, two evenings at ultra speed, the same steps on both builds. Loaded core mod: a private build of simler90's core with more fixes.

| Build | Drinks served unseen | Meals served unseen | Orders that threw |
|---|---|---|---|
| main (`06b8637bd`) | 0 | 17 | 18 |
| this branch | 24 | 20 | 0 |

The harness marked the run of this branch as failed: the pattern of the repro expected the two counters in the other order. The numbers
above are from that run. The pattern is corrected and was checked against both answers, but the run was not repeated. The second charge
itself was read in the code, not counted.
