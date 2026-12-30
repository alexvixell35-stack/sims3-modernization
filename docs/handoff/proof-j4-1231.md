# J4 proof: expansion worlds (2026-12-31)

Queue `tools/harness/queues/proof-j4-clouding-1231-ea.json`. NOT RUN. Pins clfinal1231d-ea169. New repros
`clouded-j4-horsejump-smoke` / `-ap`; the others are existing repros marked NOT RUN.

| job | switches | proof line(s) | est. min |
|---|---|---|---|
| j4-smoke | none (measurement) | findclass HorseJump n>0 | 8 |
| j4-destroygate | DestroyGate | native-defer ... src=ourdestroy | 12 |
| j4-spawngate | SpawnGate | spawngate check verify-clear / verify-block ok | 12 |
| j4-hbsail-ip | Houseboats, HbSail | mark units whole>0, plus the repro's hbsail steps | 15 |
| j4-special-ip | DiveSites, Beaches | special state kind=dive / beach | 15 |
| j4-tombs-egypt | Tombs, TombKeys, TombTreasure | tomb treasure replay | 18 |
| j4-timestatue-ol | TimeStatue, WorldTypes | born statue lots>0, pass served>0 | 15 |
| j4-horsejump-ap | HorseJump | jumps counted in game 1 and after page-in, roundtrip differs 0 | 12 |

Total about 107 min (estimate), above the 40 min target.

## Not proven by this queue
- kCloudedStoneCleanup (destroys objects): no two-stone save and no op makes a second stone. Next: a test-only op
  that clones the WeatherStone, save, reload, require `stonecleanup: destroyed`.
- kCloudedHbSailLive (needs `clouded-hbsail-live-*`, not queued).
- kCloudedTimePortal, Festivals, FutureReplays, NamedWarpTargets, ShellRecord, Spawners, Vacant, Ownables,
  KeepObjects, KeepGangways, KeepRoleSets, KeepVehicles: no job here requires a line of theirs. The plan's per-mark
  "rule-hit count" log line was not found in the base (only `mark world` / `mark blockers`).

## Open
- Line formats are read from code, not from a run.
- Tombs and time statue: "object there before, equal after" rests on the repro's own steps; no extra object census.
- Lots are born out at world load; no step enforces the 700 m camera distance.
- Horse jumps: equal jump count is not asserted (the dry run rejects a multi-line backreference). Compare the two
  `findclass HorseJump ... n=` values by hand.
- Check results: repro-wiring self-check ok, repro-order 0 unknown hits, fixes-require PASS. test-audit and dry run
  print 3 pending-ledger rows that are not from this branch.

## Steps 3 to 7 done (2026-12-31)

One commit each. Commit 3f7e753979 has a wrong subject ("hard rule-hit lines, handoff for the rest"): its rule-hit
requirements landed in bed838e4b2. History not rewritten.

Jobs now (about 91 min, estimate): j4-smoke 8, j4-sv-gates 18, j4-ip-water 20, j4-tombs-egypt 18,
j4-timestatue-ol 15, j4-horsejump-ap 12. The table above and its Open list on counts are old.

- Counts compared by the test: horse jumps, sarcophagi (game 1 vs after reload), time statues (game 1 vs page-in
  and reload; counts the statue objects, not the sculptures).
- A lot must be out before page-in: horse (held count differs from game 1), houseboat ports clouded>0, statue
  pagein lots>0, dive and beach lines with when=pagein. Tombs, spawngate, destroygate: no new assert.
