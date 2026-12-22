# 2164: NPC mermaids called to a dive lot go home when the trip fails (`mermaidgohome`)

Date 2026-12-22. Status: built from code, offline checks pass, NOT RUN in game. Switch `mermaidgohome` (tuning `kMermaidGoHome`), **default ON** (owner rule 2026-12-22 for water and beach fixes; also a stuck-NPC cleanup through EA's own path). Counters 28704-28708 (block 28704-28711). This one fix covers both cases: the refused queue add (lead "late-eps 1221 #5", no fix for it existed on upstream/main or any origin branch on 2026-12-22) and the failed trip (lead "water-beach 1222 B4").

## 1. Cause [verified, decompiled `NPCMermaidManager`, `GoHereAndScubaDive`, `ScubaDive`, `Sim`]

- A selectable Sim's `ScubaDive.Run` calls `NPCMermaidManager.RequestNPCMermaidToDiveLot(lot)`; a one-minute alarm runs `HandleNPCMermaidRequests`, which calls `BringMermaidTowniesToDiveLot(lotId)` and stores the number it returns as the lot's request count.
- `BringMermaidTowniesToDiveLot` takes free members of the homeless Mermaid household (`GetValidMermaidVisitors`), instantiates each outside the lot (`InstantiateMermaidOutsideLot`, `FindPlaceOutsideLot`) and queues `GoHereAndScubaDive` (RequiredNPCBehavior, not cancellable by the player) to the lot centre. When `InteractionQueue.Add` returns false, the else branch is empty.
- `GoHereAndScubaDive.Run` pushes `SwimHere` (mermaid) or `BoatHere` as a continuation, made with `CreateInstanceWithCallbacks(..., null, Completed, null)`: a completion callback (push `ScubaDive`) and no failure callback. A refused push, a failed route or a cancel ends the trip through `InteractionInstance.CallCallbackOnFailure` with nothing behind it.
- Nothing sends the mermaid away afterwards: she has no role or situation, and `Sim.InternalOnSetLotCurrent` sets the GoHome motive to 100 for a Sim without a home lot, so autonomy never picks Go Home. She stays outside the dive lot until the world unloads.
- The lot's request count only drops in `ScubaDive.Run` (`ClearNPCMermaidToDiveLotRequest`, Mermaid household on arrival). A failed trip keeps its share until a later request's recount resets it.

## 2. Fix

`MermaidGoHome.cs`, two whole-method swaps with stubs, installed from `ApplyTuned` only when `kMermaidGoHome` is True at load:

- `NPCMermaidManager.BringMermaidTowniesToDiveLot` (outer wrap): before EA's body, EA's `GetValidMermaidVisitors()`; after it, each of those Sims now in the world is one this call brought. Her `GoHereAndScubaDive` goes into a per-Sim table (Sim -> that interaction, lot id). A brought Sim without one (EA's `Add` refused it) is sent home at once (counter 28705).
- `InteractionInstance.CallCallbackOnFailure` (callee, scoped by the table): after EA's body, with an empty table it returns at once; else, when the failing interaction is the noted `GoHereAndScubaDive` itself or the swim it pushed (an `IopWithCallbacks` whose completion callback's target is that `GoHereAndScubaDive`), the entry is dropped and the Sim is sent home (counter 28704).
- Sending home runs on the next tick (a one-shot task, outside the queue code that fired the failure): EA's `NPCMermaidManager.ClearNPCMermaidToDiveLotRequest(lot)` for a failed trip (as `ScubaDive.Run` does on arrival), then EA's `Sim.MakeSimGoHome(sim, false)` (homeless: `GoToVirtualHome`, EA's walk away and fade). No teleport.
- Scope: NPCs only. A household, selected or unknown-scope Sim (`IsPlayerSim`) is never touched; the Mermaid household is never played. Player orders are not touched (only interactions this hook noted match).

Not done (lead B4 idea): aiming the trip at the calling diver when the lot centre is not sea. That would change EA's destination; left as a lead.

Differs from EA: a stranded NPC mermaid walks or swims away instead of standing outside the dive lot; the next diver's request can call new mermaids.

## 3. Counters and checks

| Slot | Meaning |
|---|---|
| 28704 | sent home after a failed trip (on) |
| 28705 | sent home after a refused queue add (on) |
| 28706 | would send home (switch off at runtime, hooks installed) |
| 28707 | errors |
| 28708 | trips noted |

`Fixes.MermaidGoHomeCheck run|result` (`MermaidGoHomeChecks.cs`): `run` checks the decision and trip-match rows; `result` logs one line `mermaidgohome result (switch on|off): would 28706=<n>, fixed trip 28704=<n>, fixed add 28705=<n>, noted 28708=<n>, errors 28707=<n>`. Agent dump keys `mermaidgohome_trip/_add/_would/_errors/_noted`.

## 4. Forced repro

`tools/harness/repros.json` `mermaidgohome-force`, queue `tools/harness/queues/force-mermaidgohome-1222.json` (Baseline-IP-Spring, default package). Agent step `mermaidgohome_force` (`ForceMermaidGoHomeHandlers.cs`): setup picks a dive lot with fewer than two mermaid townies and makes sure a Mermaid household member is free (EA's `RefreshMermaidHousehold` when none is); trigger calls EA's `BringMermaidTowniesToDiveLot` once and cancels each brought mermaid's `GoHereAndScubaDive` at once (EA's failure path); read after 5 s: off `verdict: BROKEN` (would 28706 up, she stands), on `verdict: FIXED` (sent home 28704 up, Go To Virtual Home queued or gone); errors 0. The refused-add case (28705) is not forced: no script call makes the queue refuse a fresh RequiredNPCBehavior push; it is counted in natural play.

## 5. Cost and unbounded worlds

`CallCallbackOnFailure` runs for every failed interaction; with no noted trip (almost always) the hook returns after one count test. The table holds at most the Mermaid household's members and is pruned on each call of the outer hook. No world-size constants.
