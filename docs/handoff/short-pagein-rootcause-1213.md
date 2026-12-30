# Clouded lots that come back almost empty: root cause (2026-12-13)

Branch `bugfix/short-pagein-rootcause-1213` from `merge/integration-1212d` (b87fec520). Not compiled into ts3fixes, not run in the game.

## Mechanism (Steam 1.67)
1. [verified, disassembly] A script object's destroy takes the world object at once, but its script handle stays: `0xD745A0` only puts the id on the pending list (iface +0xBFC). `ScriptHost_ScriptTick` `0xD80BC0` drains it at the next script tick (V-631-10).
2. [verified, disassembly] A page-in creates the objects with the same ids. At the end of the load the script drain `0x94EF80` calls bind `0xD7EC50`, which returns 0 when the id still has a handle (maps +0x1658, +0x1678; test at `0xD7EC97`). The drain then sets the destroy flag on the fresh object (`0x94F0CB`) and the lot loader destroys it (loop from `0xC71206`, call `0xC7122A`).
3. [verified, log] An object without script is not bound and survives. All four lots had `native-only=1` and native read `objects 1`. The 5 of 5/122 and 5/102 is a later managed count; what added 4 is not known.
4. [inferred] The drop end and the page-in were in the same script tick. The log has no tick number. That a page file's rows reach the drain (its script group is written) is read from comments, not traced.

Houseboats and ports: not part of the cause [inferred]. Houses that waited for a later page-in were complete, and so were the same kind of houseboat units in the same log (127/127, 92/92, 61/61), one port with `native-only=1` too (26/26).

## Fix (in this branch)
`RcSinceFlushUs` answers 0 while a dropped id has a script handle and no world object (`RcDropPending`, `RecloudCore.DropPending`). It is a condition, not a time. A live object never makes it wait. The ids stay on `RcLot.Dropped` while the lot is out (vector plus the native-only ids).

Page-ins that pass the gate [read in code]:
- `CbPageIn` (must-load, visitor, travel, save, houseboat unit, "arrive deferred", the household's own lot), `SpiStart`, `AfterFlush.Next`. The only native page-in calls are in `CbPageIn`, `CbClearEnsure` and the sliced path.
- `CbClearEnsure` (the native page-in at CloudedBorn.cs:1317) is called only from `CbPageIn`, after the gate. It destroys placeholders and loads in the same call. On a half loaded lot these can be the page's own objects, the same race, so it now asks `RcDropPending` again after the destroys and waits one tick (`kLagDestroy`). Not in the save guard's last try, which must load.
- The half loaded retry runs through `CbPageIn` and `CbClearEnsure`, so both checks apply.
- `HbPageUnit`: while one member waits, the whole unit waits for that member (it used to load the others).
- Natural same-call case found: `RcUnitRun` calls `CbPageIn(hbId, "unit port refused")` right after the one-call drop of the houseboat lot. The gate now defers it.

Wait: one script tick (one main loop iteration, about a frame). The player keeps seeing the far version of the lot that much longer. A flushed drop still waits the old 1 s.

## Does a script tick run during a save: yes
- [verified, decompile] `MonoScriptHost::Simulate` 0xD81840 calls `ScriptTick(0)` 0xD80BC0 in every iteration, before TaskObjects and before the pause test. ScriptTick first drains the destroy list (+0xC04) and only then, at its end, wakes sleeping tasks. So a task that returns from `Simulator.Sleep(0)` always comes back after a drain.
- [verified, decompiled scripts] `SaveGameSynchronous` (OptionsModel.cs) calls `Simulator.Sleep(0)` itself without a catch before the write, and Sleep throws outside a task. Every `SaveTravel` (GameStates.cs 1643, 1678, 1785) has a `Sleep(0)` just before it in the same task. So each game save runs in a task that can yield.
- [verified, our code] `SgRetry` is the last step of every barrier pass, sleeps with `Sleep(0)` for 50 ms per try, and retries for 10 s (save) or 30 s (travel, town move). Its first try is already after a tick. `SgRetry`'s comment "not in a task: wall time only" is only for a caller outside EA's save code.
- Result: no extra drain is needed, no EA function is called, and nothing is moved before the save. If a caller cannot yield, a normal save is refused as before. A travel save would write the lot as its page; `bugfix/travel-save-hold-1213` covers that.

## Paused and stuck
- Paused: ticks run [verified, above]; `CbStep` runs each frame while paused and `CbAfterFlushStep` has no pause test [read in code]. Same wait as unpaused.
- Stuck: after 5 s one line `recloud: ERROR lot=0x.. is not loaded: the game still holds the script of dropped object 0x..` and counter 9339. The gate stays closed, the row stays, so the lot counts as not loaded and keeps its far version. The log line comes on the next ask (the queue asks every frame).
- Open for Rodney: a lot that is stuck for good and must be in the save refuses every normal save, as any lot that cannot load does today.

## Forced repro: designed, NOT built
`RcSliceStep` starts the end check one step after the last destroy, so an unflushed sliced drop is already drained [read in code]. The race needs a flush or a one-call drop (houseboat unit, "unit port refused").
Op `recloud-race:<mode>` in `RcHarnessOp` (harness only, like `recloud-age`), a static `sRcRace`, default 0:
- `on` = as shipped; `cond` = condition only, the 1 s wait off; `off` = both off (control arm); `stuck` = the handle test always true; `end` = disarm.
- The modes need edits only in `RcDropPending` (off: false, stuck: true) and `RcSinceFlushUs` (off and cond: `long.MaxValue` when nothing is pending).
- Armed: `RcSliceStep` calls `RcSliceFlush(s.Id, "race")` at its first step. After `RcStage("done")` in `RcStep` and `RcSliceStep` call `CbPageIn(last dropped lot, "recloud-race")` once. For a unit the port lot is last and `HbPageUnit` brings the rest. Log `recloud-race: lot= mode= pending=N of M in=0/1`.
- Jobs: `recloud-npc` (BP) and `recloud-unit` (IP), each with `off` (must show the loss: rc -21, `objects` = native-only count) and `cond` (deferred, then `census=equal`); one `stuck` job (ERROR line, 9339 = 1, lot still out, then `end` and `census=equal`). Write the queue, dry run when no game queue runs.

## When the 1 s wait can go
When both `cond` jobs give `census=equal` and both `off` jobs show the loss in the same build. Then remove `kFlushSettleUs`, `sRcFlushedAt` and the extra stamp on `bugfix/recloud-drop-settle-1213`.

## Shared places with bugfix/recloud-drop-settle-1213
`CbClearEnsure` (it edits the household and `e` lines, this branch adds one line after the `stay` check), `RcSinceFlushUs` and the fields above it, `RcSliceEnd` (it stamps at the start, this branch sets `Dropped` near the end), RecloudTest.cs and run.ts of `recloud`. Keep both sides. Its `SgOnPage` filter keeps a half loaded lot's own objects alive; the check here stays right beside it.

## Left to do
ts3fixes compiles, the `recloud` selftest passes with 166 of 166 mutants and 38 of 38 wiring mutants. After that run only the qualified name `Sims3.SimIFace.Objects` changed. ts3agent not compiled (not touched).
The repro op and its queue, docs/51 entries (items 1-4 above and the tick findings, with their marks), PLAN and fix ledger, selftest-all. No mutant covers the wiring in `RcDropPending`, `CbClearEnsure` and `HbPageUnit`. No build registration, no version bump (at the fold). EA 1.69: managed code only, addresses not checked.
