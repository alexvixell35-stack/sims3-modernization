# Forced repros for the three HOLLOW clouding jobs: causes found, repros NOT written yet (2026-12-19, second pass below)

Branch `test/clouding-gap-forced-1219`, from `bugfix/clouding-gap-rerun-1219` @fa0acbd6a. Claimed on PR #3. This branch holds only this file: the agent ran out of context after the cause search. No repro, queue, agent command or build exists yet, and no dry run was made. Corrects two causes in `clouding-gap-rerun-1219.md`.

Logs: chain worktree `clouding-gap-lenovo`, `probe-out/queue/clouding-gap-lenovo-1219-2026-12-19-gap2-*-ts3native.log`.

## Causes

**claims-tied.** The claim did exist; the earlier triage was wrong. [verified: log]
- `armed: tied Erin Kennedy lot=0x6C11001CBF267060 why=romance`, then `recloud refused lot=0x6C11001CBF267060: a role, situation or service refers to the lot`. The unload never reached the tie rule, so `romance:0` is the kept-lot counter, not a missing claim.
- Just before: `desimrefs: kept sim=Erin Kennedy situation=VisitSituation lot=0x6C11001CBF267060 home=0`, and the same for resident Jamie Jolina (`home=1`). Erin was a visitor there. [inferred] this VisitSituation is the reference that refused the lot; `RcFacts` was not read.

**festival.** [verified: log, CloudedRecloud.cs `RcRouteClear`, DesimRefs.cs `DhKeeps`]
- `desimrefs: kept sim=Xander Clavell situation=NpcParty lot=0x6C11001CBE300EE0 home=1`: he belongs to an NPC party at his home. He routed `near` the festival lot, not to it. `DhKeeps` never cancels such a Sim, so the lot answers `(retry)`; unchanged for 97 s.

**far-away.** [verified: repros.json, FarReproChecks.cs `FnrAwayCount`]
- Repro `far-away-sv` sets `cloudedrecloudauto` and `cloudedrecloudhomes` to false and has no step that unloads an NPC home. `FnrAwayCount` counts only removed NPCs whose home is out, so nothing in the repro makes it rise.
- Step 15 (`away-arm`) accepts `takes=0`, so the job fails one step later instead of reporting HOLLOW.

## Design of the three repros

1. **Agent command `situation_clear` (new, ts3agent; none was found in a grep of the handlers).** Args `lot` (0x id) or `festival: true`, and `types` (`NpcParty`, `VisitSituation`). It ends matching running situations through EA's own exit. Refuse the whole situation if any member or its lot is household, selected or of unknown scope: no partial clear. Answer: `ended=N refused_player=N left=N` plus type and Sim names. Ending an NpcParty can send guests walking, so poll `left=0` before the re-cloud.
2. **festival:** before each of the three `recloud-kind:festival` steps (14, 21, 26), clear situations of NPCs routing at the festival lot and poll. Proof: `recloud out lot=` for that lot. Still refused = HOLLOW.
3. **claims-tied:** after step 17 (`farnpc`), run `situation_clear` on that lot, then `tied-arm`. Proof: step 20's `romance:[1-9]`. Accept only a refusal that names the tie; `a role, situation or service` = HOLLOW. The control half (steps 21-23) must still take the same Sim.
4. **far-away:** after step 14, repeat `farnpc` + `recloud-npc` (as `far-claims-tied-sv` steps 24-25) for three homes, with `situation_clear` first. Then require `takes` + `claims` >= 3 in step 15, else HOLLOW. Homes must be out at steps 16-26. The log of this run shows that home re-clouds can also be refused for `keep <Sim>`, so pick again on a refusal.

Every changed `mustMatch` needs a matching and a non-matching line from the logs above.

## Next agent

