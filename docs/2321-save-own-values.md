# 2321. A Sim that waits inside one of our fixes drops out of the save

Switch `savestackown`, on by default. Code: `mods/ts3fixes/src/SaveStackHooks.cs`. Only saves made with this mod are affected; the fault is ours.

## Cause

The game saves a running action by writing the Sim's waiting script stack value by value. At the first value it cannot write it gives up on the
Sim's whole task. Objects of our own classes cannot be written. A fix that holds one while the Sim waits therefore costs the Sim its running
action in the save. The savefail report (docs/1041) counts this as `savefail_ours`.

`tools/waiting-hook-locals.ts` finds such places in the built file. Until now each was repaired by itself (docs/12530). New ones kept coming:
21 saves of a build with most open pull requests lost two Sims, one in a line (`LswExitHook`) and one on the way into a hot tub (`HtsGetInHook`).

## Fix

While a save is written, an object of a class of ours in a local value, an argument or on the evaluation stack is written as empty. The game
writes and reads empty values without trouble. The running Sim keeps its value: only what goes into the file changes. Structs and enums of ours can be
written and stay as they are.

After a load such a place goes on with an empty value. Places that test for it go on as usual. At a place that does not, the action ends with a
script error, and the Sim starts over, as it did before.

The separate repairs of docs/12530 are still better where the value matters after a load.

## Test

`savewait-saveload` of docs/12530, Steam 1.67, simler90's core loaded, Bridgeport, both states in one session: a child bakes in the toy oven, an
adult walks to a group meal, a man walks into a rabbit hole, then save and load.

| switch | tasks not written because of us | log line |
|---|---|---|
| off | 1 (`FwOvenHook`) | |
| on | 0 | `savestackown: 1 values of ours written empty` |

No script error came after the load. In both states the child had the baking order again after the load, and it ended without a result, so this test
shows the written task and not a gain the player sees.

Not tested: the line and the hot tub after this change, and a load at a place that does not expect an empty value.
