# Saves after a save-load deferral: handoff 4 (2026-12-14)

Branch `bugfix/saveload-resave-1214` from d36df9111. State: `savedefer2` sets built and registered, suites green on them; `sCbBackoff` correction db8e3579b committed but **not compiled or run**; native full selftests and all 224 marker mutants still to run.

## Handoff 5 (2026-12-14, 19:05): read this first
- **Steam selftest crash: test fault, also in the base.** selftest+0xBEA5A (image moved by ASLR, so count from the module) is the first read in `MxVt` (memexp.cpp). The garbage words of `TestMemExpBench` point anywhere in the process, the page cache keeps "readable" for a whole pass, and another thread that frees the page meanwhile makes the read fault. `MxOnGc` (the product) catches this; the bench did not. memexp.cpp and memexp-test.h are the same in d36df9111. Proof on the base sources: a thread that allocates and frees 64 MB beside the test gives the same fault in `MxVt`, page free now, cached as readable. The full Steam selftest of the base passed once, so the fault is rare. Which thread freed the page in the first crash is not known.
- Fix (memexp-test.h): a faulted pass runs again with a fresh page cache, at most 5 times; one case forces a fault.
- **M5 on EA: test fault too.** The copied game blocks hold the Steam addresses of the frame globals, so the stub keeps them and reads 0x011F4170. Fixed in `dev/bugfix/ea-selftest-crash-1213` (merges without conflict), not merged here.
- New case for the mutant "saved ids: only behind the last hit" (clouded-test.h): by reading the code, no earlier case killed it.
- Set `savedefer3-1214` (EA whole, Steam without the agent) is registered, product at fb4f18ae5. The fixes after Duet's review need a new build and a new set name.
- **Not started: q5, q2, q3, q4 (224 mutants).** Scripts in scratch: `rs3/q5.sh`, then `rs4/mut.sh` (one --check per file as its header says, clouded.cpp with bornensure/native-check.ts). A record is per file content: files that duet/saveload-fixes changes have to run after the merge.
- Order from the coordinator: F1 to F3 of the review (dev PR 3) are written on `duet/saveload-fixes`; after its sha merge, build once, gate once. No gate and no registration before.
- `test/saveload-resave-queue-1214` (d843f7118): put it on the commit that comes out of that merge and repin its set names. Under the dry run rules of 43304cdca and b703607bb (static check with `ignoredKeys`, no dry run): the two workday repros pass; `save-mbx-guid-sv`, `-smoke-sv`, `-twogames-sv` and `-npchome-sv` are refused, "step 1 game_state until: progress". This branch's runner does support `progress` (11a817812), the one of test/save-removal-3-1214 does not. When both lines meet, keep the support and add `progress` to `UNTIL_KEYS`; do not take the guard out of the repros. No `make_household` step in any of the six.

