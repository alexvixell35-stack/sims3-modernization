# quit-freeze-repro-1228: what triggers the world-quit freeze (not found)

State 2026-12-29 14:15 PHT: second A/B run done (section "Second A/B run" below): by the plan set before it, the fix is shown to stop the quit freeze. Not ready to hand over yet (list in that section). Older text is from before it.

Gate slot quitfreeze94 (base 4d036ac19, head 8bd81a3b99): selftest and build+queues PASS, only `docs` failed (design doc, PLAN.md, fix-ledger.jsonl untouched). This commit adds all three.
Left to do, nothing of it started:
1. Push the branch to `dev` (fast-forward); the gate checks that the head is on dev.
2. New slot quitfreeze95: copy of quitfreeze94.json with the new name and `sha`, same base.
3. After gate exit 0 and with a quiet machine: `arm70.sh quitfreeze95 quit-freeze-repro-1228 chain93-quitfreeze - quit-freeze-measure-ea.json`.

## Second A/B run 2026-12-29 (chain97-quitfreeze, queue quit-freeze-measure-ea-rerun2-1229, EA 1.69)

On arm: FAIL (one `recloud: FAIL refs-lost` line, see below; repro steps and burst rule passed). Off arm: PASS, failed as expected (2 burst frames of 5 s or more). Both arms 5/5 loads, 0 new script errors, machine check ok. Switch read-back (measured): on arm 4 of 4 reset lines have `skipped>=1`, no `why=off`; off arm 3 of 3 lines `skipped=0 ... why=off`.

Saves are this run's (measured): on arm wrote `Qfm1229a..e`, off arm `Qfm1228a..e`; each save passed the harness written check before its load, and the folder times (13:40 to 14:11 PHT) match the save steps.

| arm, quit | reset final (sims, skipped, ms) | burst (plans, ms) | quit frame |
|---|---|---|---|
| on 1 | 3, 3, 0 | none | < 4 s |
| on 2 | 1, 1, 0 | none | < 4 s |
| on 3 | 23, 23, 0 | none | < 4 s |
| on 4 | 5, 4, 16 | none | < 4 s |
| on 5 | no line | none | < 4 s |
| off 1 | 4, 0, 7657 | 1484, 5495 | 9.4 s |
| off 2 | no line | none | < 4 s |
| off 3 | 5, 0, 9641 | 2616, 6856 | 11.9 s |
| off 4 | 2, 0, 62 | none | < 4 s |
| off 5 | no line | none | 4.05 s (inferred to be the quit: between the save frame and the load frame) |

Quit frames are placed by log order (save end, reset line, hitch lines, world line): inferred.

### Pooled (chain93 off, rerun1, rerun2)
Quits with a frozen frame (over 4 s with reset and burst): on 0 of 10, off 7 of 15. Fisher p one-sided 0.013, two-sided 0.020. Counting the 4.05 s frame too (8 of 15): 0.006 and 0.008. The plan before this run (another 0 of 5 on with 2 or more off freezes) is met: shown.

Unproven: that the on arm held a Sim whose search would have been expensive (a skipped search costs nothing; the one Sim not skipped cost 16 ms); the five cycles of an arm are not independent; only EA 1.69, this save, the reload path (state 7); not the 63 s size; not Steam.

### Harm in the on arm
- Measured: 0 script errors, 5/5 loads. Households 55 on all 6 world lines, Sims 265, 265, 265, 264, 264, 271. Off arm: households 55, 55, 56, 56, 56, 56, Sims 265, 262, 265, 265, 258, 275.
- The first run's 57 households / 272 Sims did not come back. The count also rises with the fix off, so the extra household is read as normal game drift (inferred). Not named; unexplained.
- `recloud: FAIL refs-lost lot=0xF5900033BA9E8C60 lost=1 [...:Fountain.mSoundHandle]` (Marina Field), in live play after the third on-arm load. `quitsimreset` acts only in states 5 to 7, so it cannot have caused it (inferred). Open for the clouding lane: a fountain sound that EA restarts (false FAIL of our check) or a real loss; not checked.
- Can a skipped reset change a save? Not in the normal path. `QsrSkip` skips only in states 5 to 7 with no save running, no forced save name, no pending one-shot UI task and no upload (`HhAuditCore.cs`); the save is written before those states are requested (see "Saves after these states" in docs/12389), and in this run every `save: end` line comes before its quit's reset line (measured). The skipped Sim stays unplaced in a world that is thrown away. Left open: a mod that saves from a world-quit handler, or an unknown engine save during teardown (inferred, none seen).

