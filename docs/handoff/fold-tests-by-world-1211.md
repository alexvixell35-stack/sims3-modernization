# Fold the clouding tests by world (2026-12-11)

Handoff. Part A is applied (two queue files edited, not committed). Part B is a design; no code written.

## A. Jobs dropped now (6 jobs, about 52 min by mean run time of earlier runs, most of which failed early)

`chain.ts` starts `queue.ts <file>` per queue and the file is read then [verified: chain.ts line 143], so edits to a waiting queue count.

| Queue | Dropped | Covered by | Why |
|---|---|---|---|
| clouded-1208v-rerun1-1210-1208z | sv-saveload, bp-saveload | savematrix sm-sv-saveload, sm-bp-saveload | same repro, ini, pins, requires; the kept job forbids 4 more lines |
| same | bp-careers-settle-saveload | careers-settle, same id | same; kept job allows 0 household touches instead of 1 |
| same | sv-/bp-clouded-sweep-1208v | sweep-a sv-/bp-clouded-sweep-1208z | same repro, ini, requires, forbids. Sweep-a has no `"rewind": "auto"`, so `sweepRewind` is off there: after a failing lot the later lots are not isolated. Add `"rewind": "auto"` to sweep-a before it starts |
| clouded-venues-resort-1211-1208z | ip-resort-daily | nothing (hollow) | all 3 IP resorts hold a rabbit hole; run on 1208y said `mark yes 0 kept 6` (cloud-venues-rerun-1211 handoff) |

Kept on purpose: `ip-clouded-hbdock`. Its replacement (27-hbdock-live) is on hold, not queued, and has another switch set. It will
FAIL as written: it requires born houseboat units, which a new game never has (docs/handoff/clouded-doorjig-1211.md, "Left" 2).

Seen, outside the allowed files:
- savematrix `bp-sm-roundtrip-q1` and `bp-sm-travel` repeat desim-save's two jobs (same repro and ini; desim-save requires one line more). Drop both if desim-save passes.
- `rv-saveload` cannot run: save Baseline-Rivervue is missing from Saves. This makes the dry run of 1208v-rerun1 exit 2, before and after the edit.
- `ip-resort-owned` and `sv-venuetype` here still have the stale checks fixed in worktree cloud-venues-rerun-1211 (its backlog script 35 no longer has `.hold`, so they may run twice).

## B. Design: one session per world + switch set

### Switch sets are really three
Against the 1208z ini, almost every `ini` entry in the jobs equals the default. What differs: `Far.Surface=1`, `Clouded.KeepObjects=0`,
and `DxDiagCache`, `LinesPerPrefix`, `ReserveIds` (not in the ini file; confirm its native default) [verified: compared all 80 jobs].
The rewind key compares the full ini, so these harmless differences split groups. Write one common ini block and the sets are:
D (default), F (`Far.Surface=1`), K0 (`KeepObjects=0`).

This also makes the ea-pins / ea-identity sweeps equal to the sweep-a / sweep-b sweeps: sv, bp, ip, ol 2 -> 1 and tb 3 -> 1
(6 jobs fewer), with the requires of both merged.

### Jobs per world (80 over the 20 1208z queue files, before part A)
SV 29 (8 of them travel to China, France, Egypt, Oasis Landing, Sims University; stone-first also travels), BP 21 + 2 Baseline-BP,
IP 9, TB 4, Rivervue 1, 14 other worlds 1 each.

### Session
1. Cold start, game 1, born game, Play (the shared prefix, cut S2b), snapshot.
2. Every test that stays in the world; rewind before each (6-8 s; first snapshot 20 s).
3. Drop the snapshot (tool `quit`) before anything leaves the world. A snapshot held across an in-session `load_save` probably breaks
   the load itself [inferred: bp-desimsave-save 12-11, load not done in 900 s with the snapshot held]; agent a8eee5f8915a23ab4 is making the
   harness drop it for such jobs. The fold depends on that change.