- Link `game-copy` in this worktree (not done). Read `RcFacts` for what sets the role/situation fact before writing item 1.
- Build the agent for EA 1.69 (`TS3_REF_DIR` on EA), register it, and pin it in the queue. The fixes package and asi stay `rc1219d-fold-1219-ea169`.
- One queue: destroy-gate and owned-hold from `clouding-gap-lenovo-rerun1-1219.json` plus the three repros; preflight and `--dry-run`.
- Gate: no `gateWaived`. selftest-all 0 FAIL on the final tree, and the mutation records the first run had waived (not recorded here).

## Second pass, 2026-12-19: reading only, still nothing built

The second agent also ran out of context before writing code. No agent command, repro, queue, build, dry run or selftest exists on this branch. The facts below come from reading this tree; they correct or sharpen the design above.

**No existing command fits.** [verified: source] `LeakCensusHandlers.cs` (`LcSituations`) and `VehicleCensusHandlers.cs` only read `Situation.sAllSituations`. `service_leave_live {op: dismiss}` ends only the repairman of the player's home. `situation_clear` is needed. Reuse from ts3agent:
- `DtScope(Sim)` in `DanceFloorHandlers.cs`: null = NPC; otherwise it names active household, selectable / selected, or unknown scope. Use it for every Sim.
- `ServiceLeaveLiveHandlers.cs` as the pattern for a handler file and its `Register...` method.

**What refuses the lot (claims-tied).** [verified: `CldScriptRefs`, CloudedCensus.cs] "a role, situation or service refers to the lot" has three sources:
1. any entry of `sAllSituations` whose `Lot` is the lot, of every type, and an entry with `SituationExited` still counts;
2. a role whose `RoleGivingObject` stands on the lot;
3. a service request for the lot.

So the command must match on `Lot`, poll until no entry is left in the list (not until it is marked exited), and report roles and service requests as separate counts. It cannot clear those two. That Erin's VisitSituation was the source here is still [inferred]: the same refusal text covers all three.

**What holds the festival Sim.** [verified: `DhKeeps`, DesimRefs.cs] Any running situation except `GroupInteractionSituation` whose fields, or those of its `Child` chain (up to 16), name the Sim. Match on the named Sim here, not on `Lot`: Xander's party is at his home, not on the festival lot. A "keeps" answer is reused for 5 s (`DH.kKeepMemoS`), so wait more than 5 s after `left=0` before the re-cloud. Above 64 running situations every Sim is kept; that answer reads `situation=cap64`.

**far-away: "pick again on a refusal" does not work as written.** [verified: `RcPickNpc`, `UnloadDesimCore.NpcPick`, `UhPlaceNpc`] `farnpc` stores its home in `sRcNpcPrepared`. Until that home is out, gone or the player's, both `farnpc` and `recloud-npc` return the same home. A second `farnpc` after a refusal therefore repeats the refused lot. Options: clear what refuses that lot and retry it, or have the harness drop the prepared home after a refusal (a change in ts3fixes, so it needs a fixes build too). Use the first unless it fails in a run.

**Choosing the lot.** The lot changes per run, and a first grep of `repro.ts` showed no way to pass a step's answer into the next step (not read in full). `situation_clear` may need to find the lot itself: the festival lot from its `SeasonalLotMarker`; the `farnpc` lot from the private static `Ts3Fixes.Fixes.sRcNpcPrepared` by reflection. Refuse when it is 0.

**Step numbers.** The numbers in the design are 1-based. 0-based indices in `repros.json`: festival re-clouds 13, 20, 25; claims-tied `farnpc` 16, `tied-arm` 17, `tied` check 19; far-away `clock normal` 13, `away-arm` 14.

**EA exit path:** read since, see the section "EA exit path" at the end.

**Order for the next agent:** EA exit path; `situation_clear` with a pure, selftested scope decision (a whole situation is refused if any Sim is not an NPC); EA 1.69 agent build and registration; the three `repros.json` entries with `regexCases`; the queue; dry run; selftest-all. Keep the fixes and asi pins of the queue easy to repin: `bugfix/clouding-recloud-slot-1219` is owned by another agent and supplies the next EA build.

