# Handoff: rc1219-recloud-census (RC lane A2, clouding RC 2026-12-19)

Branch `bugfix/rc1219-recloud-census`, worktree `.claude/worktrees/rc1219-recloud-census`, base `dev/integration/clouding-1216-main` (a13e7c886f).
Stopped at the context cap after the root-cause read for OL. No code change yet, no reservations, no build, no queues.

## Task (from the orchestrator)
Census differs after a recloud (possible data loss): france 976/1067 (first differing `Ingredient`, 91 missing), ol 502/527,
ip 6 lots FAIL `unresolved=280|448 first 1:3A7A0055411FA3A0` (houseboat ids). Root cause each, exact fixes behind the existing
clouding switches (default ON), selftests + mutants, builds.json entry, docs + PLAN line, repro queues rc1219-A-france, rc1219-A-ol,
rc1219-A-iphb (short, version read-back regex + regexCases, est. minutes line, `gateBranch`). Push to dev, no merge, no game runs.
A lot that comes back with objects missing is a FAIL, never retried.

## Evidence (OL, job clouding-1215-steam ol-clouded-sweep-1215 03:36, build ef198c8075, lot 0x37020055B4226450 Loel's Lounge)
How to read without raw logs: `node tools/harness/triage-diff.ts clouding-1215-steam --lots` (main checkout; prints the decoded
identity objdiff per lot) and `node tools/harness/log-lines.ts --dir .claude/worktrees/clouding-1215-steam/probe-out/queue --job ol-clouded-sweep-1215-0336-ts3native --match <re>` (30 calls/h).
1. Recloud #1: out 533, frozen drop; 6x `recloud: guard act=tombstone entry=E5 by=ea phase=D` with `guard target ... class=Ingredient caller=?`
   (ids F87500F65409F930/F960/F980/F9E0/FA40/FA80). In: `census=equal objects=533/533`, then `guard tombstone ids=6 destroyed=6`.
2. Recloud #2: out 527 (`census-gone=6`), in `census=differs objects=502/527`. Missing 25 = 6 SoilAutoPlant{Watermelon x2, Lime x2,
   Lettuce x2} (static 0x29BC... ids) + their 6 plants (HarvestPlantFrostable / PlantLargeTree, ids F940/F970/F990/F9F0/FA50/..) + 13 fruit Ingredients.
3. Each tombstoned id is allocated right before one plant id: they are the plants' SEED Ingredients (out of world, held in `Plant.Seed`).

## Root cause (OL) [verified in code, inferred for the run]
- [verified, decompiled Plant.cs `Dispose`] `Plant.Dispose()` destroys its soil (`soil.Destroy()`) and its `Seed` (`Seed.Destroy()`).
- [verified, SoilAutoPlant.cs] auto-plant soils create the seed Ingredient (`CreateSeed`, `RemoveFromWorld`) and the plant from it.
- [verified, ModGuard.cs:201-219 `MgDestroy`] a destroy on a frozen lot in phase D is tombstoned (E5), and `MgTombPageIn` (ModGuard.cs:230)
  destroys the same id again after the page-in ("stable ids").
- [inferred] our own frozen drop destroys the plant; its Dispose cascades into `Seed.Destroy()`; E5 sees it as an EA destroy (`by=ea`, `caller=?`
  = no non-Ts3Fixes frame, ModGuardCore.Caller) and tombstones it. After recloud #1 in, MgTombPageIn destroys the live plant's seed. The
  live plant now holds a destroyed `Seed`; at recloud #2 the plant (and with it soil + fruit, Plant.Dispose cascade or a failed restore)
  does not come back. Exact step of the #2 loss (restore throws vs a Dispose cascade) not yet read: check CloudedRecloud.cs in-path for
  a destroyed-ref drop, or grep the job for `Destroy threw|threw` on that lot.
