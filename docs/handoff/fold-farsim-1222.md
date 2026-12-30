# Fold far-Sim review findings (branch bugfix/fold-farsim-1222, from 452f90531f)

Status 2026-12-22: all six findings were read against the code and hold. **Items 1-6 are built (not run in game).** The first
agent used its context on reading. The design below is complete enough to build without reading the files whole again.
Everything here is [read in our source] unless marked [inferred]. What makes EA code throw at each site is still [inferred].

| # | Finding | Checked | Fix |
|---|---|---|---|
| 1 | MAJOR save flush loses a failed rebuild | holds | built, selftests and package compile green, not run in game |
| 2 | MAJOR FcReattach leaves a broken record | holds | built, selftests and package compile green, not run in game |
| 3 | alarms stripped before the record | holds | built, selftests and package compile green, not run in game |
| 4 | far take: throw after car and items | holds, wider | built, selftests and package compile green, not run in game |
| 5 | demote: throw after car and items | holds, wider | built, selftests and package compile green, not run in game |
| 6 | one catch for the whole T4 frame | holds | built, selftests and package compile green, not run in game |

UnloadDesim.cs belongs to another agent (UdFade undo, UdReinstateLaterTick catch). Do not edit it. Ask which helper the undo
exports before items 4 and 5: they need the same undo. No commit of that agent was found in the fold-*-1222 worktrees.

## 1. FarSimT4Core.cs Wake / Flush
**Built 2026-12-22.** `IOps.Lost` runs before `Forget` on every path. `Ft4Ops.Lost` claims with `DsRec.Lost` and the last spot, and asks
for the reinstate. `OddAtSave`: a lost rebuild is never "odd" for the save, so it is made or refused by name, also with no home, a
role, genie or imaginary friend. With no home `DsMake` tries the last spot, never on a lot that is out. Open: a homeless NPC that
stays unbuildable refuses every save until the bounded clearing (Rodney, 2026-12-22) is built on this claim. The car point below stays.

- `Wake` does `mPh.Remove`, `ops.Forget`, then returns 2. `Flush` only counts it. `Forget` removes sFt4Desc, so a callback after
  `Wake` has no description any more. Only `Ft4Wake` (FarSimT4.cs:178) claims.
- Build: add `void Lost(ulong id)` to `IOps`, called in `Wake` when `!ok`, before `ops.Forget(id)`. Ft4Ops.Lost reads d from
  sFt4Desc and does `DsClaim(d, null); UdReinstateLater(d, d.LotHome);`. Then delete line 178, so every path (wake, Ft4Flush,
  DsBeforeSave) claims once. A throw in Lost must not stop the flush: catch, Errors++, log.
- DsBeforeSave flushes at line 232 and builds its list at 256-260, so the claim is in `gone` and SaveMake retries or refuses.
  A claim with Old = null is skipped by the fade loop at 234.
- A description with no home: UdReinstateLater ignores it and DsDecide answers "odd", so that save is not refused. Decide it.
- Forget also drops the reserved car when there is no Sim (sFt4Car removed, nobody gets it). Same today in Ft4Wake.
- Test: FarSimT4Test.cs Ops needs Lost; with Broken, Flush must call Lost once per id, before Forget, and serve later ids. Pin
  in farsimt4/run.ts that Ft4Ops.Lost has both calls. IOps implementers: Ft4Ops, FarSimT4Test.cs, FarSimBuffsTest.cs.

## 2. FarCareer.cs FcReattach / FcTick
- Line 285 removes sFc, sFcDesc and sFcJob; 295 puts back sFc only. A throw in FcSettle or FcPayOut skips 303. The next FcTick
  throws KeyNotFoundException at 144 (`sFcDesc[id]`), and its catch is outside the loop, so later ids never run. DsCareer
  (DesimSave.cs:219) and FcOnCreation (194) index sFcJob the same way.
- Build: in FcReattach, `finally { sFc.Remove(id); }` around the settle; levels and re-arm each in their own try, so the re-arm
  (OnSetupWorkDayAlarms, FcL1Rearm) runs after a throw in the settle, PromoteSim or DemoteSim. In FcTick, a catch per id for the
  settle loop and for the FcTryDetach loop, with FcErrors and the capped FcLog.
