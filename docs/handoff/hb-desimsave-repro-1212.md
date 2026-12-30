# hb-desimsave-repro-1212 (repro faults, base merge/integration-1212 @bd5323e43)

NOT RUN in the game, no selftests or gate yet. Step numbers are 0-based, as in the audit.

## Done
1. hbdock-live step 6, confirmed: the 1211 log met `status out 1` after 0 s with a born second pass lot. Now: `secondpass done=True` first, then `pairing hulls=[0-9] ` (Isla Paradiso has 10 hulls; a unit that is out takes its hull along while HbSailLive is off).
2. hbdock-live step 12 and hbdock-ip step 15, confirmed in source (`recloud-in` takes all of `sRcLots`): `asked [1-9][0-9]* started [1-9][0-9]* `.
3. The live feed against `RecloudPending` = 0, confirmed in source (`HlStep`). `asked 0` is only a moment between two feed ops, so the repros hold the feed with `patches {cloudedrecloudunits: false}`. That switch gates only the feed and the unit ops. It is also off over the reload, because `CloudedBornLeft` counts units that are out. It is on again before the unit for the save and before `depart-soon`. Same in hbdock-ip and hbsail-live-h0.
4. The harness `recloud-unit-npc` op fought the feed for the op slot. hbdock-live uses the feed's own unit; the other places accept "begun" or "busy with recloud-unit" and wait for a hull to leave.
5. `order-bad=0( |$)` in 12 repros (the audit list plus desimsave-make-fix-bp). `order-bad=1` and `order-bad=01` still fail.

## Left
- Finding 6 (other `$`-anchored answers) was not searched. Audit rule idea: for each `$`-ended mustMatch, take its last literal `name=`, find it in a string concat of the pinned source, and report when another ` name=` follows in the same expression.
- Second audit list, NOT started:
  1. bp-careers-settle-saveload: `household deferred 0 of [1-9]` can read "0 of 0"; proposal `of [0-9]+`. Check first what the job still proves when nothing was deferred (hollow?).
  2. sv-careers-settle-keep and -whole (same repro): `rhactive` is read 3 s after the join and gave "lots 0". Poll up to 60 s in both places.
  3. sv-careers-settle-whole: the note says "shipping default" but the job sets KeepObjects=0; the pinned ini has 1. Correct the note.
  4. ip-clouded-hbdock steps 24 and 26: covered by 2 and 3 above; check once more.
  5. sv-saveload, bp-saveload (`deferred [1-9]`: on 1208x SV had 0 deferred lots, BP wrote no defer list) and sv-clouded-alarmcarry-1209 (answer missed `Plant.EvaluatePlantGrowth:[1-9]`): read and fix if needed.
  Rerun queue for these too.
- Rerun queues (rewind off, not armed): clouded-hbdock-live-rerun2-1212 first, clouded-hbsail-live-rerun1-1212 after it, desimsave-fix-rerun1-1212. The wait guards come from bugfix/wait-progress-trial-1212; the dry-run still reports missing guards here. After the merge add guards to the new waits (hbdock-live secondpass and pairing, both hulls waits). hbsail pins the `-on` package on purpose (HbSailLive=1).
- Check in the first run: the `live sail alarm kept` line comes only after the switch is on again.
- Gate: queue.ts needs a stamp of `gateBranch` (this branch). Nothing was gated. Merge the rabbithole and tpgate branches with this one into one branch, gate its head once and set `gateBranch` of all rerun queues to it.
- Trial merge: clean with the rabbithole and tpgate branches; 1 conflict in repros.json with wait-progress-fold and -trial (the hbdock waits changed here). Keep the steps of this branch and put their `progress` guards on the new waits.
