# Travel save and kept items (2026-12-13)

Branch `bugfix/travel-save-kept-items-1213` on top of `bugfix/travel-save-graves-1213` @531b0d1d1. Not folded: `CloudedRecloud.cs` belongs to the Alienware, their answer on PR #3 comes first. NOT RUN in the game.

## Verdict
| Part of the claim | Result |
|---|---|
| A travel save is written before `RcFinish` ran on lots that just came in | true [verified, source + logs] |
| Their kept items are then saved loose | false: they are in a container's inventory, the container lists them, and EA repairs the link back at every world start [verified, source + logs] |
| Something is lost | yes: the **carried object alarms** are in no save [verified, source + logs], 11 runs, 1 to 9 alarms each |

Evidence and sources: docs/370 sec. 231, docs/51 "Travel save and kept items".

What the player sees [inferred]: after the return, plants on such a lot do not grow, harvestables do not time out, trash cans cannot be rummaged again. Nothing is gone or floating. Possible exception: fruit in a nectar maker whose squishing was interrupted is destroyed at the return.

Households: a home or property of a household never pages out, and an item in a Sim's, family or fridge inventory is never a kept item. A household's item left in a container on a community or other Sim's lot is handled like the others.

## Done
- Fix in the save's page-in of re-clouded lots. It differs from the change named in the graves handoff: it waits until the check's replay ran (one settle pass later), waits for dropped twins, and calls `MpQueue`. Without these a lot would be finished before its replay, or mods would miss its objects after a normal save.
- The long wait is gone (`CbStarted`, docs/370 sec. 231). My first note here said "normally 2 or 3 frames": that was wrong, most checks ran to the cap of 60. Cause: the check waited for objects that never get a script. All lots of a save now wait in the same frames, with one cap for the save.
- `tools/selftest/savekept`: first 13 of 18 cases failed on the old code, then 5 of 28 for the wait (five stuck lots took 295 frames). Now 29 of 29; 20 of 20 source mutants killed (in temporary copies, `run-mutants.ts` was not needed).
- Text pins follow the new lines: `recloud`, `frozenpageout`. All 41 self-tests that read `CloudedBorn.cs` or `CloudedRecloud.cs` end with rc 0.
- ts3fixes compiles against Steam 1.67 and EA 1.69 (scratch builds, not registered).

## Left
1. Answer of the Alienware, then the fold by its owner.
2. Full `node tools/selftest-all.ts` after the game chain.
3. Game proof from the next normal travel run, no forced repro: for each lot that waits, `recloud save wait ...`, `recloud save page-in lot=...` and `clouded-alarmcarry: in lot=...` come before `save: start`, and `save-flush travel ... left=0`.

## Pre-mortem
- The travel save waits at most 60 frames in total, 2 to 5 expected [inferred]. The new line `recloud save wait` gives the real frames and milliseconds.
- Script start-up runs in the host's own script tick, not in `CbStep`, so it goes on in the yields while travelling [verified, static; not seen in a travel run]. If it does not, the lot is finished at the cap, `unready=` names it, and its census line may say `differs`.
- **The check in play now ends after 2 to 5 passes instead of 60 on up to half of all page-ins [inferred].** Something that used to settle unseen in those 60 passes can now show as `census=differs` or a later `WorldBuilderDataObject`. The waits for dropped twins and data objects are unchanged. Watch the first normal sweep for new `differs` lines.
- A script object that is not a `GameObject` is never shown by the lot query: such a lot still runs to the cap, as before.
- Carried alarms go back into a world that is about to quit. The write comes next, no simulate tick of ours runs between them.
- Mods were not told about lots that a save itself pages in before this change, and still are not. Left as it is.

## Next commands
    node tools/selftest/savekept/run.ts
    node tools/selftest-all.ts