- Fix direction (exact, behind the existing frozen/recloud switch): E5 must not tombstone a destroy that is a cascade of our own drop.
  `caller=?` (ModGuardCore.Caller returns "?" when every frame is Ts3Fixes.* / *.Destroy / *.Dispose) is the marker; better: set a
  "dropping" flag around the frozen drop's Destroy calls (find the drop loop in CloudedFrozenPageOut.cs) and return kVanilla from
  MgDestroy while it is set (no tombstone, no sMgTombIds). Pure helper in ModGuardCore + selftest + mutant (flag ignored -> tombstone).
  Also consider the seed re-link: the paged-in copy keeps its seed since the stored copy predates the drop.

## Not started
- france 976/1067: no local log found yet (grep `ls -t probe-out/queue .claude/worktrees/*/probe-out/queue | grep -i france`; likely the
  same seed/tombstone pattern since the first differing class is Ingredient; confirm with triage-diff on that queue).
- ip `unresolved=280|448 first 1:3A7A0055411FA3A0`: triage-diff clouding-1215-steam lines 30-45 (lots 0x08F300536B484C00/4DF0/4E10,
  0x3A7A005540D45EE0/5EF0/5F20); census=equal, so a ref-resolution FAIL to the houseboat id 3A7A0055411FA3A0, not object loss. Grep
  `unresolved=` emitter in CloudedRecloud.cs / RecloudCore.cs and how houseboat units (refused: "ext word not carried") are referenced.
- Reservations (ts3-agent-merge), build, builds.json `<kind>.rc1219-recloud-census-1217`, queues, docs (docs/402 G2 note), PLAN line,
  docs/51 entry for the [inferred] cascade claim, selftest-all, gate-check.
</content>
</invoke>

## Pass 2 (2026-12-17): cause read, fix built, rest open
Cause chain (OL) [verified in code unless marked]:
1. `ScriptObject.Destroy` only queues the id; the script tick drains it and runs `Dispose` later (docs/51 I-631-16, V-660-60c verified disassembly). So `Plant.Dispose` -> `Seed.Destroy()` / `soil.Destroy()` run at the next ScriptTick, after `RcSliceTick` left `sMgOwn` (`sMgOwn++` only wraps the slice loop), while the lot is still phase D. `MgGuard` sees own=false, by=ea, `caller=?` (frames are only Dispose/Destroy/hook) -> E5 tombstone.
2. `MgTombPageIn` destroys the paged-in live seed again after recloud #1 in. The live `Plant.Seed` is then destroyed.
3. `Plant.IsDataValid()` is false for a destroyed `Seed` (Plant.cs:3025); `GameObject.ValidateDataDrivenObjects` destroys such plants (GetObjectToDeleteOnInvalidData = the plant); `Plant.ImportContent` also returns false when `Seed` is null (Plant.cs:3105). Plant destroy cascades soil (Dispose) and the fruit (children). Which of the two (validate vs import) fires at #2 is [inferred]; the plant+soil+fruit loss follows either way.
Fix (ModGuard.cs `MgDestroy`, before MgGuard): a destroy whose id the drop noted as a kid (`sFpoOwn`, docs/399 14.4: all census objects noted before any destroy, so seed, soil, and kids of kids) with an owner's Dispose on the stack (`FpoDisposeOnStack`) returns vanilla with no tombstone (`ModGuardCore.OwnCascade`, counter 9578, `fixes-9578` reserved 9578-9579). Generic: covers every Dispose cascade of the drop, not only seeds. Same existing switches (G2, ON). A cascade of an EA destroy needs no tombstone either (the parent's tombstone replay re-runs its Dispose).
Selftest: `node tools/selftest/modguard/run.ts --mutate` 67/67 caught (2 core + 1 wiring mutants new, 1 wiring pin).
Build: `build/ts3fixes.package` sha256 198A0ADA8A0DD47E6D2467F4C2C60BAD7C6B46F621602DC0BF4150D199BDDBF8 (worktree has a game-copy junction now). NOT registered in builds.json (`builds.ts add - ...` wanted a different input; use `register <set> --lineage`).
france 976/1067: no local log; same pattern predicted (first diff Ingredient = plant seeds) [inferred], fixed by the same change.
ip `unresolved=280|448` houseboat 3A7A0055411FA3A0: not read (needs the log: `RcUnresolvedLog`, `unresolved-kinds` line, CloudedRecloud.cs:2069). Open.
Still to do: builds.json register, 3 queues (rc1219-A-ol / -france / -ipref; clone the ol sweep job of tools/harness/queues/archive/clouded-worlds-sweeps-ipaool-1208u.json, FAIL on census differ after 2 reclouds), docs/402 note + docs/51 entry (inferred step 3), `selftest-all --changed`, gate-check, mutation record.