## EA exit path

Static read of the EA 1.69 `Sims3GameplaySystems.dll` (IL, 2026-12-19). No game run. Types: `Sims3.Gameplay.Situations.VisitSituation` (base `RootSituation`) and `Sims3.Gameplay.Situations.NpcParty` (`Party`, `HostedSituation`, `RootSituation`; ten subclasses such as `NpcHouseParty`). All derive from `Sims3.Gameplay.Autonomy.Situation`.

**Call: the public, non-virtual `Situation.Exit()`.** [verified] EA itself ends both types with it (`VisitSituation.GuestLeftLot` and `CheckForArrivingAndLeaving`; `NpcParty.Pulse`, `AllGuestsHaveLeft`, `AllHostsHaveLeft`). Order:
1. marks the whole chain, leaf to root, as exited;
2. then per level, leaf first: the `OnExit` callback (root only), `CleanUp()`, `Dispose()`.

`Dispose()` alone only takes the object off the list. It leaves alarms, Sim links and listeners behind, so do not use it as the exit.

**When the entry leaves the list: inside the `Exit()` call, not on a later tick.** [verified] The base `Dispose` removes the object from `Situation.sAllSituations` synchronously. The "exited but still listed" state has these sources:
- `CleanUp` threw part way. The flag is set first and `Exit` has no catch, so the remaining levels stay listed. [verified: order and missing catch; inferred: that this happens in play] Candidates: `NpcParty.PartyStartingSoon` and `Happening` read `Host.Motives` without a null check.
- The list is read while an exit is still in progress, for example from a callback. [inferred]
- `Situation.PostLoad` drops entries that were saved as exited, so such entries exist in saves. [verified: the drop; inferred: how they got there]

`Exit` does not test the exited flag, so a second call on a listed entry runs the cleanup again. [verified] `Remove` takes one occurrence only: walk a snapshot of the list and call `Exit` once per entry.

**A visit can come back.** [verified] `Sim.LotChanged` and `Sim.RoomChanged` both call `VisitSituation.Create` for a Sim on somebody else's occupied home. `Exit` does not send the guest away, so a guest still on the lot gets a new visit at its next room change. The guest must be off the lot first. EA then ends the visit by itself in some paths (`GuestLeftLot`).

**Side effects of `Exit`** [verified unless marked]
- Both: removes the situation's own alarms, its autonomy desires, checks, walk style requests and situation-specific social options, and clears their callbacks. The participants lose their link to the situation.
- No teleport, no route home, no relationship or mood change in the `CleanUp` code read. Queued interactions are not cancelled: the method that cancels forced ones (`RemoveAllInteractionsFromThisSituation`) is not called by `Exit`.
- `VisitSituation`: sets one motive (commodity id 17774816, name not looked up) to 100 on the guest and on each host, NPCs only. Removes the hosts' short-term wish to socialize with the guest and the event listeners. If the guest is off the lot and no other member of its household is there, the guest loses its "greeted" state for the lot. Household Sims as hosts would lose links and social options too.
- `NpcParty`: removes the party motives of host, other hosts and guests (by stage), disposes the crasher reaction broadcasters (runs exit callbacks on every Sim they had seen), closes the player's invitation and attend notices, stops pending guest and host placement, and clears the static `sNpcParty`, even if that names another party.
- `NpcParty` always refreshes the lot's map tag for every Sim of the active household. No participant check prevents this. It is map UI only, not Sim state.

