# Travel save hold (Rodney's idea, 2026-12-13)

Branch `bugfix/travel-save-hold-1213` from `merge/integration-1212d` (b87fec520). **State: built, compiled, selftested with mutants, NOT RUN in the game.** Switch `kCloudedTravelHold` (tuning, default False; test build `build-fixes.ts --on kCloudedTravelHold`). Code: `CloudedTravelHold.cs`, `CloudedTravelHoldCore.cs`, small edits in the save barrier and guard.

Markers: [verified] = read in the decompiled scripts or our source, [inferred] = not proven.

## 1. Order of events, and where we can still stop
EA starts all of this in managed code, in a script task. The native part is only the write: `LoadSaveManager_SaveGame_Impl` 0x742A50, then 0xAB1030 (our `ClSavePre`) [verified earlier, docs/370].

**Trip out (vacation, university, future)** [verified]
1. The player confirms; the Sim's travel interaction walks to the car, van or portal.
2. `TravelUtil.FinalBoardingCall(Household, List<Sim>, WorldName, bool)` (TravelUtil.cs:2575; callers TravelUtil.cs:324 and 951, TimePortal.cs:2716). **Gate.** Nothing is torn down yet. When it answers false, EA cancels by itself: message, travel cost back (car and university), the Sims leave the interaction.
3. Foreign visitor and hologram situations are killed, the camera goes to map view.
4. `GameStates.TravelToVacationWorld` (GameStates.cs:1333): `StopOperationsThatCannotTravel` destroys service Sims and role bots, then `sTravelData` and `sIsChangingWorlds` are set. From here there is no way back.
5. `MoveToWorld` in a new task: loading screen, household stored, `SaveTravel` (GameStates.cs:1643). The result is read but never acted on.

**Trip home** [verified]: `GameStates.ReturnFromVacationWorld` (:1399), then loading screen, travel state, `SaveTravel` (:1678). Gate = its entry. Callers are the phone, the portal, the end of the trip, a death, the social worker. They have no cancel path.

**Town move** [verified]: `MovingWorldUtil.SaveGameForWorldMove` (:174) is an ordinary save with EA's prompt; then `WorldMoveRequested = true` and `MovingWorldUtil.TriggerTravelToOtherWorld(.., gameSaved)`. Both callers (MovingWorldsModel.cs:56, InWorldSubState.cs:481) do this without a break. `MoveToNewWorld` comes later and writes no save of the old town. Gate = the save itself; not calling `TriggerTravelToOtherWorld` cancels cleanly.

**Edit another town** [verified]: `EditWorld` starts `EditOtherTownSwitchWorlds`, which calls `SaveTravel` (:1785). Edit Town has already closed itself, so we can hold but not cancel.

## 2. Progress while held
- Page-ins run in the holding task itself; between attempts it gives frames with `Simulator.Sleep(0)`. Normal saves already retry this way in the live game, and the same code ran inside a travel save on 0.36.350 (`sv-travel-in-pageout`) [verified for those two; the new call site is not run].
- For a trip out the hold has its own task and the Sim waits frame by frame. A Sim that is reset does not end the hold half way.
- No loading screen is up at any gate except edit-another-town (before it as well), so the game draws, takes input and runs its clock. One page-in is still one block on the game thread, as in every save today; many lots in one attempt can freeze the picture for seconds [inferred, measure it].
- Pause: `Sleep(0)` also runs in Edit Town, which is paused; EA relies on it there [verified in code].
- EA timeout: the trip alarm (`mTriggerWorldTransition`) is removed before the boarding check (`RemoveTriggerAlarm`) [verified]. No watchdog was found in the code read; not searched further.
- A caller that cannot yield is not held (logged), it keeps the old behaviour.
- When nothing is out, short, unchecked or half loaded, the hooks call EA at once.

## 3. End condition
No time limit. The hold repeats a full save preparation without EA's write (up to 10 s per attempt while lots are out). It goes on while the number of missing lots reaches a new low, and ends after 3 attempts in a row without one. The low can only fall a finite number of times, so the hold always ends.

| Where | Lot without progress | Hang risk |
|---|---|---|
| Trip out | Cancelled by EA's own path, nothing written | None: the hold is finite; if its task dies the waiting Sim gets "cancel" |
| Town move | Save refused (EA's save error), move cancelled (EA's move message), old file untouched | None |
| Trip home, edit another town | Goes on; the travel save retries 30 s and writes as before, with the log line and 9334 | None: never blocked for good |

A lot that is in but short of objects cancels once. The next try goes through and is logged, as for normal saves. Household lots and lots of unknown scope never cancel for being short.

**Why not cancel the trip home:** with a dead household, or a child alone, nobody could start it again. Alternative, not built: skip the write of the trip home. The household travels in its own export, so only the holiday town would fall back to its last save [inferred; what the native travel save writes besides the world is not read].

