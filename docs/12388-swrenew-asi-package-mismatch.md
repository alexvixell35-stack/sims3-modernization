# 12388. SwRenew boot crash: ts3native asi older than the ts3fixes package

Branch `bugfix/swrenew-on-master-1228` (from dev/master 332866d2c8), a re-apply of `bugfix/swrenew-null-1227`.
Triage history and addresses: `docs/handoff/swrenew-null-1227.md`.

## Cause
An asi without viewer code 40 (older than the package) made `NativeGateOff` add a line to the applied list before `Apply`
had created it. The `Instantiator` constructor threw, `Apply` never ran, and a later reflected `ShortcutOn` reached `SwRenew`
with `rm->code` 0: access violation at the interpreter dispatch head (EA 1.69 0x00E54525) [code checked; the reflected call
as the trigger is inferred].

## Fix
- `Fixes.sNgOff` is set right after the probe, before anything that can throw; the constructor returns on it.
- Lines written before `Apply` wait in `sNgPending` and are flushed into the applied list.
- Every step of the constructor has its own try block: nothing escapes the class init.
- The "mod off" notice counts as told only after `StyledNotification.Show` returned (3 tries, one per world load).
- The native part of the old branch (`IlpRun` handling of a transform that left no code) is not in this port.
- Harness: job key `expectCrash`; `builds.ts add` and the queue dry run refuse a wrong-edition asi (docs/1014).

No new switch. No teleport, faked result or save-changing path, so no household exemption is needed.

## Static review
- `NativeGateOff` no longer touches the applied list before it exists. The early flush happens only when the mod is off, so
  `Apply` returning on an existing list skips nothing wanted.
- A throwing flush cannot fall through to `Fixes.Apply` with a mismatched asi (`sNgOff` is checked, not a return value).
- The merge with master kept master's world hooks inside the per-step try blocks; both editions compile.
- `expectCrash` needs `crashHunt`, a `logRequire` proof line and no `expectFail`, and matches the crash signature; a timeout
  is not a reproduction.
- `faultHunt` (dropped in the merge) has no user in any queue or script on this branch.

## Pre-mortem
- snb-off fails on the notice line: `Show` threw on every try, or the world-load handler did not run.
- snb-off voids on a loaded-world self check that a menu boot did not have.
- snb-off or snb-on: `Instantiator` is not constructed before `patches`: the mustMatch fails, no false PASS.
- `PatchCounters` answers zeros with the mod off, so only `GoHome.Run: ok` proves the patches.
- snb-on runs master's asi with an ini taken from the rc1219d set: keys added on master since then take their code default.
- The crash signature is EA 1.69 only; the queue is `edition: ea`.
- Open flag window: a second thread reading bit 0x100 (0xE56370) between EA setting it (0xE64AE3) and the bit being cleared
  still jumps to 0. Not needed for the two known hits.
- Known leftover: the comment at `mods/ts3fixes/src/Instantiator.cs:2160` cites docs/1061, which is not in this tree.

## Test status
- Old branch builds, in game: the pre-fix pair reproduced (`swrenew-boot-prefix-1227-ea`, 2026-12-27); `snb-off` and `snb-on`
  both passed (`swrenew-boot-1227-rerun1-ea`, 2026-12-27 22:08 UTC).
- This branch's builds (`swrenew-master-1228` and `-ea169`): **not run in game**. Queue `swrenew-boot-1228-master-ea`
  (`snb-off`: old asi + new package; `snb-on`: new pair), dry run exit 0.
- Offline: native selftest ok (1.67), refs-resolve-check 0 unresolved for both reference sets, `nativegate` selftest,
  `builds.ts`/`queue.ts` self-checks, `verdict.ts` self-test. The EA asi holds the `EA app 1.69.47` host string; EA has no
  native selftest. Gate and `selftest-all` not run.
