# Handoff: desimsave-1211 (2026-12-11)

Branch `bugfix/desimsave-1211` from `bugfix/fargate-1211` @262c12747. No code written yet, nothing built. Merge of the harness edits waits until chain clouded-1208z ends. Logs: worktree merge-1208z-1211, `probe-out/queue/` (read only). Kill nothing there.

## 1. bp-desimsave-save (no reload)
Verified:
- The game was alive at the menu for 15 min. Apex log: 22:35:19.780 `World mode -1 -> 0`, 22:35:19.812 `0 -> -1`; every healthy reload checked goes `-1 -> 1` and logs `clouded: saveload source open ...nhd`. Neither happened here.
- `rewind: auto`: a snapshot was held from 22:32:53 to 22:50:47. docs/270 line 230: every file handle is duplicated into the rewind host.
- Save: result 0; DBPF index sound, all compressed entries decode. Copy: `game-copy/evidence-1211/CloudedFar-bp.sims3` (main checkout).
Inferred, not proven: the held handles stop EA from replacing CurrentGame.sims3, so the load fails and EA shows its load-error dialog. The dialog text was not captured.
Competing cause: EA menu reloads that never start without any rewind (commit ad7bfbd6a, 2 of ~10 on the EA laptop, root cause unknown). Also, this load_save had no "menu settle" wait; the settle lines in bp-desimsave-travel read "world shutting down true" at that point. Check whether repro.ts settles only before load_world.

## 2. Wayne Bumble (first priority: is an NPC lost from a save?)
- `farsimt4: Wayne Bumble has no Sim after the rebuild before story entry (conflict, must be 0)`: ts3native.log line 3433, at the quit. The save ended at line 3379. So the failed rebuild is in memory, after the file was written, and cannot have changed it.
- The saved file names "Wayne Bumble" 4 times in the script state (type 6b981ed; "Strummer" 3 times). A name is NOT proof that the SimDescription record is complete.
- Still open: test-load the kept copy and read Wayne back (SimDescription present, household, home lot, job Culinary level 2; `desim: reinstate ... why=load`). Until then: "no evidence of loss", not "safe".
- Likely code gap: `Ft4Wake` (FarSimT4.cs:118) has no IsWorldShuttingDown guard; line 163 resets takes only on the tick. Callers: FarHoldSims.cs:205, FarSimNraas.cs:75, FarSimT4.cs:148/198/268/273. KStory comes from FarSimNraas.cs:75. Confirm the caller before editing.

## 3. Harness work to do
- `rewindBlock` (tools/harness/queue-rewind.ts:49): block a job whose repro has `load_save` after its first playCut (held snapshot + save load). Add a selfCheck case and a mutant. Check travel and main_menu steps too.
- Dialog text: the autopilot handles dialogs only in a world (AutopilotHandlers.cs AutopilotStep). repro.ts should read pending_dialogs on a load_save wait at the menu.
- Fail fast: see save-reload.ts (ad7bfbd6a, 979a06277): 60 s grace, 2 samples 30 s apart.

## 4. bp-fargate-closed census (not diagnosed)
- Lot 0xF590003350CDCE20, page-in why=clouded-create, 97/98: missing MovieSetPiece id 0xF87500F636A3F9B0 on MovieSet 0xF590003358C12D70 slot 0xA820F8A6. Line from the save job's log: creator `MovieSet.UpdateVisualState`. Probably remade by EA like the door jig [inferred].
- Lot 0xF59000346014B4C0, page-in why=weather stone, 30/29: extra WeatherStone id 0xF87500F636A5D130 at 766.5,34.9,1518.5. A twin or a kept original; see the stone-pin lane (ea-stone-keep-1211).
- Net worth equal on both lots, so no money difference; that does not show the objects are safe.
- Pattern to copy: CbDoorJigs / CbKeptNote, CloudedBorn.cs ~1081-1112 (228c3a047).
- Same job also failed `far gate closed` 0 lines and step 14:11:45 "no reply to reflect_call": not looked at.

## 5. 26-fargate-rerun.sh.hold (not located; edit with Read/Write only)
Add: bp-desimsave-save with `"rewind": false`; a test load of the kept copy with the Wayne read-back; the item 4 jobs once fixed.

