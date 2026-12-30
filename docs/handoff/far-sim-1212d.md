# Handoff: feature/far-sim-1212d (2026-12-12, far-Sim first fix: the `-on` set can be switched on by a package)

Base: dev `merge/integration-1212d` @a51a05941 (code tip f06dbe4df). Worktree `.claude/worktrees/far-sim-1212d` (kept).
Markers: [code] = read in the source at the place given; [built] = checked on a compiled package; [inferred] = docs/51 §848.
Nothing was run in the game. Nothing is registered in builds.json. No counter slot was used or reserved.

## Done
1. `farsimring` (Task 1). It had no case in `Fixes.SwDefault` [code: Fixes.cs before this branch], so its default was always off
   and only the agent's switch table could turn it on. Now: tuning `kFarSimRing` (Instantiator.cs, default false; XML line in
   build-fixes.ts) and `case "farsimring": return Instantiator.kFarSimRing || ShortcutOn("farfirst");`, the same form as `farhold`.
   `farsimnraas` (return-table finding F1, relayed by the coordinator) had the same gap and got the same fix: tuning
   `kFarSimNraas`, on with `farfirst` (since 2026-12-13 its default is True and the switch is `kFarSimNraas && farfirst`: a package with `kFarSimNraas=False` keeps the shims off). Before, with NRaas StoryProgression loaded the far gate closed at
   input 9 (FarTake.cs UhGate) in every package and every take became the stub.
2. The set in one file: `tools/setup/far-on.json` (13 tunings for `--on`, 3 ini keys, 27 switches that must be on, 7 that must
   stay off). `build-fixes.ts --on` uses `applyOn` (moved to tuning-defaults.ts, same behaviour, self-test cases added).
3. Selftest `tools/selftest/faron/run.ts` (no compiler, runs in selftest-all): writes the `-on` tuning XML into a package,
   reads it back the way the harness does, evaluates `Fixes.SwDefault` from the source with it. `--package <file>` does the
   same for a built package. [built] `build/farsim1212d/ts3fixes-far-on.package`: 17 tunings True, 27 switches on, 7 off;
   the standard package of the same build fails the check, as it must.
4. Read-back. `settings on:` (UserDiag.cs) lists tunings only. `farsim`, `farsimt3`, `farsimt4`, `farsimoneinst` have no
   tuning, and `farhold` / `farsimring` are on through `farfirst` without their own tuning being True. The harness op
   `cloudedborn farstate` (FarTake.cs UhState) now writes four more lines:
   `clouded-desim: far switches core: farfirst=1 farsim=1 ... farsimring=1 farsimshadow=0 farsimnraas=1`, `... take: ...`,
   `... live: ...`, and `... live-state: surface= driver= t4= ring= floor= crowd= hbsaillive=` (what really runs).
   `node tools/selftest/faron/run.ts --pins` prints `logRequire` + `regexCases` for a queue job of the `-on` package
   (52 regexes, each tested against a matching and a non-matching line in the selftest).
5. `tools/compat-scan.ts switchDefaults` follows `ShortcutOn("x")` terms: before, every switch that is on through `farfirst`
   read as off in the compat report even with `kFarFirst` True.

## Switch table (every switch of the `-on` set)
Read-back A = `^ts3fixes: settings on: (.*, )?<tuning>(, |$)`. Read-back B = `clouded-desim: far switches <group>: (.* )?<switch>=1( |$)`.

| Switch | Tuning | Implied by | Read-back | Fixed here? |
|---|---|---|---|---|
| farfirst | kFarFirst | - | A, B core, gate line | read-back B added |
| farsim, farsimt3, farsimt4, farsimoneinst | none | farfirst | B core; before only the gate line's first missing input | read-back B added |
| farhold | kFarHold (stays False) | farfirst | B core | read-back B added |
| **farsimring** | **kFarSimRing (new, False)** | **farfirst (new)** | B core, `live-state ring=` | **yes: tuning, case, implication** |
| **farsimnraas** | **kFarSimNraas (new, True; False wins)** | **farfirst (new)** | B core, gate line (`first missing farsimnraas`) | **yes: tuning, case, implication** |
| farsimfloor | kFarSimFloor | - (needs the live driver; T3 picks need farsimring) | A, B live, `live-state floor=` | read-back B added |
| eventcrowd | kEventCrowd | - (same) | A, B live, `live-state crowd=` | read-back B added |
| farsimvisitt4 | kFarSimVisitT4 | - (needs farsimt4 + farhold) | A, B live | read-back B added |
| npcpartyhost | kNpcPartyHostWake | - | A, B live | no gap. The hook is installed at startup only when the tuning is True [code: Liveness.cs ApplyLiveness]: the agent switch alone does nothing |
| clubkeep | kClubKeep | - | A, B live | no gap |
| farsimbuffs, farsimsearch | kFarSimBuffs, kFarSimSearch | - | A, B take | no gap |
| farrebuildunseen, clouddesimreturn, clouddesimwake, clouddesimtied | kFarRebuildUnseen, kCloudedDesimReturn, kCloudedDesimWake, kCloudedDesimTied | - (the three clouddesim* need unloaddesim + cloudedborn) | A, B live | no gap |
| unloaddesim | kCloudedDesimStub (True) | - | A, B take | no gap |
| unloaddesimfar, unloaddesimfarsave, unloaddesimfarwake, cloudedsaveloadnpc, farcareer, farrhl1, cloudedrecloudauto | same names with k (all True) | - | A, B take / live, `far state` line | no gap |
| (no switch) kCloudedHbSailLive | kCloudedHbSailLive | needs kCloudedHbSail (True) and ini `[Clouded] KeepObjects=1` + `RecloudKeep=1` [code: clouded.cpp:3490-3495, CloudedHbSailLive.cs:20] | A, `live-state hbsaillive=` | not a package gap; ini keys are in far-on.json, effective value added to the read-back |
| `[Far] Surface=1` | ini only | - | gate line (`first missing [Far] Surface`), `live-state surface=` | not a package gap |
| stay off: farsimshadow, unloaddesimfarblock, farsimoccult, directsimsave, directsimitems, clouddesimkeep, cloudedrecloudhomes | - | - | B with `=0` | checked off in the `-on` package |

