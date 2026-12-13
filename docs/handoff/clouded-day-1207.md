# Handoff: clouded day 2026-12-07 (PHT)

State at about 14:30 PHT. The 7-day AI usage is at 96%, over the 95% cap (`ai-pause-pct` = 95 in each worktree). The usage resets Thu 12-10 at 14:00 PHT. Nothing is running: the game is idle, every queue and chain is stopped, and no agent is live.

**Open decision for Rodney:**
- keep everything paused until the reset, or
- run the ready game queues without agents (the memory rule `non-AI-tests-past-cap`). That needs `ai-pause-pct` raised in those worktrees. Triage of any failure still waits for the reset.

## Status by world
- **OL:** green on the round trip, 28/28 (clouded-ol-rerun1-1207).
- **BP:** 48/50. The 2 tree lots differ because of **EA's tree merge at save** (verified path).
  - EA builds the lot imposter: `0xACB8A0` → `0xC6DE80` → `0x95EC10`.
  - It groups the lot's trees by model key and the +0x18 value of component `0x11ECF08`, keeps member 0, and destroys the rest (`0xACE060` → `0xC70150` → DestroyById). It happens with no mods of ours (arm C).
  - Census rule built: a tree is left out only if EA's merge removed it and its kept twin is alive (`left-out via=treededupe`).
  - **Not run yet.** Open question: whether the kept and removed trees share a position. If not, it is an EA bug that deletes a visible tree, and we fix it (rule fix-ea-bugs-too).
- **SV:** spawn gate proven in game:
  - clear `cleared=1 oneshot=1 native-drop=2`;
  - block `blocked-delta=2`;
  - household exemption holds.
  
  The pre-create block leaves nothing (`world-delta=0`). Rerun4 is ready, with all known causes fixed.
- **The other 11 worlds:** d4 rerun1 (19 jobs) is held. It needs a merge round first.

## Ready queues (not run)

| Queue | Worktree | Branch @ commit | Purpose |
|---|---|---|---|
| clouded-spawngate-repro-rerun4-1207.json | recloud-sliced-1207 | bugfix/recloud-sliced-1207 @73c702443 | spawn gate full repro + The Campus sliced re-cloud |
| clouded-bp-treededupe-1207.json | bp-tree-drop-who-1207 | bugfix/bp-tree-drop-who-1207 @87bc3ed99 | arm A: merge lines with positions; arm B: BP 50/50 |
| clouded-pagein-cost-1207.json (resume `--from pagein-cost-ol-1207`) | pagein-cost-1207 | bugfix/pagein-cost-1207 @8c24f38e7 | M0 page-in cost, The Campus |

The SV M0 job FAILed its own step (`reflect_call until atLeast 2 … 1`; `recloud-in asked 0`). It's not triaged yet. It's likely the same special-due or move-in cases that rerun4 fixed on the gate branch (inferred), and M0 is based on 096ef38a9, without those fixes.

## Measured today (M0, SV, verified)
- Native page-in is about 0.55-0.8 ms per object.
- Central Park (694 objects): `load-us=761109`, made of `begin` (script read) 320 ms plus `create` 434 ms, in **one call**. 160 objects took 257 ms; 55 took 31 ms.
- The ts3fixes `pagein-cost` line did not fire (the job failed first).
- Conclusion: the 5 s edge wait has enough total time, but without native slicing (docs/384 stage P2, a port of build A) the 761 ms is a single frame. P2 is required for big lots.

## Decisions today (in memory)
- Spawn gate: clear and block insects, gems and the class B messes; no spawns until page-in (`clouded-spawns-gate`).
- Every lot size clouds; big lots get a sliced path, never a cap (`cloud-all-lot-sizes`).
- Sliced page-in in the travel window: ETA-paced, with a preload ring (`sliced-pagein-travel-window`). Design: docs/384.
- Household early arrival: **accept the delay**, edge wait at most 5 s with the game running. A narrow household exception (`household-edge-wait-accept-delay`).
- A crash during Rodney's hardware change is a flake, but compare its signature with any later crash (`rodney-hardware-touch-flake`). The 08:41 crash turned out to be ours.
- Removing mods to narrow a cause counts as bisecting: use RE and logs (`static-before-bisect`).

