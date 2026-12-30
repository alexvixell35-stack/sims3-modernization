# SwRenew null crash (2026-12-27), static triage, no code change

Fault: AV at interpreter dispatch head (EA 1.69 0xE54525, 1.67 0xE544D5), edi = 0 (script ip). Counts as ours.

## Verified
- 2 hits: far-recover-body-1226-ea (0158) and far-recover-recskip-1227-ea (0656), build 0.36.370-rc1219n, same registers
  relative to the context (ebx=ecx=edx=edi=0, esi=eax-0x18), 33-43 s after start, thread = the jit sim thread.
- "receiver 00000000" is only the static method's missing `this`; nothing about the instance, a delegate or a holder.
- Steam 1.67 disassembly of the common push: flag test `[rm+0x44]&0x100` at 0xE56370, transform 0xE643B0 only if clear,
  `mov edi,[eax]` (rm->code) at 0xE563F8, locals memset at 0xE5643C, then jmp to the head. Registers at the fault are the
  state after that memset (eax = its destination, ecx = edx = 0). So SwRenew was entered by EA's push with rm->code == 0.
  Not a MintCall handler (its McPush zeroes locals inline and dispatches from its own head copy).
- Both crash logs end with `jit: ...ShortcutOn matched`, `...SwCurrent matched`, then the fault. No `SwTable matched`.
  A passing run goes on with `SwTable matched`. So the fault is inside MonoJit's JitPreTransform(ShortcutOn), between
  the transform of SwCurrent and that of SwTable. SwTable is SwRenew's first call, so SwRenew never ran an instruction.

## Inferred / open
- Why SwRenew runs inside ShortcutOn's pre-transform: unknown. The chain holds 3 frames (ShortcutOn, SwCurrent,
  SwRenew) in a fresh non-task context under IdExecGuard < SatbRtInvoke (runtime invoke, asi stack +0x8b4fe / +0x78cc).
  Candidate: class init run by a nested transform calls ShortcutOn while SwRenew's RuntimeMethod is half built.
- Why code == 0: flag set before code is written, or transform returned 0 without code (EA's "already transformed" exit
  at 0xE648D5 under critical section 0x11F4174). Not proven.

## Release v0.3.7
MintCall and MonoJit are on. JitPreTransform is MonoJit code, so `[MonoJit] Enabled=0` should avoid the path (inferred,
not tested). No player report checked.

## Next
- No new logging: `[Crash] NullIp` (already in 201c15d56, not in the crashed build) prints rm+0 and rm+0x44 (header words
  0 and 17). Fold it into the running line. It cannot say who called ShortcutOn; if the next hit does not settle that,
  add one line in JitPreTransform (callee name, thread, nesting depth) for Ts3Fixes methods only.
- Fast repro idea (not built): selftest host that runs JitPreTransform on a caller whose callee's transform re-enters the
  caller. The switch-generation loop in docs/1061 does NOT fit this finding: the fault is at the first transform, not at
  a later SwRenew.
- Candidate fix after proof: no nested pre-transform (or skip it for Ts3Fixes methods). Do not null-check SwRenew.
- Later jobs on any build with MonoJit on can hit it (boot only, rare).

## Second pass: the window (1.67 disassembly, capstone)
- [verified] Transform 0xE643B0: class init of the method's class (0xE64454) before the lock; GenerateCode 0xE5CA90 and the
  flag `+0x44 |= 0x100` (0xE64AE3) under CS 0x11F4174. GenerateCode stores rm->code at 0xE63C8A, before the flag.
- [verified] GenerateCode can fail: one setjmp around a class init it runs for `ldsfld; ldfld` (0xE5E3D4..0xE5E3FD), exit
  0xE63BE5 returns the exception and never writes rm->code. The transform does not check it: it sets 0x100 anyway and
  returns the exception (0xE64AF8). So the method stays "transformed" with code 0; the next caller jumps to 0.
