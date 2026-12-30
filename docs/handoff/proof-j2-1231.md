# proof-j2-1231: J2 far-Sim switch proofs (queue written, NOT RUN)

Queue `tools/harness/queues/proof-j2-1231-ea.json`: 8 jobs (8 game starts), from existing far-Sim jobs, plus per-switch `logRequire` lines. New repro `far-j2-save-sv` (far-take-teen-elder-sv, then save, reload, state read-back). The queue note maps switches to jobs. A missing logRequire line FAILs the job; a missing logReport line does not stop a PASS, so PASS proves only the hard checks (list below).

Proof lines (all from code read, none seen in a new run): see each job's `logRequire`.
- Far take: `farsim: hour .*takes=`, `liveness .* wake(T4|T3)` (floor), `vWakes` (visit T4), `liveaway: brought` (away), `clouded-desim: far state .* save-keep=True kept=[1-9]`, `npc-homes=True listed=[1-9]`, `desimreturn: state on=1 .*removed= back=`.
- `clouded-desim: state .* tied-lots=.*:[1-9]`, `farsceneyard: cast`, `farschoolbus: start`, `farwalk: made`, `farsceneact: shown row=ln-`.

## State 2026-12-31 (current; NOT RUN)
Dry run green (3 of 3 jobs; 3 preflight WARN rows, 0 FAIL). Four jobs, four game starts (`j2-cars` added later, see the last section), all on the shipped build with every feature ON (minutes are estimates, not measured):

| job | repro | steps | est min | timeoutMin |
|---|---|---|---|---|
| `j2-all` | `far-j2-all-sv` (116 + FarSimBuffs and FarSimSearch block) | 135 | 50 | 75 |
| `j2-lease` | `farsim-live-lease-group-sv` (own game start: inside j2-all over 60 min) | 33 | 45 | 90 |
| `j2-packs` | `farscenepacks-latenight-bp` (Bridgeport) | 34 | 35 | 70 |

Checks: test-audit `--at write` exit 0; queue.ts, fixes-require, verdict (`--self-test`, new logReport case), repro-wiring (`--self-check`) and repro-order-check exit 0. `selftest-all` and gate-check not run.

RecordSkip rule removed: the forbid came from the 12-05 clouded collect-all queues (3418553f8c), when record skip was
default off; it ships ON since 1047b05f0a (12-24). No J2 check needs it off; this job runs the shipped build with all
features ON.

## Audit fixes (after 6b5fb1f985)
j2-all 159 steps, timeoutMin 100 (table above is older): away-on=0 reset and far-away-sv forced re-clouds before away-arm; HOLLOW preconditions (take, held at save, tied setup, rebuild, scene cast); effect checks hard. Lease: feed 1800 s, scene/friend gates, timeoutMin 90. Packs: row "tried" gates, feed 1800 s.

PROVES (hard checks of the effect): kFarTakeTeenElder take, kUnloadDesimFarSave kept and no Sim twice after reload, kFarSimAway venue and visit body, kFarScene built and shown, claim wake, tied, kFarRebuildUnseen, kFarSceneYard, kFarSchoolBus, kFarWalk walkers, kFarSimBuffs, kFarSimSearch, parked and story wake (farsimnraas, EA entry points). DRAW ONLY: visit draw (kFarSimVisitT4). COUNTER ONLY: kFarSimFloor. ONLY REPORTS: act (only asked=), home wake. kFarViewCars is proven by j2-cars only.
Lease: kFarSceneLease, kFarSceneGroup. Packs: kFarScenePacks (ln-bar, ln-dancefloor).

## Audit 2 (on 8bb6f68aef)
- Bus, walk, road, claim, save-keep (twice=0), story checks hard; soft dropped on yard aim/state.
- All `dialog_expect accept_all` steps removed (3 jobs): the autopilot rules and safe default handle dialogs. Not run: a new-game dialog without a rule would stop the job. `tools/harness/live-tour.ts:84` still arms accept_all per tour place (shared tool, not changed): standing-rule breach, needs its own fix.
- unloaddesimhomewake left at its shipped value (off), its wait step removed. 3 forced re-clouds, second park tour cut.
- Step 24 / lease / packs HOLLOW lines already print the last status with its counters (repro.ts until timeout, 2000 chars): no edit.
- Selftest of this lane is incomplete (353 PASS, 0 FAIL, 534 of 887 not run); the big gate on the final build covers it.

Times with every wait at its limit (estimate): j2-all 178 min (timeoutMin 182), j2-cars about 55 (60), j2-lease 123 (130), j2-packs 92 (100).

## Next
1. Selftest stopped at --max-hours 1 (exit 3): 353 PASS, 0 FAIL, 534 of 887 not finished (list: probe-out/proof-j2-1231-miss.txt, gitignored). Run those (at most 3 side by side, longer limit) or `node tools/selftest-all.ts` with a higher --max-hours; it predates these edits.
2. Then gate-check (not run: no selftest stamp).
3. Then `cmd /c rmdir C:\\ts3wt\\proof-j2-1231\\game-copy` (junction link only; kept because the tests and dry run read it).
After the fixes: fix-repro-check, test-audit write and start, dry run all exit 0. No run of this lane is still alive.

## Lease, group, packs rows
kFarSceneLease, kFarSceneGroup (job `j2-lease`) and kFarScenePacks (job `j2-packs`) are now required lines.

## Still open
- kFarSimNraas is not covered (needs NRaas installed).
- Not checked: that repros written for older builds pass with switches ON by default; that `kept=` is reached (takes must be held at save time); that adults and held placeholders are available for the FarSim block in a new Sunset Valley game.

## Follow-up 2026-12-31: tour dialogs, far-view cars (NOT RUN)
- live-tour.ts no longer arms accept_all: autopilot rules, then safe default. A dialog with no safe button: queue.ts mode guard stops the job (existing), verdict.ts now reads it VOID (needs look), not FAIL; the queue.md row still says FAIL. No new rule: the one known new-game dialog with a button (smart phone) is one-button. live-wait.ts:36 still arms accept_all (not changed).
- The car checks left far-j2-all-sv: they need EA to choose to drive and could make the whole j2-all HOLLOW. Now repro `far-j2-cars-sv`, job `j2-cars` (own game start): 6 tries of at most 240 s at two road views, then `FarWalkCheck "road expect ours"` (car samples with a Sim that farviewcars sent). No car = HOLLOW; switch off or WRONG = FAIL (repro.ts now reads `farwalk check: HOLLOW:` as a hollow repro). Never seen run. The feature makes and removes no car, so there is no left-behind check.
- Scene it needs: non-city world (not Bridgeport), a far Sim in transit to a community lot whose home-to-lot line crosses a settled road view with no car for 30 real s, and EA choosing to drive it.
- kFarViewCars is proven by j2-cars only: a car carrying a Sim it sent is on screen (`our-cars` >= 1), HOLLOW if none.
- Build `ts3fixes.package.proof-j2-1231-ea169` registered, NOT pinned: the step needs a package with this source (repin or the fold) or it fails "unknown mode".

