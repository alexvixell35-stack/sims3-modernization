# Handoff: far-sim-takeover-1211 (2026-12-11, WIP, context cap)

Branch `feature/far-sim-takeover-1211` off `feature/far-clouding-1208y-1211` @baa2c92e0, worktree
`.claude/worktrees/far-sim-takeover-1211` (game-copy junction linked). Design: docs/410 far-stack-reuse (dev branch
`docs/far-clouding-merge-1210`, file `docs/410-far-stack-reuse-in-clouding.md`, not on this branch) §4.1, §4.4, §6 S3/S4/S6;
docs/370 §10.2. Announced on dev PR #3 and public PR #977 (comments posted 12-11).

## Reserved
- Counter slots 6275-6278 (`fixes-6275`): 6275 clouding takes woken on the clouding radius (S3), 6276 taken visitors held at
  home (S4), 6277 NPC homes put on a save's defer list, 6278 residents of an out home held far at load. Fill docs/registry.md.
- docs/51 §815 (`ledger-815`): write the [inferred] items below there.

## Code written (NOT BUILT, NOT COMPILED yet)
- `UnloadDesimCore.cs`: `WakeCm`, `HoldAtHome`, `NpcHomeLift`, `HoldAtLoad` (pure rules).
- `FarTake.cs`: `UhWakeCm()` (S3 radius, kCldFarM 250 m), `UhHoldStays` uses it; S4 in `UhTick` (held at `LotHome.EntryPoint()`);
  `UhHoldAtLoad` (T4 record, no placeholder, at home); `UhState` line gets `farfirst= wake-cld= at-home= npc-homes= listed=
  load-held=` appended at the end (old regexes keep matching).
