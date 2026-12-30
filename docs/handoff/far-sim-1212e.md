# Handoff: feature/far-sim-1212e (2026-12-13, EA laptop)

Worktree `.claude/worktrees/far-sim-1212e`, branch from `feature/far-sim-1212d` bff4049bf. Goal: ready to fold into
`merge/integration-1212e`. Nothing was run in the game. Markers: [run] = command run here and read, [code] = read in the
source, [log] = read in a job log, [inferred].

## Done
1. **Merge** of dev `merge/integration-1212e` 5a5fc5d64 (three-way, commit 6f97cbd4c). Four conflicts, both sides kept:
   PLAN.md, docs/51 (section 848 stays, the travel save and short page-in sections follow), docs/registry.md (9335-9339
   integration, 9340-9344 far-newrepros, next free 9345), version line **0.36.361-int1212e** (not built yet).
   ts3fixes compiles against the EA 1.69 assemblies after the merge [run].
2. **Preflight FAILs** (b5d451e95):
   - far-newrepros (11 rules): the line is 10+ joined pieces; the relaxed search ran over its budget and `requireLevel`
     called that "matches no format". Fixed in preflight.ts: over budget, the string pieces decide (>= 50 % of the rule's
     word pairs = WARN "not checkable", else FAIL). On the pinned build the rules hold 9/11 to 20/21 pairs; queue preflight ok [run].
   - desim-return (4 jobs): `"livecensus " + why + ": days "` left no build string with two rule words in a row. Fixed in
     the emitter: `LiveCensusCore.Line` holds `"livecensus hour"` as one literal, the line is byte-equal (selftest).
     Against a package built from this branch the rule is OK [run]; the pinned far-sim-1213-ea169 build still fails until the rebuild.
3. **Gate rows**: fix-ledger rows for the far lanes (05db22750). Mutant markers added: compat-scan.ts (4),
   tuning-defaults.ts (5), check-live-map.ts (5), preflight.ts (4), LiveCensusCore.cs (7). live-tour.ts: new assert
   "samples inside the hours of a place run at Normal speed also while the Sim is away" (kills the surviving mutant, checked by hand).
   FarReproTest: a case for the survivor "switch: member missing". Mutation records are keyed by blob sha in the main
   checkout's `probe-out/mutation`, so the records made in far-sim-1212d for unchanged files count here without a copy.
4. **`world-liveness-sv`**: the only reference is the superseded draft `docs/handoff/liveness-release-gate-1212.queue-draft.json`
   (DO NOT ARM, old camera-at-home design, needs a Baseline-SV save that does not exist). No repro was added; the draft's
   note now says so. The Sunset Valley arm that exists is `world-liveness-visible-sv`.
5. **Far-search question** (bp-far-search-clouded, ts3native.log 3513-3604) [log + code]:
   - The page-in of Apollo Bloom's home 0x...AE20 was **not** caused by the search or the far take. The lot was in a sliced
     re-cloud drop when an EA call hit the mod guard (`guard act=flush entry=E3 by=ea phase=D`, line 3525); the guard ended
     the drop and queued the page-in (`pagein-after-flush ... why=guard-E3 deferred`, line 3534), 29 lines before the search.
     `recloud in-why ... why=guard-E3 (after flush)` at 3578 is that queued page-in finishing. Not a wasted page-in.
   - The search built him at his own spot on that lot while it was half in (native objects in at 3550, script finish at 3582).
     `FqFar.Place` asks `CbOut` (lot in the clouded index); the arrival guard asks `CaState`, which also counts a re-cloud
     in flight (`RcIsOut`), a frozen page-out and a sliced load. So Place said "in", the arrival guard said "clouded" and,
     for an unseen NPC with far on, took him far on the next tick (`far-next-tick`, by design, CloudedArriveCore.Decide).
   - Loop risk: none found. The window is a lot between native page-in and script finish (a few ticks); outside it Place
     answers "page-in" and nobody is built. A search makes one Sim per 10 sim minutes (`kFqGapMin`). Cost: one go-live and one far take.
   - Effect in real play [inferred]: in that window a household opportunity search gets a Sim who is gone a tick later
     (as if not found). No household Sim is touched. **Not fixed** (not a must). Smallest fix if wanted: `CaOut(...)` in place
     of `CbOut(...)` for `spotOut` and the footpath lot in `FqFar.Place` / `FqClaim.Place` (FarSimSearch.cs, 3 places), plus a farsimsearch selftest pin.

6. **Mutant runs** [run, one at a time]: tuning-defaults.ts 5/5, build-fixes.ts 2/2, check-live-map.ts 5/5, compat-scan.ts 4/4,
   festival-read.ts 4/4, live-tour.ts 8/8 (the "ultra while away" mutant is killed now), LiveCensusCore.cs 7/7, FarReproCore.cs 15/15,
   preflight.ts 4/4. Tree clean after each. Gate on aa72fa52f: **mutation PASS, docs PASS**.
7. **farsim-search-clouded** (692625ecc): the far state check (held >= 1) moved behind the third take. Why the 11:07 PHT run failed
   [log + code]: `farnpc` prepared Wayne Bumble on lot 0x..F11ED680, but `recloud-npc` ranks the homes again (`RcPickNpc`: far home
   with a Sim first) and three seconds later picked 0x..5CBEAE40, where the resident Vladimir Schlick stood. He was refused with
   `excl/timedBuff`: a timed moodlet with `farsimbuffs` off. That exclusion is the rule as designed (the moodlet's minutes would be
   lost), not a bug. The weak spot is the harness: the two steps do not share the lot. Not changed; a `recloud:<lot>` from the
   farnpc answer would close it.

## Left
- **After the game chain** (was still running at 11:22 PHT): `node tools/selftest-all.ts`, then `--timing` (farsimshells,
  cloudinggates), native build for EA 1.69 and Steam 1.67 (both editions rule), build set registered in builds.json with a row
  naming far-sim-1212e (gate "build+queues"), EA queue copies repinned to it (desim-return passes the preflight only on the new build).
- Gate FAILs left on aa72fa52f: selftest stamp (above); builds.json row (above); the Steam originals name
  `*.integration-1212d` packages this laptop does not have (Alienware); save matrix: the diff touches DesimSave.cs and no
  `saveMatrix` job pins a build of this branch (blocked by the save bug, Rodney's call).
- "mutant-left" in the gate names a run-mutants journal of another worktree (release-v035 at 10:40, recloud-grave-desc-1213 at 11:25);
  both were live runs of other agents, not leftovers of this branch.
- docs/51: this branch holds section 848 only; other lanes use 849 and 850 (F2 and dead references both took 850): renumber at the fold.
- Not folded into `merge/integration-1212e` (by brief).

## Next commands (worktree root)
```
node tools/harness/gate-check.ts --branch feature/far-sim-1212e --base dev/merge/integration-1212e --no-stamp
node tools/selftest-all.ts ; node tools/selftest-all.ts --timing      # only when no game job runs
```
