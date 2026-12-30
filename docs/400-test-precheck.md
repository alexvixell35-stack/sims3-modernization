# 400 Test pre-check: `needs` (2026-12-10, built, not run in game)

Rodney 12-10: a game job that cannot test anything on its world must fail in minutes, not after a full hollow run. Cases of the night:
sweeps ran 0 lots (listed lots not clouded at the start, play had paged them in), bp-saveload had 0 deferrable homes
(`mark source=save lots=0 vacant=0`), SV careers needs world-builder data SV does not have, alarmcarry's lot paged in before the step.
`queue.ts --dry-run` only checks pins and regexes; it cannot see world facts.

## Job key `needs`

`"needs": ["wbData", "deferrableHomes>=1", "cloudableLots=0"]` (bare name = `>=1`; `>=n` or `=n`). Parsed at queue load (`--dry-run` too);
unknown name or bad form refuses the queue. Code: `tools/harness/precheck.ts` (`--self-check`), checkers below.

| need | offline (repo data) | in-game fact (first value seen decides) |
|---|---|---|
| `cloudableLots` | lots with any `would_born*` yes in `docs/data/clouded-world-scan-1206-levers.csv` for the job's world | `precheck: cloudableLots=N` (clouded-sweep.ts, before the first page-in); `clouded: born mark-written lots=N` |
| `npcHomes` | residential lots of the world in the scan (upper bound) | `precheck: npcHomes=N` |
| `wbData` | `docs/data/precheck-world-facts.json` `wbData.<world>.value` | `cloudedborn: mark replays world-builder data yes / none in world` (unknown is no fact) |
| `deferrableHomes` | - | `cloudedsaveload: mark source=save lots=N vacant=M` (N) |
| `listedLotsClouded` | - | `precheck: listedLotsClouded=N` (sweep with `onlyLots`, before listed lots that paged in join the sweep) |
| `targetLotClouded` | - | repro step key `"preNeed": "targetLotClouded"` on a `mustMatch` step: a miss is `FAIL: HOLLOW-PRE targetLotClouded: <mismatch>` instead of a clouding FAIL |

World of a job = the first token of its repro id in `suffixWorld` (sv, bp, ip, ap, ol, tb); no token = not decidable offline.
Entries in the facts file are [inferred] until a log line proves them (SV `wbData=false`: Rodney's 12-10 report, not read from a world file);
flip or delete the entry to change what the harness believes.

## Where it acts

1. Offline, three places: `preflight.ts` (WARN row `PRECHECK-FAIL <need> <world>: <fact>`, shown by `--dry-run`; a WARN, not a FAIL, so one hollow job
   does not refuse the whole queue), `queue.ts --dry-run` (the job's step list prints `needs ...: offline ...`), and `queue.ts` at the job start:
   the job is not launched, its row is `N/A: HOLLOW-PRE PRECHECK-FAIL ...` (not a FAIL, no `stopQueueOnFail` stop, chain moves on).
2. In-game: while a job with `needs` runs, every child output line and every new `ts3native.log` line (read every 3 s, from the last offset,
   reset when the game rewrites the log) goes through `PreGuard`. A violated need stops the child at once: `FAIL: HOLLOW-PRE <need>: got <n> (<source line>); child stopped`.
   Works for any job (`run.repro`, not only profile jobs).
3. Verdicts: `verdict.ts` -> HOLLOW with `pre: true`, RERUN, `needs agent: no`; `triage-pack.ts` -> class `hollow-pre`, no agent, ahead of every other class;
   `failStop` never stops the queue for it. An ordinary hollow line or FAIL is unchanged (self-checks have the mutation cases).

## Queues given `needs` (no existing require loosened)

- `clouded-worlds-sweeps-1208r` (5 jobs), `clouded-census-tb-1209` (`tb-clouded-sweep-1209`): `cloudableLots`.
- `clouded-saveload-source-1209` (sv/bp/rv): `deferrableHomes`.
- `wbData`: `careers-park-all-rerun-1209` (sv, bp), `careers-1208o-rerun1-1209` (bp-clouded-rhhh), `clouded-careers-rhhh-rerun1-1209` (sv/bp proxy, sv rhhh).
  With SV `wbData=false` the three SV jobs show `PRECHECK-FAIL` in `--dry-run` and run as N/A HOLLOW-PRE: by design.
- `clouded-alarmcarry-1209`, `-all-1209`, `-store-1209-ea`: `targetLotClouded` (repros `clouded-alarmcarry-sv` / `-st`, step `catchuppage` has `preNeed`).
- Not touched: the `clouded-static-sample-*` queues (their sweep already joins listed lots that paged in, so `listedLotsClouded` would abort a job
  that still tests re-cloud); add `needs: ["listedLotsClouded"]` there only if Rodney wants clouded page-in proven too.

## Limits [inferred]

- The first value seen decides (`shortcut`): a `mark` line written twice with growing values would abort too early; none known.
- `cloudableLots` offline never fails today (every world of the scan has >= 17 lots); it guards a typo or a future empty world.
- `preNeed` is only as exact as its `mustMatch`: it names the step's regex a world fact, so a page-in failing for another reason that still prints
  no `born=True` is also hollow-pre; the log of the job tells.
