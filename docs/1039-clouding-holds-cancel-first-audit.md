# 1039: clouding holds audit vs the cancel-first rule (2026-12-21)

Static audit only: no build, no game run. Code read on `bugfix/far-claims-tied-wake-1221` at 42514a72c. Line numbers are from that head.

## Rule (2026-12-21)

1. Default: when Sims' actions, routes or situations keep a lot from clouding (loaded, held, refused, retried), cancel those Sims' actions so the lot clouds. First case done in 58837ae7e: `RcRouteCancelEarly` (CloudedRecloud.cs:830, counter 9590).
2. Hold or refuse only when household Sims (`IsPlayerSim`, `HouseholdExempt`, native `HhExempt`; selected and unknown scope count as household) act toward that lot.
3. Even for household Sims: a far lot stays clouded; it loads only when the camera looks at it or the household Sim is almost there.
4. Addition: when existing work handles a hold better than a cancel (far take, desim, carry into the cloud, finish or fake off-lot for non-household Sims, re-target, worker picks), use that: verdict BETTER-EXISTING.

Verdicts: CANCEL (convert to EA cancel), BETTER-EXISTING (use the named mechanism instead of a bare cancel), KEEP-HH (already household-only), KEEP-SAFETY (crash, save, object-state reason), UNCLEAR.

Evidence: V = read in code at this head; I = inferred (not traced to the end).

## A. Site table

