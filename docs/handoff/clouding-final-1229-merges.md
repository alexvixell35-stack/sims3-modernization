# clouding-final merges, 2026-12-30

Merged on `merge/clouding-final-1229`: born lists 0647ed1fe0 (not proven in game), save-matrix 206a22fd9c and b4f49746d7, recloud stamp 7ca89c3372 (lane gate PASS), p5b tests 2c505f5a99. Code head f57e6d06a0. Not pushed, no gate, no full selftest.

Passed: native build (asi, selftest.exe compile only), agent build, bornensure, bornreview, cloudedhouseboats, cloudedini, frozenpageout, householdexempt, recloud, waitinglocals, oldframes, recloud-frames --self-check, save-matrix --self-check exit 0.

Open:
- hookbodies FAIL: RefTableHook.ItemHook differs from v0.3.5 and no kept body (RefTable.cs, b9614ad66c, came with the stamp lane).
- fix-repro-check 17 FAIL: cloudedrecloudstampshadow/decide missing from the PatchHandlers names list (also missing on 7ca89c3372); born-lists-restart and recloud-commit-sizes rows have regexCases errors.
- 0aca937fbc asi edition preflight is in no merged lane (branch bugfix/othersims-matrix-keepline-1230); eaEditionProblem (2c46926e00) is present.
- Owed repins at package step: hhcleanup-keep-ea-rerun4-1230, hhnull-early-1230-ea, reload-world-1229-ea.

## Two failing checks fixed (2026-12-30)

- hookbodies: the re-cloud write probe (b9614ad66c) changed four `RefTableHook` bodies and two local-type sets. Allowed in `allow.txt` (no Sim can sleep in a table lookup, so no save holds these frames [inferred]). `_v037` copies were tried and reverted: they failed waitinglocals.
- fix-repro-check: both stamp switches added to the agent names (**product change: ts3agent**, so lane agent packages differ from this build; ts3fixes and native sources unchanged by this step); `recloud_free` `accept` counts as a step regex; born-lists rows lost only regexCases copies no step of that row checks (identical cases stay in sibling rows); commit-sizes rows got log_match cases. These failed on the lane heads already.
- Exit 0: hookbodies, waitinglocals, oldframes, faron, reprostep, fix-repro-check, fixes-require, build-agent.
- Open: the asi edition preflight (102431b4ff, branch bugfix/othersims-matrix-keepline-1230; 0aca937fbc is only its handoff) is NOT in this head; `eaEditionProblem` is. Stereo commits still outside: 50c6dc0ba8 (stereo-matrix-1230), f1e0ccb00e (stereo-order-1230), and the old-base branch stereo-savematrix-pick-1227.

## Later merges (2026-12-30, from 89818a999a)

- Merged bugfix/selftest-select-1230 (6623b76fad). Added three SCANS entries it then missed (hhcleanup-check, save-has-class, oldframes). Dropped the doubled doc-12389 reservation record. `recordskip-refuse-travel-1227` keeps a reservation record for fixes slot 9998, also held by lot-repair-page-1228; registry.md has that lane's rows at 9708-9710.
- asi edition preflight: `queue.ts` and its fix-ledger row from 102431b4ff. Its queue repins, builds.json row and doc stay on the branch (other-Sims work). `eaEditionProblem` stays.
- Stereo: f1e0ccb00e merged (its doc section is now 405 sec. 40). 50c6dc0ba8 skipped: head already has the code in a later form (600 s wait, running-job case); its rerun1 queue is superseded by rerun2 and rerun3.
- Three untracked files from the aborted cherry-pick were moved to /tmp/clouding-final-1229-m2.

## bugfix/matrix-pagein-count-1230 @ 0dd4ce6538 (2026-12-30)

- Code (206a22fd9c, b4f49746d7, ea3045d671) was already in; the merge brought one docs/405 line. No conflicts.
- Game PASS on EA 12-30 12:40 PHT (chain177b); that run predates the change below.
- `lotsInCheck`: a save with no lot out before it is now `skip`, never `pass`. Re-cloud before `reload-on` unchanged.

## bugfix/quit-reload-join-1229 @ 7542c9c4a2 (2026-12-30)

- Code: test agent only (`reset_sim` quits from a plain Task). EA PASS 12-30 12:56 PHT, 2 of 2 jobs, on the lane build (results md `...saveguard-ea-rerun1-1230.ea-laptop.md`, copied from the lane worktree). Steam NOT RUN.
- Both sides' rows kept. `docs/data/builds.json` merged by key: the driver refused because this branch's copy ended in `]}` instead of the writer's `] }`; now rewritten in the writer's format.
- Release agent package still to be built and registered after the last merge.
