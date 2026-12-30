# Handoff: feature/recloud-auto-tests-1212 (2026-12-12, agent stopped at the context cap)
Goal: game test for the in-play re-cloud trigger (`kCloudedRecloudAuto`, docs/416) on `merge/integration-1212d` 691b71c99.
State: research only. NO repro, NO queue, NO regexCases written; nothing run, nothing armed. This file is the whole branch diff.

## World and lots (verified offline from `Sunset Valley.world`: lot records 0x4D1A5589 position, 0xD063545B name)
`picker_play {}` takes the Alto family, home Villa Alto 0x6C11001BCDB06290 at (916,704). Positions are lot corners, so the edge distance differs by some 10 m.
The trigger needs more than 370 m from every household Sim and 390 m from the camera (docs/416 section 1).

| Lot | Hex id | Decimal id (agent `lot:<id>`, `reflect_call`) | x,z | m from home | Objects |
|---|---|---|---|---|---|
| Library | 0x6C11001CC6D05A30 | 7787005354294925872 | 956,1140 | 438 | 256 |
| Suburban park | 0x090800218A79BDF0 | 650770290212191728 | 1143,1150 | 500 | 28 |
| Rich guy beach | 0x0908001F397A8970 | 650770280263354736 | 475,924 | 493 | 8 |
| Overlook pond | 0x0908001D2809F2B0 | 650770271380828848 | 1571,1143 | 788 | 17 |

Do NOT use while the household is at home (inside 370 m, can never go out): hospital 299, pool 317, central park 330, art museum 237, hill pond 72. Ocean beach 374 is on the edge.
Visit order: library, suburban park, beach, library again, home. The library is the only large one, so the memory gain of the visited lots is mostly the library.

## Existing ops that cover the test
- Visit: `sim_visit_lot {sim, lot: "lot:<decimal>", autonomous: false}`; household log: `household_where {}`; `autonomy {sim: "household", enabled: false}` for the members who stay at home.
- Is this lot out: `reflect_call Ts3Fixes.Fixes.RcIsOut ["<decimal>"]`, result path "" equals true. The agent reads private statics and converts the string to ulong [inferred from ReflectHandlers.ConvertTo, not run]. Born lots after a reload need `CbIndex` >= 0 instead.
- Never poll a `recloud-*` op while the trigger should work: each one sets `sRtHarnessAt` and quiets the trigger for 120 s. `recloud-auto:*` is exempt; `recloud-status` is not, use it only after the last wait.
- Memory: `"memory": true` on the repro logs commit, private and largest free block after every step. Free address space (total) is only in the `diag: mem` line: bracket with `mem_mark {tag}`. Check the exact field names in the source before writing a regex.
- Lots live: `reflect_get` count of `sRcLots` plus `CloudedBornLeft`, subtracted from the lot total (`list_lots`).
- Wait guard: `until.progress` with `native_log` (repro.ts / repro-loop.ts `progressSignal`). `profile-world.ts` has no `progress`, so run these as plain repros.
- Day: `clock_hour {hour}` moves the clock with EA AddOneHour (Sunday 08:04 start).

## Log lines, from the format strings (use for regexCases)
- Out by the trigger: `ts3fixes: recloud-auto: lot=0x<16> out answer=...` (CloudedRecloudTrigger.cs:256). The handoff of integration-1212d wants `n=` added here; leave the text after `out ` open.
- Page-out: `ts3fixes: recloud out lot=0x<16> objects=<n> census=0x<8> same=...` (CloudedRecloud.cs:1829). Other lines quote this text inside `answer recloud: recloud out lot=`, so anchor with `^ts3fixes: recloud out`.
- Page-in with the identity check: `ts3fixes: recloud in lot=0x<16> census=equal|differs objects=a/b ... pose=equal|differs ...` (CloudedRecloud.cs:1999).
- Cost per page-out: `ts3fixes: recloud: sliced lot=0x<16> ticks=.. total-ms=.. busy-ms=.. max-tick-ms=.. max-slice-ms=..` (RecloudCore.cs:769). `max-tick-ms` is the longest sim-thread step, NOT a frame time.

## Jobs planned (2)
1. `recloud-auto-visits-sv` (trigger on, `recloudAuto: true`, `rewind: false`, estimate 35-45 min, not measured): new game, Play, set the day, marks, visits, return, wait until `RcIsOut` is true for each visited lot, save, reload, `recloud-status` differs 0. Second visit to the library gives `recloud in ... census=equal`.
2. `recloud-auto-visits-sv-ctl` (both switches off; needs a package variant or the harness switch, check that queue.ts reads the value back): same steps and the same waiting time, `RcIsOut` false for each visited lot, 0 `recloud-auto: start` lines.

PASS needs, per visited lot, an out line AFTER the household left it. An out line from before the visit does not count: the trigger also clouds the lots before the first visit, so check `RcIsOut` false while the Sim is on the lot, then true later.
HOLLOW (not PASS, not FAIL): the Sim never arrived (`household_where`), a lot never got 370 m of distance, or no trigger start.
Thrash limit, proposed: more than 5 `recloud in` lines for one lot is a FAIL. Four trips can each bring the lot into the preload ring once, plus one page-in at the save. Not checked against a run.

## Missing
- Count per lot over ALL lots: queue.ts counts lines per regex, so `logForbid` covers only the four fixed ids. A lot on the route that goes in and out is not seen. Options: `n=` in the trigger's out line (other agent, merge-integration-1212d), or a read-only runner step in repro.ts that groups the log lines by lot.
- Longest FRAME during an automatic page-out: no existing source in a plain repro; the log has no timestamps. `max-tick-ms` is the substitute; a real frame time needs a profile job (`recloud-trigger-hitch-1211`).
- NPC homes: `kCloudedRecloudHomes` did not exist at 691b71c99, so its name, log text and limits are unread. An occupied home more than 370 m from Villa Alto is not chosen either (candidate by distance only: 0x4522001BE6BBCA40 at 897,1232; whether anyone lives there is unknown; `list_lots {query: "residential"}` shows households).

## Next
1. Write a generator like `tools/harness/gen/recloud-trigger-1211.mjs` (same first four steps from `recloud-sv-move`), repros plus queue `integration-1212d-recloud-auto.json`; placeholder set integration-1212d, gateBranch merge/integration-1212d, not armed. The queue shape is in `recloud-trigger-c1-1211.json`.
2. Run the regexCases check at once; dry run and audit only without a hold.
Running processes: none. Worktree: .claude/worktrees/recloud-auto-tests-1212.

## Update (second agent, stopped at the context cap)
Written: 3 repros and queue `integration-1212d-recloud-auto.json`, from `tools/harness/gen/recloud-auto-visits-1212.mjs`. This replaces "Missing" and "Next" above.
- Checked: JSON, regexCases (by the generator). Dry run refuses only because the pins do not exist. NOT run: test-audit, selftest-all.
- Next: register the set (-on, -noauto, -homes), real pins, dry run, test-audit. Not proven in game: `@sim.LotCurrent.LotId`, RcIsOut with a string argument, `"queued":true` text.
- Distance stays 370 m. n-in limit 8 is provisional: set it after run 1. Follow-up: profile job for frame time.
