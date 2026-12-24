# 12295 Orders that are broken off and take something with them (ts3fixes `skeletonkeep`, `samplekept`)

Status: built 2026-12-23 from EA's code, not yet run in game. Both switches are ON by default (EA bug fixes). No tuning value
changes. Counters are would / fixed / errors. Code: `mods/ts3fixes/src/WaitClean.cs`.

## `skeletonkeep` [116383-116385]

- Cause: an anatomy skeleton that is used from the pocket carries a mark "came out of the pocket"; at the end the owner takes it
  back only when the mark is set. Both orders ("Bone Up", "Test Skeletal") clear that mark also for a Sim who only stood in line and
  gave up, or whose order was called off.
- Trigger: a Sim studies his own skeleton, a second Sim gets in line for it and gives up. The owner leaves the skeleton on the lot.
- Fix: when a Sim gives up and the owner's pocket order for the same skeleton is still running, the mark is set again.
- Swaps: `RunFromInventory`, `Run`, `Cleanup` of both orders. EA's code runs unchanged inside.

## `samplekept` [116386-116388]

- Cause: the analysis of a scientific sample destroys the sample at its end and never asks whether it was finished. A call-off after
  one minute uses it up, and the message "the analysis went well" can appear too. EA's own science experiments put the object back
  after a break-off, so this is an oversight.
- Fix: when the loop ended for another reason than its own end (`Finished` or `StageComplete`, the question EA's loop answers with its
  result), the sample itself goes back into the pocket: kind, subject and collector stay. The message is held back in that case.
- Swaps: `InteractionInstance.DestroyObject` (acts only for this order and its own sample), `ResearchSample.Cleanup` (a reset in the
  middle), `Sim.ShowTNSIfSelectable(string, style)` (only this one text).
- A finished analysis uses up its sample as before, also when the Sim is reset during the exit animation: the exit reasons are
  cleared only before the next order begins, and a reset runs `Cleanup` before that. Read in EA's code; the forced repro has the case.

Known limits:

- The happy exit animation can still play after a call-off (EA rolls for it, 80 %).
- When the time runs out during the exit animation of a call-off, the analysis counts as finished and the sample is used up.
- When the pocket has no room, the sample is destroyed as in EA's code; this counts as an error.

## Looked at and dropped

- Massage table: a cancelled waiting order clears the mark of the table, but from the start of the massage the giver is in the use
  list, so the table stays in use. The massage orders never ask for the mark. No stuck Sims.
- CPR put back into the queue: an order goes back only when its tuning says it can be interrupted; the shipped tuning says no for CPR.

## Overlap

- `turnqueued` (docs/8303) skips EA's `Cleanup` of the skeleton orders while another Sim is at work. It does not cover giving up in
  line, which is what is left for `skeletonkeep` when both are on. Both stack.
- `studyitemback` (docs/8502) swaps `RunFromInventory` and `Cleanup` of the skeleton orders for an owner who gives up himself. It also puts the skeleton
  back when only the mark was lost, so with both on `skeletonkeep` changes nothing here; it counts for a build without `studyitemback`.

## Test

`skeletonkeep-force` and `samplekept-force` (queues `force-<switch>-1223`, University Life needed): SIMULATED in part, off and on with the
same Sims. Skeleton: all in one step, nobody walks, stands in line or studies. The owner's order counts as the one that runs, the skeleton
stands on the lot with EA's mark, and our list has the order as after the real way out of the pocket. Then EA's `Cleanup` of a second Sim's order
is called, and after it the lines at the end of EA's order. `turnqueued` and `studyitemback` are off for that call, because they cover this case too. Samples: three prepared orders get EA's own
end directly, with the exit reason of a call-off or of a finished analysis; nobody works at a station and the message is not measured.
A line with `setup:` is no verdict.