### Before hand-over to the clouding release
1. Switch is still default OFF (`Instantiator.kQuitSimReset = false`); turning it on and listing it for the release is not done.
2. Not merged: branch needs a gate pass (quitfreeze94 failed only `docs`; new slot quitfreeze95) and the merger.
3. `quit-sim-reset-1228-rerun1-1228.json` (save-and-quit pair, state 6) not run per docs/12389; the travel job there failed on `savefail_ours` (not from this switch) and has no pass with the switch on.
4. Triage of the `refs-lost` line.
5. No Steam run (the 73.4 s case was Steam).

## A/B result 2026-12-29 (chain94-quitfreeze, queue quit-freeze-measure-ea-rerun1-1229, 59bd65b4a)

Verdict: the fix is supported, not proven. Both arms finished their 5 save+reload cycles, 0 new script errors, 5/5 loads each; the chain ended normally (`chain done`, exit 1 from the off arm). On arm PASS. Off arm FAIL row is the expected freeze plus a harness bug (below).

Switch read-back (measured): on arm `quitsimreset=on` after each load and `skipped>=1` on every reset line; off arm `quitsimreset=off` and `why=off` on every final.

| arm, quit | reset final (sims, skipped, ms) | burst (plans, ms) | quit frame |
|---|---|---|---|
| on 1 | 5, 5, 0 | none | < 4 s |
| on 2 | 1, 1, 0 | none | < 4 s |
| on 3 | 25, 24, 16 | none | < 4 s |
| on 4 | no line | none | < 4 s |
| on 5 | 1, 1, 0 | none | < 4 s |
| off 1 | 3, 0, 7688 | 1488, 5555 | 9.6 s |
| off 2 | 3, 0, 15953 | 2965, 11592 | 18.0 s |
| off 3 | 4, 0, 3843 | 1198, 2339 | 5.9 s |
| off 4 | 3, 0, 62 | none | < 4 s |
| off 5 | no line | none | < 4 s |

- Measured: resets, bursts, hitch lines. Inferred: which hitch line is the quit (between the save frame and the load frame); "< 4 s" = no hitch line there (HitchAttr.HitchMs 4000).
- Measured: on arm 32 Sim resets, 31 skipped, 16 ms in all; off arm 13 resets, 27.5 s. The one Sim not skipped (`why=tasks:1`, on 3) cost 16 ms; an expensive Sim on that path is not covered by this run.
- Limit: a skipped search costs nothing, so the on arm cannot show that it met an expensive Sim. Counting quit frames over 4 s, off 5 of 10 (chain93 and this run) against on 0 of 5: one-sided Fisher p about 0.08.
- Harm: none seen in script errors or loads. Households 56 after every load except on-arm load 5: 57 (56 at the poll after its save). Unexplained; a count going up is no loss. Sim positions and Sim count are not checked by this repro.
- Machine: other apps 5.6% (on) and 4.9% (off) of game CPUs; timing marked invalid, correctness only.

Harness bug fixed here: `expectedFail` (queue.ts) read the `logForbid` FAIL line "2 lines (want <= 0)" as the `expectFailSeen` proof missing, so the off arm was called HOLLOW although the freeze showed. It now matches only the logRequire miss ("want >=").

Next: `quit-freeze-measure-ea-rerun2-1229` (same jobs, about 40 min). Another 0 of 5 on with 2 or more off freezes gives p under 0.02.

## Measuring run 2026-12-29 (chain93-quitfreeze, build b7935c2a6)
Harness FAIL only: it wanted 5 `final` lines; a quit that resets no Sim logs none. All 5 save+reload cycles ran, 0 script errors, quitsimreset off.

| quit | quitsimreset final | sync burst | quit frame |
|---|---|---|---|
| 1 | sims=7 ms=20109 | 6381 plans 13101 ms | 21.9 s |
| 2 | no line | none | none seen |
| 3 | sims=6 ms=15421 | 3765 plans 10502 ms | 18.2 s |
| 4 | sims=1 ms=15 | none | none seen |
| 5 | no line | none | none seen (a 23.8 s frame after it is in the load, unattributed) |

Verified: the quit freeze is the teardown placement search (`Route_PlanFromPoint` burst, time in quitsimreset `ms`). The `ms` jumps in single steps (sims 2 to 4: +14.6 s; sims 5 to 7: +31 ms), so a few Sims with a failing search decide it, not the count. Full 63 s not reproduced; inferred: more plan cost per call under load (42860 ms for 3787 plans with compiles running, 13101 ms for 6381 here).
Not shown: that the fix removes it (no on arm yet). Next: `quit-freeze-measure-ea-rerun1-1229` (on arm first, then off arm; about 45 min).

