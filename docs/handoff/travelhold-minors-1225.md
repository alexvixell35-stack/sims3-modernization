# travelhold-minors-1225 (branch bugfix/travelhold-minors-1225, base a7f4148e4b)

Done: three review findings in CloudedTravelHold.cs under kCloudedTravelHold (no new switch or counter).
- Each waiter beats its own fare (`sThFare` removed, `ThBeat(no)`).
- `ThFlagDrop`: a gone waiter or an off trip clears EA's travel flag only with no live fare and no home hold.
- A held trip that is off drops the flag even when `asked` was read from another waiter's set.

Limit [inferred]: a request that has not reached its boarding check is not seen by `ThFlagDrop`; EA greys a new
request out while the flag is set, and a trip past the check is cleared by EA's own finally (decompile).

Checks OK: travelhold, waitinglocals, recskipensure, savebarrier, saveguard, saveaudit, householdexempt.
Not done: selftest-all, gate-check, push, merge, package rebuild, game run.

Closed, no code change (2026-12-25): "a refused B clears EA's travel flag while boarded A's trip is under way".
EA itself has already cleared it, so `ThFlagDrop` takes no protection away. From the local decompile:

- [verified] The non-debug callers of `FinalBoardingCall(.., isWorldMove: false)` are the vacation car, the university van
  and the two time portal interactions. Each runs it inside `Run()`'s try, and `finally` sets
  `TravelUtil.PlayerMadeTravelRequest = false`, whether the call said yes or no. So a refused B is cleared by its own caller.
  Our own caller, `mods/ts3fixes/src/TravelFix1214.cs:272` (portalboarding pre-call), has no `finally` of its own but is nested in the portal interaction's `finally`.
- [verified] After a yes, `GameStates.TravelToVacationWorld` only sets travel state and adds the `SwitchWorlds` task; no
  sleep in it. A's own `finally` then clears the flag. EA keeps it only until the interaction's `Run` ends (the time portal plays exit animations and sends events first).
- [inferred] Two trips can be held at once: our code allows it (`sThFares` holds several), and the hold re-sets the flag
  while it sleeps. Whether the game lets two requests reach boarding was not shown. It does not change the result.
- Flag release is therefore unchanged: EA's `finally` (and the van's `Cleanup`), `ThFlagDrop` for a gone
  waiter, `ClearTravelStatics` and EA's trip home on world change.

Not checked: script mods that replace these interactions, the debug time portal interaction (no `finally`), a run in game.
