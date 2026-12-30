# No interaction object of ours in a save (lane save-own-interactions-1228)

`mods/ts3fixes/src/SaveOwn.cs` + `SaveOwnCore.cs`, around the EA write in `CloudedSaveBarrier.cs`. Switch `saveown` (`kSaveOwnSwap`), ON; it acts only when a clouding feature queued one of our interactions. Evidence, sweep of other objects of ours and open items: `docs/handoff/save-own-interactions-1228.md`. Not run in game.

## Design
- For the write only, a queued `RhHhWaitWork` / `HsHelmHandOff` is swapped for the EA interaction it stands for, with our priority and cancel flag. Right after, also after a failed write, ours go back where they were; a stand-in that moved or started is left alone (`save-own: not put back=N`).
- The swap wraps the write itself, not `SoOut`..`SoBack` around our `write()`, which waits frames (review of 4e93abecc).
- A clouded job or school lot that is in the world but not yet bound is bound first (EA's bind step only, no page-in). Lot still out: the trip is left out of the file and counted (`lot-out=N`).
- EA's version cannot be built although the lot is in (no job, job not bound, no rabbit hole, no helm, or a throw): ours stays in the queue and in the file, as before this fix. Counted (`kept=N`) and logged per Sim (`save-own: kept sim=<name> why=<reason>`). With the mod the trip survives the load; without it, see Known limits.
- Switch `saveown` off: nothing is swapped, the write logs `save-own: off`.
- No `OnReset`; other queued actions are not touched. `FsbDrive` has its own flush.
- Log lines: `save-own: on` once per session (switch read-back, first save), then `save-own: out=N lot-out=K running-left=M kept=J` when any is nonzero.

## Known limits
- A wait already RUNNING (or in transition) at the save stays in it, and EA's class cannot be written for it. [verified, code] `RhHhWaitWork.Run` sits in `RhHhWaitBound` and `HsHelmHandOff.Run` in `HsHandOffRun` (only while a boat trip is under way): the Sim's saved task stack holds our methods' frames and our object, not only the queue entry, and EA's interaction does not exist yet (made after the wait). Removing our class would mean unwinding the live Sim. Once the wait ends, the pushed trip is EA's class and saves normally.
- Load without the mod [verified, EA 1.69 IL; not run]: the unknown object reads as null, the task holding it is dropped and `OnLoadFixup` removes the null queue entries. [inferred] The save loads; that Sim is reset, loses the waiting trip (not at work or school that shift unless sent again) or the sail order, and the rest of its queue; not stuck.
- Load with the mod [inferred, not run]: the frames resume. The lot demand (`sRhHhDemand`) and the clock behind `t0` are not saved, so a resumed work or school wait may end early ("rhhh wait ceiling", trip dropped) or wait up to 5 min; the helm hand-off has no trip left and pushes at once.
- A queued trip whose lot is still out at the write is left out of the file and counted (`lot-out=`); no lot is paged in for a save.

## Pre-mortem
- Our own `write()` waits frames and the sim sees the stand-in. Fixed: the swap is inside the wrap of the EA write. [inferred] EA's `SaveGame` and the calls after it inside that delegate do not give up the frame.
- The write throws and the stand-in stays. [verified, code] put back in `finally`; selftest covers a throwing write.
- A second save starts with leftovers. [verified, code] `SoOut` calls `SoBack` first; selftest covers two saves.
- The stand-in changes state when made. [verified, EA 1.69 IL] `CreateInstance` sets its own fields and the static `sNextId`; the car definitions only store the car.
- A loaded stand-in never had `OnAddedToQueue`. [inferred] it runs anyway; only the destroyed-target notice is missing.
- Without the FvcRoad sync route stall fix the queue's packages run dozens of slow sync road searches per frame (farviewcars is on). Fixed: ported into both arms (below).

## Static review
- Second code review of 779c11afe: PASS (static only, no game run).
- Review of the later fixes (kept case, bind first, switch; 030213e6e): PASS (static only). Its two additions are in 339ad2bcd.
- [verified, code] household and selected Sims are swapped too: the file holds EA's instance or nothing in place of our object, not their exact state (docs/1024 "Own interaction swap", `hh-allow`); Rodney agreed on 2026-12-28: an exception to the household exemption for this fix only, unknown scope included. No teleport, no faked result.
- [verified, code] the helm stand-in comes from EA's definition directly: no helm interaction listing (and no Test) during a save.
- [verified, run] `tools/selftest/saveown`, `directsave`, `savecomplete`, `savebarrier`, `saveguard`, `clearnpc`, `householdexempt` pass. SaveOwnCore mutants run at the fold.
- Port of d7e43c7a6 (FvcRoad sync route stall fix, 76b2247d0): clean cherry-pick, mod and selftest files only; no file of SaveOwn touched. Static only, selftests not rerun.

## Packages (2026-12-28, EA 1.69)
- Fix arm: `ts3fixes.package.save-own3-1228-ea169` (76b2247d0, sha256 cf98849baa18).
- Control: `ts3fixes.package.save-own-base2-1228-ea169` (07fb0ada7 on `base/save-own-base-port-1228` = 955fc05bd + the same cherry-pick, sha256 518abfbe93b7). refs-resolve-check did not run for it (worktree without game-copy).
- The arms differ in source only by the own-interactions change. The `save-own2` and `save-own-base` 1228 packages lack the port and are no longer queued. The Steam 1.67 package was not rebuilt.

## Live queue (not run)
`tools/harness/queues/save-own-1228-ea.json`: a household waiting work trip behind a sleep, saved at normal speed; b its load with the mod, the Sim goes to work; c the same load without our mods (`ourMods: false`); d save at once with the trip first (running-left); e its load without our mods; control base package; save matrix (release mode, this branch's package). The class check is a manual step, commands in the queue note.
Work waits behind a sleep started at Energy -90; jobs a and control end N/A (void) unless it is still behind the sleep just before and after the save, and a also needs `running-left=0`. Job d (running) depends on timing: a miss means not reproduced. [inferred, not run] `lot-out=0` (the lot binds before the save, else job a FAILs); the queue shows "Work"; the Sim leaves the home lot within 300 s.
Gap: `HsHelmHandOff` has no job: the entry is offered only to a household Sim on a born (clouded) houseboat deck, and no repro or agent command sets that up (the Isla Paradiso sail repros run a household with no boat). Covered by the selftest and code review only.
