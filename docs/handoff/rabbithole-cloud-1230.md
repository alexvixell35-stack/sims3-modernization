# rabbithole-cloud-1230
## Fourteenth agent (2026-12-31): effects out of the count compare, set 1231d, NOT RUN
- 850114453c: `counts-snap` / `counts-diff` skip effects; `counts-diff` logs the missing and extra lines. 020ffd5995: `clock_hour` 2 again before the second page-out (on-repro only; the off-repro has no second one).
- Set `rabbithole-cloud-1231d-ea169` (built at 020ffd5995) replaces 1231c; queue repinned. Old set stays.
- `mustMatchRetryS` on status steps 5 and 10 left out: `queue.ts` refuses it on a repro step (not in `STEP_KEYS`, repro-loop.ts), though repro.ts would read it.
- [inferred] `clock_hour` 2 does nothing while the hour is still 2; past 2 it walks to the next night (up to 23 one-hour steps).
- Left: game run, gate, push.
## Thirteenth agent (2026-12-31): count compare fix, set 1231c, NOT RUN
- c3b1a53614: counts-diff leaves out Sims, carried and random objects (`RecloudCore.PlacedLines`); selftest case fails without the filter.
- Set `rabbithole-cloud-1231c-ea169` (commit c3b1a53614, full build, pair number 2) replaces 1231b; queue repinned. Build dir `game-copy/rabbithole-cloud-1231c-ea169`.
- `dialog_expect`: every load_world and load_save in both repros already has a fresh window; repros unchanged.
- Left: game run, gate, push.
## Twelfth agent (2026-12-31): set 1231b built and pinned, offline checks, NOT RUN
- Set `rabbithole-cloud-1231b-ea169` (commit 1c93c27646, lineage `rabbithole-cloud-ea169`) replaces 1231, which never prints `jigs=`. Queue `rabbithole-cloud-1231-ea` pins it.
- On-repro now also checks `rh-keep` on the City Hall lot id (`log_match` with `{{hex16:LOT}}`).
- Left: game run (another agent starts slots), gate, push. Reach warnings at steps 5 and 9 (no until-wait after picker_play) remain.
## Eleventh agent (2026-12-31): repro, control and queue written, NOT RUN
- Repros `rhcloud-cityhall-sv-1231` and `-off`; queue `tools/harness/queues/rabbithole-cloud-1231-ea.json`. Preflight ok, dry run rc 0 (4 reach warnings from steps copied from `recloud-rabbithole-sv`), test-audit at write no finding after the progress guard.
- Lot id: `list_lots` is decimal, `recloud:` parses hex; new `{{hex:NAME}}` in walk-target.ts fillVars.
- Set files were only in `game-copy/rabbithole-cloud-1231-ea169/`; copied (no overwrite) to the flat `game-copy/ts3*.rabbithole-cloud-1231-ea169` names preflight needs.
- [inferred] counts snapshot (static, CloudedRecloudTrigger.cs:750, never reset) survives `load_save`. `REFUSED counts, no snapshot` = it does not: compare with the snap line in the log.
- [inferred] City Hall at 02:00 has no Sim on it. A Sim in the lot vector would refuse first with "a Sim" and the control goes HOLLOW.
- Untracked scratch: none in the worktree; generator scripts are in /tmp. No gate, run or push. Resort and forced -7 not in this queue.

