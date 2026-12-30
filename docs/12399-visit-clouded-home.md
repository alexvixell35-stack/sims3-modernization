# 12399 visit a clouded home (cloudedvisit), arrival hitch, new-game start

Branch `bugfix/visit-home-1230`, 2026-12-30. Status: built, offline tests run, NOT run in game. Design base 5daaec4581; the text below is the design as written, before the code.
As built: `mods/ts3fixes/src/VisitWant.cs`, notes in `docs/handoff/visit-home-1230.md`, queue `tools/harness/queues/visit-home-1230-ea.json`, set `visit-home-1230c-ea169`.


Paths are under mods/ts3fixes/src. [code] = read in source. [inferred] / [unverified] = not proven.

## A. Scope first: where the greyed visit can come from
- Game-started page-outs keep a home with an NPC on it (RtStay, CloudedRecloud.cs:1833-1919) [code].
- The born path does not remove a Sim standing on the lot (see C) [code].
- Left over: a resident with no Sim from a save load (sUdRsLater, no claim: never pages his home in), a claim from an
  earlier removal (harness op, save cycle), then `clouddesimkeep` off (DesimReturn.cs:157-166) [code].
- How often a player meets this in normal play is [unverified]. It is likely much rarer than the problem statement says.
- Far-Sim residents (DrFar): covered by step 7 below.

## A. Design: a "visit wanted" flag, the existing desim return does the work
1. Hook `VisitLot.Definition.Test(Sim, Lot, bool, ref GreyedOutTooltipCallback)`. Same patch as cae608db0 VisitHold.cs:36.
   Return EA's answer unchanged. If refused, the actor is a player Sim, not autonomous, and sUdRsLater or sDs has a
   resident of the target (KoLivesAt): set sVisitLot = target.LotId, sVisitUntil = now + 30 s.
2. DrTick (DesimReturn.cs:105): move the first entry of sVisitLot to the front of sUdRsLater before the loop.
3. DrOne (DesimReturn.cs:157): `keep = RetLoadsHome(..) || hid == sVisitLot`. The page-in is then the existing one
   (SpiWantLot, sliced; CbPageIn without slicing) and the make is UdRsInstantiate (UnloadDesim.cs:516).
4. Keep the home loaded until the flag ends: RtStay hold "visit wanted" at CloudedRecloud.cs:1833/1840/1919.
5. Clear the flag in DrReset (DesimReturn.cs:51) and on expiry. Memory only, nothing in a save.
6. Switch `cloudedvisit`, ON by default (Instantiator.cs ~1307, Fixes.cs ~3002). Off = today (control arm).

Result: the first menu is still greyed. A second opening, a few seconds later, is enabled, judged by EA's own test.
7. Far-held resident (shipped `unloaddesimfar`). `RetClaim` refuses his claim, so steps 2-3 never see him. `VstFar`
   (VisitWant.cs, from DrTick while a want lives) pages the wanted home in (`UD.VisitFar`), then ends the hold with
   far-Sim's own `Ft4Wake(d, KNear)`: far-Sim drops its record and builds the Sim at its stored spot. No new return
   path or switch. Needed because `unloaddesimhomewake` ships OFF; the only other wake is the camera radius [code].

No block, dialog, wait, faked result or teleport of household or selected Sims (they are never on the list;
`DrReturnable` refuses household, selected and unknown scope in step 7).

Why not in the same call: the make needs LaterReady (UnloadDesimCore.cs:487), false until the post-page-in checks
(sCbChecks, CloudedBorn.cs:1907/2192) are done. Making a Sim inside Test right after a synchronous page-in skips that
rule and adds a menu hitch. If first-open is a must, that is a separate in-game probe.

No pop-in: DrOne's camera gate stays (FrbWaits / DrUnseen, DesimReturn.cs:157). With the camera on the home the make
waits. FrbWaits gives up after kFrbWaitS (UnloadDesimCore.cs:574) and builds at the least visible spot (existing rule).