# Handoff 2 (2026-12-11, second agent): release blocker for the clouding build

## Answers
1. **Wayne line at the quit** [inferred from EA's code order; no stack captured]: `SimDescription.Dispose` sets `mIsValidDescription=false`, then `CareerManager.LeaveAllJobs`. Our LeaveJob hook calls `FsnTouch` and `Ft4Wake`; `RebuildNow` refuses an invalid description, so it counts a conflict. The save had ended, so that save is not affected.
2. **NPC missing from the world after a reload** [read in code, not run]: the flush keeps clouding takes held (`kUnloadDesimFarSave`), so the save has the description and no Sim; the stub fade leaves the same. At load `UdReinstate` skips a resident whose home is clouded, and no caller found makes it at the page-in. The record is in the save (no path found that drops it); the test load is still to run.
3. **Does EA make the Sim?** Read so far: no general path. Special cases only: the household becomes active (Household.cs:4270), boarding school, playdate, school / rabbit-hole followers, coworker opportunity, apartment door. The career work-day end returns on a null `CreatedSim` (Career.cs:3165). Phone invite and party not fully read. So the NPC can be missing with no bound [inferred].
4. **Save without our mod:** same as 3: no general EA repair found, so the save depends on us. NRaas Overwatch RecoverMissingSims would repair it (docs/370 §42.4).
5. **Released builds:** not ON by default. v0.3.3 has no UnloadDesim / CloudedBorn. v0.3.4 has UnloadDesim.cs with kCloudedBorn and kCloudedDesimStub False (source and tuning XML at the tag) and no FarTake / FarSimT4; registered rc-v034 packages also false, ini `[Clouded] Born=0` in rc-v034-1211. This branch's tuning has kCloudedDesimStub, kUnloadDesimFar, kUnloadDesimFarSave True: unreleased.

## Recommendation (decision needed, not built)
Make every Sim-less NPC (far takes AND stub fades, `sUdGone`) before each save, travel save included; refuse the save's "kept" path. Make it on the world lot next to the home, not at its entry point, so `BeforeEnter` does not page the home in on the save frame (docs/410 §4.2 is why the keep exists) [inferred, needs a run]. Cheap interim: `kUnloadDesimFarSave` False, but that covers far takes only, not stub fades. Keep the reinstate-later fix for saves already made.

## Done in this commit
- `FarSimT4`: `WakeRebuilds` / `Drop`: no rebuild and no conflict when EA deletes the description or the world ends; a failed wake of a valid one goes to `UdReinstateLater`.
- `UnloadDesim`: `sUdRsLater`: skipped-for-clouded residents are made once the home is in (once a second, live state, `UdRsDecide` re-decides, so household / selected / unknown scope stay EA's).
- Selftests farsimt4, unloaddesim pass; mutants 6/6 and 3/3 killed, recorded. Mutants cover the Core rules only, not the game-side wiring. Compiles against the game DLLs (`build-fixes.ts` rc 0, build/ts3fixes.package). **Not registered, not staged, not run, selftest-all and gate-check not run.**
- Worktree has a `game-copy` junction: remove it only with the cleanup tool.

## Check before the build
- `CbIndex < 0` may turn true early in a sliced page-in, and is -1 for all when `CbLive()` is false: the later pass could make a Sim on a half-loaded lot.
- Failed wakes inside `FarSimT4Core.Flush` do not reach `UdReinstateLater`.
- The junction build used this branch's source with the main checkout's game-copy.

## Still to do
1. The pre-save make above, after the decision; then build name, register, builds.ts check.
2. Repro that fails without the fix: far-held NPC, home clouded; save, reload, page the home in, NPC must exist. Second: save + reload with job, visitor, party due.
3. Queue desimsave-rerun1-1211 (rewind false) and `probe-out/queue/backlog/25-desimsave-rerun.sh.hold` (Write tool): NOT started. The NPC read-back (exists, household, home, job, relationships, household count) needs a new CloudedBornCheck op or agent command. No pre-take Wayne data was found or looked for.
4. Harness (section 3) and the fargate census (section 4): NOT started. repro.ts:195 already calls untilMenuSettled; check that it covers this load_save.

# Handoff 3 (2026-12-11, third agent; stopped at the context cap)
Written: `mods/ts3fixes/src/DesimSave.cs` (pre-save make, career hand-back, refuse + dialog, resume tick), core rules in `UnloadDesimCore.cs` (SaveMake, SaveDecide, SaveRefuses, SaveResume, LaterReady), call in `SbRun`, load census line, later make waits for the page-in and its checks. unloaddesim and savebarrier selftests pass.
- **In-flight fades are a second loss path** [verified]: `GameObject.FadeOut`'s destroy alarm is `AlwaysPersisted`, so a save mid-fade removes the Sim after the load. The make destroys and remakes them.
- **Travel never refuses** [verified, GameStates]: EA ignores `SaveTravel`'s result and leaves the world, so a refusal would lose the session. It is written with a loud log line. Rodney to confirm.

To do, in order:
1. `node tools/setup/build-fixes.ts` in a worktree: NOT confirmed to compile (the last run printed nothing and `build/ts3fixes.package` kept its 23:03 time; its hash is the OLD build, do not register it).
2. `node tools/selftest/unloaddesim/run.ts --mutate` crashes (a mutant does not compile, not found which); 12 new mutants are in, then record them with gate-check.
3. Register `ts3fixes.package.clouded-desimsave-1211`, `builds.ts check`. docs/index, PLAN, ledger not updated.
4. Read: does EA's AlarmManager skip a persisted alarm whose owner Sim is destroyed (leftover fade alarm)?

Risks: a made NPC in the saved file walks home after the load and pages a clouded home in; a save mid-shift pays the far worker pro rata and the rest of that shift is unpaid; the census counts every NPC resident of a clouded home with no Sim, so EA's own could show; NPCs with no home are counted `odd` and left to EA.

Live repros for the next agent:
1. Far-held + stub-faded + mid-fade NPCs, homes clouded: save, reload: log `desimsave: held N made N refused 0 simless-by-us 0`, N > 0; then `load census simless-by-us 0`; each NPC exists, same household, home, job, funds; homes did not page in at the save; `resumed` > 0.
2. Same save loaded without our mod: every NPC exists.
3. Travel (out and back) with held NPCs: same lines, kind=travel save.
4. Two saves in one shift: no double pay. Save As, autosave, save-and-quit: one line each.
5. Forced make failure: dialog, no file change; next save works.
6. Kept save `game-copy/evidence-1211/CloudedFar-bp.sims3`: Wayne Bumble: census, page his home in, he is made after the page-in ends.

# Handoff 4 (2026-12-11, fourth agent)
Built and registered: `ts3fixes.package.desimsave-1211` (sha256 f7be8cd4603c..., also `game-copy/ts3fixes.package.desimsave-1211`). Compiles; unloaddesim selftest passes, 51/51 mutants killed and recorded. NOT run; full selftest-all and gate-check not run.
- Fade alarm: NO, it cannot destroy the remade Sim [verified, ledger V-836-1]; the remake also removes it.
- A worse hole in the same place, fixed: EA disposes a destroyed Sim one tick late, so a Sim caught mid-fade still looked present, was not remade, and no line said so (V-836-2). The make waits up to three `Sleep(0)` for it; still pending = refused (game save) or logged (travel).
- Second hole, fixed: an EA `Instantiate` on a fading Sim returned that Sim and ended our claim, so the save forgot it.
- Travel: same three tries as a game save, then a log line and the write; `UdReinstate` makes the NPC on return. Never blocked.
- Not fixed, not cheap: after a load, a remade Sim walks home and pages its clouded home in. The save holds no mod data, so nothing tells it from a normal street walker, and taking every unseen street NPC would thin the world. Cost: extra page-ins, no loss.
- Limit: a file saved mid-fade by an earlier clouding test build still loses that Sim within one sim-minute of the load, after the load census ran. Those builds were never released. Its description stays, and the next load makes the Sim.
Checks for the live run: I-836-1 and I-836-2 (the `Sleep(0)` drain and `Objects.IsValid`).
