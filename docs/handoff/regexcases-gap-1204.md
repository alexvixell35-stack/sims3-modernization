# regexCases with no check behind them (2026-12-04)

Rule: a regex that has `regexCases` must be one a run checks. A repro's case must be the `mustMatch` of one of its steps or
loop steps (a cleanup `mustMatch` is never checked). A queue job's case must be a key of its own log rules (`logRequire`,
`logForbid`, `apexLogRequire`, `apexLogForbid`, `extraAsi.logRequire` / `logForbid`, `scriptErrorsReport` with
`scriptErrorsReportBefore`). A queue-level case must be such a key of one of the queue's jobs. Otherwise the case lines
suggest a check that never runs, and a repro can PASS without proof.

Checks: `reproRegexErrors` and `queueRegexGaps` in tools/harness/fixes-require.ts. `fix-repro-check.ts` runs the repro rule on
all of repros.json. `pr-preflight.ts` runs both rules on repros.json and on the queues a branch changes. Old queues are not
held to the rule repo-wide, because of the queue-level list below.

Sweep: both rules over `git show <ref>:tools/harness/repros.json` and every `tools/harness/queues/*.json` of each ref.
Job-level gaps: 0 on every ref (queue.ts already refuses them at parse).

| ref | commit | repro gaps | queue gaps | not on origin/main |
|---|---|---|---|---|
| origin/main | c72e8c62 | 0 | 517 | 0 |
| feature/dt2-replaymode-1204 | 3ee4c890 | 0 | 517 | 0 |
| feature/farsim-calib-1204 | 1f170fc6 | 0 | 517 | 0 |
| feature/fo11-fire-1204 | dfcbdabb | 9 | 517 | 9 |
| feature/fo12-traffic-seasons-1204 | 4f52197d | 6 | 517 | 6 |
| feature/fo15-worldlot-1204 | 4f52197d | 6 | 517 | 6 |
| feature/fo4-fo5-1204 | 9a778468 | 0 | 517 | 0 |
| feature/fo5-sidecar-native-1204 | 6fd1e1e1 | 0 | 517 | 0 |
| feature/fo6-models-1204 | 96ce1918 | 0 | 517 | 0 |
| feature/fo7-promote-1204 | ff45b4bc | 3 | 517 | 3 |
| feature/fo8-fo9-1204 (before this fix) | b915c42f | 6 | 517 | 6 |
| feature/fs11-fs14-1204 | 7b41f71d | 0 | 517 | 0 |
| feature/fs12-1204 | fd676bad | 0 | 517 | 0 |
| feature/fs16-placeholder-1204 | 6c25e848 | 0 | 517 | 0 |
| feature/fs17-fs18-1204 | 6c25e848 | 0 | 517 | 0 |
| feature/fs5-one-instance-1204 | 0619ddcc | 0 | 517 | 0 |
| feature/fs6-fs7-1204 | 0f36988d | 0 | 517 | 0 |
| feature/fs8-hold-1204 | 25dac45c | 0 | 517 | 0 |
| feature/fs9-fs10-1204 | 4672aa74 | 0 | 517 | 0 |
| feature/fx1-far-surface-1204 | 58334bab | 0 | 517 | 0 |
| local/farstack3-1204 | 6a721724 | 3 | 517 | 3 |

## Repro gaps (none on origin/main)

Fixed on feature/fo8-fo9-1204: the six FO-7 / FO-8 repros now carry each regex as `mustMatch` on the step it describes.
farobj-apply-save's regex also changed: the counts line ends `, by class f/d/t` (FarApply.cs `FarApplyCheck`), so
`/parked 0$/` never matched a real line; it is now `/parked 0, by class /`. Branches stacked on FO-7 / FO-8
(fo7-promote, fo11-fire, fo12-traffic-seasons, fo15-worldlot, local/farstack3) get these fixes when they rebase.