All 34 names are in the agent's `patches` list (PatchHandlers.cs) [code, checked by the selftest].

## Findings
- [code] "eventcrowd and farsimfloor do nothing without farsimring" is too strong: both still pick T4 records, and the crowd
  also removed and homeless Sims; only the loop over parked T3 Sims is inside `if (FrOn())` (Liveness.cs, EventCrowd.cs).
  The fix is still right: without the ring the T3 Sims are never picked and the per-frame go-live budget is not applied.
- [code] With `farsimnraas` on, household add / remove, job join / leave and age-up wake a far Sim before EA's code runs
  (FarSimNraas.cs FsnTouch), also without NRaas: the safe direction, but never run in a game (docs/51 I-848-4).
- [code] Other far switches with no case, off in every package, none on the `-on` list: farsimshadow, farsimplace,
  farsimvisit, farsimvisitlive, farsimprebuild, farsimloadbatch, farsimvenue, farsimwork, farsimdrift, farsimtrace,
  farsimrecord, farsimreplay.
- The earlier package line `--on kCloudedHbSailLive=true,kCloudedDesimReturn=true` writes the value `true`, which
  builds.ts reads as a string, not a boolean: use the names without `=true` (far-on.json does).

## Build and selftests (this branch)
- ts3fixes compiles against `game-copy/assemblies-ea169` (exit 0, `build/farsim1212d`, log `probe-out/farsim-fixes.log`).
  Not registered: standard sha256 854b9d4a9f4d..., far-on af4f704de253... (work copies, the version line is still 348).
- Passed once each: farsimnraas, farsimring, farsimsearch, farsimbuffs, eventcrowd, liveness, tpgate, householdexempt, unloaddesim, faron,
  `tuning-defaults.ts --self-test`, `compat-scan.ts --self-check`. No mutant run.
- `selftest-all.ts --changed --base a51a05941 --no-compile` (before the farsimnraas commit): 50 PASS, 4 FAIL, none in a file
  this branch touches [inferred to be failures of the base, not rerun there]: `builds.ts` (3 builds without lineage),
  `hook-sites.ts --check`, `cloudedsliced` (CbPageIn SpiCancel pin), `swap-stack-audit.ts` (FarBuffCore.cs:22).
  `cloudinggates` also fails on a venue mutation anchor ("VEN ep after"). The native compile gate and the full run were skipped
  (a game job was running).
- ts3agent and ts3native were not built (no change there).

## Left / next
1. Build agent: `node tools/setup/build-fixes.ts --on "$(node tools/selftest/faron/run.ts --print-on)" --name <name>`, then
   `node tools/selftest/faron/run.ts --package <built package>`. The ini of the far-on job needs the three keys of far-on.json.
2. Queue writer: paste `node tools/selftest/faron/run.ts --pins` into the far-on job (`docs/handoff/far-smoke-1212.queue-draft.json`
   is still a draft with placeholder pins); the repro must call `cloudedborn farstate` after the far driver started.
3. First far-on game job reads docs/51 §848 (ring counters 5303, 5304, 5309 = 0).

## Decisions for Rodney
- `farsimnraas` is on with `farfirst` (coordinator's instruction, finding F1). Settled 2026-12-13 (docs/handoff/far-sim-1212d-merge-1213.md):
  a package with `kFarSimNraas=False` keeps the NRaas shims off; the tuning's default is True and the switch is `kFarSimNraas && farfirst`.
- `kFarFirst` still waits for the RX-9 sign-off; this branch only makes the set switchable.
