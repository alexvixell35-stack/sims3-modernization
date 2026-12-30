# Handoff: save-trip-hold-1222 (save gaps)

Branch `bugfix/save-trip-hold-1222` from dad363edfb, worktree `.claude/worktrees/save-audit-1222`. Paths: mods/ts3fixes/src/.

## Done
1. native clouded-test.h: leftover `keep_0x1.sims3.keep-*` removed at test start.
2. kKeepFailedTrip: a trip whose full copy failed has its own text.
3. BuReattach: the park goes only after the restore worked; `Back` keeps it out of saves meanwhile (same guid as the live urn).
   A parked logic without a proxy is logged once (counter 9631) and counts as not attached. Restore failures: 9632.
4. Outbound trip hold (BoardHook only, `sThOut`): BuTripRefuse attaches, counts, detaches; any urn not attached = trip
   cancelled with our one notice (9630). ThWork counts parked urns for outbound trips only. No switch (kCloudedTravelHold).
Tests: saveaudit `bu-attach` and `th-board` with mutants.

## Inferred, check in a game run (kCloudedBornUrns on)
- Proxy stays non-null after Simulator.DestroyObject. If not, every outbound trip and first save on a born-urn town is refused:
  look for "parked urn without a proxy".
- Attach + detach without a write leaves the urn as it was. Fixup and CreateAlarmSpawnGhost are safe to repeat on a retry.
- Sims' posture and car after a cancel, followers, camera, a reset during the hold, the time portal's look.

## Accepted on a cancel (static agent)
Cost refunded once, no pause/dialog/lock, a new trip can be planned. Sims left at the far lot, cancelled EP11 opportunities,
enrollment data: accepted. The time portal must be switched on again.

## Next steps (later agent)
a) Visa days on a refused trip home: each refused request runs VisaManager.UpdateDaysSpentInWorld again and adds the trip days
   once more (China, Egypt, France); the existing hold has this bug today. Hold before TriggerTravelBackToHomeWorld.Run and the
   daily vacation check add them, or undo them (TravelUtil 1087-1115, VisaManager 181). Then add the urn check for the trip home.
b) Acting Sim reset or destroyed while the hold yields: EA's refund never runs, money lost (inferred). Refund exactly once.
c) University trip home: OnTermCompleted has run before the hold; check a second request does not run it twice.
d) Safety copy at departure (needs a new native "copy now" call): in SgKeepWrite for kHold copy when a keep list is non-empty,
   KeepFrom(SgTripSave()) + SwKeepCopy walking up from the nhd path (g_clNhdWorld, clouded.cpp); failed copy = cancel
   (return 11, set sThWhy), set Kept so departure does not copy twice; old native or SgTripSave() == "" = no cancel.
- Edit Town has no urn check. Register the lane builds, PLAN.md and fix ledger rows before the lane gate.