- [verified] JitPreTransform (monojit.cpp:1539) discards IlpXform's result, so a listed callee whose generation failed
  there never raised anywhere; its comment assumed EA would transform again.
- Fix: IlpXform (ilpatch.cpp, owner of every transform) clears 0x100 when a transform returned an exception and left code 0,
  and logs `il transform: failed with no code: <method>`. Selftest in ilpatch-test.h. Load-time path only.
- NOT proven as the cause of the two SwRenew hits: SwRenew is in no compile list (never pre-transformed) and its source
  shows no `ldsfld; ldfld` [inferred, IL not dumped]. SwRenew's reason for code 0 is still open. On the next hit, look for the new
  log line above `[Crash] NullIp`.
- Not looked at: the other transform callers (0xE53EB0, 0xE52B60, 0xE52B90); mempool 0xE9A350 bumps without a lock of its
  own, so an overlap with an rm is a second, unchecked candidate [inferred].
- Also: the logs' `matched` lines are printed before the CloudWarm queue check in JitOne, so before the world is up they do not
  show that JitPreTransform ran. The "inside ShortcutOn's pre-transform" inference above is weak [verified in code: JitOne].
- `selftest.exe --ilpatch` passes. Left: the gate's full run; boot-only repro queue (not written). v0.3.7 has MonoJit on and the same ilpatch path.

## Third pass (2026-12-27): class-init lead, detector, wider fix
- Lead [mechanism verified in 1.67, cause of the 2 hits inferred]: SwRenew inlines Instantiator.TuningSet (`ldsfld; ret`,
  0xE5E0F4-0xE5E189), so generating it runs Instantiator's cctor (0xE5E3FD); a throw leaves SwRenew marked with code 0.
- Fix now: IlpRun handles code 0 (and no +0x24 native body) after any transform result. Success with no code is unmarked and
  transformed once more. Logs `il transform: no code (failed|returned success|second try)` with exception type, message and
  inner chain. No managed stack in native; the cctor body is now in a try that logs `e.ToString()` into AppliedLog.
- Open: a thread that reads flag 0x100 at 0xE56370 after EA set it and before we clear it still jumps to 0.
- Telling the cases apart on a hit (ring lines `mono null ip: ev`, filter SwRenew): `e` then `U` = transform threw; `t`
  code 00000000 then `U` = success without code (0xE63BE5); `e` on one tid and `t` code 00000000 on another = lock waiter
  (0xE648D5); `t` with nonzero code, 0 at the crash = record overwritten. `P`/`Q`/`D` show pre-transform / CloudWarm; a
  `T` with no `P` = lazy call. The `no code` line survives even if the ring has moved on.
- Checked: `selftest.exe --nullip` and `--ilpatch` pass, build-fixes.ts compiles. The whole native selftest stopped at
  `rwait-test.h:109 k.rwTimeouts > 0` (not touched here, timing; not rechecked alone). No selftest-all, gate or game run.

### Not built: deterministic repro
Test build of ts3fixes only (`#if`): throw once in Instantiator's cctor at a point reached by the class init that SwRenew's
generation starts, outside the new try. First prove from the managed call order that SwRenew's transform is what starts that
init (Apply -> ShortcutOn would make it a recursion, not a first init). Arms: old native (crash), new native (no crash,
`no code (failed)` line). One boot each. Note a throw at the cctor's end may not reproduce if Instantiator is initialized earlier.

### Not built: boot queue
Rate: 2 hits in 564 launches on asi rc1219d since 12-18 (0.35 %): 843 boots for 95 %. Same repro `far-claims-tied-sv`
(both hits): 2 of 26: 38 boots, about 2 h at ~3 min a boot [estimate]; small sample and mixed packages, weak. Template: job
frb-claims-tied-recskip in far-recover-recskip-1227-ea.json (new game, -disablestoryprogression, fixes package
far-recover-body-1226-ea169); quit after the world is up. logRequire `mono null ip: ring on` (else HOLLOW), logForbid
`mono null ip: eip` and `il transform: no code`. Window-widening arm: `[Crash] NullIpDelayMs=5` (logs `DELAY MODE`).
Smoke of 2 boots first. Needs: asi build from this branch, pins, builds.json row, gate papers.

