# Handoff: third fold into merge/integration-1212e (2026-12-13 evening, EA laptop)

Worktree `.claude/worktrees/cand-review-1213`, branch `merge/fold-int1212e-1213` on top of eed9f922e (pushed to dev under that
name after every step). Nothing ran in the game. Markers: [run] = command run here and read, [code] = read in the merged source.

## In (three-way merges, one commit each, in this order)
| Branch | Tip | Merge commit | Settled by hand |
|---|---|---|---|
| bugfix/cand-review-1213 (far-Sim candidate with review fixes) | 9f6117041 | a33f0ec12 | `DesimSave.cs` (reset, save order), `queue.ts` NEVER_LOG, version line, docs/51 numbers, docs/370, index |
| bugfix/no-active-household-pagein-1213 | 7146c7df1 | 67ba2ec8e | version line, docs/51 section, householdexempt `sites.json`, swap-stack table recomputed |
| bugfix/child-placeholder-1213 | 2532b4707 | 2c7fabcbe | `queue.ts` NEVER_LOG, docs/51 section |
| bugfix/repro-faults-1213 | 262c29c11 | 15e5808e8 | `live-tour.ts` (both sends kept), `repros.json` merged by row |
| bugfix/publish-strip-guard-1213 | d73357f89 | 74755196d | none |
| bugfix/bigpark-census-1213 (coordinator, 21:00 PHT) | 0f674d325 | 2a78b6bc6 | PLAN, docs/51 |
| bugfix/tester-results-1084-1213 (coordinator, 21:00 PHT) | 8229eeee6 | 08ea0daea | PLAN |

Not merged, as told: `feature/rabbitholecloud-on-1213`, `bugfix/beside-skip-ea-default-1213` (game jobs pending).

## Numbers that met, and who moved
- **Native version line: 0.36.364-int1212e** (355 the base, 356-nohh1213 the lane, 362 the candidate, 363 after the first merge).
- **docs/51 sections.** 849 to 857 stay the candidate's. The base's 849 (held Sims) is **858**, its 850 (planned route) **859**
  (`docs/416` follows). The no-household lane's 851 is **860**. The child-placeholder lane's 852 is **993** (agent-merge put it
  past the reserved range). PLAN rows, fix-ledger line, index lines and lane handoffs follow.
- **Ledger ids.** The park crowd ids V-1213-40 .. I-1213-47 met the base's I-1213-40 .. 42 (held Sims): they are **70 .. 77**.
  Still double, from before this fold: the stand-down ids V-1213-20 .. 26 and the base's I-1213-20 .. 27. Not renamed.
- docs/370: 229.2 (grave lookup, base), 230, 231 (travel save, candidate), 232 (spawned object, bigpark).

## Combined flow, read for ordering faults [code]. None found
- `DsBeforeSave`: G3 drop, fades ended, `DsHouseholdSave(false)`, drain, `DhTick(true)`, `UhTick`, `DsHouseholdSave(true)`,
  `HeldSaveScan`, `DvBeforeSave`, makes, `HeldSaveEnd`. A household member the save makes has its body before the held scan.
- `UdTick`: `DhTick`, `DsHouseholdTick`, `UhTick`, `DvTick`, `HeldBackTick`, `DsResumeTick`. PosHook ends with `FcGoLive`, `HeldBackTick`.
- `HeldBodiless` asks `FcHeld` = a far record exists. A record G3 drops (evicted household) is no longer held, so the sweep
  cleans its giver or father reference at the next pass; a later move-in makes a new body without it. Same as before HeldRefs.
- `RcWhyNot` route loop: route-cross pass, then tied, then situation-kept (`DhKeeps`), then the trigger's own refusal. The pass
  only lets a lot go whose Sim is near and not headed there.
- `RtNpcHold`: hidden worker first (`StaysInside`), then on-lot / uses / route end, then the route-cross refusal.
- `GwPush` / `GwOwners`: untouched by the candidate. A far Sim without a body has no career location: stale, no push, as before.
- No active household: `IsPlayerDesc` answers household for everyone, so the G1 orphan pass and the save's makes leave the
  homes the no-household lane now loads alone. Save-load list: every lot kept in (`HouseholdTargetKeep` unknown).
