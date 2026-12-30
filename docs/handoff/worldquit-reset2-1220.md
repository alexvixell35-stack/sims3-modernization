# Handoff: worldquit-reset2-1220 (2026-12-20)

## Fourth agent (2026-12-20, lenovo triage of reset2 09:25)
- Verdict HOLLOW (repro): `festival-state: ... season=5 target=2 kick=1 venue=ConstructionFestival window=0 ... hour=0.01`. The 0:00 jump crossed into day 1: the marker still held the day-0 Construction set and EA now targets the season (kick pending until vanilla 3:00), so the window=0 kick=0 gate failed in 20 s.
- Fix on bugfix/worldquit-reset3-1220: test_env hour 23 (day 0, past the 8-23 window close, target = Construction = marker season, no kick). Rerun queue tools/harness/queues/clouding-worldquit-reset-rerun3-1220.json, builds reused, dry run 0.
- Unproven: a festival notice alarm made overdue by the 15-hour jump; the recloud-poll gate reports it as hollow. Midnight comes ~1 real minute after Play at normal speed: the hand runs on the first frames, so it lands before.

## Third agent (2026-12-20)
- aa5448f60 (test_env Live;Map in gameplay-preconditions.csv) reverted: shared checks are not relaxed. The repro now pauses right after picker_play, jumps the clock (test_env hour 0) in live mode, gates on festival-state window=0 kick=0, then runs at normal speed for the hand. Frames between live and the pause could still hand at 8:00; the recloud-poll gate reports that as hollow. realism --self-check ok, fix-repro-check ok, dry run exit 0.

Branch bugfix/worldquit-reset2-1220 (from dev/bugfix/lotlimit-takeout-1220 @1a0828d4e), worktree C:\ts3wt\worldquit-reset2-1220 (has a game-copy junction: unlink it before any worktree removal).

## Verdict run 1 (clouding-worldquit-reset-1220, job worldquit-reset): hollow repro
- `recloud-poll`: "recloud: recloud refused lot=0x7D6F001A00D62480: festival window (markers=1 sub=kEP8_Festival)"; refused 6274 0->1, done 6273 0, handed 6272 1.
- Clock at the hand: Sunday 08:00 (new game start), inside the festival window (default 8-23, 1 h lead). The refusal is final in EvrStep (a==1), so no in-world retry exists.

## Done (committed)
- repros.json clouding-worldquit-reset-sv: `test_env {hour:0}` in the family picker (before the hand at live), `festival-state:any` gate (window=0 kick=0, hollow otherwise), recloud-poll now an until gate `^recloud: running recloud:0x...` (hollow when refused/ended). regexCases added and tested. fix-repro-check ok.
- Queue tools/harness/queues/clouding-worldquit-reset2-1220.json (gateBranch bugfix/lotlimit-takeout-1220, builds reused), dry run exit 0. fix-ledger row.

## Not done (context cap)
- selftest-all, gate-check, push (verify ls-remote), chain start (`TS3_PROPAGATE=0 node tools/harness/chain.ts start worldquit-reset2-1220 --after <tail> <full queue path>` from this worktree), autoshare (copy C:/ts3wt/_selftest-logs/chain-autoshare-gap2r4.ts to a unique folder), rc4-ea-handoff.md top line, PR #3 post.
- Overlap: bugfix/wqdiag-hook-1220 (queue clouding-worldquit-rerun1-1220) is the first-load fall-to-menu diag, not this reset test: no duplication.

## Unproven
- test_env/AddOneHour in the family picker (no live-mode gate on test_env, but never used before Play); if it throws, move the jump after Play with the speed paused.
- A pending festival notice (FestivalTNS) also refuses; festival-state does not show it; the new recloud-poll gate reports it as hollow.

## Finish status (2026-12-20 PM, second agent)
- Gate with --base 75a37317a is the wrong base (79 commits, inherited mods/ files raise a builds.json FAIL): use `--base 1a0828d4e` (real parent) for selftest-all and gate-check.
- The "1 fail" in the selftest stamp was `tools/harness/realism.ts --self-check`: `clouding-worldquit-reset-sv: step 3 test_env in Map (valid: Live)`. Fixed in aa5448f60 (gameplay-preconditions.csv test_env states Live;Map; realism self-check ok). Unproven in game: if the agent refuses test_env in the picker, move the jump after picker_play with speed paused, and move the festival-state gate step with it.
- Keepkinds timeout fix cherry-picked (e11115522 from d3621bac8, touches only tools/selftest/keepkinds/run.ts). Other timeouts seen under load alone: cloudedhouseboats, cloudedidentity, pr-preflight (passed alone on rerun).
- Still to do, in order: wait for the heavy-turn lock (C:\ts3wt\_selftest-logs\heavy-turn.lock, create with openSync 'wx', lane+pid, unlink after the gate), `node tools/selftest-all.ts --base 1a0828d4e` (own process killed mid-run, no valid stamp for this tip), `gate-check --branch bugfix/worldquit-reset2-1220 --base 1a0828d4e` with timeout 5400 and output to a log, confirm probe-out/gate/bugfix__worldquit-reset2-1220.json has the tip sha, push (token helper), chain start --after <tail>, autoshare (copy chain-autoshare-gap2r4.ts to a unique folder, pass the real chain pid from the chain json, check alive and no post), rc4-ea-handoff.md top line, PR #3 note.