## Fourth pass (2026-12-27): cause found, fixed in 71dc330e9
- Cause (other agent's notes, key points checked in code): both hits ran asi rc1219b (no viewer code 40) with a newer
  fixes package. `NativeGateOff` added to `AppliedLog()` before `Apply` had made the list: NRE in the Instantiator
  constructor, `Apply` never ran, the agent's later reflected `ShortcutOn` got `SwRenew` without code. A package/asi
  mismatch, not timing. [verified: Fixes.cs:61-62, :799, NativeGate.cs; inferred: the reflected call as the trigger]
- Step 1 of the old lead is NO [verified, IL walk of the built DLL]: generating `SwRenew` cannot start Instantiator's
  class init. The first `ShortcutOn` call is inside the constructor (Apply, ApplyTaskCountHook, Patch, SdRecord, SdSync),
  and none of the other 123 ts3fixes cctors reaches `ShortcutOn`. It only met an init that had already failed.
- The 38-boot queue and the throw-once hook are dropped (never built).
- At 9b02ccdb8 (outer try) the same fault no longer crashed but silently left every fix off with no notice. Fixed now.
- v0.3.7: the tag has no `NativeGate.cs` [verified: git ls-tree; d357412d3 is not in the tag], so no gate, no notice and
  no such throw. A v0.3.7 player with a missing or old asi does not get this crash. Not checked: other asi-mismatch
  effects in v0.3.7, and the published asset against the tag.
- `tools/selftest/nativegate/run.ts`: OK (shape 8, mutants 6/6). `tools/setup/build-fixes.ts` builds (not registered).

### Left
1. Queue, short boots, 4 arms: (a) asi rc1219b + a package without the fix, expect the crash: it must be a build between
   d357412d3 and 9b02ccdb8 (the hits' rc1219n package); 9b02ccdb8 itself does not crash. (b) asi rc1219b + fixed package:
   no crash, log `native gate: ... MOD OFF`, notice shown. (c) no asi + fixed package: same. (d) matching pair: normal
   start, fixes applied. Base on job frb-claims-tied-recskip (queue far-recover-recskip-1227-ea; it needs the agent's
   `patches` call to reproduce (a)). Arm (c): check the harness can run without an asi.
2. Cherry-pick limits54 93824743e and the selftest load commits (git log of C:\ts3wt\npc-item-file-1227: 18671efe3,
   df0f5b3fc, 3b7e17af4, ff78ff9a6, 0f8252f4a, eaf810b53, 16feda97c, eb2450d91, 56ea615c2, a7feb5c04, 213cc702b,
   04870560f). None checked as present; limits54 is not in.
3. Build asi + packages (EA 1.69), builds.json rows, pin, dry run; PLAN.md, fix-ledger, docs/index.md, pre-mortem,
   static review.
4. Open flag window (old brief step 4): not designed. The ilpatch fix stays; it would not have stopped this crash (a
   failed class init fails the second transform too) [inferred].

## Fifth pass (2026-12-27): picks and builds done, queue not written
- Cherry-picked the 12 selftest / gcmark commits (limits54 93824743e was already in). Two selftest.cpp conflicts resolved
  to the picked version, keeping the `--nullip` / `--ilpatch` lines.
- Built from this head (not registered): `native/ts3native/out/ts3native.asi` (+ selftest.exe; `--ilpatch`, `--nullip` pass,
  `--clouded` passed only on the older selftest.exe) with `probe-out/swrenew-scratch/nb.cmd` (CRLF cl lines; build.cmd is LF
  here); `build/ea169/ts3fixes.package` with `TS3_REF_DIR=<main>/game-copy/assemblies-ea169 TS3_BUILD_DIR=build/ea169
  node tools/setup/build-fixes.ts`.
- Next: copy both into the main checkout's game-copy as `*.swrenew-null-1227-ea169`, `tools/builds.ts add` (asi and
  ts3fixes) + `register --lineage`, then the queue.

### Queue design (checked in code, not written)
- Old asi: `ts3native.asi.rc1219b-fold-1218-ea169` (cca7e04d, same bytes as rc1219d; version string rc1219n). Pre-fix
  package: `ts3fixes.package.far-recover-body-1226-ea169` (commit 9daea0fc: has d357412d3, not 9b02ccdb8). Its builds.json
  row and the base job frb-claims-tied-recskip are on branch far-recover-recskip-1227 (b57da53dc); agent
  `ts3agent.package.claims-tied-fix-1223b-ea169`.
- New repro `nativegate-boot` (save "menu", main menu only): accept the dialog, then `patches`.
- A log-only crash arm is NOT possible: queue.ts itself calls `patches` before every scenario (~line 5019, recloudAuto),
  which calls ShortcutOn by reflection and crashes the pre-fix pair. So: arm a with `crashHunt: true` (queue goes on), put
  last; its row reads CRASH = reproduced, PASS = not reproduced. queue.ts has no expected-crash PASS.
- Arm b (old asi + new package): step mustMatch `ts3native gave no answer \(missing, not loaded or older\), MOD OFF`.
- Arm d (new asi + new package): step mustMatch `GoHome\.Run: ok` in `patches` result.applied.
- Every arm: logRequire on the `ts3native <version> ` line (else HOLLOW). The notice has no log line and shows on world load
  only: visual not checked.
- Arm c (no asi) is not possible: the harness allows asi "none" only with ourMods false, which refuses ts3fixes. It takes the
  same kMissing branch as arm b.
- Game time about 4 boots of 3-5 min [estimate].

### Still open
Register, queue + dry run, PLAN.md, fix-ledger, docs/index.md, pre-mortem, static review; design note for the flag window
(a second thread reading 0x100 at 0xE56370 before we clear it).

## Sixth pass (2026-12-27): registered, boot queue written, papers
- Builds: `ts3native.asi.swrenew-null-1227-ea169` (b8ddeb05088d, 0.36.376-followfold1224b), `ts3fixes.package.swrenew-null-1227-ea169`
  (1452f4fd128c), lineage `swrenew-null-1227`. `--clouded`, `--ilpatch`, `--nullip` pass on the built selftest.exe.
  builds.json also carries the `far-recover-body-1226-ea169` package row, copied from bugfix/far-recover-recskip-1227.
- Queue `tools/harness/queues/swrenew-boot-1227-ea.json`, dry run exit 0, NOT RUN. 3 boots, about 5 min each [estimate]:
  `snb-off` (fixed package, old asi: MOD OFF line, PatchCounters answers), `snb-on` (fixed package, its asi: `GoHome.Run: ok`),
  `snb-prefix` (old bug, last). PASS on snb-prefix means REPRODUCED: new job key `expectCrash` in queue.ts turns the crash into
  PASS and a quiet run into FAIL. It proves only that the pre-fix pair crashed after loading the old asi, not where.
- No 4th arm: no asi is refused by the harness, and no package built at 9b02ccdb8 (silent all-off) is registered.
- Worktree: `game-copy` is now a junction to the main checkout's (old copies moved to `build/game-copy-own-1227`). Unlink
  before removing the worktree.

### Static review (final code: 71dc330e9, d1f468010, 92e6c03ef, 93f99290a, GC mark picks; harness diff)
- `NativeGateOff` no longer touches the applied list before it exists: notes wait in `sNgPending`; `Flush` creates the list when
  none is there. Early flush happens only when the mod is off, so `Apply` returning on an existing list skips nothing wanted.
- `sNgOff` is set right after the probe, before anything that can throw; the constructor returns on it, so a throwing flush
  cannot fall through to `Fixes.Apply` with a mismatched asi.
- Notice: `sNgTold` is set only after `StyledNotification.Show` returned; 3 tries in all, one per world load; then the line
  `native gate: notice shown` in the applied list. Covered by `tools/selftest/nativegate/run.ts` (source shape), not by a run.
- Shipped GC mark code: e3d81a302 and fa15b6f25 have the same `git patch-id --stable` as 6cc4d796b and f114b7b23 (44727dd501ce,
  abbb87c6ace3), the copies reviewed as safe elsewhere. No differences.
- The constructor body is in try blocks that log. No teleport, fake or save-changing path: no household exemption needed. No new
  switch.
- `expectCrash` requires `crashHunt`, a logRequire proof line and no `expectFail`, and matches the crash signature; a timeout is
  not a reproduction; killed, N/A, VOID and known-cause rows are untouched.

### Pre-mortem (final code)
- The crash signature (AV reading 0 at 0x00E54525, module+0xA54525) is EA 1.69 only. The queue is `edition: ea`; on Steam 1.67
  it would not match and snb-prefix would not read PASS.
- snb-prefix stays up: the queue's `patches` call did not reach `ShortcutOn` at the main menu. Reads FAIL NOT REPRODUCED.
- snb-prefix crashes for another reason: the signature does not match. Reads FAIL, read the crash triage in the row.
- snb-off fails on the notice line: `Show` threw on all tries, or the world-load handler did not run. Real fault, not a harness one.
- snb-off voids or fails on a loaded-world self check the menu boot did not have (RouteAsync is off in that arm for this reason).
- snb-off/on: Instantiator not constructed before `patches`: the mustMatch fails, not a false PASS.
- PatchCounters answers zeros with the mod off: the step only proves the call no longer throws; `GoHome.Run: ok` proves the patches.
- The old bug hides behind a different asi/package pair (any asi without viewer code 40): same branch, covered by snb-off.

### Flag-window design (not built)
Window: EA sets `rm+0x44 |= 0x100` (0xE64AE3, under CS 0x11F4174) even when generation failed; `IlpRun` clears it after the
transform returns. A second thread reading the flag at 0xE56370 in between jumps to code 0.
- Option A (preferred): in the `IlpRun` path hold EA's own CS 0x11F4174 across transform and the clear. It is recursive for the
  same thread, but the reader at 0xE56370 takes no lock, so this alone does not close it.
- Option B: hook EA's flag write (0xE64AE3): set 0x100 only when `rm->code != 0` or a native body exists (+0x24). No window,
  one site, no per-call cost; the next caller transforms again and gets the exception EA meant to raise. Needs the site bytes
  checked on 1.67 and 1.69 and a selftest. This is the one to build.
- Not needed for the two hits (this fix removes their cause); build it only when a `no code (failed)` line shows up.


## Seventh pass (2026-12-27): review fixes, stopped at the context cap
Done:
- Items 1-4 in one commit (d1f468010): miss matches `FAIL|HOLLOW: ... events not fired` / `log rules not checked`;
  `expectCrash` is a regex on row.crash; timeout is not a reproduction; verdict.ts reads the arm as PASS, no switch
  suggestion. snb-prefix wants `ACCESS_VIOLATION reading address 0x00000000 +at 0x00e54525 in \S+\+0xa54525\b`
  [verified: chain-far-recover-body-1226-ea.log:101, chain-far-recover-recskip-1227-ea.log:94; row.crash is that triage
  text]. `queue.ts --self-check` and `verdict.ts --self-test` PASS.
- Item 5 (92e6c03ef): `Fixes.sNgOff` set right after the probe, the constructor returns on it.
  `tools/selftest/nativegate/run.ts` PASS. Not built.
- Item 7 [verified in code]: reflect_call returns `Describe(int[], 1)` = a list of ints, the harness matches
  `JSON.stringify` of it (`[n,n,n,...]`), so the PatchCounters regex matches.

Left:
- Item 6: in `NativeGateNotice` set `sNgTold` only after `StyledNotification.Show`, cap tries (`sNgTries < 3`, retried
  on the next world load), then `CctorNote("native gate: notice shown"); CctorNotesFlush();`. snb-off is main menu only
  (save "menu"), so the notice never shows there: give it a test save (world load), then a `patches` step with
  mustMatch `native gate: notice shown` (the line is in the applied list, not in ts3native.log). Check that queue.ts
  accepts a loaded-save job with the mod off.
- Item 8: patch-id of e3d81a302 vs 6cc4d796b and fa15b6f25 vs f114b7b23. Not run.
- Item 9: items 5/6 change the package. Rebuild (fifth pass commands), register, repin swrenew-boot-1227-ea.json so no
  pin of 1452f4fd128c remains, dry run. The registered build and queue still carry the OLD package.
- Item 10: PLAN.md, fix-ledger, docs/index.md, pre-mortem line "crashes for another reason: reads PASS" (now FAIL).

## Eighth pass (2026-12-27): notice, loaded-world arm, rebuild
- Item 6: 93f99290a (notice) and the queue commit after it: snb-off loads `Baseline-IP` (writes no save) and requires
  `native gate: notice shown`. The repro's main-menu dialog step is gone (the queue's load path handles it).