## Freeze runs
- EA, released v0.3.7, `v037-plain-smoke-bp-ea` (Baseline-BP-Spring), worktree `dryrun-memo-sig-1228`, ts3native.log: `sync burst frame: t=156414953, 3787 plans 42860 ms`, 3695 of the plans in `Route_PlanFromPoint` under `RouteBackoffHook` (STATUS.md says 63 s frame).
- Same chain, `v037-plain-smoke-sv-ea`: `sync burst frame: t=160384062, 2392 plans 9066 ms`.
- Steam (Alienware, not on this machine): 73.4 s once, Bridgeport, 12635 plans (STATUS history); docs/12389: 2.0 to 73.7 s at equal settings. The quit-stall-1228 captures are not here.

## The run that did not freeze
`quit-sim-reset-ea-off` has the same save, `-disablestoryprogression`, 120 s ultra, save, reload as the EA smoke. No `sync burst frame` line; `quitsimreset: state=7 sims=1 skipped=0 ... why=off`. The ON arm had `sims=5`. So the number of Sims reset at teardown differed (1 vs 5) [observed]; that this or the placement search of one of them decides the freeze is [inferred].
Differences left (none shown to matter): fixes package (branch build vs released), StallWatch ini keys, machine load (the freeze run had compiles running).

## Safety queue result 2026-12-29 (chain98-quitfreeze, `quit-sim-reset-ea-safety-1229`, EA 1.69)

All 3 jobs ran; all FAIL.

| job | result | what happened |
|---|---|---|
| savequit-off-ea | harness fault | no `quitsimreset: state=6` line, so the skip path never ran. Save `QsrQuit1229Off` passed the written check (32.0 MB) before `quit_game` (measured); "PASS: quit to desktop, no crash line"; 0 script errors. |
| savequit-on-ea | harness fault | same, save `QsrQuit1229On` (32.0 MB). |
| travel-ea | FAIL `savefail_ours` 1 line | trip to France and back, save (33.3 MB), reload reached live mode; 0 script errors (measured). |

- Longest frame at the state-6 quits: not read (no `quit timeline` lines; log-lines hourly limit reached).
- `savefail_ours`: the line itself was not read, not attributed. `quitsimreset` never skips in states 9 to 13 and the job forbids such a skip (inferred: not the cause). The travel job of 12-28 failed on it too.
- Households 37 before the travel save, 25 after its reload (measured, ready and until lines). Not explained. Check in the rerun.
- The travel repro never ran `sim_census` although the queue note and docs/12389 said it did: "all Sims there once" is NOT measured. Fixed (3 census steps in repros.json).
- The forced state-6 reset was a Task added before the quit; it left no line. Now it runs from `World.OnWorldQuitEventHandler` and logs the state it saw (b1ef2d02c; package `ts3agent.package.quit-sim-reset-1229-ea169`, registered). That the callback fires in state 6 is inferred; the log line will show it.
- Save-and-quit saves: the save ends before the quit is requested (measured order here; decompiled: saves are synchronous and before state 6). The measuring runs cover reload (state 7), not desktop quit. The rerun's `savequit-load-ea` job loads the on arm's save.

Next: `quit-sim-reset-ea-safety-rerun1-1229` (4 jobs, about 50 min; dry-run ok, not started), on a quiet machine (selftest was at 10% CPU in two jobs). If travel fails on `savefail_ours` again: read the `savefail:` line, then run a travel arm with the switch off to attribute. `node tools/selftest-all.ts` was NOT run on b1ef2d02c and this commit (agent token limit).

Still missing before default ON in the clouding release: a state-6 result, a travel pass with census, the Steam proof (Alienware, bugfix/quit-sim-reset-1228 @db28910b3d), `kQuitSimReset = true` and release listing, gate pass and merge, triage of the `refs-lost` line.
- Selftest on f27dfc3d4 (measured): 643 PASS, 0 FAIL, 0 TIMEOUT. Next: gate `quit-sim-reset-ea-safety-rerun1-1229.json` (`--base` full sha of 4d036ac19, detach.ts by bare name), start with `_selftest-logs/arm70.sh`. Not gated, not started.
- quitfreeze99 dry run stopped on the load job: its save is written by the job before it. queue.ts now counts quit-cycle --save-name as written by the job and VOIDs a loader whose save was not written since the queue started; travel scratch save renamed to quit-sim-reset-travel-r1 (the old name was in the harness store). Dry run ok (measured).
- Next (agent stopped at its token limit, not gated): wait until the household-loss-1229 gate slot has exited, never two slot starters at once. Then config _selftest-logs/quitfreeze100.json = quitfreeze99.json with the new name and the current head sha (same base 4d036ac19), start slot-run.cjs through detach.ts by bare name without --child; gate exit 0 in slot-quitfreeze100.out, then arm70.sh quitfreeze100 quit-freeze-repro-1228 <new chain name> <household chain or -> quit-sim-reset-ea-safety-rerun1-1229.json. Household agent had waited on the file quitfreeze100.json; the coordinator told it to stop.
