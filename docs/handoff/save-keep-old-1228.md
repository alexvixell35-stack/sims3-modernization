# Keep the old save (bugfix/save-keep-old-1228, 2026-12-28)

From 40cdd1f92. No new switch (under [SaveWrite]).

- World file `.nhd` missing in an existing save folder: full `.keep-<UTC>` copy before EA replaces the folder. A failed copy warns (log, notice); the save goes on.
- Save returns 0x10 after the backup step worked: `.backup` is renamed to `.keep-<UTC>`. If the rename fails, a marker `ts3native-protect-<name>.sims3` goes in the user folder (beside Saves). The next backup step retries; while it cannot, it copies the current target to `.keep` and skips EA's backup, so `.backup` stays.
- Notice: `ClIcCarry` op 26 (read once), shown by `SgReplaced`.
- Selftest: `selftest.exe --savekeep 1..4`. On the old code 1, 2 and 4 fail; 3 (backup step fails, nothing renamed) passes, as a negative check.
- Cleanup: nothing in our code deletes or rotates `.keep-*` folders.
- Travel saves: they write the working copy only and have no backup step, so neither case applies [inferred for "replaces no player save"].
- `build.cmd out` (one asi for Steam 1.67 and EA 1.69) and its selftest pass; saveaudit and saveguard selftests exit 0.
- Not done at first handoff: managed build (done below), mutant lines, game run, builds.json.

## Follow-up (2026-12-28)

- Backup step result: a non-zero low byte means success [verified, disassembly]: EA 1.69 call at 0xAAFE8E, then `test al,al; je 0xAAFEB0` to error 0x10; Steam 1.67 has the same code at call 0xAB134E. `g_swBakOk = (r & 0xFF) != 0` is right.
- Managed build of ts3fixes (`build-fixes.ts`, Steam 1.67 and EA 1.69 reference assemblies): compiles without errors; `refs-resolve-check.ts --src mods/ts3fixes/src` exits 0 for both.
- `--savekeep 3` guards the backup-result check: without `&& g_swBakOk` in `savewrite.cpp` it fails (selftest.cpp line 2429).
- Still not done: mutant lines, game run, builds.json.

## Review fixes (2026-12-28, 956a06bf0)

- The game's own backup step is no longer skipped on a target that a later save wrote: a save that works writes a byte into the protect marker, and the marker then ends.
- No `.nhd`, or the backup step is blocked: full copy, else rename, else move the files one by one (`SwKeepAside`). Answer 4 = only part kept.
- Notices name the exact folder (`ClIcCarry` op 27, one char per id). Op 26 is reset at the start of each save.
- `--savekeep 5..7`. With `savewrite.cpp` from 2bfb17f03, 5 and 7 fail [verified, run]; 6 passes on both (guard against piling up copies).

## Static review

Diff 40cdd1f92..956a06bf0 against this doc: no new switch; no teleport or fake; keeping the old save applies to every household (it only adds copies or renames, never deletes a `.keep-*` folder). The only delete is our own protect marker.

## Pre-mortem

- Move-aside (answer 4) leaves the target folder split when a file is open: the notice says to keep the folder. The game replaces the target right after.
- `g_swLast` lasts one session: a restart can add one more copy (`shortcut:` in the code).
- `.keep-*` folders are never cleaned up, so they use disk space until the player removes them.
- An older asi has no op 26/27: managed code catches it and shows nothing or an empty folder name.
- Not run in game. Mutant lines not run (they run at the fold).
- 956a06bf0 did not compile the managed mod (`Carry(27, (ulong)i, 0)`, CS1503). Fixed with `(uint)i`: `build-fixes.ts` clean on Steam and EA 1.69 reference assemblies, `refs-resolve-check.ts` 0 unresolved on both [verified, run].
- `tools/selftest/savekept` did not compile (stubs stale since ba2a74081 and 7c2272e33); stubs added, 29 of 29 ok, mutants 20/20.

## Second review (2026-12-28)

- Half-written target: `ts3native-half-<name>.sims3` beside Saves, written before the copy of the new save (hash 0), given the target's hash on 0x10, deleted when a save works. While it matches, the target is not copied, backed up or named; EA's backup step is skipped and the notice keeps naming the good copy.
- A copy cut off by a crash leaves hash 0: the target counts as half written until a save works, even if the player renamed a kept copy back over it first.
- Move-aside is all or none: a part move is moved back (answer 3). Answer 4 now means moving back failed too; the notice names both folders.
- `.keep-*` folders are unlimited. Half targets are no longer kept, and nothing deletes good copies automatically.
- `--savekeep 8..10`: two failed saves (half target with and without `.nhd`), a copy cut off by a crash. 6 and 7 now expect the new rules.

## Third pass (2026-12-28)

- The second-review code compiles (Steam 1.67) and `--savekeep 1..10` pass [verified, run].
- Cut-off copy (marker hash 0): the marker now records the names, sizes and times of the target before the copy. The target counts as half written only if it differs from that and is not byte-equal to `.backup` or a `.keep-*` copy. While in doubt it is copied to `<name>.sims3.unsure-<UTC time>`, and no notice calls that the earlier save.
- `--savekeep 11` (good copy renamed back) and `12` (copied back with other times); 10 also checks the `.unsure-` copy.
- Each fails without its fix [verified, run]: 7, 8, 9, 10 with `savewrite.cpp` from 05626b99b; 11 without the before-copy comparison; 12 without the kept-copy byte comparison.
- Native selftest, saveguard 473, saveaudit, savekept 29/29 pass [verified, run]. Build `native.save-keep-old-1228` (asi 6cd9c5ce07fd, one binary for Steam 1.67 and EA 1.69). Managed `ts3fixes.package`: Steam 1.67 4fa964e3ad40, EA 1.69 8b025563eb2b, 0 unresolved references on both.
- Not done: game run, mutant lines, gate-check, push.

## Fourth pass (2026-12-28, three review findings, all confirmed in the code)

- Older `.keep-` put back after a cut off copy: `.backup` (the newest good save) is now renamed to `.keep-` before the game's backup step. `--savekeep 13`.
- `.unsure-` copy fails: the half written target is renamed to `.unsure-<time>` and an empty folder left, so the save goes through. The game's backup step is already skipped for a half target; that the game's copy step fills an empty or missing folder is [inferred]. `--savekeep 14`.
- Comparisons check entry counts and file sizes before reading and run once per copy. The result is not cached inside a save.
- No player doc describes `.keep-*` (only the in-game notices and dev docs), so no `.unsure-` line was added.
- 13 and 14 fail without their fixes; `--savekeep 1..14`, native build and selftest, saveguard, savekept 29/29, saveaudit pass [verified, run]. Build `native.save-keep-old-1228` asi 7e4aced6b290; managed code unchanged, packages as above.
- Not done: game run, mutant lines, gate-check, push.