## Edge cases
| Case | Behaviour |
|---|---|
| Two-lot houseboat | KoLivesAt takes DsHome or VirtualLotHome. DrOne pages DsHome; if the menu lot is the other one, pass the target to the page-in too [unverified] |
| Apartments | only if the unit uses VisitLot.Definition [unverified]; other definitions stay as today |
| Resident at work | has no claim (or EA's test refuses him): greyed, which is true |
| Away (boarding school, passport, placeholder) | UdAway: wait-away, stays greyed |
| Far-Sim holds him | step 7: home pages in, far-Sim wakes him; a take still fading is met on a later pass |
| Page-in or make fails | existing backoff, DrFail retries; flag expires; greyed as today |
| Paused / build mode | DrHeld: nothing happens until unpause; menu opened in pause stays greyed |
| Menu on a second home | the last one wins (one flag) |
| Phone invite, go-with, story orders | not this test: out of scope |

## Pre-mortem (it shipped and failed)
- "Still greyed": players do not reopen the menu. Log line "visit wanted" / "made ... " shows the delay.
- "Still greyed": another refusal (nobody answers, asleep is not a refusal).
- Far wake: the spot stored at the take is not on the home (taken away from it): he is built there and stays greyed, as in EA.
- Far wake: the Sim is made twice. Guarded by `Ft4Wake` (`HasSim`, `Going`) being the only maker used.
- Far wake: every spot seen (`farrebuildunseen`) delays it up to 20 s of the 30 s want.
- Sim appears at the door on screen after the kFrbWaitS give-up.
- Patch of a nested Definition.Test fails to install: TunedLog must report it; the repro asserts the hook ran.

## C. New game: resident on a born lot (the reported removal does not happen at default switches)
- Born path: CloudedBorn.cs:2918 calls UdLive, which calls ClearArea(lot, "born", clouded=true) (UnloadDesim.cs:689) [code].
- An NPC on the lot classifies kDestroy / kWalkOff, goes to `touch`, and UnloadDesim.cs:137
  `if (clouded && touch.Count > 0 && DrOn()) return false` refuses before any removal. The lot is paged in [code].
  A heading Sim gives kPageIn (UnloadDesimCore.cs:95): refused too. DrOn = clouddesimreturn (ON) + unloaddesim.
- The stay check is already there, inside ClearArea, not as RtStay. No code change for C.
- Only two ClearArea callers (689, CloudedRecloud.cs:1838), so houseboat paths meet the same guard [inferred].
- Memory: EA instantiates every NPC household at home at a new game (docs/370 sec. 12.4, 37 / 24 lots). Those homes load.
  That is today's behaviour, so no further loss; the gain at start is vacant and community lots. Born lots are not
  re-left out here; the normal re-cloud still refuses an occupied home.
- Only with clouddesimreturn OFF does the born path remove them. Then: same SimDescription (id), inventory stashed
  (UdFade, UnloadDesim.cs:198) [code]; career lives on the description [inferred]; motives are not stashed, so needs come
  back as EA's new-Sim defaults [inferred]; position is the home entry point or a far spot, not the old one [code :516].

## Files and estimated lines
| File | Lines |
|---|---|
| new VisitWant.cs (patch, TestHook/TestOrig, flag, harness op `visittest:<lotId>`: Test only, no queue) | +55 |
| DesimReturn.cs (front move, keep, reset) | +8 |
| CloudedRecloud.cs (hold) | +3 |
| UnloadDesimCore.cs (pure VisitWants(on, auto, player, hasResident), VisitLive(now, until)) | +6 |
| Instantiator.cs, Fixes.cs (switch, apply call, harness dispatch) | +6 |
| existing pure test + tools/selftest-pure.txt | +15 |
| tools/harness/repros.json (A, B, C) | +90 |
Switch lists, tunable XML or registry entries may be required by gates [unverified].

## Offline tests
Truth table of VisitWants (off, autonomous, non-player, no resident = false); VisitLive expiry; RetStep with keep=true
on a clouded home gives kRetPageIn, keep=false gives kRetHome. One mutant each.

## EA repro A (two arms: cloudedvisit off, then on)
Why `visittest`: a refused `sim_visit_lot` still passes VnQueue.InsertHook (CloudedVenues.cs:320), whose SpiQueueWant
may page the home in by itself and spoil the control. A greyed menu entry is never ordered by a player.
1. Load Sunset Valley clouded (existing clouded prefix jobs). `clouddesimkeep` off (default).
2. Pick an NPC home with one adult at home; record full name and SimDescriptionId (read op: name [unverified]).
3. Camera far from it (`camera`, exists). `reflect_call CloudedBornCheck "recloud:<lotId>"`, `recloud-poll` (exists;
   harness ops are not held by RtStay). Check `desimreturn` (exists): removed+1, the lot is out.
4. `visittest` -> refused (greyed), both arms. Wait 20 s. `visittest` again.
   Control: still refused, desimreturn back unchanged. Fix: allowed, back+1, log "pagein home=" and "made sim=".
5. Fix arm: `sim_visit_lot {autonomous:false, lot:"lot:<id>"}` (exists) -> queued:true.
6. Same Sim: a Sim with the recorded SimDescriptionId is on that lot; one description of that name; career unchanged.
   Control for pop-in: step 4 once with the camera on the home; record the make time and the screen.
7. If step 3 leaves no claim (far-Sim took him), set unloaddesimfar off for both arms and say so.

## Queue visit-home-1230-ea (what a run answers)
- Off and on arm, both far-Sim off (`unloaddesimfar:false`; shipped is true): with the same removed resident, the visit
  stays greyed without `cloudedvisit` and is paged in, allowed and visited with it. The on arm waits for `pagein home=`
  before the camera moves, so the camera cannot be the cause. The off arm ends by moving the camera to the home and
  recording `visittest:again` (no required value).
- `visit-home-shipped-1230` (`unloaddesimfar:true`): does the fix work for players. It records whether
  `visittest:claim` finds a home and the `allowed=` answer, and requires neither. No home claimed: HOLLOW, not PASS.
  A PASS means "recorded": read the step log for the answer.
- The home-again check compares `LotId` (read as a JSON number, so ids closer than double precision would look equal).

## EA job B (measure only, no code)
CaArrive already logs the page-in time in ms (CloudedArrive.cs:67, `clouded-arrive:` line) [code].
1. Clouded Sunset Valley. 5 times: put the selected Sim on a clouded lot (`cloudedborn arrive hh`, `arrive-poll`: in
   the mod, no repro job uses them yet), mix of small home, large home, community lot; wait 15 s between.
2. Capture frame times around each call (tools/harness/frame-times.js [usage unverified]); report ms and worst frame.
3. Real trip once: `own_vehicle`, `sim_visit_lot {vehicle:true, autonomous:false}` to a far lot. Record whether any
   `clouded-arrive:` line appears (the queue hook may have paged the lot in before arrival) and its ms.
The ms value covers the synchronous call only; the worst frame also shows work that follows it.

## EA repro C (new game, guard test, passes today)
1. New game Sunset Valley with born clouding (existing new-game prefix). At start pick an NPC resident on his home.
2. Record SimDescriptionId, needs, career, position; run 2 sim-hours, camera far.
3. Assert: lot not in the born list; same id on the lot; needs not reset to defaults; career equal; `visittest` allowed
   (or refused for an EA reason: nobody home because he left for work, record it). No `clouded-desim: fade` line for him.
4. Record born lots left (`cloudedborn status`) as the memory number.

## In the harness today / missing
Exists: clouded load and new-game prefixes, camera, recloud / recloud-poll, desimhome, desimreturn, status,
sim_visit_lot (returns queued / test / why), own_vehicle, arrive hh / arrive-poll (mod side).
Missing: `visittest` op, a read of a Sim's id / needs / career (not searched), jobs A, B, C.

## Static review
Result of the review of 004ca897f8: rules PASS, tests strengthened (proving repros). Open: everything marked [unverified] above; no in-game run; steps never tried before this queue are the camera-on-home arrival wait and the re-cloud after a visit (the latter waits for the selected Sim to walk home first).

Step 7 (far-held resident), static review by the author only: scope via `DrReturnable`, hold ended only by `Ft4Wake`,
returns at once without a live want, memory only. Selftest cases "visit far" pass. NOT run in game; queue
visit-home-1230-ea does not assert a far-held resident [unverified].

### 2026-12-30 review fixes (set `visit-home-1230c-ea169`)

Design:
- The last wanted lot takes a new want while its home is in (`VisitRecord`): page-in plus the camera wait can outlast
  30 s. `sVstLot` is cleared by `VstReset` (via `UdReset`) at both world resets (load / travel) [verified: CloudedBorn.cs].
- A far hold's own placeholder on the home no longer counts as away (`VisitAway`); school, vacation and passport do.
  A clouded home normally has none, because unload takes NPC placeholders [verified: `PlaceholderOnUnload` caller],
  so this guards a rare case.
- Test op `visittest:claimfar` (argument of the existing `reflect_call`, no new agent command). `visit-home-shipped-1230`
  now requires the `far wake for=` line and `visittest:again` `allowed=1` for the same lot id before the camera moves,
  after a second click. No far-held resident: HOLLOW. This replaces "requires neither" above.

Pre-mortem: (1) a home EA refuses for another reason renews the want every 30 s and keeps it from game-started
re-clouds while the player keeps opening that menu; (2) the renewed want wakes a far-held resident of that home, which is
what the click asked for; (3) the claimed resident wakes before the second click, so the far wake line is from the first
want: the log match still holds; (4) `IsResidentialLot` filter claims nothing: HOLLOW, not PASS.

Static review (author): scope unchanged (`DrReturnable`, hold ended only by `Ft4Wake`), cheap early return kept,
no allocation added to the menu test, memory only. Selftest unloaddesim passes. NOT run in game.