- Pay: `FC.Run` moves FromH and `TakeDue` clears DuePay before PayOwnerSim is called. So a throw may lose a payment but a retry
  cannot pay it twice. Keep that order and never put the amount back. Do not retry Pending after a throw; count FcLost.
- Pay, settled (2026-12-22), safer than the line above: `FcSettle` adds `s.Pay` to `r.DuePay` after `Run` (early return only when DuePay is
  0 too), and `FcPayOut(d, c, r)` calls `FC.TakeDue(r)` as the last step before `PayOwnerSim` (for a player: take, FcMust0, no pay). A throw
  before EA's call keeps the amount for the next settle, a throw inside it is never retried. Write mPerformance in a finally.
- Keep all three tables until the drop step (they are consistent during the settle), then remove all three together. Move the body of the
  FcTick loop to a function per id (`continue` becomes `return`). FC_MUT anchors and pins that move: `FcPayOut(d, c, FC.TakeDue(r));`,
  the `FC.HWait` / `FC.HGone` lines with `continue`. farrhl1/run.ts reads FarCareer.cs too.
- Other FcReattach callers: DesimSave.cs:221, DirectSave.cs:98 (after its own FcSettle at 96).
- Test: the game side does not compile offline. Put the step order (settle, drop, levels, re-arm, each guarded) and the per-id
  loop into FarCareerCore with delegates, and test there: settle throws, pay throws, promote throws; the record is gone, the re-arm
  ran, later ids are served, pay is called once. farcareer/run.ts pins the text of the pay, level and re-arm lines and has
  FC_MUT anchors: update both together.

- As built: `FC.Reattach`, `FC.Each`, `FC.Guard`, `FC.Accrue` and `FC.PayDue` in FarCareerCore.cs. A pay still due when the record is
  dropped, and a pay EA threw on, count FcLost and are logged (`unpaid=`); neither is retried.

## 3. FarCareer.cs FcTryDetach 215-224
- Build `rec` (reads c.Performance) and store sFc, sFcDesc and sFcJob before the first alarm goes.
- Storing alone is not enough: a throw half way leaves a record with some EA alarms still armed, so both EA and the model run the job. On
  a throw, reattach at once (AReleased). `FC.SetupNeeded` looks only at the end handle, so a partly stripped set whose end handle
  is still valid would not be completed: clear the rest first, then re-arm.

- As built: `FC.Detach` (store, strip, then on a throw clear the rest and reattach). Not covered: `FcL1Strip` catches its own throw, so a
  half-finished strip of the game-day, demotion or carpool alarms does not reach this undo (FarCareerL1.cs, other branch). A strip that
  throws every time is tried again once a sim hour; the errors are counted and the log is capped.

## 4. FarTake.cs FxTakeForUnload 135-154
- The catch returns Refused with the car, items and beds gone. UdHandOff then calls UdStart, which may let a living Sim walk off.
- Wider: DsNote (143) has already claimed the Sim. If it lives on, DsBeforeSave (238-240) destroys it at the next save. The undo must
  end that claim too (sDs entry with Old == s; see DsBuilt for the matching DrBuilt).
- Build: in the catch, when s is alive and not in sUhTakes: car back (T4.CarBack rule), items back (UdRestore), claim ended,
  exception logged. Registering the take first is worse: UhTick would then hold a take whose fade never started.
- UdRestore treats what the inventory holds as fresh EA grants; check that it drops nothing of a Sim that was never rebuilt.

- As built: `d4d9621d19` is merged and the catch calls `UdUndo` (alarm, opacity, items, car, claim). The far take keeps the car in `UhTake.Car`,
  which `UdUndo` does not know, so the catch first puts it in `sUdCar`: it goes back to the Sim, or waits for the next Sim when the fade
  alarm cannot be ended. The Sim is put in `sUdFading` first, so in that case the ceiling tries once more. A throw before the car step undoes
  nothing; a take already registered answers Pending. The answer stays Refused, so the stub may still fade the Sim, whole again.