- Item 8: patch-ids identical (static review above).
- Item 9: `ts3fixes.package.swrenew-null2-1227-ea169` (15ce84520249), built with absolute `TS3_BUILD_DIR` (a relative one fails:
  csc runs with cwd in the source folder). Native unchanged since 3612aeb47: asi kept. Queue repinned, pre-fix arm keeps
  `far-recover-body-1226-ea169`; no pin of 1452f4fd128c remains. Dry run exit 0, NOT RUN. snb-off loads a world now, so about
  8 min instead of 5 [estimate].
- Item 10: done (PLAN.md, fix ledger, this file).

Left before the gate: fresh agent runs `selftest-all.ts` (incremental) and `gate-check.ts --branch bugfix/swrenew-null-1227`
(record mutation if it asks), pushes; then fold and run the queue. PLAN.md row stays "needs gate and fold".

## Boot queue, 2026-12-27 evening (NOT armed, regate needed)
- The pre-fix arm moved to `tools/harness/queues/swrenew-boot-prefix-1227-ea.json` (gateWaived: its old package is never part of the gated sha).
- Both queues now pin `ts3native.ini.rc1219b-fold-1218-ea169-eacrash` / `rc1219d-fold-1219-ea169-eacrash`: the old inis had all of [EaCrashFixes] at 0 (ea-ini bug, fixed by 7143569fa). Same ini source, 17 keys on, DeviceListLock=0.
- Start gate refuses swrenew-boot-1227-ea until a new gate pass: the new ini bytes are not in builds.json at 087a67350.
- Next: gate-check the branch at its new head (base 087a67350), then one chain with both queues, `--after v037into-ea-smoke-1227`, TS3_PROPAGATE=0, new chain name (swrenew-boot-1227-ea is used).