- ChildPlaceholder: the G1 orphan pass takes the exact type `Sim.Placeholder` only; `CphNote` lists ChildPlaceholder objects
  and `sDs` claims; `CphCheckKids` counts a far record as a reason.
- `live-tour.ts`: the candidate's `place_sim` every 10 s, behind the lane's "event place only once open" gate and 2 h bound.

## Found and fixed at the fold
- `clouded-desim-refs-sv`, `-off-sv`, `-ctl-sv` (candidate) used scratch names `delete_scratch` refuses: found by the lane's new
  `repro-order-check.ts`. Renamed `Repro-...` (d7fa4f640).
- `unloaddesim` pins: G1-last pin failed on the F-C comment (also on cand-review itself); reinstate-arm pin failed on the
  `CphWorldStart` line of the child-placeholder lane. Both pins still ask the order.
- `faron` failed on the base already: `kCloudedHbSailLive` is on by default there and stood in the `--on` list.

## Switches (6f453d668)
`kEventCrowd` and `kCloudedDesimReturn` are **on by default** (source and package XML). `tools/setup/far-on.json` asks them as
`tunablesOn`; its `--on` list is 11 tunings. A package arm "without the crowd" now needs `--on kEventCrowd=False`.

## EA 1.69 compile of the eed9f922e tip (asked by the Alienware) [run]
ts3fixes and ts3agent compile against `game-copy/assemblies-ea169`. `tools/static/refs-resolve-check.ts` with
`--game assemblies-ea169`: 0 unresolved, 0 ambiguous name-only GetMethod, 0 missing by-name members, 0 public-only lookups of
non-public members.

## Known, not this fold's
- `queue.ts --self-check` refuses on this laptop while `TS3_LAUNCH=ea` is set; run self-checks with it unset.
- `registry.ts check`: 5 problems, all on the base (slots without a row, old overlaps with fixes-6060).
- `agent-merge.cjs finish` was not run for any branch: the Alienware lanes have no worktree here, and this fold works in the
  candidate's worktree.

## Handoff to the next agent (2026-12-13, about 21:55 PHT)

The fold round stopped here because the agent reached its context limit. Branch `merge/fold-int1212e-1213` on dev holds
everything below; dev `merge/integration-1212e` is still at eed9f922e (not folded yet).

### Merged and proven

- Seven branches merged, one commit each (table above): cand-review-1213, no-active-household-pagein-1213,
  child-placeholder-1213, repro-faults-1213, publish-strip-guard-1213, bigpark-census-1213, tester-results-1084-1213.
- Compile: ts3fixes builds for EA 1.69 (`game-copy/assemblies-ea169`) and Steam 1.67
  (`game-copy/incoming-steam167/x/assemblies-steam167`) after every merge and after the saveload-pageone change.
  Native 0.36.364-int1212e: EA asi (`ea-build.bat`) and Steam asi (`build.cmd out-int1212e`) built at 46d8d82f4, native
  selftest ok on both, `selftest.exe --clouded` PASS.
- eed9f922e on EA 1.69 (asked by Alienware): ts3fixes and ts3agent compile; `refs-resolve-check --game assemblies-ea169`
  reports 0 unresolved, 0 ambiguous name-only GetMethod, 0 missing by-name members, 0 public-only lookups of non-public
  members. The same check on the set built from 46d8d82f4 gives the same four zeros.