**Precondition for `situation_clear`.** Check everything first, then exit; refuse the whole situation if any item fails:
- The lot's household is not null, not the active one. (For a party on a community lot: no household is fine.)
- `VisitSituation`: `Guest` and every Sim in `mHosts`, `mMostFriendlyHost`.
- `NpcParty`: `Host` (not null, not destroyed), `OtherHosts`, `Guests`, `SimsWhoLeftParty`, `SimsWhoLeftEarly`, plus every entry of `GuestDescriptions` by its household. An invited household Sim is named only there until it arrives. Refuse if `mHandleCrashersBroadCasters` is not empty, because its callbacks can reach Sims that are no participants.
- Both: `SimsWithInteractions`, and the Sim fields of the `Child` chain.
- `DtScope` must return null for each Sim. It answers "no Sim" for null, so an unset optional field has to be skipped on purpose; a Sim without household is refused. Other situation types: refuse, their `CleanUp` was not read.

With this, no household, selected or unknown-scope Sim is a participant. [inferred from the fields above] For `NpcParty` the guarantee excludes the map tag refresh. If "touches nothing of the household" must hold literally, refuse `NpcParty`.

**Poll condition.** Right after the call: no entry in `sAllSituations` is the same object. For the lot: no entry with `Lot` equal to the lot, exited or not, on several polls in a row, with the guest off the lot. Still listed right after `Exit` means the cleanup threw: report the exception, do not fall back to `Dispose`. For a party, then wait more than 5 s (`DH.kKeepMemoS`).

**Is `VisitSituation` a plausible source of "a role, situation or service refers to the lot"?** Yes. [verified: possible] `CldScriptRefs` marks the `Lot` of every entry of `sAllSituations`. A visit puts itself there when it is made, with the visited lot, and an NPC walking onto another household's home is enough. [verified: limit] `Create` refuses community lots, the Sim's own home and homes without household, so a visit can never be the source on the festival lot. That Erin's visit was the source in the failed run stays [inferred]: the refusal text does not name the entry. Roles and service requests give the same text and are not cleared by `Exit`.

**Open:** one live call to confirm same-call removal and to see whether a cleanup throws; whether a load can leave the same situation in the list twice; the name of commodity 17774816; `OnExit` subscribers (only `Service.AddAssignment` and `Daycare.StartDaycareDay` found in this DLL, other DLLs not searched).

## situation_clear is built (2026-12-19), repros and queue still to do

`mods/ts3agent/src/plugin/Handlers/SituationClearHandlers.cs`, selftest `tools/selftest/situationclear/run.ts` (the real handler and the real `DtScope` against stand-in game types). Build `ts3agent.package.situationclear-1219-ea169` in builds.json, file `build/ea169/ts3agent.package` in this worktree (not staged in `game-copy`). Compiled and selftested, **never run in the game**. Claims: docs/51 section 875, static only. This section replaces item 1 of "Design of the three repros": there is no `festival` or `types` argument.

`situation_clear {lot: "<id, 0x id or name>", sim?: "<name or id>", poll?: true}`
- Clear: calls `Situation.Exit()` on every `VisitSituation` of the lot. All or nothing: one refusal ends none. The reply never throws for a refusal; check `refused`.
- Refused: the active household's lot, a lot without household, any participant `DtScope` does not clear, a visit without guest, a participant list or situation lot that cannot be read, any `NpcParty` on the lot.
- Reply: `found`, `exited`, `still_listed`, `refused` + `refused_why`, `errors` + `errors_what`, `listed` + `listed_types` (every situation type on the lot, exited ones too), `guests_on_lot` (the named Sim, else every Sim that does not live there).
- `poll: true` reads only; its `refused` is what a clear would answer. Roles and service requests give the same re-cloud refusal text and are not in this list.

**NpcParty is never ended**, because its cleanup refreshes the active household's map tags and closes the player's invitations. **The festival repro must therefore pick a Sim without a party.** A clear on the festival lot itself is always refused (no household); use it there as a poll only. The Sim's visit, if any, is on a home lot.

