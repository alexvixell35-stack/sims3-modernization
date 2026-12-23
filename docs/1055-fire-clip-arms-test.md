# 1055: fire-clip in-game proof (repro fire-clip-arms), v0.3.6 rc4 risk fixes

Status: test only, no mod change. Queue tools/harness/queues/v036-riskfixes-1220.json (job v036-fireclip-arms-steam, pins v036rc4b-steam167). Handoff: docs/handoff/riskfixes-1220.md.

Repro `fire-clip-arms` (tools/harness/repros.json): one load, 10 rounds alternating the fireclip + firecliphh runtime patch toggle off/on, in the smallest indoor room (2..10 tiles, hollow if larger or not full). Fire first lit with call:false, the room_full until-step waits for a full room, then start_room_fire doors:true call:true sends the fire department. Household stands by the mailbox. Proof: FireClipCheck counters (cases >= 1 and a handled case, errors 0), put-out status, list_sims deaths, sim_where stuck checks.

## Pre-mortem
- Room still hollow on the test save (no small room): the job reports hollow, not a pass.
- The 08:30 run read 7/8 tiles burning because the fire department was called with the first ignition; fixed by splitting the call.
- Burn sample covers the active Sim only; there is no burn event counter without a mod change.

## Static review
Only repros.json and the queue changed; no game code, no switch turned off. Selftest-all incremental 180 PASS, 0 FAIL on the clean tree.

## Rounds proof (fire-clip-rounds, 2026-12-20; branch bugfix/fireclip-react-proof-1220)

Status: test and repro only, no fix, no default change, NOT RUN in a game. fire-clip-arms (5 rounds per arm) cannot tell if the react half helps or hurts household Sims. Rodney decided the fix stays ON for household Sims and the stuck "Fire!!!" state gets fixed (bugfix/fireclip-stuck-1220 @f7204151f9, reported by its agent, counters 7980 flee, 7981 ring, 7982 stay [verified in its FireClip.cs]; not touched here). This test must prove that NEW build.

Parts:
- tools/harness/fire-watch.ts: local repro step `fire_watch` (reads only): per 2 s tick fires, fire positions, fireclip_* counters (on change), per household Sim in_world / selectable / ghost / interaction / routing / standing / x, z / `d` = flat distance to the nearest burning fire; every 3rd tick moodlets and queue.
- mods/ts3agent (this branch, test tool): `start_room_fire status` returns `fire_pos` (x, z, at most 24); `patches` returns fireclip_react_flee / ring / stay when the build has them. NOT COMPILED here; needs an agent build with the stuck-fix counters AND this change (agentSet in PIN).
- tools/harness/gen-fire-rounds.ts: writes repros `fire-clip-rounds` (rounds 1-20) and `fire-clip-rounds-2` (21-40, arms flipped) and the queue. 10 rounds per arm per job, ABBA (off,on,on,off / on,off,off,on). Per round: arm toggle, clear, smallest indoor room (2..10 tiles, pick fits) lit with call:false, until room_full (maxS 24, else the job FAILs hollow), roster tick, fire department called, fast speed, fire_watch up to 45 s, normal speed. Arms differ only in the patches toggle fireclip + firecliphh. `--check` selftests the generator.
- tools/harness/fire-round-report.ts `<job1>-repro.jsonl <job2>-repro.jsonl [--log ts3native.log]`; selftest: no args.
- Queue tools/harness/queues/v036-fireclip-rounds-1220.json: two jobs (own load each), profile minutes 33, timeoutMin 45 (25 was too short; about 60-85 s per round), scriptErrorsMax 0, switch read-back by the kFireClip / kFireClipHh settings-on lines, version read-back by the asi version line, regexCases for every regex, fixesRequire fireclip_errors<1 only.
- REPIN: `PIN.set` (asi / ini / ts3fixes) and `PIN.agentSet` (ts3agent) in gen-fire-rounds.ts, then `node tools/harness/gen-fire-rounds.ts`; also update `version` / `versionOk` / `versionBad`. Pinned to v036rc4b-steam167 until the build exists: on that pin the report says HOLLOW by design.