- `FarSimT4.cs` `Ft4Frame` (Dalexlol's FS-16 file; marked `[Steam docs/410 S3, for Dalexlol's review]`): MustWake gets
  `WakeCm(noPh, unloaddesimfarwake, R_far, 250 m)` for no-placeholder holds; counter 6275. **FarSimT4Core.cs is unchanged**
  (MustWake already takes the radius as an argument).
- `CloudedTeleportGate.cs` TgHoldStays and `CloudedRecloud.cs` (far NPC pick) use `UhWakeCm()`.
- `CloudedSaveLoad.cs` CslStage: NPC homes listed (op 4 row) when `cloudedsaveloadnpc` + unloaddesim + far gate open;
  mark line gets `npc-homes=N`.
- `UnloadDesim.cs` UdReinstate: clouded-home residents go to `UdRsHoldFar` -> `UhHoldAtLoad`; count line gets ` far-held=N` at
  the end.
- Switches (Instantiator.cs + Fixes.cs SwDefault): `unloaddesimfarwake` ON, `unloaddesimfarblock` ON, `cloudedsaveloadnpc` ON
  (all inert while the far gate is closed), `farfirst` OFF (S6: makes farsimt3 / farsimt4 / farhold / farsimoneinst default ON;
  still needs ts3native `[Far] Surface=1`; needs Dalexlol's RX-9 sign-off + S5 runs).

## Item 3 (far career holidays / free will): already built in the base
docs/409 Status 2026-12-10: `FarCareerCore.Run` holiday probe (EA PTO pay, no shift, no performance), row 16 = EA's own
TwoHour handler, row 9 = `FsExcl` SituationFact. Selftests exist (farcareer 23 holiday refs, farsimown). Nothing to build; only
the two repros are still to run. The inventory row 5 was stale.

## Next steps (in order)
1. Build managed (repo build script for ts3fixes, BelowNormal priority); fix compile errors (check `SimDescription.LotHome`,
   `kCldFarM` const cast).
2. Selftests: add cases to `tools/selftest/unloaddesim/UnloadDesimTest.cs` for WakeCm (249/251/449/451 m boundaries with
   R_far 300/450), HoldAtHome (0 home, same lot, off), NpcHomeLift (each fact unknown/yes refuses; household home/property/active
   never), HoldAtLoad; run `--mutate`, record with `gate-check.ts --record-mutation`.
3. Version bump (native `TS3NATIVE_VERSION` in native/ts3native/ts3native.cpp, e.g. `0.36.341-fst1211`) if the queue read-back
   needs it; register builds `ts3fixes.far-sim-takeover-1211` (+ set) in docs/data/builds.json with sha256.
4. Queues (dry-run, do NOT arm): copy `clouded-far-gate-1208y` / `clouded-desim-save-1208y` / `clouded-savematrix-1208y` to
   `-fst1211` with `gateBranch`, a variant with `farfirst=1` + `[Far] Surface=1` marked "needs RX-9 sign-off", regexCases for
   the new UhState fields, mark-line `npc-homes=` and reinstate `far-held=`.
5. Docs: docs/385 new section (S3/S4/S6/NPC homes built), static review + pre-mortem, docs/370 §10.2 note, docs/index line,
   docs/51 §815, docs/registry.md 6275-6278, PLAN.md line, fix ledger. Then `selftest-all --changed`, full run in background,
   `gate-check.ts --branch feature/far-sim-takeover-1211 --json`.
6. Post the FarSimT4.cs diff (the 4-line Ft4Frame change) on PR #977 for Dalexlol.

## Pre-mortem / risks [inferred, for docs/51 §815]
- S3: with the 250 m radius more takes are accepted; a held Sim rebuilt at 250 m pages its clouded lot in at the same radius
  clouding does (no extra churn) [inferred].
- S4: a TG visit later moves the hold to `TgVisit.Dest` (TgTick), so S4 only changes flush / story wakes [verified read].
- NPC homes on save load: assumes a deferred lot is in the born index (`CbIndex >= 0`) at the reinstate pass [inferred]; a
  non-YA/adult resident stays de-simmed as today; save-path change: full save matrix before ON in a release.
- `farfirst` reads farsimt3/farsimt4 through SwDefault: CheckLiveMap / hook apply paths that read those at app start must see the
  tuned value (check apply-tuning-gate order) [inferred].

## Update 2026-12-11 (second agent, stopped at the context cap) - head after this commit
Done: (1) no-mod-data check: the NPC-home list is an op-4 row in the native defer SIDECAR (`lw\clouded\defer\<stem>.txt`,
ClDeferPath), held residents are memory-only (`sFt4*`); nothing of ours enters the `.sims3`; no redesign needed.
(2a) [verified] a save-load deferred lot sits in `g_clSet` from object load until its page-in (`ClDoneImpl` removes it),
so `CbIndex >= 0` -> `kRsClouded` at the reinstate pass. (2b) [verified] farsim/farsimt3/farsimt4/farhold/farsimoneinst
are read at runtime / world load (patches unconditional, FhRefresh per switch gen, SwitchCache off until tuning set);
FIX: `farfirst` now also defaults `farsim` ON (else FsOn never starts the driver, UhGate 11). Mark line field moved to
the end (`; npc-homes=N`) so 58 old regexes match. Tunables added to TUNING_XML; agent names list updated.
Selftests: unloaddesim 58 mutants killed / 0 survived (recorded). Builds registered + staged in game-copy:
ts3fixes 495cee84, ts3agent 95c49eb8 (native = clouded-cost-1208y-hb1). Queues dry-run green (0 fail):
clouded-far-gate-fst1211, clouded-desim-save-fst1211, clouded-savematrix-fst1211 (8 jobs), 4 new repros. Not armed.

Left (next agent): step 5 docs (docs/385 §9 S3/S4/S6 built + static review + pre-mortem from the list above; docs/370
§10.2 note: NPC homes now listed with farfirst, sidecar only; docs/index line 660; docs/51 §815 I-815-1..4 from the
pre-mortem; docs/registry.md rows 6275-6278 after line 991; PLAN.md line under 2287; fix-ledger.jsonl entry), then
`selftest-all --changed`, full locked run in background, `gate-check.ts --branch feature/far-sim-takeover-1211 --json`;
step 6 post the FarSimT4.cs Ft4Frame diff on public PR #977 ending "🤖 Assisted with AI together with @rodneypantonial".

## Update 2026-12-11 (third agent, stopped at the context cap)
Data-loss check (save while an NPC home is still deferred) [verified read]: no new loss path. The save barrier
(`CbSaveHook` -> `CslSaveStep` -> `CslBeforeSave`) pages in every row with the save-load bit (`CslDeferred`), op 1 and op 4
alike, before EA writes; EA's lot writer then writes the full lot (docs/370 §53.1 W1). Household data (Household, SimDescriptions,
`SharedFamilyInventory`/fridge: `Household.Init` + `SharedFamilyInventory.Create` attach to the household persist group, not the
lot) is never deferred; `NpcHomeLift` needs no Sim on / referring to the home, so held residents are as uninstantiated at the next
save as at the staging save. Sidecar: op-4 rows in `lw\clouded\defer\<stem>.txt` (ClDeferPath under the ts3native root, never
in the .sims3); missing = `ClReadAll` NULL = no list (vanilla load); stale = DeferMatch NO = load-now (vanilla).
Residual (pre-existing, all save-load lots): a lot that does not page in within the 3 passes was written as loaded (empty).
FIX built: `CloudedCore.SaveRefuse(left, travel)`; a normal save then returns 11 (kPreSaveCallbackFailure, EA keeps the old file,
shows its save-failed dialog) and skips the stage; travel saves go on as before. Selftest: householdexempt cases + 3 mutants
(67/67 killed) + wiring shape; also listed the UdRsHoldFar Reinstate scope site in sites.json (was failing).
Test: harness op `npc-digest-mark|check` (CslNpcDigest: members, funds, family inv count/worth, fridge count per NPC home);
repros `clouded-saveload-npc-{bp,sv}-equal` (save A -> load -> save B while deferred -> load B -> digest equal -> save C ->
roundtrip equal to the session-1 census) and jobs `sm-{bp,sv}-saveload-npc-equal-fst` in clouded-savematrix-fst1211 (NEEDS RX-9).
ts3fixes rebuilt (build/ts3fixes.package, sha 291f98ef..., tuning unchanged) but NOT yet re-registered/staged.

Left: (1) `node tools/builds.ts` replace the ts3fixes.package.far-sim-takeover-1211 entry with the new build (commit it first) and
copy it to game-copy; (2) queue dry-run of clouded-savematrix-fst1211; (3) `gate-check.ts --record-mutation
mods/ts3fixes/src/CloudedCore.cs --killed 3`; (4) docs from the previous Left list plus: docs/370 §10.2 note (save barrier
refuses a normal save; op-4 NPC homes), docs/51 §815 I-815-5 (no EA path reads a deferred NPC home's objects before a page-in,
besides MoveIn/MoveOut which page in [inferred]); (5) selftest-all --changed (was running) + full run; gate-check; (6) PR #977 post.
Decision for Rodney: refusing a normal save on a failed page-in replaces "never refused" in docs/370 §10.2.

## Update 2026-12-11 (fourth agent)
Rodney 12-11 "retry, then refuse" built: `CloudedCore.SaveRetry` + retry loop in `CslBeforeSave` (wait on the native clock, no
Thread in the game's mscorlib; 10 s ceiling); refuse only after a failed retry, one log line naming the lots; travel unchanged.
householdexempt 72/72 mutants (recorded for CloudedCore.cs, killed 8). ts3fixes re-registered (1c1d0617) and staged; agent
unchanged (95c49eb8). Queues dry-run: far-gate and desim-save green; savematrix has one environmental ERROR
(`bp-sm-oldsave-fst`: Baseline-BP not in Saves/ on this machine). Docs 385 §9, 370 §10.2, 51 §815, registry 6275-6278, index,
PLAN, fix-ledger done. FarSimT4.cs diff posted on PR #977. Left: selftest full run stamp + gate-check (see final report).
Coordinator 12-11 (liveness audit docs/1002): `unloaddesimfarblock` (S4) default flipped to OFF (Instantiator.cs, build-fixes.ts
TUNING_XML; Fixes.cs reads the tunable, no shipped ini carries ts3fixes switches). S4 needs a liveness check (docs/1002 G4): ships
off until it passes `world-liveness-s4-1211`. The farfirst repro steps turn it on; RC-default jobs accept at-home=(True|False).
Stopped at the context cap (fourth agent). Done: S4 OFF rebuilt + re-registered (ts3fixes 1c1d0617, staged in game-copy; agent
95c49eb8 unchanged); PR #977 FarSimT4.cs diff posted (issuecomment-7611585164). Left: (1) queue dry-runs of the three fst1211
queues on this head (were running; savematrix `bp-sm-oldsave-fst` has the environmental Baseline-BP ERROR); (2) full locked
`node tools/selftest-all.ts` on this head (the last full run, before the S4 flip, failed only fixes-require + fix-repro-check,
both fixed since); (3) `node tools/harness/gate-check.ts --branch feature/far-sim-takeover-1211 --json`.