- New model-world tests (46d8d82f4): `tools/selftest/alarmcarryshell` (then 61 cases, 222/222 mutants killed, 20 equivalents
  listed) and `tools/selftest/childplaceholder` (36 cases, 67/67, 2 equivalents). The three findings in CloudedAlarmCarry.cs
  (wide-mode Global timer on a live outside object, private fields of a helper's base class, no Global manager) and a
  fourth (owner of a left Global timer) are **fixed** by `bugfix/alarmcarry-findings-1213` (d9b30a6e0, merged): the
  asserts are strict, 69 cases, 241/241 mutants, docs/51 §861. Proven on the model world only, not in game.
- saveload-pageone (Alienware's 1212e smoke, sv-core-saveload `equal no objects 2/2 census 811c9dc5/e0d1208f`): the
  reading is right, CslPageOne took the census in the call that started CbPageIn. Now the op only starts the page-in
  (`pageone lot=0x.. started`), CbFinish calls CslPageOneJudge right after it judged the lot and before the catch-up, and
  the new op `saveload-pageone-result` answers `pending` until then. All 12 repro steps in repros.json became start,
  poll (maxS 120, fails when no check ever judges), strict read; regexCases added; pins and 6 wiring mutants in
  `tools/selftest/csldeferredcatchup/run.ts`. Not run in game.

### Mutant checks of the new player code

- Done, ad-hoc mutants of the cand-review lines (each killed by its selftest): FarSimT4.cs 2/2 (farsimt4), DesimRefs.cs
  2/2 (desimrefs), DesimSave.cs 1/1 (unloaddesim), Liveness.cs 2/2 (liveness), UnloadDesim.cs 1/1 (desimrefs);
  `desimrefs/run.ts --mutate` exit 0.
- Missing: two ad-hoc mutants had an anchor that is not unique and did not run (DesimSave.cs `if (!active) continue;`,
  second occurrence, line 135; Liveness.cs `if (forVenue) sLgForVenue[x.Id] = venue;`, pinned 3 times by liveness);
  `unloaddesim/run.ts --mutate` was not run.
- Missing: run-written mutation records for the changed core files. The first batch wrote none: a `.cs` file needs
  `--check`. Run one at a time, capped, then `git status` must be clean:
  - `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/LivenessCore.cs --check "node tools/selftest/liveness/run.ts"`
  - `... DesimRefsCore.cs --check "node tools/selftest/desimrefs/run.ts"`
  - `... UnloadDesimCore.cs --check "node tools/selftest/unloaddesim/run.ts"`
  - `... CloudedTravelHoldCore.cs --check "node tools/selftest/travelhold/run.ts"`
  - `... CloudedRhCloudCore.cs --check "node tools/selftest/rhcloud/run.ts"`
  - `... CloudedCore.cs --check "node tools/selftest/cloudedcensus/run.ts && node tools/selftest/saveguard/run.ts && node tools/selftest/identitykeep/run.ts"`
  - CloudedAlarmCarryCore.cs, FarSimOwnCore.cs and FarSimShadowCore.cs have no `// mutant:` lines; the gate will say
    whether it wants records for them (then add mutant lines, do not hand-enter a record: a fold gate refuses those).

### Commands for the rest

Run heavy jobs one at a time and capped (`capped.ps1 <script.sh>`: cores 6-9,12-13, idle priority), never beside another
agent's selftest-all or native build. `TS3_LAUNCH=ea` is set on this laptop and makes `queue.ts --self-check` fail: unset
it for selftest-all.

1. `TS3_LAUNCH= node tools/selftest-all.ts --defer-timing` while a game chain runs; the final
   `TS3_LAUNCH= node tools/selftest-all.ts --timing` only with no chain running or after 01:30 PHT. Possible first
   failures: the `kind:"switch"` line appended to `docs/data/fix-ledger.jsonl`, the SLOW class of the two new tests,
   `tools/selftest/alarmcarryshell/modeltest.ts` (a library without `--self-check`).
2. `node tools/harness/gate-check.ts --branch merge/fold-int1212e-1213 --base dev/merge/integration-1212e` (add
   `--full-timing` for the fold). It needs the pushed tip and the mutation records above.
3. Fold: fetch dev; if `merge/integration-1212e` is still eed9f922e push the fold tip to it (fast-forward), else merge it
   into the fold branch first and repeat 1 and 2.
4. EA set `int1212e-ea169`, from the folded commit: rebuild native (`ea-build.bat <worktree>\native\ts3native`), then
   packages with `tools/setup/build-fixes.ts` (TS3_REF_DIR = assemblies-ea169): main, `-desim` (`--on
   kDesimRefs,kDesimSitKeep`), `-on` / `-main` (far-on.json list), `-main-eventcrowd`, `-homeskeep`, and ts3agent. A
   trial build from 46d8d82f4 lies in the scratch folder only and lacks the saveload-pageone change: do not register it.
   ini = `tools/ea-ini.ts` rc ini plus `[Far] Surface=1`, `[Clouded] KeepObjects=1`, `RecloudKeep=1` (`BesideSkip` stays 0
   on EA; compare with `game-copy/ts3native.ini.far-sim-1213-ea169`). Copy to `game-copy/*.int1212e-ea169[-variant]`,
   `node tools/builds.ts add` each (lineage `integration-ea169`; `add`, not `register --lineage`, which repins queues),
   `node tools/builds.ts check` each. kEventCrowd and kCloudedDesimReturn are on by default now: an arm without them
   needs `--on kEventCrowd=False`.
5. Queues, as EA copies pinned to the set, read-back `^ts3native 0\.36\.364-int1212e ` (the EA asi carries no `ea`
   suffix: the drafts' `int1212eea[0-9]+` and `348-int1212cea` patterns will not match) with `match` lines on 0.36.364
   and `noMatch` on another build: `tools/harness/queues/integration-1212e-smoke.json` (its one job is sv-core-saveload,
   so the EA smoke has it), `save-matrix-integration-1212e.json`, `docs/handoff/recloud-grave-desc-1213.queue-draft.json`,
   `docs/handoff/beside-skip-on-ea-1213.queue-draft.json`, `tools/harness/queues/clouded-rabbithole-1211-rerun2-1213-ea.json`,
   `tools/harness/queues/far-liveness-f2-1213.json` (copy it, its chain runs from another worktree). Then
   `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts <file> --dry-run` each. Do not start them.

Not done on purpose: `agent-merge.cjs finish` (the lanes have no worktree here), feature/rabbitholecloud-on-1213 and
bugfix/beside-skip-ea-default-1213 (not to be merged). Stand-down ledger ids V-1213-20..26 still share numbers with
I-1213-20..27 of the base.

## Second agent (2026-12-13, about 22:45 PHT): replaces the lists above where they differ

Done, committed and pushed on `merge/fold-int1212e-1213`:
- Merged `bugfix/alarmcarry-findings-1213` (d9b30a6e0; docs/51 §861) and `bugfix/cache-audit-fixes-1213` (4c0926406; its
  docs/51 §858 met the held Sims section and is **§862**, references follow). Conflicts: docs/51 and householdexempt `sites.json` only.
- ts3fixes and ts3agent compile for EA 1.69 and Steam 1.67 at 89f2055f3; `refs-resolve-check` on both `Ts3Fixes.dll`: 0 / 0 / 0 / 0.
- The three selftest failures were no code faults. frozenpageout S5: `FpoDirtyPoll` still runs before every early return of
  `CbStep` (the no-household lane split that return in two). rhcloud: `RtNpcHold` still passes a hidden worker over first; the
  route-cross line made the pinned window longer, and the pin now asks that order. interaction-sweep-report: two repros stood
  after the `sweep-*` block, moved in front of it. The three checks pass alone.
- `stonercl: ERROR <n> weather stones` is in `queue.ts` NEVER_LOG (sample, source pin, mutant line); the self-check passes.
- alarmcarryshell: limit 180 s.
- FcHeld is joined to the shared held predicate already (`HeldRefs.cs` `HeldBodiless`, from held-sim-leak-sweeps-1213): nothing to do.

Left:
1. `selftest-all` was **not run** on this tip. Capped, `TS3_LAUNCH=` unset, `--defer-timing`, no `--timing`. alarmcarryshell's new limit
   and everything the two merges touch beyond keepkinds, cloudinggates, householdexempt and buffstate are unproven until then.
2. No mutation record written by a run (21 files; compared by blob with `probe-out/mutation`). Commands as in the earlier list; `.cs` needs `--check`.
   - With `// mutant:` lines: CloudedCore, CloudedRhCloudCore, CloudedTravelHoldCore, DesimRefsCore, LivenessCore, UnloadDesimCore;
     tools/harness fix-repro-check, live-tour, npc-ledger, queue, repro-order-check; tools/selftest-all; tools/setup/build-fixes.
   - Without any, so lines must be added first: BuffSharedStateCore, CloudedAlarmCarryCore, FarSimOwnCore, FarSimShadowCore,
     ObjFailMemoCore, PoolFailMemoCore; tools/harness clouded-sweep, dryrun-memo.
3. The two ad-hoc mutants (DesimSave.cs line 135, Liveness.cs `sLgForVenue`) and `unloaddesim/run.ts --mutate`: not run.
4. Version read-back: the source line is `0.36.364-int1212e`, no `ea` suffix, for both editions. The drafts that ask
   `int1212eea` or `348-int1212cea` (recloud-grave-desc-1213.queue-draft.json, clouded-rabbithole-1211-rerun2-1213-ea.json) cannot
   match. Either the EA set gets its own version line or the copies pinned to the set ask `^ts3native 0\.36\.364-int1212e `. Not changed here:
   the queues are repinned with the set.
5. Waiting for the coordinator's word: gate-check, push to `merge/integration-1212e`, EA set `int1212e-ea169` (after the double mailbox fix).

## Third agent (2026-12-13, about 23:55 PHT): replaces the second agent's "Left" list

Done, pushed on `merge/fold-int1212e-1213`:
- `selftest-all --defer-timing`, capped, at a144f0816: 570 PASS, 2 FAIL, 0 TIMEOUT, 5 SKIP. Both FAILs were shape pins that had not followed
  the merged code (cloudedsliced: the guarded fail-memo call before `SpiCancel`; recloudtrigger: the new `W.HouseVia` argument). The rules
  hold [code]; both pass alone at the tip. Its ts3fixes compile gate was skipped: this worktree has no `game-copy/assemblies`.
- Before that run: buffstate had no class (PURE now), the cloudedalarmcarry pin follows `AcWorldReset`. After it: cloudedlotjournal has
  120 s and is SLOW.
- Mutant lines for the eight core files without any, at the end of each file. 16 of 21 records were clean on the first run;
  the other five and the ad-hoc mutants: see the result line below. `unloaddesim/run.ts --mutate` exit 0.
- The ad-hoc DesimSave.cs mutant (`if (!active) continue;` in the save step) survived at first: `UD.HouseholdClaim` answers nothing for a
  Sim that is not active, so it changed no result. The line is pinned in both places now.
- **Result at 5e4cab9fd: 21 of 21 records clean, written by a run, 0 survivors; ad-hoc mutants 4/4 killed; worktree clean after each run.**

Records lie in `probe-out/mutation` of the main checkout, one per blob: a change to a core file, also by the two branches still to come
(bugfix/born-double-mailbox-1213, bugfix/named-warp-hold-1213), needs a new one.

Left, in this order (capped, one at a time, `TS3_LAUNCH` unset):
1. On the coordinator's word: merge the two branches, then for each changed `*Core.cs` or core `.ts`:
   `node tools/harness/gate-check.ts --run-mutants <file> --check "<the check named above its mutant lines>"`, then `git status --short` must be empty.
   queue.ts needs `--check "node tools/harness/queue.ts --self-check && node tools/harness/queue-wiring-selftest.ts --self-check"`.
2. Compile ts3fixes and ts3agent for both editions: `TS3_REF_DIR=<main>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag fold-ea169`,
   the same with `<main>/game-copy/incoming-steam167/x/assemblies-steam167`; `node tools/harness/build-agent.ts` with each. Last done at 89f2055f3;
   the C# changes since then are comment lines only.
3. Full `node tools/selftest-all.ts --timing` on the final tip, only with no game chain running: no full run was made after a144f0816.
4. On the coordinator's word: `node tools/harness/gate-check.ts --branch merge/fold-int1212e-1213 --base dev/merge/integration-1212e --full-timing`,
   the push to `merge/integration-1212e`, the EA set and its queues (steps 3 to 5 of the first list, version read-back note 4 of the second).