### Result rule (written before any run, revised 2026-12-20 for the stuck-fix build)
Reasons for the changes from the first draft: (1) the fix now splits react repairs into flee / ring / stay, so "acted" is flee + ring, not repaired (a stay is no repair). (2) "Fire!!!" while standing also shows in the off arm, so it is not stuck by itself; stuck needs the Sim within 4 m of a burning fire (4 m = lower bound of the fix's flee distance, FleeMin), measured by the new `d`. Standing in Fire!!! 4 m or more away is printed separately, not counted. (3) Without fire positions stuck cannot be measured: HOLLOW. Everything else is unchanged.
- Clean round: whole roster (Sims at the job's first start tick) alive and in_world at the `start` tick, room_full proven, >= 3 watch ticks. Only clean rounds enter arm numbers; a Sim lost earlier makes later rounds not clean (listed, not hidden). Death: ghost or not in_world; "dying began" = first tick with selectable false while in_world; cause = fire-like moodlets last seen (+ ts3native.log lines with --log).
- INSUFFICIENT: fewer than 15 clean rounds in an arm. Not a verdict; rerun.
- HOLLOW: no tick carries a Sim distance; or flee + ring rose in fewer than 3 clean on rounds; or off rounds never showed react_would > 0 (case never arose).
- RemoveFire half: acted = clip_room + clip_any + near_walks + normal_place + snaps > 0 over on rounds; 0 = "RemoveFire UNTESTED", never a pass. Flag "stay not rare" when stay > flee + ring over on rounds.
- WORSE: more deaths in on than off (any on-only death), or on mean stuck s per round > 1.2 x off + 2, or median fire-out time on > off + 4 s.
- HELPS: not WORSE and (mean stuck s on <= 0.75 x off and >= 4 s lower, or median fire-out >= 4 s faster with p90 not worse, or fewer deaths). Else NOT WORSE (no benefit seen).
- Stuck second: tick with interaction Fire!!!, standing, not routing, d < 4 m, times the real tick gap. Also printed per arm: Fire!!! after fires out, Fire!!! standing >= 4 m, moving ticks, stuck s total/mean/median/p90/max, time-to-out median/mean/p90/capped, flee/ring/stay. No significance claim; humans judge.

### Known limits
- Per-Sim repairs are not counted by the fix (global counters). A counter delta goes to a Sim only when exactly one household Sim was in Fire!!! or routing at that tick, else "shared". Exact per-Sim counts need a diagnostic counter in FireClip.cs (fix package change, Rodney's call; none added).
- "Non-brave Sim ends >= min m from the fire and is out of Fire!!! for 2 samples" (the fix agent's expectation) is not an automatic check: brave / firefighter traits are not read. Humans read the per-Sim ticks.
- Dead Sims cannot be revived in a job; two jobs = two loads limit the bias. 2 s ticks are the resolution floor.

- Counter meaning (fix agent, bugfix/fireclip-stuck-1220 @b97524cd61, reported, not verified here): flee also counts flees over EA's own successful plan, so flee + ring > 0 does not prove a stuck Sim was repaired; stay now means no flee place and EA's plan left as is (expect stay > 0 only when no safe place exists). The HOLLOW and "stay not rare" rules are unchanged; read stuck seconds, not the counters, for benefit.

### Pre-mortem
- sim_where on a dying Sim errors: row has err, gone only with ghost / not in_world.
- room_full until hollows in a later round: job FAILs hollow, rerun, not a result.
- Fast speed stretches Sim time per tick; both arms the same.
- Window 33 min ends before round 20 at the slowest pace: report lists the missing rounds, INSUFFICIENT.
- Fire y vs x,z: distance is flat (x, z); a fire on another floor reads near. Same room, one floor in this repro.

### Static review
tools/harness (fire-watch, fire-round-report, gen-fire-rounds, profile-world and reach-check wiring, repros.json additions, one queue), ts3agent read-only fields, docs. No mod behaviour, switch or default changed; the one game write is the existing patches arm toggle, restored to ON in cleanup.