## Chain swrenew-boot-pair-1228-ea, job snb-on FAIL (triage 2026-12-28): wrong-edition asi

- Verified: `ts3native.asi.swrenew-null-1227-ea169` (b8ddeb05088d) is not an EA edition build. The EA game
  (host `Sims3Launcher.exe`) skipped all of it, so the fixed pair was never tested. Not a product fault shown, not a harness
  time/path fault; the build check was right to refuse.
- `Bin/ts3native.launcher.log`, written at the snb-on start (the next start overwrites it):
  `ts3native 0.36.376-followfold1224b 2026-12-28 03:50:56` / `host Sims3Launcher.exe ... pe 6707155C` /
  `SKIP all: host is not TS3W.exe at 0x400000`. A working EA asi says `release: ... EA` and `host build: EA app 1.69.47`.
- Offline LoadLibrary in 32-bit PowerShell: same `not TS3W.exe` line; rc1219b-fold-1218-ea169 says `host is not EA app 1.69.47`.
- Next: build the EA edition asi of this branch, register it under a new tag with lineage, pin it in snb-on of a
  `swrenew-boot-1227-rerun1-ea` queue (keep snb-off first; snb-prefix already reproduced, rerun not needed unless the
  comparison requires the same session), update the `logRequire` version, dry-run. Add a check that an `-ea169` asi holds
  the EA host string (builds.ts add or queue.ts --dry-run); the preflight passed this file.