- **farobj-apply-skip** (fixed here): `farapply: counts; apply True, read True, rows [1-9]\d*, lots [1-9]\d*, replayed [1-9]\d*, rearmed \d+, removed \d+, fallback 0, diff 0, left 0, `. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo7-promote-1204, feature/fo8-fo9-1204, local/farstack3-1204.
- **farobj-apply-order** (fixed here): `farapply: d12: ok; `. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo7-promote-1204, feature/fo8-fo9-1204, local/farstack3-1204.
- **farobj-apply-save** (fixed here): `farapply: counts; apply True, read True, .*, fallback 0, diff 0, left 0, .*, parked 0$`. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo7-promote-1204, feature/fo8-fo9-1204, local/farstack3-1204.
- **farobj-apply-classes** (fixed here): `seeded: ea/model food \d/\d, dish \d/\d, trash \d/\d, equal True;`. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo8-fo9-1204.
- **farobj-park-block** (fixed here): `blocks by class.* (TrashPile|ServingContainer|PreparedFood) [1-9]\d*`. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo8-fo9-1204.
- **farobj-household-never** (fixed here): `home: home 0x[0-9A-F]+, state [0-2], held False,`. On: feature/fo11-fire-1204, feature/fo12-traffic-seasons-1204, feature/fo15-worldlot-1204, feature/fo8-fo9-1204.
- **farfire-block** (fixed on local/farstack4-1204): `seeded: lot 0x[0-9A-F]+, state 5, held False, .*burned True, .*equal True;`. On: feature/fo11-fire-1204.
- **farfire-model-promote** (fixed on local/farstack4-1204): `seeded: lot 0x[0-9A-F]+, .*burned False, ea fires 0, model starts 0, equal True;`. On: feature/fo11-fire-1204.
- **farfire-household-never** (fixed on local/farstack4-1204): `home: home 0x[0-9A-F]+, gate True, state [0-25], held False;.*fireNearHousehold 0,`. On: feature/fo11-fire-1204.

Fixed on local/farstack4-1204 (far stack 4 merge): each FO-11 regex is now the `mustMatch` of the `FarFireCheck` step
it describes, checked against FarFire.cs (`farfire: <what>: <line>; fire ..., fireNearHousehold n, left ...`):
farfire-block on the last `seeded` read (after the boundary pass), farfire-model-promote on the `seeded` read after
the promote, farfire-household-never on both `home` reads. feature/fo11-fire-1204 itself still has the gaps.
`fix-repro-check` on the merge: 0 repro gaps.

## Queue-level gaps on origin/main (517 in 70 queues)

Every far branch has exactly these and no others. Most are a suite's shared
case list copied into reruns and subsets whose jobs no longer have the rule. Some full suites carry cases for failure
lines (`jit verify MISMATCH`, `jit: fault`, `^FAIL mono jit`) that no job forbids. Those read as guarded and are not.
Worst: the v0.3.3 release suites (v033-final-suite-1203, -ea, -ea2, v033-gate-rerun1-1203: 14-16 each, among them
`jit verify MISMATCH`, `jit: fault`, `^FAIL mono jit`, `^yieldrefuse: .*RunBehavior`) and the atlas release / gate queues
(atlas-4096-release-1127, atlas-poc-gate-wn2-1128: 19 each). A plain `scriptErrorsReport` / `scriptErrorsAllow` regex
counts as checked here (a run applies it to the script-error count). Fix per queue: add the rule to the job that should
check it, or drop the case. Not changed here.