- The page-in and count asserts are also in the existing repros (hbsail, egypt, timestatue), so other queues that
  use them get them. Same for dialog_expect 900 s and sameMaxS = maxS (same limit as before; it only satisfies
  test-audit's wait-progress rule, it is not a real stall guard).
- Checks: queue.ts self-check ok, fixes-require PASS, repro-order 0 unknown, test-audit no V lines (P pending-ledger
  and order rows left), dry run rc=0 with preflight FAIL on 4 lines the pinned clfinal1231d build does not have
  (keepobj, destroy-gate, divesites, beaches). selftest-all not run (no gate asked).

Next, exactly: build ts3fixes from this head, register `ts3fixes.package.proof-j4-1231`, repin `fixesPackage` in every
job (all pins are replaced by the final build set), dry run again, then selftest-all and gate-check.

Open, not hard requirements: vehicles, rolesets, gangways, namedwarp, festivals, futurereplays, ownables (which lot
holds such an object is world data, not readable from code); shell (penthouse, no Bridgeport job); vacation
pre-spawn (needs a spawner on a born vacation lot); horsejump linked (needs connected jumps). TimePortal:
`cloudedborn: time portal replay lot=0x.* portals=N` (CloudedTimePortal.cs:69), written at page-in of a born lot
whose portal lifts it; in Oasis Landing the j4 statue repro holds the fill after arrival, so the page-in is not
certain.

## Audit fixes (2026-12-31)

- Horse: unhold, fill wait, then roundtrip `differs 0 pending 0`; `horsejump linked` required, a `value_check` reads HOLLOW
  when no jumps connect.
- Agent replies do not reach ts3native.log (only `DiagLine` does), so the four `status left [1-9]` logRequires are gone;
  step `mustMatch` + `hollow` instead (IP and Egypt game 2, statue `hold`, new statue `state ... held [1-9]`).
- IP: hold before helm/sail, both sails and the mid-trip save run with the deck clouded, then unhold and fill. Not run.
- SV: fill wait + roundtrip after the destroygate probe. `dialog_expect` re-armed before block 2 / game 2.
- Added logRequire: `adventure keys lot=0x`, Egypt roundtrip equal/differs 0, `pass-delta snap`, IP `gangways=`
  (docs/370: 8 empty ports in IP).
- Read from the first run, not required (world data): `ownables=`, `vehicles=` rule lines, `festivals=` (SV).
- Estimate now about 101 min: j4-smoke 8, sv-gates 22, ip-water 20, tombs 18, timestatue 15 (timeout 120), horsejump 18.
- Dry run rc=0; preflight FAIL on the lines the pinned clfinal1231d build lacks (now also `gangways`), until the repin.

## Second fix round (2026-12-31): step 1 done, steps 2 and 3 left (context cap)

Done (55ea6904be): j4-horsejump-ap counts connected jumps with the new read-only op `CloudedBornCheck jumplinks`
(game 1, after the reload while held, after page-in), saves with lots held out and reloads, so kCloudedHorseJump
matters. About 17 min (estimate). Needs a new ts3fixes build. NOT verified: test-audit, dry run, regex cases,
queue-wiring-selftest, C# compile.

Left, step 2 (clouded-j4-ip-water; read from source, not edited):
- a. Use the existing pattern `recloud-unit-npc` + `until recloud-poll` matching "recloud unit out ..." (with hollow),
  under `hold`, before `HbSailCheck sail` (copy from the repro that already uses it; no port id is known to a queue,
  so not `recloud-unit:<port>`). Check first: the op takes the port lot with hull and gangway out unless the hull is
  kept (kCloudedHbSailLive, default ON, `bool sail` in CloudedRecloudUnit.cs RcUnitRun); confirm HbSailCheck sail
  still finds a live hull. Add logForbid `recloud unit (fail|FAIL)|recloud: FAIL ` so a failure does not read HOLLOW.
- b. second sail `trips=([2-9]|[1-9][0-9])`. c. dive/beach half first, or split the job. d. re-cloud before the
  `left [1-9]` assert (step 33). e. drop logRequire `gangways=[1-9]` (report only). f. raise timeoutMin (now 100).

Left, step 3: a. `pass-delta snap lots=[1-9]` to `cloudedworldtypes: arrival pass=[0-9]+ born=[1-9]` and say in the
job text it proves the hook ran, not the delta. b. Egypt step 17 as 2d. c. destroygate (steps 43-44): own
`pagein lot={{homeLot}} ... census=equal`. d. check in source that re-clouded lots come back after a reload
(Isla, Egypt), else the required roundtrip line reads FAIL without a fault.

## Third agent (2026-12-31): step A done, edits researched but NOT made (context cap)

A done at f488e633c8: `node tools/setup/build-fixes.ts` rc 0 (build/ts3fixes.package, not registered); queue dry run rc 0.
Preflight FAIL lines are only strings the pinned clfinal1231d build lacks (not re-checked against the new build).

Apply (queue = proof-j4 queue json; step numbers 0-based):
1. Queue j4-timestatue-ol: logRequire and both regexCases `pass-delta snap lots=[1-9]` (lines 297, 852, 916) to
   `cloudedworldtypes: arrival pass=[0-9]+ born=[1-9]` (format CloudedWorldTypes.cs:374, :411); job text: proves the hook ran, not the delta.
2. `clouded-j4-sv-gates`: after step 43 (repros.json lines 526223-526243) add a `log_match` step, `until` log_match
   (all path "" matches `census=equal`, everyS 2, maxS and sameMaxS 120), mustMatch `census=equal`, no hollow, match
   `cloudedborn: pagein lot={{homeLot}} why=dgprobe[^\r\n]*census=equal`. {{homeLot}} is `0x`+X16 (same as the log) and
   is filled in args/until/mustMatch. No unhold needed: hold only stops the background fill (CloudedBorn.cs:3056).
   Check the flushed page-in keeps why `dgprobe native-event` (CloudedBorn.cs:3100-3110, CloudedVenues.cs:505).
3. `clouded-special-egypt` (only this queue uses it): move step 17 (lines 214003-214014) to after step 19 (ends 214052).
4. B4: no change needed. The save pages re-clouded page rows in before EA writes, or writes a keep row
   (CloudedRecloud.cs:83-84, :3037-3043); after reload roundtrip lists them from the save snapshot or a list row
   (CloudedBorn.cs:3397-3408, :3466). Read in source, not run.
5. `clouded-j4-ip-water`:
   - `sail` still finds the hull after `recloud-unit-npc`: kCloudedHbSailLive (ON) keeps it (CloudedRecloudUnit.cs:149),
     HsDeckBorn is CbIndex of the houseboat lot (CloudedHbSail.cs:111).
   - Step 11: `hold left [0-9]+`, drop its hollow. Then insert the `recloud-unit-npc` step, copied from repros.json
     about lines 267726-267770 (until recloud-poll `recloud unit out ...`, hollow; add sameMaxS 150). Add logForbid
     `recloud unit (fail|FAIL)|recloud: FAIL ` with regexCases.
   - Step 17: `trips=([2-9]|[1-9][0-9])`, keep hollow. Only the re-clouded unit may have a born deck, so it rests on
     that hull being docked again after the first trip.
   - Step 33: move after step 35 (recloud).
   - Order: steps 0-4, then 29-49 (special half), then 5-28 (sail half), with a copy of step 30 (dialog_expect) before
     step 6. hbsail counters may already be above 0 from the special half (not checked whether they reset per world).
   - Queue: remove logRequire `gangways=[1-9]`, put it in the job's `report`; timeoutMin 100 to 120. Line ranges:
     `node probe-out/proof-j4-1231-loc.cjs <repro> <from> <to>` (untracked helper).
Then: test-audit, regex cases, dry run, queue-wiring-selftest (420 s).

## Fourth agent (2026-12-31): edits applied (head f8864616a7)

- 3059a176b5 (B1-B3), f8864616a7 (C). B4 needs no change. No game run, gate, push, selftest-all or package build.
- Checked: test-audit at write rc 0 (P lines only), 250 regex cases, repro count 2319 unchanged, queue dry run rc 0, queue-wiring-selftest --self-check rc 0.
- `gangways=[1-9]` is in the j4-ip-water note: the queue `report` key only takes /native counters.
- Open: the dry run prints preflight FAIL for keepobj, destroy-gate, divesites and beaches against the pinned clfinal1231d build (repin to the built package before a run). Not checked whether hbsail counters reset per world now that the special half runs first.

## Audit list applied (2026-12-31)
- Done: sv-gates home page-in proof also accepts "recloud in lot=" after the ourdestroy defer line; ip-water counter keeps, born waits, recloud-in, second unit re-cloud, hard fill waits; recloud-auto:off before every CloudedBornLeft wait; dialog_expect re-armed; queue logForbid (sv-gates, ip-water, egypt) and notes.
- Inferred: re-clouded home finishes in RecloudIn (CloudedRecloud.cs:2596); ~45 min ip-water estimate; native-defer line is capped at 50 per run.
- Lint cannot test a regex holding {{name}} against a real line: step 38 of ip-water has no regexCases.
- Check the dry run and test-audit (write, start) exit codes; no game run, gate or selftest-all.

## Second audit list applied (2026-12-31, on head 7e35de0410)
- sv-gates step 46 now requires the home's last `recloud out lot=` followed by `recloud in ... census=equal`.
- sv-gates: `native-defer ... src=ourdestroy` logRequire removed (line capped at 50 per run; step 44 proves the defer). This replaces the "after the ourdestroy defer line" wording above and the j4-destroygate evidence line.
- logForbid `recloud in lot=... census=differs` = 0 in sv-gates, ip-water, egypt (j4-tombs-egypt).
- ip-water step 41: `until` got `all` (` running=0$`). Without `all`, repro.ts cannot poll on mustMatch (untilAll calls `all.map`).
- No game run.