4. Last: one shared save + reload step (or one test that leaves the world). Nothing rewinds after it.
Each test stays its own job with its own verdict (Rodney's 12-11 choice, docs/410 §2).

### Does a rewind survive save + reload, quit to menu, travel?
- Quit to menu / reload: no [verified]. 12-11 22:35 (bp-desimsave-save): the bridge gave the snapshot up at the quit, "keeps 1024 MB alive, the
  limit is 1024 MB (rewindMaxKeptMB)"; the next job's rewind was refused and the game restarted. 12-05 c13: 3 of 3 refused after reloads (GDI guard).
- Travel: not tested, but the world is torn down the same way [inferred]: no.
- Saving without leaving: fine for memory; the save file on disk stays, so each test needs its own save name [inferred].
- In-world bodies: about 17 rewinds worked since 12-05; one failed (1208t, target ended).

### Tests that cannot share
| Reason | Tests |
|---|---|
| leaves the world (final only) | saveload, venuetype, identity-keep, stone-keep, stone-first, pins-recloud, allon-compare, desimsave / sm-*, hbdock, hbsail-trip, settle-saveload, resort-owned |
| starts at game 1, not the born game (cut 4) | saveload, settle-saveload, pins-recloud, stone-first |
| other load-time switches | F (far-gate open, far-rh, farcareer, desimsave), K0 (settle-whole, settle-saveload) |
| starts from a fixed save | bp-sm-oldsave, bp-stone-keep-10m, rv-saveload |
| needs a travel world | 5 sweeps, 2 identity roundtrips, 1 pins (egypt): group by destination, roundtrip last |
| marks at load | all of them check the mark in the shared prefix; season-settings must be checked by hand (its own steps come before the born load) |

### Can the final save + reload be shared?
Yes, for tests of the same start state: SV venuetype + identity roundtrip + stone-keep (born, save, menu, load). Likely: SV/TB/IP
pins-recloud with saveload (game 1), IP hbdock + hbsail-trip. No: quit-save, travel and old-save are different save paths.
Price: a failing shared reload does not say which test broke it, so rerun that one alone.

### Before and after (estimate)
Costs from docs/410 §0 means: 8.5 min load + quit, 4.5 min checks per job; snapshot or rewind about 0.6 min.

| | Jobs | Game sessions | Hours |
|---|---|---|---|
| Now (all 1208z queues, before A) | 80 | about 66 | about 17 (80 x 13 min) |
| Fold, finals not shared | 65 | about 42 | about 11 |
| Fold, finals shared | 60 | about 36 | about 10 |

Session counts are hand-grouped from the job list, not a planner run. Today's planner without the common ini block only gets 66 -> 57.

### Risks
- One crash loses the snapshot: the next job reloads cold (existing fallback), so the group loses about 8 min, not its results.
- Two failed rewinds turn rewind off for the rest of the queue (existing rule). A leaving test in mid-group triggers it. Hence leavers last.
- A bad line in the shared prefix (for example `census=differs` at the born load) FAILs every job of the group.
- State on disk (saves, page files) is not rewound; only `clearUserDirs` is.
- A test can pass only because of the shared start: keep one cold run of each repro per release.

### What to build (about 1-2 h for one agent, plus one smoke job)
1. Queue generator: extend `snapshot-worlds.ts` with a common ini block, the leaver-last order and merged sweep requires. Most of the gain; the rest is regenerated JSON.
2. Repros: one shared prefix per world (today the cuts are 8, 9 or 10 because of the `hold` step and an extra prefix step).
3. `queue-rewind.ts`: do not plan a rewind after a job that leaves the world; let a `sweepRewind` job join a group (blocked today) as the last in-world test.
4. Optional test: `rewindMaxKeptMB` = 3072 in the rewind Bin state. If it survives a reload, leavers can share too. The GDI guard may still refuse.
5. Smoke: BP set D, 3 jobs (fargate-closed, park-all, sweep), require 2 rewinds.
Agent a1d3a6b613abfa8f5 edits the ea-* / season queues for rewind; build on its result.
