# Save failure detector (2026-12-20), branch feature/save-fail-detector-1220

Built from feature/save-stack-root-fix-1220 @0dca702760. No doc number taken: docs/1041 stays with the save-stack-check branch (feature/save-stack-check-1220), which builds the static check and the hook fixes. Fold: both branches touch SaveStackHooks.cs; this one adds a block before SmBegin and four lines in SmWriteHook.WriteHook.

## What it does [verified in decompiled ScriptCore, see save-stack-root-fix-1220.md]
- SmWriteHook.WriteHook (always installed, no switch) subscribes TaskStateCollection.SaveFailure(ulong id, string message) for the write, unsubscribes in the finally.
- Per failed task, one line `savefail: task=<hex> scope=.. sim=.. ours=yes|no why=method|this|stack|field|none|unreadable frames=outer>..>inner` (12 frames, 80 chars a name, 700 a line, 50 lines a session).
- ours = a hook method of this assembly on the stack, or `this`, an eval-stack value or a field value whose type is of this assembly (SmOurs). Frames are read with ContextOrig / ValueOrig (the game's own calls: no mapping, no dump). Unreadable task (swap refused, throw) counts as the game's.
- One line per save, also 0 and 0: `savefail: savefail_ours N savefail_game M (session: ours X game Y)`. Counters are static ints, no registry slot (as nearestlotlazy).
- Read-only: every step is in a catch-all, the handler never throws into the save, the written bytes do not change. No switch. No teleport, fake or save-data change: no household exemption needed.
- Open: the enum/struct rule of the root-fix handoff is not needed here: ours is decided by the runtime type's assembly.

## Harness (tools/harness change, merges between game runs)
queue.ts: `SAVEFAIL_FORBID = {'savefail_ours [1-9]': 0}` is merged into logForbid of every saving job (run.saveReload / matrix / saveMatrix / a repro named *save*), in `jobLogForbid`. Selftest asserts match and no-match lines. The new queue carries regexCases for the key.

## Tests
- tools/selftest/savestackglue (494 checks): no failure -> 0/0 line; game task vs hook frame vs value of ours split; saved bytes equal the unhooked save; handler cannot read the task; log throws in the handler; the game's writer throws; refused swap; line cap; listener count 0 after every save. Mutant markers (10) at the end of SaveStackHooks.cs, run at the fold.
- Static review: the added block uses only SmOurs / SmOursMethod / SmWho (existing), ContextOrig / ValueOrig only when SaveStackMap.Refused == 0.

## Pre-mortem
- The event never fires on a real failed save: then the per-save line says 0 0 and the scan still shows failures by other lines (the srm3 scan). The queue requires the line only, not a nonzero count.
- SaveFailure raised on another thread: the static counters are plain ints (lost counts possible, no crash).
- ContextOrig after the task ended returns false: counted as the game's, why=unreadable. A run with many "unreadable" lines means the task is gone before the event: move the read, not the rule.
- A stub method on a failing stack counts as ours even if not the cause: intended (the unmodded game cannot load it).

## Queue
tools/harness/queues/savefail-detector-1220.json (NOT ARMED, dry-run green): sfd-smoke-steam, sfd-save-loop-steam (save-write-loop, detector line >= 3), sfd-srm3-scan-steam (srm3-savefail-fix, detector line >= 30; rate with srm3-scan.ts --prefix SvFail-fix-). Pin: ts3fixes.package.savefaildet-1220-steam167 (builds.json, lineage save-fail-detector-1220), asi/ini/agent = v036ufrc4-steam167. One game run covers this and feature/save-stack-check-1220: merge both, rebuild, repin, then arm. Smoke first; the dry run advises smoke, scan, loop.