- bundle-day-1124-rest-rerun2-1124.json, bundle-day-1124-rest-rerun3-1124.json (25 unchecked in each):
  - `^(FAIL|SKIP) lane a|FAIL rows left`
  - `^OK   ea fix VbOwnerDelay alias copy 0xA89696 -> 0xA89030: 1 call sites`
  - `^OK   ea fix: VbFreeDelay .docs/67 §44.: VB wrappers freed 2000 ms`
  - `^OK   ea fix: VbOwnerDelay .docs/67 §44\.1.: draw owners of 0xA85DF0 freed 2000 ms`
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd `
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd gsLot rdLot `
  - `^OK   lane a ghost sweep per lot: mode 2 \(1 count only, 2 remove\), verify 1, `
  - `^OK   lot hub: ready 0x3 `
  - `^crash forensics: VB BAD`
  - `^crash forensics: VB guard .docs/67 §44. on: release ring 2048, owner delete ring 2048`
  - `^crash forensics: VB guard at AV`
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^ghost sweep lot: lot [0-9A-F]{16} done, mode 2, `
  - `^lane a: autshadow reset at cut, .*, reset ok$`
  - `^lane a: world load, .*, reset ok; `
  - `^lane a: world quit, .*, reset ok; `
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of \d+\)$`
  - `^m8: (report|world quit|world load), m8Hits \d+, m8Misses \d+, m8LotDrops \d+, m8RowsDropped \d+, m8WouldHit \d+$`
  - `^ts3fixes: lanea gate: (\w+) (True|False)$`
  - `^ts3fixes: lanea: .*, doorgen lots [1-9]\d*, `
  - `^ts3fixes: lanea: .*, subscribers (?!2$)\d+$`
  - `^ts3fixes: lanea: world load, envlist 0/\d+, tp \d+/\d+, loop 0/\d+, .*, lots live True, subscribers 2$`
  - `^ts3fixes: lanea: world quit, .*, loop 0/\d+, .*subscribers 2$`
  - `ghost sweep lot: .*(given up|FAIL left)|slice faulted`
- hookflat-correct-1124-m1124c-rerun1-1124.json (22 unchecked):
  - `^(FAIL|SKIP) lane a|FAIL rows left`
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd `
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd gsLot rdLot `
  - `^OK   lane a ghost sweep per lot: mode 2 \(1 count only, 2 remove\), verify 1, `
  - `^OK   lot hub: ready 0x3 `
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^ghost sweep lot: lot [0-9A-F]{16} done, mode 2, `
  - `^lane a: autshadow reset at cut, .*, reset ok$`
  - `^lane a: world load, .*, reset ok; `
  - `^lane a: world quit, .*, reset ok; `
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of \d+\)$`
  - `^m8: (report|world quit|world load), m8Hits \d+, m8Misses \d+, m8LotDrops \d+, m8RowsDropped \d+, m8WouldHit \d+$`
  - `^ts3fixes: deadref travel FAIL: `
  - `^ts3fixes: deadref travel step: PostTravelingFixUp reached`
  - `^ts3fixes: deadrefdescrev scan: .* pins 2 hooked / 2 no-hook / 0 mismatch / 0 refused`
  - `^ts3fixes: lanea gate: (\w+) (True|False)$`
  - `^ts3fixes: lanea: .*, doorgen lots [1-9]\d*, `
  - `^ts3fixes: lanea: .*, subscribers (?!2$)\d+$`
  - `^ts3fixes: lanea: world load, envlist 0/\d+, tp \d+/\d+, loop 0/\d+, .*, lots live True, subscribers 2$`
  - `^ts3fixes: lanea: world quit, .*, loop 0/\d+, .*subscribers 2$`
  - `ghost sweep lot: .*(given up|FAIL left)|slice faulted`
- bundle-day-1124-vb-rest-rerun1-1124.json, bundle-day-1124-vb-rest-rerun2-1124.json (21 unchecked in each):
  - `^(FAIL|SKIP) lane a|FAIL rows left`
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd `
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd gsLot rdLot `
  - `^OK   lane a ghost sweep per lot: mode 2 \(1 count only, 2 remove\), verify 1, `
  - `^OK   lot hub: ready 0x3 `
  - `^compat: Apex Radiance found at start \(.*ApexStandDown=1`
  - `^diag: Bin add-ons: ApexRadiance\.asi \d+ KB v\d+\.\d+\.\d+\.\d+, d3d9\.dll 1\d{3} KB `
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^ghost sweep lot: lot [0-9A-F]{16} done, mode 2, `
  - `^lane a: autshadow reset at cut, .*, reset ok$`
  - `^lane a: world load, .*, reset ok; `
  - `^lane a: world quit, .*, reset ok; `
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of \d+\)$`
  - `^m8: (report|world quit|world load), m8Hits \d+, m8Misses \d+, m8LotDrops \d+, m8RowsDropped \d+, m8WouldHit \d+$`
  - `^ts3fixes: lanea gate: (\w+) (True|False)$`
  - `^ts3fixes: lanea: .*, doorgen lots [1-9]\d*, `
  - `^ts3fixes: lanea: .*, subscribers (?!2$)\d+$`
  - `^ts3fixes: lanea: world load, envlist 0/\d+, tp \d+/\d+, loop 0/\d+, .*, lots live True, subscribers 2$`
  - `^ts3fixes: lanea: world quit, .*, loop 0/\d+, .*subscribers 2$`
  - `ghost sweep lot: .*(given up|FAIL left)|slice faulted`
