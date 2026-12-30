# Clouding switched-off tests: L2 (2026-12-31), WIP

Branch `test/clouding-off-l2-1231` from 0f5a441107. Worktree has NO `game-copy` junction yet. Not pushed.

## Done
- Test ops in ts3fixes, NOT COMPILED (only the `genericcatchup` selftest ran: PASS):
  - `catchuppick-npc`: picks the lowest-id inhabited NPC home that `RcHomeRefusal` accepts; sets the catch-up pick, so
    `catchuprecloud`, `catchupalarms:`, `catchupend:` work on it. Answers `pick lot=0x.. npc=1 homes=N`.
  - `catchupcontrol:<hh|pick>[:mark]`: read only. `control who=.. lot=0x.. mode=mark|read clouded=.. same=1|0|none
    plants/dishwashers/terrariums=a/b/c running=.. dirty=.. alarms=..`; no object facts while clouded.
  - `catchupplace:<item>` now also accepts the `catchuppick-npc` lot (only that lot; active household, active lot,
    selected Sim and unknown scope still refused). Needed: the NPC arm could place nothing otherwise.
- Pure test `GenericCatchUpCore.NpcHome` with 10 cases.
- No new agent command (ops go through `CloudedBornCheck`), so no gameplay-preconditions row.

## Findings that change the L1 step list [verified in code]
- An inhabited home is never born (`CloudedBorn.cs:874`), so it is not in the born marks: no `catchuppage` for the NPC
  lot. Flow: pick-npc (loaded), place and arm, `catchuprecloud`, advance clock, `recloud-in`.
- Re-clouding an occupied home needs what `RcPickOk` needs (de-sim, D10). If `homes>0` but `lot=none`, set
  `kCloudedUnloadDesim` or whatever `UdOn()` reads in the repro (name not checked).

## Done later (2026-12-31)
- ts3fixes compiles (refs-resolve 0 unresolved); `genericcatchup` PASS, 19/19 mutations. `catchupplace` now rechecks the NPC home at place time.
- Repros `clouded-catchup-npc-save-on-sv` / `-off-sv`, queue `clouding-off-l2-1231-ea.json` (generator: `build/test-clouding-off-l2-1231/gen.cjs`, untracked).
- repro-order-check 0 not known, fixes-require --self-check, queue --dry-run, test-audit --at write: pass (against the OLD L1 pins).
- De-sim: `kCloudedDesimStub` and `kCloudedRecloudHomes` ship ON; the repro sets neither.

## Left
1. Set build from this branch (the pinned L1 set lacks the new ops), pin both jobs, builds.json rows, fix-ledger row, PLAN.md.
2. preflight, queue --dry-run, test-audit --at start, swap-stack-audit, test auditor, gate, slot, game run.
3. Unproven until run: an NPC home is accepted by the re-cloud; its household objects do not trip the catch-up; `sCxPick` / `sCpMarks`
   survive `load_save` (else hollow); the re-clouded lot stays out across the save; hh object counts stay equal over the clock jumps.
4. OFF arm keeps `kCloudedCatchUp` on (only the three generic switches off), so a catch-up line still proves the lot was judged.

## Audit fixes (2026-12-31, after 69dddc9dcb)
- Done: catch-up patterns end before the 470-char split; reload read-backs no longer wait for any born lot; household log step has a mustMatch;
  `catchupplace` refuses with no selected Sim; save step waits for `save_in_progress` false; dialog window re-armed before each `picker_play`.
- Trigger `cloudedrecloudauto`: no change needed, queue.ts turns it off for a job without `recloudAuto` and reads it back (ships ON). That it
  holds across `load_save` is inferred.
- What the job proves: page-in at save, then reload (the save barrier pages the home in before the write), not "saved while out".
  The household control shows "left alone", not that the replay exemption works.
- Not done: game 1 kept (step 14 `hold left [1-9]` likely needs its born marks, inferred). Set build (Left 1) not started: context limit.
- Open: a mechanism name past column 470 would sit on the `+ ` line and be missed; the `threw=` forbid has the same split.
- ts3fixes compiled with these edits, refs-resolve 0; genericcatchup PASS; queue --dry-run and test-audit --at write/start pass (OLD L1 pins).
- Generator `build/test-clouding-off-l2-1231/gen.cjs` rebuilds from `head-parent.json` (repros.json of 5ec5bbcb52) copied over repros.json.

## Set built, NOT pinned (2026-12-31, context limit)
- Done: CbDiag continuation forbids (e5764c9511). `threw=` on a `+ ` line matched in both arms; OFF arm also matches a
  replayed name on a `+ ` line. Not matched: a cut inside a name, or right after `threw=`.
- Built from e5764c9511 (EA 1.69; native build.cmd selftest ok via `msvc-dl\ea-build.bat`), sha256 12:
  - `native/ts3native/out-ea169/ts3native-ea169.asi` b6cdd874c13a
  - `native/ts3native/out-ea169/ts3native-ea169-rc.ini` 97fee2168f79: byte-equal to clfinal1231d ini after CR strip
    (SaveLoad=1, CarrySave=1); same hash as the L1 ini. Use this one, not `ts3native-ea169.ini`.
  - `build/test-clouding-off-l2-1231/set/ts3fixes.package` 56cf55f34415, `ts3agent.package` 5861cf75edf7 (= L1 agent)
- `queue.ts --dry-run` needs the queue FILE PATH; it ran on the old pins and printed a plan (tail only read).

## Pinned (2026-12-31, 5a476eb4e1)
- Set `clouding-off-l2-1231-ea169` in `game-copy/`, 4 builds.json rows (commit e5764c9511, lineage clouding-off-l2; agent and ini are byte-equal to the L1 ones). Both jobs repinned, require `Born=1 SaveLoad=1` on the born version line. Fix-ledger row, PLAN.md entry.
- genericcatchup PASS (19/19), preflight 0 warn 0 fail, queue --dry-run reach 0 errors, test-audit --at write and start exit 0, repro-order-check 0 not known, fixes-require --self-check PASS.
- test-audit P lines, not acted on: pending-ledger rows of other branches (commit "pending" / ""), 4 flake candidates in selftest stamps, the two jobs could be folded (~8 min).

## Left, in order
1. Test auditor, swap-stack-audit, gate, slot, game run.
2. Gate base: newest ancestor with a note in refs/notes/gates is 33840d2640 (2026-12-30, 773 commits back). Parent lane 0f5a441107 has none; 8958879b72 (base of slot cloudingoff274) has none either.

## Audit fixes to the queue (2026-12-31, cdf93fa6b8 and a70dbaf662)

- Repros: five waits need `^log_match: ts3fixes: `; the OFF judged step needs `dt=..h fires=` (an early `mechanisms=none` exit is a miss).
- Queue forbid: `rew|ew|w` count only on a continuation line ending `pick=1` and not followed by `season-upd=`; `threw|hrew` as before.
- Junk pile replay on the NPC home: proven by the repro step bound to the pick lot (now fails on a miss). The ON logRequire still counts any lot.
- Page-in at save is not asserted by any step.
- `gen.cjs` rewrites the queue JSON from L1 and drops the later hand edits: after a regenerate, restore the queue with `git checkout`.
- Checks: genericcatchup, repro-order-check (0 not known), fixes-require --self-check, preflight 0 warn 0 fail, queue --dry-run, test-audit --at write and start: rc 0. No game, gate or selftest-all.