## Review fixes on `duet/saveload-fixes` (2026-12-14, not compiled, not run)
Rule from Rodney via the team: warn, make a full copy of the save, then save; every wait has a maximum.
- F2: a deferred lot with one object too many (native -21 with every saved id there) is refused like a short one (`SgRowExtra`, asked right after native's count; load-now too).
- F3: `sSgSaved` is dropped at world quit (`SgShortReset`).
- F1: before, the second save of a short lot was written with log lines only; the only copy was EA's `.backup`, which the next save replaces. Now the first refusal shows a notice, and the save that writes the lot shows a notice and has native copy the old save whole to `<name>.sims3.keep-<UTC>` at the info step, before anything is written (`SgKeepWrite`, savewrite.cpp `SwKeepCopy`, ClIcCarry ops 12/13). Once per lot; a failed copy is tried again at the next save; never written over or removed. Without the save hooks or with an older native the save goes on and the notice says no copy was made.
- F4: a lot without its saved scripts refuses the player's save once (notice), then saves go on after the notice and the copy. The travel hold and a town move do not wait for it; a travel save copies the save too, since the next save after the trip writes its working copy [guess: a travel save's info step holds the save's path].
- F6: a short household or unknown-scope lot is checked too: refused once, then written after the copy, also with `kCloudedSaveRefuseShort` (never refused for good).
- F7: a load-now row of a lot that neither native nor the scripts can find ends with one line and no entry.
- Still refused at every save: a lot that is out for good (would be written empty), household-born ones included.

## Written
1. **Binds read before the call** (`clouded.cpp` `ClLoadNowImpl`): the page-in call is on its own line. Case and mutant are in.
2. **The guard's lists** (`CloudedSaveBarrier.cs`, `CloudedBorn.cs`): `SgShortReset` runs only in `CbWorldQuit`, no longer in `SbReset`, which `CbWorldLoaded` also reaches. Save, Save As, queued and travel saves pass the one barrier write that asks the guard. New gap found and closed: `ThWork` / `ThLeft` (`CloudedTravelHold.cs`) did not count `sSgNoScript`, so a trip or town move was not held for such a lot. A travel save itself is still written once EA runs it (existing rule, unchanged).
3. **-21 in the workday job**: `ClPageInEnd` judges a deferred lot by the object ids the save wrote for it (`ClDeferWhole`): the same set or -21, also for one object too many. Without an id line the row's count decides, as before. `saveload ids-differ` names a difference. Managed asks the same list (`SgRowLost`, `DeferRow` 4 and 5) right after the page-in (`CbCheck.RowLost`, judged in `SgPageShort`) and after load-now (`SgRowShort`).

Third object: five lots (stage lines `objects=2 native=3 random=1 late=1`), taken out by `CbLateObj` (loose Spirit, footprint Null, pole or station piece). No log line shows its class. The `parts` line now ends with `late-objs=[class id key hidden parent]` (`CbLateName`); the creator is only in the `clouded-create` line of the session that makes it.

## Done in handoff 3
- Set `savedefer2-1214-ea169` (asi 0.36.366-savedefer2, fixes; ini and agent bytes of savemark-1214b-ea169) and `ts3fixes.package.savedefer2-1214-steam167`, built at c80da17be. Retail native compiles (not registered).
- Green: saveguard (25 shapes), cslreader (37/37 mutants), travelhold, cloudinggates, savebarrier (7/7), recloud, frozenpageout, cloudedsliced, cloudedcensus (11 mutants). EA `selftest.exe --clouded` passes.
- householdexempt failed on two unlisted sites of the base (`CdPlaceholders`, `CloudedCreate.cs`). Reviewed (a household lot or an unknown active household pages in) and listed; **not rerun**.
- The Steam native selftest did not compile (a lambda hid `lot`, `clouded-test.h`); fixed in a701da82a, **not recompiled**. The product asi sources did not change.
- EA full native selftest stops in MonoThread M5 (access violation); `docs/handoff/beside-skip-on-ea-1213.md` names the same stop, not looked at again here.

## Since handoff 3
- householdexempt passes with the two listed sites (run at 4445c72c5).
- db8e3579b: `CbWorldLoaded` marks the lots given up on again (`SgBackoff` for every `sSgPartial` key) after `sCbBackoff.Clear()`; one case in `SaveGuardTest.cs`, one source check in `saveguard/run.ts`, one mutant in `CloudedBorn.cs`.
- Both save queues (branch `test/saveload-resave-queue-1214`, d843f7118) are pinned to `savedefer3-1214-ea169` / `savedefer3-1214-steam167` and native 0.36.366-savedefer2, with regex cases. Not dry-run: the sets do not exist yet. `ids-differ` and `saved-ids lost` match the formats in the sources. A merge of that branch into this one has no conflict (checked with merge-tree before the repin).
- Job `c` was stopped for v0.3.5 while the Steam selftest ran: it had compiled, there is no result. No mutant had started, the worktree was clean.

### Other resets in `CbWorldLoaded` (read in the source, not run): no loss found, no fix
- `SaveGate`: an old token cannot free a newer gate (`Leave` compares it).
- `ThReset`: only the running trip hold; `ThWork` / `ThLeft` count `sSgNoScript` and `sSgShort`, which stay over the load.
- `UdReset`: its lists are filled after the world start; it sets the reinstate pending again.
- `SpiReset`: sliced page-ins start only in live state, after this event.
- `RcWorldLoaded`: re-cloud rows are made in play; a missing `sRcBorn` census makes a lot count as dirty, the safe side.
- `sCbHeldBorn`: log once per lot only.
- `sCbHhBorn`, can a save come first: yes, without loss. The save retry and `SgLastTry` both go through `CbPageIn`, and `CbClearEnsure` checks the household rule itself before the last-try rule.

## Waiting job (scratch `rs3/all.sh`, log `rs3/all.log`)
Starts when `ts3fixes.package.v035-saves2-1214-ea169` stands in `dev/bugfix/v035-saves-1214` and save-removal-1214 has a full green selftest stamp of its HEAD, or when a file `rs3/go` exists; gives up after 10 h (`rs3/order.log` names what it waits for). Before each part it waits for a free machine. Results `rs3/q*.log`:
| Part | What |
|---|---|
| q0 | full native selftest Steam and EA of this branch, then EA of the base d36df9111 (exported to `rs3/base`) for MonoThread M5 |
| q1 | saveguard, savebarrier, travelhold, recloud, householdexempt; then the fixes packages `savedefer3-1214-ea169` and `-steam167` |
| q5 | EA selftest of 4445c72c5 with the test-only fix of `dev/bugfix/ea-selftest-crash-1213` (`rs3/fixed`, scratch copy) |
| q2, q3 | mutants: CloudedTravelHold + CloudedSaveBarrier (39), CloudedBorn + clouded.cpp (35) |
| q4 | mutants: CloudedSaveGuard (150, one record per file, so one part) |

q2 to q4 edit product files in place: no edit, build or `git add -u` in this worktree while they run; afterwards `git status` must be clean.

### Results (15:14): the script ended inside q5, no cause known, not started again
- **MonoThread M5 on EA is not from this fix**: the base d36df9111 stops at the same place, right after the line "GC_oom_fn wrapper: lock free for another thread ...", with C0000005 at an address ending in 0400 (base 03040400, this branch 02BE0400).
- **Steam full selftest stops, new**: C0000005 at selftest+0xBEA5A, right after the "mem access" line. One run. The base was not run on Steam, so it is open whose it is. `--clouded` passes on Steam and EA.
- q1 at fb4f18ae5: the five suites pass with the `sCbBackoff` correction. Fixes packages built, not registered: EA 42eb7d3053b0, Steam a2984fcf5925 (scratch `rs3/ea169`, `rs3/steam167`).
- q5 has no result (`rs3/o-fixed.log` ends at the stall watch line, no exception line). q2 to q4 did not start: 0 mutants done.
- To go on: first the Steam selftest again on this branch and on the base (a map or `rs2/n2-steam` symbols name the function at +0xBEA5A), then q5, q2, q3, q4.

## Next
1. q0: the same M5 stop on the base means it is not from this fix; write it down with the log line. Otherwise find the cause. A green q5 shows the rest of the EA selftest passes too.
2. If q1 fails to compile or a suite is red: fix first, the mutation records are per file content.
3. Merge `test/saveload-resave-queue-1214`. Register `savedefer3-1214-ea169` (new fixes package; asi, ini, agent bytes of savedefer2, the product asi sources did not change) and `savedefer3-1214-steam167` (asi and ini from scratch `rs2/n2-steam`, fixes from q1). No Steam agent exists for this branch: build it with `tools/harness/build-agent.ts` (`TS3_REF_DIR` = the Steam 1.67 assemblies, own `TS3_BUILD_DIR`). The EA ini differs from the repo ini on purpose.
4. Dry run of both queues, then commit everything, selftest-all (TS3_EXE and TS3_LAUNCH unset, TEMP as the long path), `gate-check --base d36df9111`. Nothing committed after the stamp.
5. Gate PASS: after chain removal1-1214 has ended, queue `saveload-resave-1214-ea` as chain `saveresave-1214`.
6. The mutant "retried lot not noted for re-cloud" (CloudedSaveGuard.cs) has two places; only the first is mutated (so in the base too).
7. Which test builds that were given out contain points 1 and 2 of "Written" (1212e, 1214, fs16): not checked.
8. Open from handoff 1: the +41 / +31 objects between the kept MbxA saves are not explained and the workday saves are not compared, so "no save damaged" is not shown.

Assisted with AI
