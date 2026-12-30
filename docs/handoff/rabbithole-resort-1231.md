# rabbithole-resort-1231
## 2026-12-31: Isla Paradiso resort cloud job written, NOT RUN
- Queue `tools/harness/queues/rabbithole-resort-1231-ea.json`, set `rabbithole-cloud-1231-ea169`.
  - `rhcloud-resort-on` (repro `rhcloud-resort-ip-1231`): unmodified world, the proof.
  - `rhcloud-resort-PLACED-tower` (repro `rhcloud-resort-PLACED-tower-ip-1231`): `buy_object` places a tower; NOT the proof.
- Picking: `@type:ResortTower` (BeachTower, ModernTower, SmallTower, SpanishTower) nearest the selected Sim, then checked to be on a resort lot. Else HOLLOW.
- Open: a resort whose only rabbit hole is another class, or a resort tower that is not the nearest tower, reads HOLLOW. Premade resorts do have a rabbit hole (corrected 2026-12-31, below).
- Dependency: compare after reload can show door-jig losses on a correct build. Fix in progress on test/rabbithole-cloud-1230, set `rabbithole-cloud-1231b-ea169`; repin this queue to it.
- `{{hex16:NAME}}` added to walk-target.ts fillVars (lot id as the native log pads it). The log lines are bound to the picked lot by `log_match` steps, not queue logRequire.
- Checks: walk-target --self-check ok, dry run rc 0 (preflight ok; reach warnings on picker_play steps copied from the town repro). No gate, run, push or selftest-all.

## 2026-12-31: merged onto test/rabbithole-cloud-1230 @ 5de05559a7, set 1231b, NOT RUN
- Queue pins `rabbithole-cloud-1231b-ea169`; timeoutMin 190 (wait caps 9055 s plus two 900 s world-load command timeouts).
- Both resort repros: cloud, page in (jigs=0), cloud again, prove out, `savecomplete-hold`, save, `status on=1 out=0 lots>=1`, compare (jigs=0), `savecomplete-go`, then `load_save` with `reload: true` (any jigs). `dialog_expect` armed before each long step.
- Resort check: the picked lot must be type `community:kEP10_Resort`, else HOLLOW (checked offline with `mustMatchFail`).
- Open: `fixes-require.ts --self-check` fails on one error in `rhcloud-cityhall-sv-1231` (no regexCases match line for the rh-keep `log_match` pattern), inherited from 5de05559a7; fix belongs to the town lane.

## 2026-12-31: audit fixes (test files only), NOT RUN
- Premade resorts do have a rabbit hole: every Isla Paradiso resort in `docs/data/clouded-world-scan-1206-levers.csv` is kind `rabbit hole`. The PLACED-tower job and repro are removed.
- Fixed lot `0x08F30054A57E8950` (decimal 644859535197899088), the only resort without a "role giver" pin (audit). Set with `System.String.Concat` (not run live); the `community:kEP10_Resort` and tower steps still prove it.
- New job `rhcloud-resort-off` (repro `rhcloud-resort-ip-1231-off`, `RabbitHoleCloud=0`): refusal `pinned: rabbit hole` for that lot, any `recloud rh-keep` line fails, no save.
- Re-cloud `retryOn` also waits on role/situation/service refers, near the selected Sim, route on the lot, lot changed between marks. Dialog armed again for the fill after the reload.
- `rhcloud-resort-off` timeoutMin 140 (wait caps 6035 s plus 1800 s of world-load command timeouts).

## 2026-12-31: merged town head 50599aa3a3, OFF rule widened, NOT RUN
- **DO NOT RUN this queue** until the next town head (set `rabbithole-cloud-1231d-ea169`) is merged and the queue repinned to it. The town audit found that counts still include visual effects (false FAIL); 1231c is superseded, the queue still pins 1231b (1231c repin skipped).
- `rhcloud-resort-off` accepts `pinned: rabbit hole` or `rabbit hole (never out, docs/370 sec. 201)` for the fixed lot only, as the City Hall check does.
- To check against the town repro at the next merge: single `CloudedBornCheck status` reads right after `picker_play` (steps 4 and 9, both resort repros; step 9 has mustMatch); `clock_hour 2` (step 16) then reads before the first cloud (step 24 on, 22 off). Unchanged here.
- Checks: repro-order-check, fixes-require self-check, preflight, queue dry run, test-audit `--at write`, `rhcloud`, `recloud` pass. `recloudtrigger` FAILS 1 source-shape check ("test counts: lost = snapped objects now missing", run.ts:78); `mods/` and `tools/selftest/` are identical to town head 50599aa3a3, so the fix belongs to the town lane.

## 2026-12-31: merged town head 0b0616e23a, queue on 1231d, NOT RUN
- Replaces the "DO NOT RUN" and "to check at the next merge" lines above. Queue repinned to set `rabbithole-cloud-1231d-ea169` (not rebuilt).
- Taken over from the town repro: `until` on the two `status` reads (both resort repros); ON repro only: `dialog_expect` with `all_seconds` 900, `clock_hour 2` and a fresh `counts-snap` before the second cloud. ON repro steps after the old step 33 move up by 2 (1-based); earlier numbers are unchanged.
- Concat lot id (never run live), read only: `reflect_call` returns a string as is, `keep` path "" takes it, `644859535` + `197899088` = `0x08F30054A57E8950`, so `{{hex:LOT}}` and `{{hex16:LOT}}` print that id.
- No step proves that game 2 is a born game: counter 6003 (`marks`) is not cleared at world quit, `CloudedBornLeft` 0 also holds with no born lots, and no `logRequire` names a `born lots` line. `cloudedborn: world ... born lots [1-9]` would.

## 2026-12-31: camera moved away before each cloud, NOT RUN
- The mod keeps lots near the camera loaded, so both resort repros now: camera on the resort (position read back), `pick_lot` community lot 1000 m or more from the selected Sim, camera there with `farFrom` (HOLLOW unless more than 700 m from the resort; new step key in fixes-require.ts). The distance is measured at run time, not known now.
- Step numbers (replace the ones above): ON camera steps 25-27, cloud 28, camera again 39, second cloud 40, 54 steps. OFF camera steps 23-25, cloud 26, 26 steps. No later step needs the camera on the resort, so it is not moved back.
- ON job logRequire: `cloudedborn: world IslaParadiso born lots [1-9][0-9]* switch True` (proves a born game).
- Checks: repro-wiring, reprostep, repro-loop, repro-order-check, fixes-require, walk-target self-checks, queue dry run (1 WARN: the born-lots regex is not checkable against built formats), test-audit at write and at start. Not run: game, selftest-all, gate. `iniDiffOk` added against native/ts3native/ts3native.ini of this branch; no reader of that key found in tools here.
