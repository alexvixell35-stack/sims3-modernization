# Triage: bp-careers-settle-* and sv-clouded-alarmcarry-1209 on build 1212d (2026-12-13)

Branch `bugfix/triage-bigpark-alarm-1213`, base `89f2055f3` (merge/fold-int1212e-1213). Read from the complete job logs. The triage changed no code; the fix below was built later the same day.

## A. bp-careers-settle-whole, lot 0x6C1100342B1C14A0 (Butterfly Esplanade)

**Our check was wrong (explanation A). No object of the lot is lost.**

- `parts ... objects=98 raw=118 ... spawn=19 outside=1 ... worth=73416 unlisted=0[]` [log line 4404]
- `objdiff ... total=21 ... missing=0[]`, 21 extra: 19 with `spawn=spawned` (insects, small pets, wildflowers, a gem, a seed), plus the keyboard and tip jar of a busker. [log]
- 20 of the 21 rows have `src=native+script`. Only one has `src=script`, so it is not in the lot's own list: `0xF87500F645D58C60 MinorPetBirdLarge, Yellow-Naped_Amazon, spawn=spawned`. It is the `outside=1`. [log]
- The worth is 527 short (73416 / 73943). EA's price range for this bird is 500 to 550 (handoff/bigpark-census-1213.md). Its price is not printed, so "the bird is the 527" is [inferred].
- `3183ec23b` (in this base; `0f674d325` only registers its builds) keeps such a bird out of the subtraction: count 98 + 1 = 99, outside 0, worth 73416 + 527 = 73943. It solves this log [arithmetic on the log, not run].
- The handoff of that branch expected `raw=100 spawn=1`. The real numbers are larger because 18 more spawns stood on the lot. The verdict stays the same.

**bp-careers-settle-keep does not show this fault.** The same lot passed: `rc=0 objects=99 vanilla=99 worth=73943 vanilla-worth=73943 census=equal` (line 4632). The log has no `differs` and no `objdiff` line, every `cloudedborn: pagein lot=` line is equal, and the repro ended PASS. Why the queue failed it is **not known**: the exchange folder has no queue log or results row. Ask for that row.

Neither job is the second mailbox fault: no `811c9dc5` in either log.

## B. sv-clouded-alarmcarry-1209, lot 0x0908001D21C2C960 (Crystal Springs)

Failed step: `recloud-in`, answer `recloud: in asked 0 started 0 pending 0 deferred 0`. The lot was already back, so the clock jumps ran with the lot loaded and the test proved nothing about missed time.

**The four alarm carry fixes do not explain it.** The carry worked: `out ... captured=13 global=0 left=0`, then `in ... captured=13 restored=13 owner-gone=0 target-skip=0`. [log]

**Cause: our mod guard ended the drop and paged the lot in.** Log lines 5227-5250:

    recloud: guard act=tombstone entry=E5 by=ea phase=D
    recloud: guard act=flush entry=E3 by=ea phase=D
    cloudedborn: pagein-after-flush ... why=guard-E3 deferred
    recloud in-why ... why=guard-E3 (after flush)

- EA destroyed an object of the lot between two drop slices. The guard chose "tombstone": let the destroy run, the lot stays out. [log]
- EA's `GameObject.Destroy` calls `UnParent()` itself [verified, reference]. Our `UnHook` guards that call as E3, and E3 in the drop phase always flushes and pages in [verified, `ModGuard.cs`, `ModGuardCore.Act`].
- So the tombstone answer undoes itself for a destroy that runs through `GameObject.Destroy`. That the E3 line here came from inside the E5 destroy is [inferred]: the lines are adjacent, the log has no stack.
- Not known: which object EA destroyed, and which EA caller did it. The guard line names neither.
- Same pair of lines on far-sim (handoff/far-sim-1212e.md point 5 quotes the E3 line), so it is not only this lot.

**Second finding [verified, source].** `MgTombPageIn` is called only in `CbFinish`, after the `recloud` path has left through `RcFinish`. `RcFinish` says so itself ("this path returns before CbFinish's CiPageIn"). Only re-clouded lots are ever frozen, so the tombstone list is not replayed there, and the log has no `guard tombstone` line. `RcFinish` does call `FpoKillAfterPageIn`, which is meant to apply the game's destroys again. Whether that covers a tombstoned id was **not checked**.

Can the player lose something? Nothing lost in this log: `census=equal objects=70/70 pose=equal state=equal`. The open risk is the opposite: 70 of 70 came back although EA had destroyed one, so an object EA removed may return. Cost otherwise: a wasted page-out.

### Fix (built, not run in the game)
- **Guard.** `DrPlDestroyHook.DestroyHook` marks a tombstoned object as `sMgDying` while EA's destroy runs. `MgObjects` (E3, E6) lets a call pass when one of its two objects is the marked one. `GameObject.Destroy` takes the object out of its inventory (E6), calls `UnParent` (E3) and then destroys the contained objects, in that order [verified, IL of the 1.69 assembly]. So the inventory removal had the same fault as the UnParent.
- The design asked for `sMgOwn++` around the destroy. Not done: that would also switch off E5 for the contained objects and the guard for every other object. Contained objects still get their own tombstone, and a write to another object still flushes.
- A destroy for a household Sim, the selected Sim or an unknown scope never gets a tombstone [verified, `ModGuardCore.Act`], so it is never marked and flushes as before.
- A class that calls `UnParent` in its own `Destroy` override before the base call is not covered: no tombstone exists yet at that point. The lot then comes back as before, nothing is lost.
- **Log.** A new line after the tombstone line: `recloud: guard target lot= id= class= caller=`. The old guard line is unchanged, because queues match it to its end.

**Does `FpoKillAfterPageIn` cover a tombstone? No** [verified, source]. `FpoForgive` asks `MgForgive` first, so a tombstoned id never enters `sFpoKill`. The object came back with the lot. Fixed:
- `FpoKillAfterPageIn` now calls `MgTombPageIn(lot)`. It runs in `RcFinish`, after the census and before the alarm carry. The list is removed before the replay, so it runs once; an object already gone is skipped.
- The ids also go into `sFpoKilled`, so the alarm carry does not report their alarms as lost.
- `FpoKillPending` is also true for a lot with tombstones, so a save pages the lot in first and the file does not keep the object.

### Test
`clouded-alarmcarry-sv` pauses only after `recloud out`. The lot can come back before that, as here. After the product fix, let the step fail with its reason: a check after the pause that the lot is still out.

## Next
- Rerun queue: `tools/harness/queues/clouded-guard-tombstone-1213.json` (not started).
- Ask Alienware for the queue log and results row of `bp-careers-settle-keep`.
- **Compile is open.** `ts3fixes` was not compiled for EA 1.69 or Steam 1.67: another agent's selftest-all held the one heavy slot. Run `gt-build.sh` in the scratchpad through `capped.ps1`; it builds `ts3fixes.package.guard-tombstone-1213` (Steam) and `-ea169` into `build/steam` and `build/ea`. Then register both in builds.json.
- The queue's dry run stopped at preflight on the EA laptop: the integration-1212e files and the new package are not in its `game-copy`. Its regex cases pass (checked with node). Repeat the dry run where those files are.
- The queue runs `modguard-g-ops-1210` first: the harness destroys one object between two drop slices, so the fault happens every time. The alarm carry job alone can pass without any destroy.