## Ninth pass (2026-12-28): real EA asi, rerun queue, edition check
- `ts3native.asi.swrenew-null-1228-ea169` (7dc2d59e81f2, source ce2bdf42c, the CI `/DTS3A_TABLE` cl line run locally).
  Edition [verified]: holds `EA app 1.69.47`; offline load says `host is not EA app 1.69.47`. No EA native selftest
  (CI builds none either). Version unchanged, 0.36.376-followfold1224b, so snb-on's `logRequire` needed no edit.
- The `-1227-ea169` row stays, noted WRONG EDITION.
- Queue `swrenew-boot-1227-rerun1-ea`: `snb-off` then `snb-on`, dry run exit 0, NOT RUN. No `snb-prefix`: it reproduced on
  12-27 with pins this rerun does not change, and the comparison is pass/fail lines, not timing. `snb-on` removed from the
  old queue.
- Check: docs/1014 "Wrong-edition asi check" (static review and pre-mortem there).
- Left: gate (base 33bf6bf41), then run the rerun queue, then fold. The fix is still unproven in game.

## On master, 2026-12-28 (`bugfix/swrenew-on-master-1228`, from dev/master 332866d2c8) - WIP
- Cherry-picked only the swrenew commits (71dc330e9 .. 30dbfdb18). Left out: the mono null ip detector lane
  (93824743e..9b02ccdb8) and the selftest/GC mark flake fixes (39b6b97f7..1da05d9db), plus e359257cd.