## Tenth agent (2026-12-31): game test design only, stopped at the context limit. No repro, no queue.
Existing reads are enough for points 1 and 4; no C# needed. Verified by reading unless marked.
- Object ids and count: `recloud-auto:counts-snap:<lot>` / `counts-diff:<lot>` (CloudedRecloudTrigger.cs RtCounts) compare id:class lines of one lot: PASS `objects=N/N classes=same lost=0`. Refuses while the lot is out, so an answer also proves it came back. Covers all content objects (superset of the kept ones). Snapshot is a static: [inferred] survives save + `load_save reload` in one process; `REFUSED counts, no snapshot` would show it does not. A real quit needs another read (ids are not written to the log).
- Lot id: repro.ts has `"keep": {"LOT": "0.id"}` and `{{LOT}}`. Get it with `list_lots {"query":"city hall"}`. That id is DECIMAL: counts-snap takes it, `recloud:` parses hex [inferred, check RcParseList], so force the page-out with `recloud-rhnpc` (picks its own lot) or confirm the format first. If rhnpc picks, its lot must be the counted one; a `keep` of the whole `recloud-rhstay` text does not give the id (keep has no regex: add `keepRe` in repro.ts if needed).
- Went out: log `recloud rh-keep lot=0x.. kept=[1-9]` (only a rabbit-hole lot writes it) and `recloud out lot=0x.. objects=[1-9]`; came back: `recloud in lot=0x.. census=equal`. No rh-keep = HOLLOW.
- Base: `recloud-rabbithole-sv` (steps 4-12 born game, 13 rhsnap, 18-22 rhnpc/poll/rhstay/rhdiff) and `-off` for the control (RabbitHoleCloud=0: assert `paged=False` / no `recloud out`). Sim inside: `recloud-rhstay inside=[1-9]`, household refusal via `recloud-rhplayer`.
- Retries: copy that repro's `until` + mustMatch on rhnpc/poll; retry on "(retry)", "in use", "interaction targets".
- Queue: header and pins from `queues/spawnclear-proof-merged1-1230-ea.json`, set `rabbithole-cloud-1231-ea169`, `releaseDefaults` true, read back `kCloudedRecloud`, `kCloudedKeepObjects`, born line `KeepObjects=1 RabbitHoleCloud=1` (off arm 0). Save name e.g. `RhCloud-1231-a` (grep that it is unused).
Point 2 (resort): missing read = "lots that hold a RabbitHole" (lot id, resort or not). `resort-out` (CloudedResortStaff.cs RsfResort) takes a resort without checking for one; `list_lots {"query":"resort"}` lists resorts and `lot_objects {"lot":..,"near":"@type:RabbitHole"}` may tell per lot (unread). rh-keep kept>=1 in the log proves it after the fact.
Point 3 (-7): no harness switch forces -7 (`saveguard-fail` refuses the page-in but is not -7). -7 = the born lot holds more than its kept ids (clouded.cpp ~2692). To force it: `buy_object` with `near` a point on the lot while it is out, then save (docs/1003 sec. 10/12: the save's retry loads beside it). Unread: whether buy_object works on a paged lot.
Also check docs/1003 sec. 5 (old queue) is replaced; gate paperwork (PLAN.md, fix-ledger, preconditions rows) not started. `cloudedcensus` / `recloud` selftests still not confirmed green.

## Ninth agent (2026-12-31)
- City Hall guard in `RkBegin` committed (03626096c7, docs/1003 sec. 14). Set `rabbithole-cloud-1231-ea169` registered (ts3fixes rebuilt, agent, asi and ini byte-identical to the 1230 set); it replaces 1230, lineage `rabbithole-cloud-ea169`. `swap-stack-audit --self-check` ok.
- Left: repro and queue ("Next" below), game test.
- `cloudedcensus` (rc=0, about 8 min) and `recloud` (rc=0, about 9 min, 253 of 253 mutations caught) are green on the City Hall guard source; the earlier rc=124 was only the 300 s limit.

## Eighth agent (2026-12-31): set built and registered, stopped at the context limit
- `rabbithole-cloud-1230-ea169` (built from 9d06fa32ca, pair 2 in asi and fixes; ts3agent carries no pair mark), lineage `rabbithole-cloud-ea169`, commit 86fb0e3977. Test ini has `RabbitHoleCloud=1`; shipped stays 0.
- Lane selftests from cloudedcensus on: all rc=0 except `cloudedcensus` and `recloud` (rc=124 at `timeout 300` in the mutant runs; recloud's checks passed: 63 and 430) and `visitorcount` (stale pin, fixed, green). Rerun those two alone without the 300 s limit.
- Open code task (coordinator, not started because the set was already registered): in `RkBegin` (CloudedRabbitHoleLive.cs) refuse the page-out for now, with the existing retry reason, while `CityHall.AwardJig` is set; add an rhcloud case with a mutant. Then rebuild ts3fixes and register a new set name.


## Seventh agent (2026-12-30): three open items settled (docs/1003 sec. 13), stopped at the context limit, NOTHING BUILT
Done: `FpoEnd` fix (0042668495), `bornreview` compile fix, pair number stays 2, `TokenPrune` and `RcPageSet` no change.
Left, in this order:
1. Rest of the lane-touching selftests (only bornensure .. cloudedcache ran, all green once bornreview was fixed): `grep -lE "CloudedRecloud|CloudedBorn|CloudedHbSail|CloudedRabbitHole|CloudedSaveGuard|CloudedFrozenPageOut|CloudedRhCloud" tools/selftest/*/run.ts`, each with `timeout 300`, in the background. Two lane changes had already broken pins nobody ran.
2. Build set `rabbithole-cloud-1230-ea169` from one head, `TS3_REF_DIR=game-copy/assemblies-ea169`, absolute `TS3_BUILD_DIR`: `node tools/setup/build-fixes.ts`, `node tools/harness/build-agent.ts`, native as in .github/workflows/build.yml line 62 (`/DTS3A_TABLE`; name must carry -ea169).
3. Ini: copy of `native/ts3native/ts3native.ini` made as the EA release-queue ini is, with `RabbitHoleCloud=1` (line 3275; shipped stays 0, needs KeepObjects=1).
4. `builds.ts add <file> --name ... --commit <sha> --lineage clouding-release` (branch in `--note`). Do NOT use `register` without `--no-repin`: it would move release queues onto this test set, whose head lacks the clouding-final fixes. A lane lineage (`rabbithole-cloud-ea169`) is the safer choice if main agrees.
5. Then repro and queue ("Next" below).

Branch `test/rabbithole-cloud-1230` from bb1c255654, worktree C:/ts3wt/rabbithole-cloud-1230 (game-copy is a junction). Stopped at the context limit. **No run-ready queue yet**: the 12-30 fix below needs a new ts3fixes package first.

## Facts
- Rerun `clouded-rabbithole-1211-rerun2-1213(-ea)`: archived in `tools/harness/queues/archive/`, pins int1212e, no result file and no result in PLAN.md or the docs. A time-limited log search gave no hit. Treat as never run [inferred].
- Worker fix c640e8e18c and deeds fix bc18123592 are in bb1c255654 [verified].
- Third fault, docs/1003 §8 [verified in the source]: `RcStale` always refused a rabbit-hole lot in the in-play trigger. Fixed in `CloudedRecloud.cs`, not compiled.
- Pins in use now: `clouding-final-prep2-1230-ea169` (native 0.36.379-rcm1230, commit 0d349b5f79). mods and native do not differ between that commit and bb1c255654, so its asi and agent can stay; ts3fixes must be rebuilt with the fix.

## Sixth agent (2026-12-30): kept objects at page-in and save, stopped at the context limit
docs/1003 sec. 12. Two destroy lists now spare kept objects. `rhcloud` (50 rules, 28 shape, 42/42 mutants), `saveguard` and `recloudtrigger` green, ts3fixes compiles. Nothing registered, no game run.
Open, in this order:
1. A page row whose -7 never clears (script sees more than native, or a placeholder in use) stays out at the save: `SgLastTry` (CloudedSaveGuard.cs:949) takes deferred lots only. Decide whether page rows get the last try too; read `SgRefuse`, `CslSaveRefuse` and what is written for such a lot first.
2. Proof in the game: after a save with the lot out, compare each kept id once in memory and once in the reloaded save.
3. Then build ts3fixes, agent and native as one set and make the queue ("Next" below).

## Fifth agent (2026-12-30): two keep sets done, stopped at the context limit
docs/1003 sec. 11. Ordinary rabbit hole lots never had two keep sets; the houseboat port did, and it goes out now (managed only, native unchanged). `rhcloud`, `hbsail`, `saveguard`, `recloudtrigger`, `keepkinds` green, rhcloud mutants all killed, ts3fixes compiles.
Open, not started, in this order:
1. `CbEnsureObjects` (CloudedBorn.cs:1421) and its callers: can it destroy a kept live object or make a second copy?
2. Save after the page-in: every kept object once in memory and once in the manifest (`SgManifestWrite`, CloudedSaveManifest.cs:60; EA's tail that destroys the twins, clouded.cpp keep gate 2).
3. Fourth agent's list items 1 (rest), 2 and 4. Its item 3 is answered.
4. For Rodney: the shipped ini has `RabbitHoleCloud=0`.

## Fourth agent (2026-12-30): save path half done, stopped at the context limit
Item 1 in part: docs/1003 sec. 10. One real fault fixed (`SgLoaded` counted a kept NPC that was gone as lost page content). `saveguard` 581/581, `rhcloud` 45 rules and 25 shape checks, `recloudtrigger` green; the mutant (line removed) fails both `saveguard` and `rhcloud`.
Still open, in this order:
1. Rest of the save path: twins of kept records at the page-in (CL 1674, 1738 and EA's tail), `SgManifestWrite` (CloudedSaveManifest.cs:60), a stuck page-in (`SgHold`, `SgLastTry` takes only deferred lots), `CbEnsureObjects` against the keep set, `TokenPrune.cs:42` (reads the out census).
2. Not read: pair number and interface match, `FpoEnd` (CloudedFrozenPageOut.cs:433), `RcPageSet`.
3. Not started: how often `PairRefused` (CloudedRecloud.cs:1808) hits; start at `RkPlan` (CloudedRecloudKeep.cs:50) and `KeepPlan`. Read whether `RkPlan` keeps a RabbitHole or IRoleGiver itself (comment at CloudedCore.cs:820): then a rabbit hole lot could have both sets often. Native count design only if it is common.
4. Not built or registered: ts3fixes, agent and native as one set. `node tools/setup/build-fixes.ts` has no help mode, any call builds.
Read narrow: this step cost about 100k tokens, mostly long lines in CloudedRecloud.cs and CloudedSaveGuard.cs.

## Third agent (2026-12-30): the five suspected faults are settled, docs/1003 sec. 9
Four real and fixed (drop list, two keep sets, NPCs inside, compare), one not real (script tasks). `rhcloud` green, 36/36 mutants killed; `recloudtrigger` green; ts3fixes compiles. Not done: package registration, `saveguard` and the full selftest run, queues, game run, push.
Still open: lots with both keep sets stay in whole until native adds its identity count to the fixed one; the "Not read at all" list below; first game run must show `recloud rh-keep` with `inside-npc` above 0 followed by `recloud out` and a page-in without -7.

## Reading step, second agent (2026-12-30): stopped at the context limit, NOTHING BUILT, no source changed
Paths: `CloudedRecloud.cs` = RC, `CloudedRabbitHoleLive.cs` = RH, `native/ts3native/clouded.cpp` = CL. Read these line ranges only; the whole files cost ~100k tokens.

Settled:
- Compare by id: the census `before` is taken before `RkBegin` (RC 1747-1749), so it holds the kept rabbit hole. `RcFinish` compares it with a full census again. The kept hole does not count as missing or as grown. [verified]
- Created twice at page-in: no. A live id gives `ClGateAct` = 2 (CL 1674, 1738-1739): the page record loads under a new id as a twin. [verified] EA's tail then destroys that twin without running the rabbit hole's Dispose. [inferred from the comments CL 1594-1597, not read]
- Double count of kept objects: no. `ClRhKeepArm` clears the lot's older identity (CL 1603), so `KeptOn` counts only the ids of this rabbit-hole set; `RkKept` comes from the trimmed vector. `left` (RC 2365-2370) subtracts two separate sets. [verified]
- `RkTrim` selftest: with the line in `RcStale` removed, `rhcloud` fails (23/24, exit 1); with it 24/24 and 39 rules pass. It is a text check of the source, not a run of the logic. [verified]

Suspected faults, read and decide in this order:
1. **Kept objects in the native-only drop list.** `RcNativeOnly(id, vector)` (RC 1965, body 1186) gets the trimmed vector. `rkKept` ids are taken out again at about RC 2045, the rabbit-hole set is not. If the body returns every lot id without a script that is not in the vector, script-less children in the keep set are destroyed with the drop. Check this before any game run.
2. **Both keep sets on one lot.** `RkRegister` sends only `rkKept.Count` (RC 1984). The page-in prefers that number over the identity count (CL 2689-2692), so the rabbit hole is left over and the page-in can answer -7. Reachable only when the rabbit hole is on the keep op's cloud list; else `RkPlan` refuses. [inferred] Possible fix: refuse the pair, or register the sum.
3. **Effects of the kept rabbit hole.** `KeepIds` is set from `s.RkKept` only (RC 2322). An effect of the live hole that starts or ends while the lot is out then reads as `differs` or `grew`, a false FAIL. `RcDropBorn` (RC 2364, body 2421) does not get the rabbit-hole ids either.
4. **Sims in the native lot vector.** If NPCs inside are in it, `RcObjectsRefusal` (RC 1126) refuses, or `left` is not 0, or the page-in answers -7 (before - kept > 0, CL 2692). Comments in `CbClearEnsure` name "vector Sims", so check it.
5. **Script-task refusal.** `RcTaskPre(id)` (RC 1752, body 246) gets no keep set, and `RcTaskRefusal` (RC 1946, body 197) gets one only for a houseboat. Not read: whether a rabbit hole has a task that refuses.

Not read at all: the pair number / interface match, the save path with a lot partly out, `FpoEnd` (CloudedFrozenPageOut.cs 433), `RcPageSet` for references from a kept to a paged object.

Still to do in this step: fixes for the above with a selftest each, the ts3fixes build and its builds.json row, selftests `recloudtrigger` and `saveguard`. The queue agent must not start before that.

## Next
1. Read what docs/1003 §8 lists as unread: `ClKeptOn` against `RkKept` in `RcDropEnd` (left counted twice?), `RcTaskPre` on a rabbit hole, the rest of `RcFinish` (compare by id), pair number check, the save path of a CL_KEEPS lot.
2. Build ts3fixes for EA 1.69, register it (branch, commit, lineage clouding-release).
3. Test ini: copy `game-copy/ts3native.ini.release-queues-1230-ea169` to a new name with `RabbitHoleCloud=1`.
4. Queue: base on the archived EA rerun2 (`sv-rh-auto`, `sv-rh-on`; `sv-rh-off` as baseline) with the header, pins and save rules of `spawnclear-proof-merged1-1230-ea.json`. Remove the int1212e version regex; use 0.36.379-rcm1230.
5. Still missing in the repros: a save to a NEW name with the lot out plus a clean reload; proof that the rabbit hole is usable (a Sim enters while the lot is out); HOLLOW with a reason when no lot went out or nobody was inside. `recloud-auto-rabbithole-sv` steps 9-12 are the base. Look at 3521030bf5 and 6198e613e9 (branch bugfix/until-verdict-1228, not contained here): they change the until rules of `recloud-rabbithole-sv`.
6. preflight, test-audit.ts, queue dry-run, then the lane gate.

## Added job: a resort with a rabbit hole (Rodney 2026-12-30, not started)
- World: Isla Paradiso, a resort that is not changed (or Sparkling Sands), its rabbit hole intact, `RabbitHoleCloud=1`.
- PASS: the resort goes out in part (`recloud rh-keep` and `recloud out` for that lot); rabbit hole and door jigs stay live; staff keep their hire records and roster; resort-owned objects come back by id; guests or tourists keep their room; a save under a new name reloads clean.
- HOLLOW with a reason when the resort never went out. Log the rule that refused it (`recloud refused lot=...` or the `recloud-auto` summary line).
- Read first as a base: repros `clouded-resort-ip`, `clouded-resort-own-ip`, `resortstaff-keep-ip` (tools/harness/repros.json) and `CloudedResortStaff.cs`. First check that the chosen resort really holds a `RabbitHole` object.
- Another read-only agent traces the resort code path; its findings go to the main agent and must be read before the build.

## Audit fixes of queue rabbithole-cloud-1231-ea (2026-12-31)
- Done, commit ac1ac0f0fa: lot id bound (`{{hex16:LOT}}`, new in walk-target.ts `fillVars`), `secondpass` wait before `clock_hour`, `a Sim` retried, `reload: true` added to `load_save` (it would have been refused in world), `dialog_expect` armed again before the reload (the agent caps a window at 900 s). `rh-keep` in the queue's `logRequire` is not bound to the lot (static regex, City Hall id not recorded).
- Next commit: `lost=N jigs=K` (`RecloudCore.LossText`), `jigs=0` required after the page-in, any number after the reload.
- Left: (3) build ts3fixes, register set rabbithole-cloud-1231b-ea169 (lineage rabbithole-cloud-ea169, `builds.ts add`, agent/asi/ini unchanged, pair number 2), pin the queue (without this the new `jigs=` mustMatch FAILs on the old package); (4) fix-ledger row for 03626096c7 (put the sha in the two "this commit" rows), docs/1003 sec. 3-5 (static review, pre-mortem, new queue), PLAN.md queue entry; then preflight, dry run, test-audit.ts, swap-stack-audit --self-check; delete probe-out/rabbithole-cloud-1230-*.

## 2026-12-31: second audit fixes (tests only)
- cf20ee2823: City Hall repro now saves with the lot out (ON); unique-lot check, dialog window, retries, timeouts (ON 200 min, OFF 170 min).
- 250ddfd6e2: recloud-auto patterns allow jigs=0; ledger shas.
- Queue stays on set rabbithole-cloud-1231b-ea169. NOT RUN, not pushed. selftest-all, mutants, gate not run.

## 2026-12-31: test-only fixes on 1308124723 (no build, set 1231d stays)
- recloudtrigger "test counts" check follows `RecloudCore.LossText` (fails with the call or Missing arguments swapped).
- City Hall ON repro: `dialog_expect` armed again before the night walk, `counts-snap` retaken after it (later diffs use it; the steps after moved by 2). ON and OFF: `until` on the steps 5 and 10 status.
- Open: `marks` (counter 6003, kept in AppDomain data, never cleared) carries from game 1, so step 10 does not prove game 2 is a born game, despite its note.
- Not run: game, gate, selftest-all. Not pushed.
- recloud selftest: stale anchor of mutant 4 ("counts: a visitor is counted") updated; repro-order-check, fixes-require self-check, preflight, queue dry-run, test-audit, recloudtrigger passed. recloud after the anchor fix: PASS, 254 of 254 mutants caught, wiring 50 of 50.
