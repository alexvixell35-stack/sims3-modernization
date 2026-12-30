# reload-world-1229 handoff

Branch bugfix/reload-world-1229 (from merge/clouding-final-1229 fedbcae0c). Finding: docs/204 §12.

Done
- Q1: Compaction is off by default (ts3native.ini `[Compaction] Enabled=0`, compaction.cpp default 0). Opt-in players
  could reach the holiday world after trip, return, save (v0.3.7 Compaction.cs:221).
- Compaction fix (de514cc7e). `node tools/selftest/compaction/run.ts` passes; its new checks fail on the old source.
- Q3: ReloadLastWorld has no IL caller.

- Harness: `menuReload` (repro-loop.ts), used by repro.ts and profile-world.ts; wiring selftest fails on the old code.
- Queue `tools/harness/queues/reload-world-1229-ea.json` written, dry-run OK, not run (about 12 min, estimate).

Not done
- Run the queue (also the only live proof of the menu route). Native selftest beyond build.cmd and selftest-all not run.
- Optional, from the earlier plan: in-world reload with `inWorld: true` to reproduce; menu load without ts3native and ts3fixes.

Review and gate prep (2026-12-29, second agent)
- Diff review: no fault found in Compaction or menuReload. The queue mustMatch needed lookaheads (reply keys come in hash order).
- `"inWorld": true` added to 15 reload steps in 10 repros that name the in-world path or test state surviving it.
- Queue: job 1 (menu reload, home must open) and job 2 (control `bp-reload-world-inworld-1229`, passes only when France opens).
  World = travel_state reply; .nhd = "saveload source open" lines in the ts3native.log copy.
- Ready for gate: YES (2026-12-29, third agent). EA builds `ts3native.asi|ts3fixes.package.reload-world-1229-ea169`
  (commit 40592f09e, lineage `clouding-release`) pinned in all 3 jobs, agent clouding-final-1229b-ea169. Job 3 (Compaction
  on in its ini) added. Dry run exit 0, test-audit exit 0, compaction and repro-wiring selftests ok. No gate, selftest-all
  or game run yet; EA native selftest not run (Steam build.cmd rc 0).

## Gate queue step (2026-12-29)

- dc6b68c4a: compaction-verify dry run rc=0 (rewind off with reason, regexCases, save lines now require result 0 = native success).
- rc=0 also: clouded-lot-visitors-ea-1228-ea169, family-switch-1227-ea169, trip-hold-port-1228, trip-short-wait-1228, reload-world-1229-ea (pins are this lane's builds, commit 40592f09e).
- trip-short-wait-1228 prints `preflight: FAIL` with rc=0: the gate passes it (gate-check `dryRunner` reads only the exit code); a live run is a different matter. No build of its own lane found in builds.json.
- The gate picks 44 EA-edition queues, not 5. Five fail so far on deleted `atlas.asi` pins (in no checkout): atlas-pond-world-1127, atlas-window-restore-1127, atlas-houseboat-ip-1127, atlas-rebase-p3-1126, boatroutenull-ip-1127. They are picked because 259ccfd35 added `inWorld` to four atlas repros. The run had not finished when this was written.
- Open decision: restore those atlas.asi builds into game-copy, or move the five finished queues to `tools/harness/queues/archive/` (the gate does not read it). Do not drop the `inWorld` flags: they keep the repros on EA's in-game load path.
- Final: 12 of 44 fail (C:\ts3wt\_selftest-logs\reload-world-1229-all-dry.txt). 11 on missing old pins (asi, fixesPackage, extraAsi): the five above plus footprint-ghost, golive-final, golive-unseen-gate2, lc6a-perlot-correct-1123, mem-suspects-verify, master1112b-verify. The 12th, spring-saves-one, fails on audit findings (V rewind, more not read).

## spring-saves-one gate fix (2026-12-29)

- Queue: object form with `"rewind": "off"` and a reason. Repro `make-spring-all`: `sameMaxS: 240` on its three warm-up waits.
  Dry run rc 0 (remaining `P pending-ledger` lines do not fail it). Not run in game.
- Checks: repro-wiring and queue-wiring `--self-check`, repro-order-check: ok. selftest-all on this head was stopped
  at the coordinator's request; the full one runs on bugfix/quit-reload-join-1229.