- Conflicts: Instantiator.cs (master's world hooks kept inside the fix's per-step try blocks); queue.ts (expectCrash
  kept, faultHunt dropped); PLAN, index, ai-usage, change ledger (swrenew lines only). mononull builds.json rows removed.
- NOT done: managed and native compile (1.67, EA 1.69), queue.ts self-check, nativegate and builds selftests, new
  builds + builds.json rows naming this branch, repin of `swrenew-boot-1227-rerun1-ea` (or a new queue) and dry-run,
  PLAN.md / fix-ledger.jsonl entry for this branch, top-level design doc with "pre-mortem" and "static review"
  (the text is in this handoff above; 106x numbers up to 1069 are taken on other branches).
- Not pushed, no gate. game-copy in the worktree is a junction: remove the link before any worktree removal.

## On master, 2026-12-28: done
- Compiled (1.67, EA 1.69), registered `swrenew-master-1228[-ea169]` (builds.json `add`, no `register`: no auto-repin), queue `swrenew-boot-1228-master-ea` dry-run exit 0, NOT RUN. `faultHunt`: no user. PLAN, ledger, index, docs/12386 done.
- `swrenew-boot-1227-rerun1-ea` had already run on 12-27 22:08 UTC: snb-off PASS, snb-on PASS (old branch builds).
- Found: `build-fixes.ts` runs refs-resolve-check against the Steam assemblies even with `TS3_REF_DIR` set to EA; run it with `--game` for an EA package.
- Left: review, gate, push, run the queue, fold. No selftest-all, gate or push done.