## Pass 3 (2026-12-17): ip unresolved cause + fix, build, queues
- ip `unresolved=280|448` [verified in log]: all `unresolved-kinds` are `object:N`; every named id is census-named by houseboat unit lot `0x3A7A005540D45ED0` (re-clouded out, stayed out). Cause [verified in code]: `RcSeed` prunes the paged lot's own ids from `sRcTokObject`. Not a Sim, not a moving houseboat. Whether the lots reference those objects is [inferred] (docs/51 I-402-8).
- Fix: `RecloudCore.TokenSource` + `sRcTokPruned` (CloudedRecloud.cs seed / `RcResolve` / `RcDropTokens`). Selftest recloud 187/187 mutants, 41 wiring.
- Build `ts3fixes.package.rc1219-a2` sha256 6e922a80a28f2b50ba23ff384d524195b826eddf73c05bf35abd67fbf9d17c44 (contains OwnCascade + pruned map), registered lineage clouding, `--no-repin` (set has only the fixes package; asi/ini are clouding-1216-steam167). Merger: the fix needs folding into the integration build; queued branches without it: all.
- Queues `tools/harness/queues/rc1219-A-ol|france|ipref.json` (1 sweep job each, logForbid unresolved-kinds + regexCases, version read-backs from the 1216 asi). Dry-run: ol OK; france/ipref dry-run see log of the commit. france needs its world travel step first (repro note) [not verified]. No two-recloud repro exists; the sweep cycle is one out/in per lot.
- Not run: no game. Gate: see PLAN row.

## Pass 4 (2026-12-17): wrap-up
- FOLD NOTE: A2, C2 and U1 all edit RecloudCore.cs (3-way merge, never take a side).
- Mutation recorded (gate-check --record-mutation): ModGuardCore.cs killed 67/0 survived, RecloudCore.cs killed 187/0.
- `selftest-all --changed`: all PASS. Full `--timing` on head 016b464e92: 7 FAIL, none in files this branch touches (diff vs 2166f35f59 = CloudedRecloud/ModGuard/ModGuardCore/RecloudCore + modguard/recloud selftests + queues): proven-fixes (unseenhouseboatview not default-off), queue-wiring-selftest, pre-gate, selftest-all --self-check, householdexempt (anchor "list written before the save"), savebarrier, saveguard (forwarder shape). They pass on the main checkout (master), so they are inherited from the clouding lineage base [inferred: not re-run at the base]; the merger must fold/fix them. Re-run of the self-check set alone: 310 PASS 0 FAIL.
- ipref queue dry-run: exit 0.
- gate-check: runs queue behind other rc1219 gate-checks on the selftest lock (heavy), 3 attempts ended with no verdict text (`.claude/gate-a2.txt`, only "slow dry-run" lines); NOT confirmed PASS. Rerun when the lock is free. No C2 mutant-left journal seen.
- Not done: master merge, game runs.

## Stopped 12-17 night
Head 081c9bbccd (committed, clean). Lenovo gaps closed: fix-ledger row, plus doc 1029 (pre-mortem, static review) and PLAN row; ModGuardCore.cs mutation 67/0 recorded earlier. Not done: selftest-all on this tree, gate-check --base, push. Next: one `node tools/selftest-all.ts`, then gate-check as in the U1 handoff.
