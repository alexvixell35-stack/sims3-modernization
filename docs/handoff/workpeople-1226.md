# Handoff: `exbosstown` and `hangswitch` (docs/12535), 2026-12-26

Branch `fix/workpeople1226`, from upstream/main `790682275a`. Built from decompiled code, NOT RUN in game. Remove this note when the work is finished (as on `fix/talkend1226`).

## Done
- `mods/ts3fixes/src/WorkPeople.cs`: 4 hooks, both switches default ON, read per call. Slots 120470-120475 (would / fixed / errors each), `kCounterSlots` 120476. Switch names, tunables, `build-fixes.ts`, `PatchHandlers.cs` names and `CheckLiveMap.cs` are in; the fixes package builds.
  - `exbosstown`: `CareerManager.get_IsBoss` / `get_IsCoworker`. Not inlined: both bodies branch, so they are none of the six inline shapes of docs/293. All readers are covered, also `StoryProgression/LeaveJob.cs:91`, which the lead did not list. The entries stay. A job counts when it is the owner's `Occupation` or his `School`: classmates are colleagues too, and a test on `Occupation` alone would lose them.
  - `hangswitch`: `OnTimePassed` of `HangWithCoworkersTone` and `PrivateEyeHangWithCopsTone`; `mNumSwitches` goes back to 1 before EA's test. "would" counts ticks, not changes, so it is much higher in the off arm.
- `ForceWorkPeopleHandlers.cs`: commands `exbosstown_force`, `hangswitch_force`, registered in `SystemHandlers.cs`.
- Check for the repros: `Ts3Fixes.Fixes.WorkPeopleCheck`: `run` gives `workpeople check: hooks 4 of 4; verdict: OK`; a switch name gives `<switch> result (switch on|off): would N=n, fixed N=n, errors N=n`.

## Lines the commands print
- `exbosstown force (switch off): after he quit, still protected: boss yes, colleague yes, would 2, fixed 0; control ok; errors 0; verdict: BROKEN`
- `exbosstown force (switch on): after he quit, still protected: boss no, colleague no, would 2, fixed 2; control ok; errors 0; verdict: FIXED`
- `hangswitch force (switch off): partners change at intervals 1 3 (colleagues), 1 3 (police), would 48, fixed 0; control ok; errors 0; verdict: BROKEN`
- `hangswitch force (switch on): partners change at intervals 1 2 3 4 (colleagues), 1 2 3 4 (police), would 6, fixed 6; control ok; errors 0; verdict: FIXED`
- A failed control ends the command with `control failed: ...` and the state it saw; `setup: ...` says nothing about the fix.

## Not done
1. `tools/harness/repros.json`: `exbosstown-force`, `hangswitch-force`, before the `sweep-*` block. Copy the form of `leftbadtalk-force` on `fix/talkend1226` (steps, `regexCases`), without `badtalkreact`. The arm patterns start with `<switch> force \\(switch off\\): `, which no control line has.
2. `docs/12535-work-people.md` in the form of docs/12534, plus its line in `docs/index.md`.
3. `docs/registry.md` row 120470-120475; `docs/data/registry-reservations.json` blocks `doc-12535` and `fixes-120470`.
4. `docs/data/swap-stack-audit.csv`: four rows (`WpeBossHook.BossHook`, `WpeWorkerHook.WorkerHook`, `WpeHangHook.TimeHook`, `WpeCopsHook.TimeHook`).
5. `docs/data/gameplay-preconditions.csv`: two command rows. `tools/harness/sets/proven-fixes.txt`: one "default ON, so not listed" comment.
6. All branch checks and `node tools/harness/fixes-require.ts --self-check`; so far only the two package builds ran.
7. The PR text. It must say plainly that more former bosses and colleagues may now move away or die by story, at the game's own rates.

## Doubts
- `exbosstown-force` needs two instantiated NPC adults without a job, one NPC at level 5 or higher whom nobody has as boss or colleague, and one more worker. Not checked for a fresh Sunset Valley; the setup errors give the counts.
- `hangswitch-force` needs a police station with an officer.
- No household twin, as for `townmatch`. No mutation run (small fixes).
- Merge with `fix/talkend1226`: `kCounterSlots`, the first names in `PatchHandlers.cs`, and the registry rows touch the same lines; the higher slot count wins.