- hookflat-correct-1124-m1124c.json (21 unchecked):
  - `^(FAIL|SKIP) lane a|FAIL rows left`
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd `
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd gsLot rdLot `
  - `^OK   lane a ghost sweep per lot: mode 2 \(1 count only, 2 remove\), verify 1, `
  - `^OK   lot hub: ready 0x3 `
  - `^ghost sweep lot: lot [0-9A-F]{16} done, mode 2, `
  - `^lane a: autshadow reset at cut, .*, reset ok$`
  - `^lane a: world load, .*, reset ok; `
  - `^lane a: world quit, .*, reset ok; `
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of \d+\)$`
  - `^m8: (report|world quit|world load), m8Hits \d+, m8Misses \d+, m8LotDrops \d+, m8RowsDropped \d+, m8WouldHit \d+$`
  - `^ts3fixes: deadref travel FAIL: `
  - `^ts3fixes: deadref travel step: PostTravelingFixUp reached`
  - `^ts3fixes: deadrefdescrev scan: .* pins 2 hooked / 2 no-hook / 0 mismatch / 0 refused`
  - `^ts3fixes: lanea gate: (\w+) (True|False)$`
  - `^ts3fixes: lanea: .*, doorgen lots [1-9]\d*, `
  - `^ts3fixes: lanea: .*, subscribers (?!2$)\d+$`
  - `^ts3fixes: lanea: world load, envlist 0/\d+, tp \d+/\d+, loop 0/\d+, .*, lots live True, subscribers 2$`
  - `^ts3fixes: lanea: world quit, .*, loop 0/\d+, .*subscribers 2$`
  - `ghost sweep lot: .*(given up|FAIL left)|slice faulted`
- atlas-4096-release-1127.json, atlas-cas-accept-save-wn2-1128.json, atlas-cawstitched-4096-1127.json, atlas-cawstitched-farlot-1128.json, atlas-cawstitched-render-1128.json, atlas-cawstitched-render2-1128.json, atlas-cawstitched-render3-1128.json, atlas-cawstitched-render4-wn2-1128.json, atlas-poc-gate-wn2-1128.json, atlas-poc-lots-wn2-1128.json (19 unchecked in each):
  - `^atlas 0\.3\.16 p1=2 loadA=4 w8192=1 rings=2 fz=3 rebase=9 oop=\d+ seed=\d+ born=\d+ tiles=\d+ paint=\d+ heights=\d+ built .*, TS3W\.exe link stamp 0x[0-9A-F]{8}$`
  - `^atlas:rebase sea (window|range): `
  - `^atlas:rebase sea local: `
  - `^atlas:rebase sea local: .* off`
  - `^atlas:rebase sea local: SeaLocal=1, 0xB60A11 and 0xB60B33 patched`
  - `^config probe: \[Config\] SceneQuadTree `
  - `^physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000$`
  - `^physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000, \[World8192\] PhysicsRoot=1$`
  - `^scene box: default 2048 m depth 6 -> 8192 m depth 8 `
  - `^scene quadtree: root 2048 x \d+ x 2048 m, depth 6$`
  - `^scene quadtree: root 8192 x \d+ x 8192 m, depth 8$`
  - `^w8192 PaintIndex .* 0x00C2[0-9A-F]{4}: installed \(\d+ bytes, expected bytes matched, read back ok\)$`
  - `^w8192 PaintIndex: 7 of 7 sites installed$`
  - `^w8192 Routing R7 0x0082A1D4: skipped \(ts3native\.ini \[EaCrashFixes\] PortalFlagRefs=1 owns `
  - `^w8192 Routing R[1-7] 0x00[0-9A-F]{6}: installed \(\d bytes, expected bytes matched, read back ok\)$`
  - `^w8192 Routing: 6 of 7 sites installed$`
  - `^w8192 routing: fallback`
  - `^w8192 self-check: PASS \(\d+ checks, 0 failed\)$`
  - `^w8192: SKIP`
- bundle-day-1124-correct-m1124b-ea.json, bundle-day-1124-vbowner-m1124d.json (18 unchecked in each):
  - `^(FAIL|SKIP) lane a|FAIL rows left`
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd `
  - `^OK   lane a consumers: asSimIds asTier asLotTier asLite spDoor doorHold rd gsLot rdLot `
  - `^OK   lane a ghost sweep per lot: mode 2 \(1 count only, 2 remove\), verify 1, `
  - `^OK   lot hub: ready 0x3 `
  - `^ghost sweep lot: lot [0-9A-F]{16} done, mode 2, `
  - `^lane a: autshadow reset at cut, .*, reset ok$`
  - `^lane a: world load, .*, reset ok; `
  - `^lane a: world quit, .*, reset ok; `
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of \d+\)$`
  - `^m8: (report|world quit|world load), m8Hits \d+, m8Misses \d+, m8LotDrops \d+, m8RowsDropped \d+, m8WouldHit \d+$`
  - `^ts3fixes: lanea gate: (\w+) (True|False)$`
  - `^ts3fixes: lanea: .*, doorgen lots [1-9]\d*, `
  - `^ts3fixes: lanea: .*, subscribers (?!2$)\d+$`
  - `^ts3fixes: lanea: world load, envlist 0/\d+, tp \d+/\d+, loop 0/\d+, .*, lots live True, subscribers 2$`
  - `^ts3fixes: lanea: world quit, .*, loop 0/\d+, .*subscribers 2$`
  - `ghost sweep lot: .*(given up|FAIL left)|slice faulted`
- v033-gate-rerun1-1203.json (16 unchecked):
  - `Attempting to yield in a non-yielding context`
  - `OK   mono jit \(docs/527\): Mode=1, .*VtOps=1, .*NewVt=1, `
  - `StackOverflowException: The maximum stack depth for the interpreter has been exceeded`
  - `^FAIL mono jit`
  - `^OK   mono jit i8 templates \(docs/537 .{1,2}39\): I8Tmpl=1, 21 templates`
  - `^OK   mono jit yield bodies \(docs/537 .{1,2}36(, .{1,2}37)?\): YieldBodies=1, \d+ rows; region code only`
  - `^OK   mono jit yield-body inlining \(docs/537 .{1,2}39\): YbInline=1, 4 keys`
  - `^OK   yield refusal diag \(docs/537 .{1,2}40\): EA yield refusals logged`
  - `^jit: LazyRetVt=1: ret\.vt returns natively.*rows in force$`
  - `^jit: compiled `
  - `^jit: lazy ret\.vt \S+ \(\d+ bytes\)`
  - `^jit: refusals by reason \(first tick\)`
  - `^yieldrefuse: .*RunBehavior`
  - `jit verify MISMATCH`
  - `jit verify: .* off for the session`
  - `jit: fault`
- v033-final-suite-1203-ea.json, v033-final-suite-1203-ea2.json (15 unchecked in each):
  - `OK   mono jit \(docs/527\): Mode=1, .*VtOps=1, .*NewVt=1, `
  - `^FAIL mono jit`
  - `^OK   mono jit core-mod match \(docs/537 .{1,2}34\): CoreModMatch=1, \d+ normalized rows`
  - `^OK   mono jit i8 templates \(docs/537 .{1,2}39\): I8Tmpl=1, 21 templates`
  - `^OK   mono jit yield bodies \(docs/537 .{1,2}36(, .{1,2}37)?\): YieldBodies=1, \d+ rows; region code only`
  - `^OK   mono jit yield bodies \(docs/537 .{1,2}36, .{1,2}37\): YieldBodies=1, \d+ rows; region code only .*YieldBodiesClauses=1 \(\d+ clause rows`
  - `^OK   mono jit yield-body inlining \(docs/537 .{1,2}39\): YbInline=1, 4 keys`
  - `^jit: LazyRetVt=1: ret\.vt returns natively.*rows in force$`
  - `^jit: compiled `
  - `^jit: lazy ret\.vt \S+ \(\d+ bytes\)`
  - `^jit: refusals by reason \(first tick\)`
  - `^yieldrefuse: .*RunBehavior`
  - `jit verify MISMATCH`
  - `jit verify: .* off for the session`
  - `jit: fault`
- v033-final-suite-1203.json (14 unchecked):
  - `OK   mono jit \(docs/527\): Mode=1, .*VtOps=1, .*NewVt=1, `
  - `^FAIL mono jit`
  - `^OK   mono jit i8 templates \(docs/537 .{1,2}39\): I8Tmpl=1, 21 templates`
  - `^OK   mono jit yield bodies \(docs/537 .{1,2}36(, .{1,2}37)?\): YieldBodies=1, \d+ rows; region code only`
  - `^OK   mono jit yield-body inlining \(docs/537 .{1,2}39\): YbInline=1, 4 keys`
  - `^OK   yield refusal diag \(docs/537 .{1,2}40\): EA yield refusals logged`
  - `^jit: LazyRetVt=1: ret\.vt returns natively.*rows in force$`
  - `^jit: compiled `
  - `^jit: lazy ret\.vt \S+ \(\d+ bytes\)`
  - `^jit: refusals by reason \(first tick\)`
  - `^yieldrefuse: .*RunBehavior`
  - `jit verify MISMATCH`
  - `jit verify: .* off for the session`
  - `jit: fault`
- atlas-seed2-bake-1127.json (9 unchecked):
  - `^atlas:seed evict lot=\d+ members=[1-9]$`
  - `^atlas:seed leak check evictLeft=0 pending=0$`
  - `^atlas:seed looks pool pg=1 ok entries=[1-9]\d* hash=[0-9a-f]{16}`
  - `^atlas:seed native switches SeedLooksBake=0 SeedShadow=1 SeedSave=0$`
  - `^atlas:seed on 0\.2\.0-seed2 \(SeedSims=1, Verbose=0\), native 2, pg newest 1, self-check PASS, save bracket ok, looksBake=0 shadow=1 save=1$`
  - `^atlas:seed promote lot=\d+ household=\d+ why=save$`
  - `^atlas:seed regen match world=\S+ lots=[1-9]\d* hash=[0-9a-f]{16}$`
  - `^atlas:seed shadow lot=\d+ dist=\d+ members=[1-9] live=[01] created household=\d+ us=\d+$`
  - `^atlas:seed write save world=\S+ ticks=\d+ sims=[1-9]\d* lots=[1-9]\d* hash=[0-9a-f]{16} rc=0$`
- bundle-day-1124-rest-lanea-rerun2-1124.json (9 unchecked):
  - `^OK   ea fix VbOwnerDelay alias copy 0xA89696 -> 0xA89030: 1 call sites`
  - `^OK   ea fix: VbFreeDelay .docs/67 §44.: VB wrappers freed 2000 ms`
  - `^OK   ea fix: VbOwnerDelay .docs/67 §44\.1.: draw owners of 0xA85DF0 freed 2000 ms`
  - `^crash forensics: VB BAD`
  - `^crash forensics: VB guard .docs/67 §44. on: release ring 2048, owner delete ring 2048`
  - `^crash forensics: VB guard at AV`
  - `^diag: Bin add-ons: ApexRadiance\.asi \d+ KB v\d+\.\d+\.\d+\.\d+, d3d9\.dll 1\d{3} KB `
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
- bundle-day-1124-rest-rerun1-1124.json (8 unchecked):
  - `^OK   ea fix VbOwnerDelay alias copy 0xA89696 -> 0xA89030: 1 call sites`
  - `^OK   ea fix: VbFreeDelay .docs/67 §44.: VB wrappers freed 2000 ms`
  - `^OK   ea fix: VbOwnerDelay .docs/67 §44\.1.: draw owners of 0xA85DF0 freed 2000 ms`
  - `^crash forensics: VB BAD`
  - `^crash forensics: VB guard .docs/67 §44. on: release ring 2048, owner delete ring 2048`
  - `^crash forensics: VB guard at AV`
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
- atlas-lazyslide-pond-rerun1-1204.json (6 unchecked):
  - `Edge hold: sim 0x\w+ lot 0x\w+ household=1 `
  - `Fog cost: tile .* terrain \d+ ms, routing \d+ ms`
  - `Fog lot 0x[0-9a-fA-F]+: clear after \d+ ms`
  - `Fog tile -?\d+,-?\d+: stage terrain`
  - `P1 cost: lot 0x\w+ .*budget \d+ ms \(clouded\)`
  - `P1 cost: lot 0x\w+ decode [\d.]+ ms \(worker\)`
- kit-k1-smoke-1120.json, kit-k2-smoke-1121.json (4 unchecked in each):
  - `OK   mono jit \(docs/527\): Mode=2, .*code region 12288 KB \(CodeKB\), 8192 methods \(MaxMethods\)`
  - `^OK   mono jit core-mod match`
  - `^jit: refusals by reason \(.*; [1-9][0-9]* matched by the normalized hash$`
  - `matched by the token-normalized IL hash`
- atlas-8192-patches-rerun1-1127.json (3 unchecked):
  - `^w8192 Routing R7 0x0082A1D4: skipped \(ts3native\.ini \[EaCrashFixes\] PortalFlagRefs=1 owns `
  - `^w8192 Routing: 6 of 7 sites installed$`
  - `^w8192 counters: routing graph 256 x 256 chunks, rebuilt [1-9]\d* \(above 16383: 0\), fallback 0; `
- atlas-p0-load-p0fix-1127-m18.json, atlas-p0-load-p0fix-1127.json, atlas-p0-load-rerun3-1127.json (3 unchecked in each):
  - `^physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000$`
  - `^scene quadtree: root 2048 x \d+ x 2048 m, depth 6$`
  - `^scene quadtree: root 8192 x \d+ x 8192 m, depth 8$`
- atlas-p0-load-rerun1-1127.json (3 unchecked):
  - `^physics root: 4096 -> 8192 m at 0x00FEFBCC, read back 0x46000000$`
  - `^scene quadtree: root 4096 x \d+ x 4096 m, depth 7$`
  - `^scene quadtree: root 8192 x \d+ x 8192 m, depth 8$`
- atlas-knowncases-rerun3-1204.json (2 unchecked):
  - `^p1 in: shift: object list not readable `
  - `^p1 in: shift: page frame \(0, 0\), window \(-?[1-9]\d*, -?\d+\): \d+ objects moved \(0 rounded to the nearest float\)$`
- bundle-skipped-1124-m1124d.json (2 unchecked):
  - `^ea fix: VbFreeDelay: first draw owner 0x[0-9A-F]{8} delayed`
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
- cp2-lothook-edit-town-m1124b-rerun1-1124.json (2 unchecked):
  - `^ts3fixes: lothub: world load, world gen [3-9]\d*, .*subscribers 2$`
  - `^ts3fixes: lothub: world quit, .*subscribers 2$`
- gc-markhelpers-correct-1118.json (2 unchecked):
  - `^GC mark helpers off \(MarkHelpers=0\)$`
  - `^OK   GC mark helpers: MarkHelpers=2 \(threads 2\) MinSplit=64 g5Mode=1: 8 mark-bit sites lock bts, 2 lock or, overflow deferral 0xE4C390, 6 call sites \(0xE49FDF direct\)$`
- apex-lampdead-stress-1125-m1124e.json, apex-staleobj-stress-1125-m1124g.json (1 unchecked in each):
  - `^diag: Bin add-ons: ApexRadiance\.asi \d+ KB v\d+\.\d+\.\d+\.\d+, d3d9\.dll 1\d{3} KB `
- atlas-p0-load-rerun2-1127.json (1 unchecked):
  - `^scene quadtree: root 2048 x \d+ x 2048 m, depth 6$`
- atlas-rebase-p3-1126.json (1 unchecked):
  - `^OK   ea fix: PortalFlagRefs `
- atlas-seed-sims-1126.json (1 unchecked):
  - `^atlas:seed load world=\S+ key=[0-9a-f]{16} status=(missing|stale) pg=1 seed=[0-9a-f]{16} ticks=\d+ sims=[1-9]\d*$`
- atlas-seed2-p3p4-1127.json (1 unchecked):
  - `^atlas:seed looks bake done perSlot=3 sims=42 fail=0: `
- atlas-tile-pager-1126.json (1 unchecked):
  - `^atlas:oop-host atlas-oop plugin 5 loaded: protocol 4, `
- bar-service-smoke-1201.json, release-verify-v033-m1203.json (1 unchecked in each):
  - `^yieldrefuse: .*RunBehavior`
- bundle-day-1124-correct-m1124b-rerun1-1124.json, bundle-day-1124-correct-m1124b.json, bundle-day-1124-correct-rerun1-1124-m1124c.json, bundle-day-1124-correct.json, cp4b-correct-1123-rerun1-1124.json (1 unchecked in each):
  - `^m8 B-gain: [0-9]+\.[0-9]{3}% of lookups \(\d+ of ([2-9]\d{2}|[1-9]\d{3,})\)$`
- doorfast-shadow-ip-1129.json (1 unchecked):
  - `^ea fix: LotLevelPastEnd: `
- gc-markhelpers-time-1118.json (1 unchecked):
  - `^OK   GC mark helpers: MarkHelpers=2 \(threads 2\) MinSplit=64 g5Mode=1: 8 mark-bit sites lock bts, 2 lock or, overflow deferral 0xE4C390, 6 call sites \(0xE49FDF chained after SubTimers\)$`
- gc-markhelpers-verify-1118.json (1 unchecked):
  - `^GC mark helpers off \(MarkHelpers=0\)$`
- ilpatch-b87-1116b-rerun3-1116.json, ilpatch-b87-rerun2-1116-1116b.json, ilpatch-b87-rerun2-1116.json, ilpatch-b87-rerun3-1116c.json, ilpatch-b87-rerun4-1116c.json, ilpatch-b87-rerun5-1116c.json (1 unchecked in each):
  - `^il patch: b87-scavenger-sleep applied to Sims3.Gameplay.Opportunities.ScavengerOpportunity::OnAdded`
- jit-vslot-correct-1120-rerun2.json (1 unchecked):
  - `^modtime: world live: load / menu phase so far [0-9]+ samples over [0-9.]+ real s \([0-9.]+ s sim thread CPU\)$`
- mono-autshadow-worldindex-1115-mm.json, mono-autshadow-worldindex-1115.json (1 unchecked in each):
  - `autshadow cut29: WorldIndex=1 WorldIndexCheck=0`
- mono-autshadow-worldindex-timing-1115.json (1 unchecked):
  - `autshadow cut29: WorldIndex=1 WorldIndexCheck=1`
- offload-a-diag-1118.json (1 unchecked):
  - `^OK   job queue workers: JobManager_Init arg 1 -> 0x3 \(2 generic workers\)`
- offload-a-jobqueue-correct-1118.json, offload-a-jobqueue-time-1118.json (1 unchecked in each):
  - `^OK   lot stream: ready 0x[0-9A-F]+ `
- release-verify-rc1119-rest-m1124d2-ea-rerun1-1125.json (1 unchecked):
  - `^release: 0.36.303-eam1124b2 EA$`
- taskseam-manymods-1120.json (1 unchecked):
  - `^SKIP task seam \(ScriptHost_RunTask call sites\)|^SKIP task seam \(OneShot`
- unseen-rate-ab-1118.json (1 unchecked):
  - `^OK   anim split \(docs/22 §6.1\): anxReady \d+ \(pose sites on, .*time step on, .*locomotion pass (own|behind loco window)\)`