- Not given back: bed ownership and the references DhScrub cleared (as in `UdUndo`). When the alarm cannot be ended, the moodlets of
  `UhTake.Buffs` are not kept for the next Sim. A living Sim still has its own: FbTake only reads them.

## 5. FarSimT4.cs Ft4Demote 323-369
- With a record, the catch calls Ft4Wake: the Sim still exists, so `Built` runs and Forget gives back car and moodlets. Items and
  beds do not come back, and the exception is not logged. Add UdRestore for a living Sim, and the log line.
- Wider a: a throw after line 333 and before Held (335) leaves sFt4Desc, sFt4Ph and sFt4Pos without a record: FcHeld then says held.
  Call sFt4Ops.Forget(id) there.
- Wider b: a throw after s.Destroy() (357-360): CreatedSim is still set until EA's Dispose runs, so Ft4Wake counts it as built by
  another path and forgets it. The NPC then has no Sim and no claim, as in item 1. Use DsDoomed(d) and claim it there.

- As built: `DemoteThrew` in FarSimT4Core.cs decides. No record yet: `Forget` (wider a). Record and the Sim stays: `Built` (car and moodlets
  back), then `UdUndo` for the items; the Sim is put in `sUdFading` first, as in item 4. The exception is logged, capped.
- Wider b, other than planned: no claim. When the Sim goes anyway (`DsDoomed`, or CreatedSim already changed) the record stays held, as after
  a normal demote. Ending it would give the car to the Sim that is going, and EA parks or sells it then.
- Not given back: bed ownership and the references DhScrub cleared (as in `UdUndo`).
- The "P3 broken" line (`p.LotCurrent != d.LotHome`), confirmed and fixed 2026-12-22. EA's `Sim.Destroy` does not touch CreatedSim; `Sim.Dispose`
  clears it, and that runs in the next script tick [verified, decompiled; V-631-10]. So the `Ft4Wake` right after `s.Destroy()` got true from
  `HasSim`, and `Built` ended the record: no Sim, no claim, car on the Sim that goes. Fix: `IOps.Going` (`DsDoomed`), and `T4.Wake` keeps the
  record while it is true. This also covers a flush or another wake in the same tick. The wake on that line is gone.
- Changed by it: a Sim whose placeholder is not on its home lot is no longer meant to be rebuilt at once. It stays held and wakes like any other
  (approach, alarm, story, save); `sFt4OffHome` still counts it and must be 0. That the line is ever reached is not seen in a log.
- Open: a save in the very tick of a demote. The record is kept now, but the drain in DsBeforeSave waits only for Sims in `sDs`, so that save
  may be refused by name where the Sim was lost without a word before [inferred, read].

## 6. FarSimT4.cs Ft4Frame 234-299
- One try covers both loops, so an id that always throws stops every later wake and demote. Catch per id in the wake loop (247) and
  the park loop (283); Errors++ and a line capped by sFt4Lines / kFt4LogCap. Keep `near` as it is (one approach wake a second) and
  the `break` after a demote. farsimt4/run.ts pins several lines of this method.

- As built 2026-12-22: both loops of `Ft4Frame` catch per id (`Ft4Threw`: Errors++, capped log). An id that threw rests up to 10 s real time
  (`T4.Threw`, `T4.Skips`, `kThrewUs`), then it is tried again. A demote that threw while the Sim stays rests too; before, it was picked again
  every frame and the `break` kept every other Sim from its demote.
- While a held id rests, its frame wakes (approach, scope) wait too; the direct wakes (alarm, story, save) do not.
- Open: `CreatePlaceholder` that answers null throws nothing, so that Sim is still picked every frame.

## Left
Items 1-6 are done; one commit per topic. Not run by this lane, for the fold: directsave, savebarrier, belongings, deadrefs and playpick
(they run mutants), the gate, mutation runs and a game run. The covering selftests: farsimt4, farcareer, farrhl1, farsimbuffs, desimrefs, directsave,
unloaddesim, savebarrier, belongings, eventcrowd and faron (they read these files) and the ts3fixes package compile. No new counter is
needed. Mutation runs are waived until 12-25; do not call `mutants --dry`. No switch values change.
