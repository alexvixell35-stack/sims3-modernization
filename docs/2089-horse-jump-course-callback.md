# 2089. Horse jump course: a deleted jump leaks a global route callback (`horsejumpcb`)

**Status:** built from code 2026-12-18, default off, NOT RUN in game. Branch `fix/horsejumpcb-1218`, counters 9996-9999 (reservation `fixes-9996`), selftest `tools/selftest/horsejumpcb`.

## 1. What players see

A horse runs a jump course while one of the course jumps is deleted, sold or otherwise destroyed. When the rider's run ends or is reset, a script error follows. After that, every route plan in the game calls the dead interaction's route callback for the rest of the session. That is a small per-plan cost, and the interaction is kept alive. EA's `base.Cleanup` (the standard exit and the end of the mounted interaction) does not run either.

## 2. Cause [verified, decompiled]

- `HorseJump+RunJumpingCourse` adds its `PostPlanDelegate` to the static `Route.PostPlanCallback` while it plans and runs the course (`Delegate.Combine` after `DoPlan`, and again in `PersistPostLoad`).
- Its `Cleanup` first runs `foreach (ObjectGuid g in HorseJumps) GameObject.GetObject<HorseJump>(g).RemoveFromJumpCourse(Actor);`. Only after that loop does it remove the callback (when `mActiveRoute != null`) and call `base.Cleanup()`.
- `GetObject` returns null for a jump that no longer exists. The resulting NullReferenceException skips both the removal and `base.Cleanup`.

The single-jump interaction `HorseJump+Jump.Cleanup` uses `Target` (the object in use), so it does not have this shape.

## 3. Fix (`horsejumpcb`, `kHorseJumpCb`, default off)

A hook runs before EA's `Cleanup` (`HjcHook`) and does two things:
1. If the run still holds its route, it removes the run's callback from `Route.PostPlanCallback`. The delegate is bound through `Fixes.Bind` to the same private method EA uses, so it compares equal to the one EA added. The hook then clears `mActiveRoute`, so EA's own removal is skipped and never runs twice.
2. It drops the course jumps that no longer exist from `HorseJumps`. EA's loop then releases the remaining jumps and reaches `base.Cleanup`.

The fix makes no other change. There is no teleport and no change to save data, and it applies to every Sim (an EA bug fix under the CLAUDE.md household rule). The hook installs only when `kHorseJumpCb` is True at load, and the runtime switch decides each call.

Counters:
- 9996: callbacks removed first (switch on).
- 9997: missing jumps dropped (switch on).
- 9998: would (switch off): a run with a held callback or a missing jump.
- 9999: errors.

## 4. Mod overlap

None found. NRaas Overwatch adds its own `Route.PostPlanCallback` handler (StuckCheck) but does not touch the course run; simler90 not checked.

## 5. Repro (not run)

`horsejumpcb-forced` (`repro_horsejumpcb`) needs no course and no rider. It makes a `RunJumpingCourse` instance that never runs, gives it a route, lets EA's own `PersistPostLoad` add the callback, puts one guid without an object into `HorseJumps` and calls `Cleanup`. The same call without that guid is the control.

Expected results:
- **Switch off:** a NullReferenceException in `RunJumpingCourse.Cleanup`, and the invocation list of `Route.PostPlanCallback` stays longer than its value before the run (9998 = 1).
- **Switch on:** no error, the list goes back to its baseline, and 9996 and 9997 are at least 1.

## 6. Proof status

Built from code, not run in game. The offline rule checks (7 rows, 5 mutants) and the wiring checks are in `tools/selftest/horsejumpcb/run.ts`.