| # | file:line | refusal / reason string | protects | current behaviour | verdict |
|---|---|---|---|---|---|
| 1 | CloudedCore.cs:576-596 `RecloudDecide` rules kActive, kHome, kHouseholdProperty, kHouseboat, kHouseholdNear, kSelectedNear | "active lot", "household home", "near a household Sim", "near the selected Sim" | household | refuse | KEEP-HH (V). Rule 3 may narrow kHouseholdNear for far lots (section B) |
| 2 | RecloudDecide kSimsOn, kSimRefers, kOccupied (lifted by `UnloadDesimCore.Lifts` when DesimClear=yes, UnloadDesimCore.cs:17) | "a Sim is on the lot", "a Sim refers to the lot" | any Sim | refused when unloaddesim off or the household walk reaches the lot; else ClearArea desims/far-takes NPCs | BETTER-EXISTING (V): ClearArea + `UdHandOff` far take (UnloadDesim.cs:97, 149). Gap: only when `ud` on and household walk complete; incomplete walk = unknown = refuse (KEEP-SAFETY for unknown scope) |
| 3 | RecloudDecide kOpenInteractions; set at CloudedRecloud.cs:446-449 | "an interaction targets the lot or its objects" | any Sim | an NPC with "exit slot" or "posture container" on the lot refuses even with ud on; with ud off any NPC queued target refuses | CANCEL (V): NPC posture/exit slot = EA cancel (or BETTER-EXISTING: UdStart's cancel+walk/fade already does it for on-lot NPCs; extend the exemption to exit slot / posture for non-household) |
| 4 | RecloudDecide kObjectsInUse; CloudedRecloud.cs:484-489 | "an object on the lot is in use" | any Sim | refuse on any user, household or NPC | CANCEL for NPC users (V). BETTER-EXISTING: frozen path `FpoResetScan` (CloudedFrozenPageOut.cs:711) already cancels/fades/resets NPC users; the non-frozen fact still refuses before it. Household user stays refuse |
| 5 | RecloudDecide kScriptRefers (`CldScriptFact`) | "a role, situation or service refers to the lot" | NPC roles/situations/services, no Sim present | refuse | UNCLEAR (I): no Sim action to cancel; role givers / services would lose their target. Candidate: end the NPC situation (EA `Exit`) if no household Sim is in it. Needs design |
| 6 | RecloudDecide kPendingRoutes; CloudedRecloud.cs:452-467 | "a route ends on or crosses the lot (household: ...)" | household (only `x.Household` sets it) | refuse | KEEP-HH (V); rule 3 applies when the lot is far (section B) |
| 7 | CloudedRecloud.cs:855 `RcRouteClear` UdTied | "a tied Sim routes to the lot: ... (retry)" | non-household Sim tied to household (pregnant, romance, guest, phone: FarSimRebuild.cs:144) | retry, no cancel | CANCEL route only, body kept (V for current code, I for safety): the tie protects the body, not the route. A guest heading to the household home never reaches here (home is kHome) |
| 8 | CloudedRecloud.cs:856 DhKeeps | "a Sim a running situation names routes to the lot: ... (retry)" | non-household when unloaddesimfar off; household | with UhOn: cancelled early (58837ae7e); without: retry | DONE when UhOn (V); CANCEL also when unloaddesimfar off (gate `RouteCancelsKeeper(hh, UhOn())` only needs `!hh`) |
| 9 | CloudedRecloud.cs:857 RtOurs | "a Sim routes to the lot: ... (retry)" (trigger never cancels an NPC, docs/416 §1) | any NPC | in-play trigger gives the lot up | CANCEL (V): docs/416 §1 "never cancel" predates the rule |
| 10 | CloudedRecloudTrigger.cs:358-392 `RtNpcHold`, called CloudedRecloud.cs:1567 and at commit :1611 | "a Sim is on the lot or heads there: ... (retry)", "a planned route crosses the lot ... (retry)" | any NPC | trigger refuses, cooldown, asks later | BETTER-EXISTING (V): let the trigger fall through to ClearArea + far take (on-lot / heading NPCs) and `RcRouteCancelEarly` (routes). Crossing-only route: CANCEL is overkill; `RtCrosses` pass-by allow (CloudedRecloud.cs:854) already exists, use re-target / ignore when the route only crosses |
| 11 | CloudedRecloud.cs:1568 + DesimReturn.cs:214 `KoHold` (clouddesimkeep) | "a resident is at home: <name>", "a removed resident waits to return: <name>" | NPC residents of an occupied home | the home stays loaded, no retry | BETTER-EXISTING (V): far take of the resident (`UdHandOff` -> `FarSurface.TakeForUnload`) and `DesimReturn` re-instantiation; KoHold exists to stop return-loops (docs/1003-era). UNCLEAR whether the loop risk is solved; check DesimReturn loop counters before converting |
| 12 | UnloadDesim.cs:74, UnloadDesimCore.cs:31 `KeepScope` odd | "keep <name>" (carried / carrying / in a vehicle NPC) | NPC in an odd state | lot stays loaded | KEEP-SAFETY (I): resetting a carrier or vehicle Sim has crashed before (UdOdd comment, docs/370 §42); convert only with a carry-safe cancel (put-down first). UNCLEAR |
| 13 | UnloadDesimCore.cs:37 kPageIn (ClearArea clouded=true) | "heading N" / pagein-for why=heading | NPC heading to an already clouded lot | the clouded lot pages in for an NPC | BETTER-EXISTING (V): teleport gate far arm (CloudedTeleportGate.cs:20-23) and `TgTripQueued` (UnloadDesim.cs:112) take unseen NPCs at trip start; seen NPCs still page in. Extend: seen NPC heading to a far clouded lot = re-target or cancel |
| 14 | UnloadDesim.cs:131 "on the clouded lot N" (DrOn) | NPC on a lot already out | NPC | keep in | KEEP-SAFETY (V): removing it would lose the Sim (comment at :130); far take handles it in CloudedArrive |
| 15 | UnloadDesim.cs:138 "desim in flight N", CloudedRecloud.cs:1573 "desim in flight (retry)", :140 "far in flight" | wait for fade / walk-off / far confirm | NPC removal in progress | retry | KEEP-SAFETY (V): transient, already cancel-based |
| 16 | CloudedRecloud.cs:873 "route cancel in flight N (retry)" | wait 2 s ceiling then fade | NPC | retry | KEEP-SAFETY (V): this is the cancel path itself |
| 17 | CloudedFrozenPageOut.cs:722 `HouseholdUser` | "frozen: household user ..." | household | refuse | KEEP-HH (V) |
| 18 | CloudedFrozenPageOut.cs:725 RtOurs user | "a Sim uses <obj>: ... (retry)" | NPC | trigger never cancels | CANCEL (V), same as #9 |
| 19 | CloudedFrozenPageOut.cs:733 UdTied user | "a tied Sim uses <obj> ... (retry)" | tied NPC | retry | CANCEL interaction only (I), body kept, as #7 |
| 20 | CloudedFrozenPageOut.cs:734 DhKeeps user | "a Sim a running situation names uses <obj> ... (retry)" | NPC in a situation | retry, no cancel, no fade | CANCEL (V): same change as 58837ae7e for object users (gate on `!IsPlayerSim`) |
| 21 | CloudedFrozenPageOut.cs:799 `FpoArriveCancel` | "household" / "npc arrives (retry)" | household arrival; NPC only for the trigger | F cancelled, lot stays live | KEEP-HH for household; NPC part CANCEL/BETTER-EXISTING via teleport gate Unloading hold (CloudedTeleportGate.cs:18) (V) |
| 22 | CloudedRecloud.cs:930-939 `RcObjectsRefusal` "in use" | "object X: in use" | any user | refuse | CANCEL for NPC users (V), as #4 |
| 23 | CloudedRecloud.cs:941-944 "held by a Sim", "in a Sim's inventory" | object leaves with a Sim | object state | refuse | KEEP-SAFETY (V): the drop would destroy an object a live Sim holds. For an NPC carrier: BETTER-EXISTING = far take with carry (CloudedCarry.cs, I) |
| 24 | CloudedRecloud.cs:927 "a Sim" in the vector | Sim object in the lot vector | any | refuse | KEEP-SAFETY (V): should not happen after ClearArea |
| 25 | CloudedOwnedHold.cs:43 `OhRefusal`, CloudedCore `HeldGate` kHouseholdHeld | "household Sims or household-owned objects on the lot" | household | refuse | KEEP-HH (V) |
| 26 | CloudedRecloud.cs:1588 "kept object gone after the spawn gate (retry)"; :1599 census moved while frozen; :746 walk stale | object/census changes | save/page integrity | retry | KEEP-SAFETY (V) |
| 27 | CloudedFestivalLots.cs:113 `FlRefusal`, `RcFestivalRefusal` | "festival ..." | festival window objects and NPC crowds | refuse | UNCLEAR (I): festival NPCs could be cancelled, but the festival state is lot-bound (docs/370 §161 M4) |
| 28 | CloudedAlarmCarry.cs:378 `AcRunning`, AlarmCarryCore.cs:34 | "a yielding alarm is running ..." | script callback on the stack | refuse/retry | KEEP-SAFETY (V): destroying objects under a running callback |
| 29 | CloudedRabbitHoleLive.cs:357, :581 `RhRecloudGate` | "rabbit-hole cloud kept: N household, selected or unknown-scope Sim(s) inside" / map tag | household inside; map tag | refuse | KEEP-HH (V); map-tag part KEEP-SAFETY |
| 30 | CloudedHousehold.cs:86-105 `HpMust` | kSimRefers "route <who>", kCameraNear "camera eye" | household routes, camera | clouded lot is paged back in / kept | KEEP-HH (V); this is the rule-3 site (section B) |
| 31 | CloudedPreload.cs:13-21 `PlHeld` | ring member (household anchor, route end, camera) | household | re-cloud refuses ring members | KEEP-HH (V); rule 3 narrows the ring for far lots |
| 32 | CloudedArrive.cs:16-17 | household arrival pages in sync; NPC far take else page-in | household / NPC | page-in | KEEP-HH for household; NPC page-in fallback = BETTER-EXISTING far take already first (V) |
| 33 | CloudedTeleportGate.cs:17-18 Loading / Unloading hold (60 s ceiling) | HELD | any Sim placement | hold | KEEP-SAFETY (V): no placement on a half-built lot |
| 34 | CloudedCore.cs:996 `sStRcTransient` stone retry | retry list | as the rules | retry | follows rules 1-3; no change of its own (V) |
| 35 | `RcRouteClear` and `FpoResetScan`, `UdNoReturn` (2026-12-22, docs/handoff/fold-fade-odd-1222.md) | "a role Sim, genie or imaginary friend routes to the lot / uses <obj>: ... (retry)" | role NPC, genie, imaginary friend | cancelled first, refused only where the fade would come; the cancel is kept 10 min across reruns | KEEP-SAFETY (V): our return never makes the body again |

Not audited in depth (time): CloudedTravelHold.cs, FarHold*.cs, CloudedSaveGuard.cs, CloudedRecloudKeep.cs, CloudedVenueGate.cs, native ts3native gates, docs/1024 table cross-check. They are listed for a second pass.

Counts (34 rows, primary verdict): CANCEL 9 (#3, 4, 7, 8, 9, 18, 19, 20, 22), BETTER-EXISTING 6 (#2, 10, 11, 13, 21, 32), KEEP-HH 7 (#1, 6, 17, 25, 29, 30, 31), KEEP-SAFETY 9 (#14, 15, 16, 23, 24, 26, 28, 33, 34), UNCLEAR 3 (#5, 12, 27). #21 and #32 keep their household part.

## B. Rule 3 feasibility: partly yes

Existing pieces (V unless marked):
- Camera: `kCameraNear` with the docs/1007 ring (CloudedCore.cs ~965, LOD distance x 1.415 + 32 m, min 250 m); `HpMust` eye check (CloudedHousehold.cs:101); unseen tests `TownieUnseen`, `UfPosUnseen` (DesimReturn.cs:207).
- Household route geometry: `HpSeg` route segments and `SegHitsBox` (CloudedHousehold.cs:80-99); route end as a preload anchor with ETA order (CloudedPreload.cs:15-17, PreloadCore).
- Arrival: `CaArrive` sync page-in at Sim.InternalOnSetLotCurrent (CloudedArrive.cs:11-17); the H2 queue-insert hook pages the destination in when a household Sim queues a visit (CloudedArrive.cs:161-163, docs/391 MP-2); teleport gate Loading hold (CloudedTeleportGate.cs:17).
- Page-in seam with sliced loads: `PsRequest / PsCancel / PsStep` (CloudedPageInSeam.cs), page-in cost data (CloudedPageInCost.cs).

What is missing: today a household route reaching a clouded lot pages it in at once (HpMust kSimRefers on any segment hit; H2 at queue insert). Rule 3 needs: (a) H2 and HpMust to defer the page-in while the lot is far from the Sim and off camera; (b) a trigger "ETA <= T or distance <= R" per household router, reusing PreloadCore's ETA order; (c) the camera ring as the other trigger; (d) a hard backstop: `CaArrive` sync page-in stays (Sim never stands on an unloaded lot), teleport gate Loading hold stays.

Risks: arrival before the sliced load finishes = a sync page-in hitch at arrival (measured cost: CloudedPageInCost; inferred 0.85 ms/object, CloudedCore kMsPerObject); route target objects absent while clouded: EA's interaction targets an object on the lot (VisitLot targets the lot, fine; "use object X on lot" needs X live): such interactions must keep today's immediate page-in (I); a route planned against a clouded lot has no lot footprint/portals (I: the route ends at the lot edge and re-plans after page-in; verify live). Household rule: this is a defer of a load, not a teleport, fake or save change, so allowed for household Sims (docs/1024).

Effort: (a)-(c) 2-4 h agent build + selftest; 1-2 live jobs (~15 min each) for hitch-at-arrival and object-target interactions.

## C. Build order

1. One switch-gated CANCEL change for NPC users and routes: #8 without UhOn, #20, #9/#18 (drop docs/416 §1 "never cancel"), #3/#4/#22 for NPC users, using the existing `RecloudCore.RouteStep` cancel/wait/fade path and `FpoResetScan` (~1-2 h, 1 live job).
2. BETTER-EXISTING #10: in-play trigger falls through to ClearArea + far take instead of `RtNpcHold` refusal (~1 h + 1 job).
3. Tied Sims #7/#19: cancel the interaction, keep the body (~30 min + repro with a pregnant / romance NPC).
4. #13 seen NPC heading to a clouded far lot: re-target or cancel instead of page-in (~1 h).
5. Rule 3 (section B) (~2-4 h + 2 jobs).
6. Design pass for UNCLEAR #5, #11, #12, #27 (Opus/Fable, ~1 h).
7. Second audit pass over the files listed as not audited.