## 4. All saves
| Save | Refuse | Hold | Gate | Worst case today | With the switch |
|---|---|---|---|---|---|
| Normal, Save As, save and quit | yes | 10 s retry | the save barrier | nothing written, EA error; a short lot is written at the second try | same |
| Trip out | no | yes | `FinalBoardingCall` | lot as page; a lot deferred at load has no page and is lost from the new file | cancelled, nothing written; a short lot at the second try |
| Trip home | no | yes | `ReturnFromVacationWorld` | as above | as above, only after 3 attempts without progress |
| Town move | yes (new) | yes | its save, then `TriggerTravelToOtherWorld` | as trip out | cancelled, old file untouched |
| Edit another town | no | yes | `EditOtherTownSwitchWorlds` | as trip out | as trip home |
| Background (`SaveWhenModalExits`, `AutoSave`) | yes | no | the save barrier | nothing written | same |

## 5. Native or managed
Managed: the result, the cancel and the messages are all there, and a native hold at the write would be after the teardown. Household: the only change is the wait.

EA 1.69: no native address is used. The four methods are found by name; if one is missing, none is used and the log says `travel-hold: SKIP` (30 s behaviour). There is no 1.69 script DLL in `game-copy`, so the names there are not checked [inferred].

## 6. Tests to run (queue not written)
Make lots fail with the agent op `saveguard-fail`, end it with `saveguard-on`.
1. Trip out, nothing out: no `travel-hold:` line except `hooks in` (that line is there with the switch off too).
2. Trip out, slow lot: `saveguard-fail`, travel, `saveguard-on` after 15 s. Want `try=1 ok=0`, then `go travel`, no 9334, the lot whole after the trip.
3. Trip out, lot that never loads: want `STUCK travel`, EA's message, the money back, still in town, save file date unchanged, re-clouding works again.
4. Town move, never: save error, `town move cancelled`, still in the old town. Then "continue without saving": the move goes on.
5. Trip home, slow and never: `go` / `STUCK travel home`, home in both cases.
6. Edit another town with a slow lot.
7. Window check in 2: no "not responding", longest freeze.

About 1.5 h of game time in two queues. Writing them: about 30 min.

## Open
- `bugfix/recloud-drop-settle-1213` adds the count and retry of short page-ins. It needs no change here: the hold reads `sSgShort` and runs the barrier again.
- Between the gate and the travel save re-clouding stays frozen. If EA fails in between, it stays frozen until the next save.
- The agent op `travel_vacation` uses the same interaction, so tests pass the gate.
- EA's message for a cancelled trip does not name the lot; the log does.

## 7. Trip save gaps (2026-12-22, `bugfix/save-trip-hold-1222`)
**Built and selftested, nothing run in game.** Base `bugfix/save-audit-fixes-1222` dad363edfb. All inside `kCloudedTravelHold` / `kCloudedBornUrns` (tuning True), no new switch.

- **Park kept:** `BuReattach` drops a parked urn only after the restore worked; a parked urn without a proxy is logged once (9631) and counts as not attached; restore failures 9632.
- **Trip out:** any parked urn that does not attach cancels the trip by EA's own path, one notice (9630).
- **Trip home, urn rule (Rodney 2026-12-22):** the household goes on the last round, the old save kept as a full copy (9634). The owner is judged first, then one `Fixup` and reattach (9636 repaired). Not repairable: left broken (9637). The delete branch (9638) is unreachable with EA's code [verified in the decompile]: `Dispose` nulls the household, and an unknown owner counts as household, so the urn is kept.
- **Visa days once:** EA's `VisaManager.UpdateDaysSpentInWorld` adds are recorded (hook), taken off while the trip home is held and put back when it goes (9633). A fifth hook: if it does not go in, no travel hook is used.
- **Fare:** a watcher refunds the travel cost once if the waiting Sim stops ticking (100 yields) or unwinds, and takes it back if the Sim returns (9635).
- **University:** `OnTermCompleted` runs once, a refused and repeated trip does not complete the term again [verified, decompile].
- **Failed safety copy:** a trip whose full copy failed has its own notice (`kKeepFailedTrip`).
- **Household:** the change to save data (the unreachable urn delete) refuses household and selected records and unknown owners. Holds and cancels apply to all Sims (docs/1024).

Tests: `saveaudit` (`bu-attach`, `bu-lasttry`, `keep-travel`, `th-board`, `visa-days`, `travel-fare`, with mutants), `travelhold`.

### Static review
The builder read the EA paths it relies on in the decompile (`Urnstone.Dispose`, `SimDescription.Dispose` / `Fixup`, both callers of `UpdateDaysSpentInWorld`). An independent code review of 1461829b39 runs separately; its result is not part of this entry. Open for it: `BuSaveRefuse` may list urns in `sSgKeepUrn` that the ClearNpc copy step never writes [inferred].

### Pre-mortem
1. A live urn loses its proxy check after `Simulator.DestroyObject`: every outbound trip and first save on a born-urn town is refused. Log: "parked urn without a proxy" [inferred].
2. `Destroy()` on the paged-in urn throws or takes a Sim with it. Guarded by the claimed-grave and ghost checks, and the full copy exists first [inferred].
3. Attach and detach without a write changes the urn, or `Fixup` is not safe to repeat [inferred].
4. A cancelled trip leaves Sims' posture, car, camera or the time portal wrong [inferred].
5. A stale visa entry from a dying Sim is dropped with a given-up trip; EA counts again on the next ask [inferred].
6. A paused game gives a false refund, taken back when the Sim ticks again [inferred].
7. Edit Town has no urn check.
8. The safety copy at departure is not built (needs a native "copy now" call).
