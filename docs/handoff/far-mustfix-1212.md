# Far-Sim review must-fix items (2026-12-12)

Branch `bugfix/far-mustfix-1212`, from dev `merge/integration-1212d` @a51a05941. To be merged into `feature/far-sim-1212d`.
Source of the list: `docs/handoff/far-review-1212.md` (branch `docs/far-review-1212`). Nothing was run in the game.
No switch, default or tunable was added or changed. Household, selected and unknown-scope exemptions are unchanged.

## Done

| Item | Commit | What |
|---|---|---|
| M1 | 71ab8e5ee | `npcpartyhost` live check asks for 3 swaps. `CheckLiveMap.cs` is generated, so the fix is in the generator: a `// live-swaps: Hook n` line in an Apply body raises the count of chained swaps (`tools/static/check-live-map.ts`, self-check case), and `ApplyLiveness` carries `// live-swaps: LgPartyHook 3`. Regenerated file: only that line changed (0 -> 3). |
| M2 | 48c43260c | `FarSimT4.cs` rebuild of a take without a placeholder: own spot first when it is known and not on a lot that is out (`UnloadDesimCore.TakeOwnFirst`), else home footpath first as before. The approach wait uses the same rule. `FrbFind` records the spot source; `FrbAt` writes a capped line `farrebuild: spot sim= why= src=own|footpath|entry ownFirst= own= footpath= entry=`. |
| M3 | 4a67cb012 | `EcMay` leaves out a Sim whose home is out as a vehicle proxy (`EventCrowdCore.HomePagesIn`, the test of `FarSimSearch.cs` `FqFar.Place`). Skips count in crowd slot 8 = 9316; `proxy-home-skips=` in the `eventcrowd: state` line. |
| M4 | 6076839f6 | `Liveness.cs` `LgPutBack`: slot 9228 += hosts put back, line `npcparty: far hosts put back n type= total=` (20 at most), from `RiHook`. |
| M5 | 8a126d77a | `desim-return-1212.json`: `^ts3native 0[.]36[.][0-9]+-int1212d ` in `logRequire` of all 4 jobs, with regexCases (1 match, 3 noMatch). |
| minor | a652d63a2 | `FarSimWho.cs`: a failed refusal count goes to 9291, not 9265; `count-errors=` in the far refusals line. `FarSimSearch.cs` `MakeLive`: a failed wake puts the old place back in `sFt4Pos`. |
| minor | 741b02dcc | `DesimReturn.cs` `KoHold`: 9255 counts one per home and world (`sKoKept`, cleared in `DrReset`). |
| F3 pin | (last commit) | eventcrowd selftest pins that `EcMake` writes the festival spot before the wake and that the rebuild asks it first (return-table finding F3, same path as M2). `sFt4AsPlaced` is not set in `EcMake`: EA's safe-spot step still runs for a crowd Sim. |

Why M2 is not a plain `true` [verified in code, effect inferred]: an unload take usually stood on the lot that went out, so its own
spot is on a lot that is out; building there would page the lot in. `FrbTry` already refuses a zero or invalid spot.

Counter slots (rows in `docs/registry.md` updated, all inside ranges already reserved):
9228 party hosts put back; 9316 crowd candidates left out for a proxy home (was "hosts put back", never written); 9291 failed
refusal count; 9255 meaning made exact.

## Checks

- `ts3fixes` builds against `game-copy/assemblies-ea169` (`TS3_REF_DIR`), after every code commit.
- Selftests PASS: farsim, farsimbuffs, farsimlive, farsimnraas, farsimown, farsimpark, farsimring, farsimsearch,
  farsimt4, farsimvisit, eventcrowd, liveness, householdexempt, unloaddesim, tpgate; `check-live-map.ts --self-check` and `--check`.
- **farsimshells FAILS** (rc 1, 216/216 core, 40/41 shape): `FAIL shape: shadow: FsExcl asks the core`. The pin reads only
  `FarSimShadow.cs`, which this branch does not touch, so it fails on a51a05941 too [inferred, the base was not run]. The pin
  wants `return FarSimShadowCore.Excl(delegate(int f)`; the merged `FsExcl` no longer returns it directly. Fix the pin (or the
  line) on `feature/far-sim-1212d`.
- Queue dry run: refused only for the int1212d build files that are not on this machine (16 x "missing"); no regex problem.
- Not run: `tools/selftest-all.ts` (a game chain runs; vanilla.ts fails then), mutants (`run-mutants.ts`: one at a time per
  machine), the native build (nothing native changed), any game job.

## Left

- M6 (repros and queues for `farrebuildunseen`, `clouddesimwake`, `clouddesimtied`, `farsimbuffs`, `eventcrowd`, the party
  put-back): not in this branch. The new read-backs to gate on: 9228 above 0 for the party repro, `farrebuild: spot ... src=own`
  for a venue take, 9316 for a crowd with a proxy home, 9291 = 0.
- Mutant run for the new markers: 3 in `UnloadDesimCore.cs` (own first), 3 in `EventCrowdCore.cs` (proxy home).
- Review minors not touched: far-search 3 (named negative wake kinds), desim-return 1 and 3, far-rebuild 2-7, far-buff 1,
  event-crowds 2-4, tpgate 2.
- `PLAN.md` and `docs/index.md` were left alone (the tunable agent works on `feature/far-sim-1212d`; add the lines at the merge).
- 9316 grows once per candidate list while such a Sim stays a candidate: it shows that the skip fires, not how many Sims.

## Next commands

```
git merge bugfix/far-mustfix-1212        # on feature/far-sim-1212d
TS3_REF_DIR=<repo>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts
node tools/selftest/unloaddesim/run.ts && node tools/selftest/eventcrowd/run.ts && node tools/selftest/liveness/run.ts && node tools/selftest/farsimsearch/run.ts
node tools/static/check-live-map.ts --check
```