## Fixed today (branches on dev, **none merged into master yet**)
- **bugfix/clouded-native-guard-1207 @a2d23a515:** all 160 `CloudedNative` calls go through `CbLive` wrappers. This fixes the Born=0 crash (EIP 0). Native stubs are a follow-up (§113).
- **feature/spawngate-repro-1207 @302dcfbab:**
  - the union spawner query;
  - `tuningPinMiss` (queue.ts refuses a pin whose switches the queue needs are off).
- **bugfix/recloud-dropborn-fx-1207 @4293797cc:** owner-less effects from a festival teardown are dropped the EA way.
- **bugfix/recloud-sliced-1207 @73c702443:**
  - sliced re-cloud drop (10 ms slices, flushed on page-in, save or quit, §114);
  - objdiff rows on re-cloud;
  - the `spawnblock` lot pick;
  - rewind exe staleness check (§115);
  - drop-flush settle (1 s);
  - seed skips special-due lots;
  - pre-create spawn block (§116);
  - `in-why` printed first;
  - `held` step;
  - MoonDial and AlchemyStation effect restarts (§117).
- **bugfix/bp-tree-watch-1207 @38d5206b2:** the tree watch, arm C without our mods, preflight allowing `asi:"none"`.
- **bugfix/bp-tree-drop-who-1207 @87bc3ed99:** TreeDropDiag v2/v3, the merge census rule (§117 on that branch; renumbered to docs/370 §120 at the clouded-1207 merge, its §112/§116 became §118/§119), docs/04 F21.
- **bugfix/pagein-cost-1207 @8c24f38e7:** M0 timers and `tools/harness/pagein-cost.ts`.
- **bugfix/reap-watchers-flake-1207 @92a96c5d0:** the reap-watchers self-check matches only its own marker.
- **bugfix/cleanup-rules-1207 @239bd0656:**
  - temp gate 2 h;
  - pushed worktrees count as done;
  - gamecopy rules;
  - publish-public.ts cleans its temp dir;
  - `windowsHide` in player-baseline.ts.
  
  Selftest-all wasn't green as a whole: 1 lint FAIL, fixed afterwards.
- **Earlier today:** bugfix/selftest-flakes-1207 @19a75a976, bugfix/ol-leftovers-1207, bugfix/ol-fxjig-1207, bugfix/clouded-fx-jig-rules-1207.

## Next, in order (after the reset or on Rodney's go)
1. Run spawngate rerun4, treededupe, and the M0 OL resume. Read them with triage-diff.ts first.
2. Treededupe arm A: check the kept and removed positions. If they differ, design the EA bug fix.
3. **Merge round** (ts3-merger): every branch above into master, reconciling the doc § numbers (§117 is used on two branches) and builds.json. Rebuild one combined build with the 47 kClouded* switches on and repin d4 rerun1 (`clouded-integ-1205d4-rerun1-1207.json`). Run selftest-all once.
4. Run d4 rerun1 on the other 11 worlds.
5. docs/384 build: M0 OL numbers, then P1 (freeze), P3 (ETA + edge wait, option B), P4 (ring), P2 (native create loop, required).

## Open, not urgent
- Fix-ledger: 1 row dated 12-08 (bad timestamp), 6 rows with an odd `kind` (`fix`, `ours`, `feature`).
- No running fix count per release: tag switches as fix, feature or diag, plus a count script (Rodney asked; offered, about 1 h, not started).
- About 186 C# selftests share fixed output paths.
- Disk: C: at 164 GB free; about 200 worktrees kept; `rewind-bridge-1119` (443 MB) is kept because queue.ts:3025 reads it.
- S3SS draft and PR #983 vs #985 still await Rodney. Apex settings PR (docs/381) is due this week.
- Delete the `ai-pause-pct` files after the 12-10 reset.