**Steps for claims-tied** (`far-claims-tied-sv`; numbers are today's, `farnpc` = 17, `tied-arm` = 18):
1. After 17, take the lot id from its answer `farnpc lot=0x... sim=...`. The step runner cannot hand it on today: its only such key, `keysFromPrev` (`tools/harness/repro.ts`), copies item keys. Add a small step key for it, or pass the lot by name from a fixed save.
2. `situation_clear {lot, poll: true}`: log it. `listed_types` shows whether a visit is the cause at all; this was only inferred for the failed run.
3. `situation_clear {lot}`: require `refused` 0, `errors` 0, `still_listed` 0, `exited` = `found`. `found` 0 is a valid answer (nothing to clear), not proof of the exit path. A refusal = HOLLOW.
4. Poll at least three times some seconds apart: `listed` 0 each time. `guests_on_lot` 0 as well, with one conflict to solve: step 20 needs the tied Sim's body on the lot. So the tied Sim must live there (a resident is no guest and gets no visit). If `farnpc` placed a non-resident, its visit comes back: pick again.
5. Then 18 to 20 unchanged. Proof is `romance:[1-9]` in step 20; a refusal with `a role, situation or service` = HOLLOW. Run the poll again before the control re-cloud (22), which must take the same Sim.

**Steps for festival** (`clouded-festival-sv`; re-clouds at 14, 21, 26), before each of the three:
1. `situation_clear {lot: <festival lot>, poll: true}`: log `listed_types` and `guests_on_lot`.
2. An `Npc...Party` in `listed_types`: do not clear; wait for its own end, or pick a Sim without a party. Still there at the timeout = HOLLOW.
3. A Sim routing there that has a visit on an NPC home: `situation_clear {lot: <that home>, sim: <Sim>}`, same checks as above.
4. Poll `listed` 0 and `guests_on_lot` 0 several times in a row, then the re-cloud. Proof: `recloud out lot=` for that lot.

Pin the fixes and asi as before; only the agent pin changes to the build above.

**Not proven:** removal inside the same call, no exception from a live cleanup, household state unchanged, and that a visit caused the refusal. Desires removed by `Exit` and `OnExit` subscribers in other DLLs were not checked for Sims outside the participant list.

## far-away: repro written, NOT RUN (branch `test/clouding-gap-faraway-1219`)

- **No ts3fixes change and no `situation_clear` needed.** The existing op `recloud:<A>,<B>,...` tries the next home after a refusal [verified: `RcOutList`, `RecloudCore.NextCandidate`], so `farnpc` is not used.
- `far-away-sv` now has six `recloud:` steps over six Sunset Valley homes after the clock step. Each step starts at another home: an "in flight" answer ends a step without trying the next home.
- Gate: after `away-arm` moves the camera, `takes + claims` must reach 3 within 60 s, else `FAIL: hollow repro`. `FnrAwayCount` leaves out player Sims.
- Queue: `tools/harness/queues/clouding-gap-faraway-1219.json` (rc1219d fold builds, no `gateWaived`). Selftest: `tools/selftest/farawayhomes/run.ts`.
- [inferred] The six lot ids come from the 2026-12-19 run log and from docs. That each one is an occupied home in this world, and that clouding three of them leaves three NPCs away, is not proven until a run. A wrong id is refused and the next one tried.
- If the run is HOLLOW: read the `recloud candidate` lines for the refusal reasons, then replace the refused homes.

## selftest-all failures of 12-19, 16:03 to 16:11

Two selftest-all runs overlapped in this worktree. `realism.ts --self-check` was a real failure: the `situation_clear` row in `gameplay-preconditions.csv` had gate `none`, while the handler calls `RequireLive()` first (for `poll` too). The row now says `live`. The nine compile tests failed on a csc call that exited 1 [verified] and all pass alone. Likely cause: both runs write the same `build/selftest/*.exe` [inferred: csc's message was not logged; two parallel `cloudedidentity` runs reproduce a failure, at the first csc call rather than the mutant one]. Run only one selftest-all per worktree. No full clean run exists for this branch yet.
