# far-testfix-1212

Branch `bugfix/far-testfix-1212`, base dev `merge/integration-1212d` @a51a05941. Implements the fixes of
`docs/handoff/far-test-review-1212.md` (branch `docs/far-test-review-1212`). No game job was run. Not merged with the newer
`merge/integration-1212d` 713743ecc: the far-Sim merge does that.

## Done (one commit per item)

| Item | Commit | What |
|---|---|---|
| E1 | b0b14fb5d | merge of `feature/festival-repro-1212` @85929ace7 (`live_census`, `live_tour`, `festival_read`) |
| S1 | 39f304ad3 | go-live distance bounds 250 m (cloud job) and 450 m (far-only job) |
| S2 | 3c718cb71 | cloud job runs the release switch set (`unloaddesimfarblock` off, `at-home=False`) |
| S3 | 3cc233203 | ledger mark after each `farnpc` |
| S4 | 4a5c2dedb | second take is hard, `held` 2 or more before `level-arm` |
| S5 | f3edf47ce | `farnpc` prefers NPCs with a career (FarTake.cs, unloaddesim selftest) |
| S6 | 9a64e11ce | far-only job forces go-far at ultra and checks the park |
| S7 | 9deb73bb1 | ledger check is hollow without a `bodies` count; agent pinned from this tree |
| D1 | b6289f1b7 | control job requires the line the off arm writes |
| D2 | 65eea6d98 | control's last check passes when the loss shows |
| F1 | def2006cf | three takes in the clouded far-search job |
| F2 | be1b797b0 | `bp-far-search` requires both check lines |
| E2 | ccb4e66a4 | far switch set read back; `eventcrowd` on in `ev-on` |
| L1 | f781c29e0 | the tour starts on Monday 9:00 in every arm |
| - | 22ee91c5a | four regexCases no step of `far-smoke-cloud-bp` uses removed |
| - | 252a87445 | selftest classes for festival-read, live-tour, burnttilefloor |
| - | 4c2180eb5 | realism table row for `live_census` (E1 brought the command without it) |

Agent package `game-copy/ts3agent.package.far-testfix-1212-ea169` (built 12-12 21:40 against the EA 1.69 assemblies, after the last
agent source change b0b14fb5d; registered in docs/data/builds.json). Pinned in `docs/handoff/far-smoke-1212.queue-draft.json`.

## Selftest (`node tools/selftest-all.ts`)

One FAIL came from this branch and is fixed: `tools/harness/realism.ts --self-check` (`live_census` had no row; the base passes;
fixed in 4c2180eb5).

Six FAILs are not from this branch. Each was run alone on a worktree of a51a05941 and on this branch, same message on both [proven]:

| Test | Message | Cause |
|---|---|---|
| `tools/builds.ts --self-check` | 3 current set builds without a lineage (`*recloud-trigger-1211*`) | builds.json of the base |
| `tools/harness/interaction-sweep-report.ts --self-check` | repros.json: entries after the `sweep-*` block | repros.json of the base |
| `tools/swap-stack-audit.ts --self-check` | 3 new swaps not in the table (FarSimSearch.cs, Liveness.cs), 1 stale row (BurntTileHook.LocHook) | table not recomputed on the base (docs/242) |
| `tools/selftest/cloudedsliced/run.ts` | `FAIL CbPageIn success branch: SpiCancel(id)` | source pin of the base |
| `tools/hook-sites.ts --check` | output is byte-equal on base and branch | base; which row fails was not read |
| `tools/offload-override-scan.ts --self-check` | ENOENT `game-copy/analysis/callgraph/index.json` | this laptop: the file is not in game-copy (base worktree: ENOENT on `game-copy/assemblies/ScriptCore.dll`, it had no game-copy link) |

Also from the base: `UNLISTED tools/harness/gen/recloud-auto-visits-1212.mjs` (no self-check, no NO_SELF_CHECK entry).

## Dry runs (`TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts <file> --dry-run`, 12-13)

Every queue parses (the queue-level regexCases are tested at parse, and every logRequire / logForbid key of every job has a case)
and is then refused by the preflight for missing pins only, as expected until the 1212d build set exists:

| Queue | Preflight problems | Other than a missing pin |
|---|---|---|
| `docs/handoff/far-smoke-1212.queue-draft.json` | 6 | none (`PIN-TBD` asi / ini / ts3fixes) |
| `tools/harness/queues/desim-return-1212.json` | 16 | none (`*.integration-1212d` files are not on this laptop) |
| `tools/harness/queues/far-search-1212.json` | 8 | none (same) |
| `tools/harness/queues/event-crowds-1212.json` | 6 | none (`PLACEHOLDER-1212d`) |
| `tools/harness/queues/liveness-visible-1212.json` | 10 | none |
| `tools/harness/queues/liveness-visible-1212-more.json` | 34 | none |
| `tools/harness/queues/liveness-visible-1212-smoke.json` | 1 | none |
| `tools/harness/queues/liveness-release-gate-1212.json` (not changed by this lane) | 54 | 4 jobs: repro `world-liveness-sv` is not in repros.json (draft from bdee336aa) |

Regexes of this lane read against the line they must match [code]: go-live (FarSimT4.cs:139), far state (FarTake.cs:340-346),
`desimreturn: state on=` (DesimReturn.cs:201, written with DiagLine), `farsimsearch check:` with ` (find)` / ` (control)`
(FarSimSearch.cs:288-290, 318, 344), `eventcrowd: lot=` (EventCrowd.cs:131-134), `far surface v2 on` (FarSurface.cs:284),
`settings on:` (UserDiag.cs:97).

## Left
- Pins: asi, ini and ts3fixes of 1212d in all queues above (placeholders now); then the dry runs must be green.
- `liveness-release-gate-1212.json`: repro `world-liveness-sv` does not exist (4 SV jobs); use `world-liveness-visible-sv` or drop them.
- The six base FAILs above belong to the far-Sim merge (`builds.ts backfill`, `swap-stack-audit.ts --recompute` and review, sweep block order, cloudedsliced pin, hook-sites).
- Review points not in this lane: 1.8 (small points), 1.9 (missing repros: `bugfix/far-newrepros-1212`), 2.3, 2.4.
- No job has run: S6 "parked at ultra in 90 s" and the `reason=2` of a recloud take stay [inferred].

## Next commands
```
git fetch dev bugfix/far-testfix-1212
node tools/selftest-all.ts
TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts docs/handoff/far-smoke-1212.queue-draft.json --dry-run
```
