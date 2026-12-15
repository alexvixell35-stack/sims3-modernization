# 1002. World liveness with clouding and far-sim ON: EA's sources, our gaps, fixes, measurement (2026-12-11)

Static audit only, nothing built or run. Ledger §829. Requirement (Rodney 2026-12-11): with clouding and far-sim ON the
world must look as lively as vanilla, by ratio, not exactly: Sims still visit the household, walk between lots, and fill
venues, parks and streets. Household exemption unchanged (CLAUDE.md, docs/271).

Managed paths are under `game-copy/decompiled/Sims3GameplaySystems/` (local only). Takeover-lane paths are on
`feature/far-sim-takeover-1211` (dev, worktree `.claude/worktrees/far-sim-takeover-1211`).

## 1. EA's liveness sources and what their pickers need

Key fact: everything that makes a Sim *do* something on its own (meta autonomy: go to a venue, a park, visit a lot) is
run by `Sim.Autonomy` (`Sims3.Gameplay.Actors/Sim.cs:46289`), a component of the instantiated `Sim` [verified]. A
`SimDescription` with `CreatedSim == null` never runs autonomy. Pickers that take a `SimDescription` and call
`SimDescription.Instantiate` themselves stay open to far Sims (the instantiate is the go-live, FarTake.cs header
`:20-24` on the takeover lane) [verified].

| # | Source | Picker / file:line | Pool | Far Sims eligible today? |
|---|---|---|---|---|
| S1 | Autonomous visits to the household (`VisitLot` meta interaction, `VisitSituation.Create` at arrival from `Sim.LotChanged`) | `Core/VisitLot.cs:24` (`MetaInteractionScoredByVenue`), `Actors/Sim.cs:53996`, `Situations/VisitSituation.cs:1522`; rate limits docs/347 §2 | instantiated only (autonomy) [verified] | **no** |
| S2 | Venue, park and community-lot population | `Autonomy/Autonomy.cs:2400-2409` `GetDesiredNumSimsForMetaObject`: desired count x `min(1, LotManager.Actors.Count / GetTotalSimsRequired(h))`; total = sum of desired over `Autonomy.PublicMetaObjects` (`Autonomy/MetaAutonomyManager.cs:995-1036`, hourly alarm `Autonomy.cs:716`); occupancy read `Core/Lot.cs:1128` `NumSimsGoingToOrAtThisLot` | instantiated only; **the target itself shrinks with the live actor count** [verified] | **no**, and the remaining live Sims are also sent less |
| S3 | EA's venue filler (retired service Sims hang around community lots / parks) | `Services/FakeMetaAutonomy.cs:263-285` (pool from service pools), `:293-330` `FindAssignment` (community lots with meta rabbit holes, parks; `kMaxNumAssignedSims` = 1, `:58`) | service pool `SimDescription`s, built by the service | yes (own pool) [verified]; lot list from `LotManager.AllLots`, clouded venue handled by H5 (docs/370 §43, row at docs/370:1566) |
| S4 | Street pedestrians / walkbys | no walkby or pedestrian manager class exists (grep of Systems + Objects for WalkBy / Pedestrian / Stroll managers: only stroller objects) [verified]; street life = live NPCs routing between lots (S1, S2, S3), services, roles, cars (`TrafficManager`, docs/584 row 5) | instantiated only | **no** (a far Sim never walks a street) |
| S5 | Household-thrown party guests | `Situations/HouseParty.cs:308-313` (`CreatedSim`, else `Instantiate(Parent.Lot)`) | `SimDescription` | yes [verified] |
| S6 | NPC party invites to the household | host: `Situations/NpcParty.cs:1170-1192` (`host = host2.CreatedSim; if null return false`, `:1187-1190`); candidate hosts from the household's relationships `:1195-1233`; guests instantiated at the host home `:2534-2538` | host instantiated only, guests any | **host no** [verified], guests yes |
| S7 | Play dates | `ChildAndTeenUpdates/PlayDateManager.cs:240-243`, `:256` | `SimDescription` | yes [verified] |
| S8 | Role Sims (venue staff, explorers, servobots) | `Roles/RoleManagerTask.cs:454-466` (`Role.IsSimValidForAnyRole` / `IsSimGoodForRole` over descriptions), `:434`, `:441` instantiate | `SimDescription` | yes [verified]; role start instantiates (docs/324:397) |
| S9 | Phone invites, social worker and other services | `Objects.Electronics/Phone.cs` (10 instantiate sites), `Services/SocialWorker*Situation.cs` (2 each); far read sites docs/342 | `SimDescription` / service pool | yes [verified for the instantiate sites; the far-read UI rows are docs/342] |
| S10 | EA story progression | `StoryProgression/*.cs` (CreatedSim read in 10 files, 1-3 each, for move/kill side effects) | households and descriptions | yes, not instantiation-driven [verified by grep]; NRaas SP overrides: docs/347 §3 |

## 2. Our features that shrink the pools

The mechanism is one: a Sim that is far, de-sim'd or held is out of `LotManager.Actors`. That removes it from S1, S2,
S4 and S6-host, **and** lowers S2's target for every venue in proportion (`Autonomy.cs:2407`). Nothing re-adds it
when a picker would have wanted it: T4 records go live on camera approach, scope, age, wake-first, save or switch-off
(FarTake.cs `:20-24`), or when EA itself calls `SimDescription.Instantiate` (S5-S9), never for S1/S2/S4/S6-host
[verified on the takeover lane: no picker trigger in FarTake.cs / FarSimT4.cs; FarSimShadow.cs is compare-only].

| Feature | Effect on liveness | Shrinks pool | Blocks a visit | Delays go-live |
|---|---|---|---|---|
| Far-sim T3/T4 (docs/324, FS-16; `farhold`, `farsimt4`) | far NPCs never run autonomy: no autonomous visits, no venue trips, no street walks; S2 target drops by live/total | yes (S1, S2, S4, S6) | yes (S1: autonomous visits by far friends never start) | yes (only camera approach wakes) |
| `unloaddesim` stub / far take (docs/385) | Sims on an unloading lot walk off and fade or are taken far | yes | no | n/a |
| Clouded NPC homes + held at load (`cloudedsaveloadnpc`, `UhHoldAtLoad`, takeover lane) | residents of out homes start far: from load on, `Actors.Count` is low | yes, largest at load [inferred, size per world unmeasured] | yes (as far-sim) | yes |
| S4 `unloaddesimfarblock` (FarTake.cs `:199-206`, `UnloadDesimCore.cs:94`) | a visitor taken while its visited lot clouds out is held far at its home entry, not at its spot | yes (it joins the far pool) | **not a household visit**: `HoldAtHome` needs home != visited lot and clouded lots are never the household's [verified `:94`; the "never household lot" part is the clouded mark rule, docs/370]; it **ends an NPC-lot visit early**: after a page-in of that lot the visitor is gone, vanilla keeps it for the rest of the stay (min stay 1 h, `VisitSituation.cs:838`) | the Sim's go-live moves to its home edge |
| Clouded venues (`kCloudedVenues`, docs/370 §43) | a paged-out venue drops from the meta-object set until a destination hook (H1-H10) pages it in [inferred] | lowers `GetTotalSimsRequired`, which partly offsets the actor drop | no (H hooks page in at pick) [inferred] | page-in latency |
| Throttles: `autliveguard` (registry 538-541), docs/144 unseen throttle (OFF), go-live unseen-only (docs/222) | fewer or later autonomy searches for unseen Sims | no | can delay S1/S2 picks [inferred] | yes |

S4 verdict: not a household-visit block; it is one more path into the far pool and it cuts NPC-lot visits short. It ships
ON only after the §4 ratio holds with S4 ON vs S4 OFF (note for the takeover lane, §5).

## 3. Fixes (worst gap first)

All keep household, selected and unknown-scope Sims untouched (they are never far: FarTake.cs header). Every go-live
below uses the exact path (`SimDescription.Instantiate(Vector3)` at an unseen edge, docs/222, docs/355), so a picked far
Sim is a real Sim from then on.

1. **G1 S2 venue / park population and S4 streets (worst: world-wide, every hour).** Far model `FarVenue` blocks
   (docs/345 state 7, switch `farsimvenue`, today shadow-only in FarSimShadow.cs) go live when the venue is within the
   clouding radius of the camera or a household Sim: enqueue go-live at the venue lot edge, unseen, and push EA's own
   venue meta interaction. `FarTransit` blocks whose straight line crosses the camera radius go live at the radius edge
   and walk the rest (street life). Budget: docs/325 (one instantiation per 3 sim frames). Stand-in if the budget is
   exceeded: none needed for the ratio, because the S2 scaling (`Autonomy.cs:2407`) already redistributes the live
   actors; the go-live count per hour is set so that live NPCs within the radius match vanilla's ratio (calibrate from
   §4 OFF runs).
2. **G2 S1 autonomous visits to the household.** Make the far model's `VisitProposed` live: rows T14/T16
   (FarSimModel.cs rows 14 and 16, switch `farsimvisit`), draw with EA's own limits (docs/347 §2.5: 3 days per visitor,
   24 h per household lot, `VisitPlayer` curve, `Lot.CommonVisitTest` as `ea_ok`), go live at the household lot's
   street edge unseen `PrebuildHours` before, then push `VisitLot`; EA creates the `VisitSituation` on arrival
   (docs/347 §2.1). Rate check against the arrivals counter (§4 L3).
3. **G3 S6 NPC party hosts.** Pre-hook on `NpcParty.GetAllParticipants` (`NpcParty.cs:1170`): when the chosen host is
   far, go live at its home first (the party pages that lot in anyway), then let EA continue. Small; parties are rare.
4. **G4 S4 `unloaddesimfarblock`.** Hold the taken visitor at the visited lot's spot until its EA leave time (visit
   start + min stay, `VisitSituation.cs:838`), then move the record to home. A page-in inside that window finds the
   visitor where vanilla would. Until built, ship S4 OFF unless §4's S4 pair passes.
5. **G5 Held at load.** Covered by G1/G2 once those exist; until then cap the share of held residents so the live
   NPC count stays at >= 0.9 of vanilla's at load (needs the L7 baseline).
6. **Throttles.** No change; measured by the same queue (they are in the ON arm).

## 4. Measurement

Existing counters: only `FarSimShadow.cs` `kFsEaVisits` (in the fixes-1780 block, NPC arrivals on the household home lot,
`:449`) and 1898 (arrival list size), both inside `farsimshadow` (default off, docs/354). No live-NPC-near-camera,
street or venue-occupancy counter exists (registry grep 2026-12-11) [verified].

New diagnostic switch `livecensus` (default off, read-only, household not touched), one sample per sim-10 min,
counters reserved at build time with `node tools/registry.ts reserve fixes 10`:

| Slot | Metric |
|---|---|
| L0 | samples |
| L1 | sum of live non-household NPCs within 60 m of the camera target |
| L2 | of L1, those on no lot or the world lot (street) |
| L3 | NPC arrivals on the household home lot (first `LotChanged` per visit; logic of FarSimShadow.cs `:449`) |
| L4 | `VisitSituation` starts with the household lot as host |
| L5 | Sims on community lots, sampled 12:00-14:00 and 18:00-20:00 |
| L6 | L5 samples |
| L7 | sum of `LotManager.Actors.Count` minus household |
| L8 | sum of far-held records (T3/T4) |

Queue `world-liveness-abba-1211` (not written, needs the `livecensus` build): Bridgeport, player baseline save, ABBA
OFF / ON / ON / OFF, 2 sim days per job, camera parked on the household lot with a scripted tour of the 3 nearest
venues at 12:00 and 19:00. ON = all clouding switches + far stack (`farfirst`, ts3native `[Far] Surface=1`) + S4;
OFF = all clouding and far switches off. Pass: per metric, mean(ON) / mean(OFF) >= 0.9 for L1, L2, L3 per sim-day,
L5 / L6. Follow-up pair `world-liveness-s4-1211` (ON with S4 on vs off) gates S4. Smoke first (queue.ts). Estimate:
4 game runs, about 40-60 min each.

## 5. Open

- Share of NPCs held at load per world (L8 at t=0) is unmeasured; it sets how bad G5 is.
- Whether clouded venues really leave `Autonomy.PublicMetaObjects` (§2 row) is not read in code.
- The takeover lane was active during this audit (uncommitted edits 14:51-14:52), so no handoff note was committed
  there: the S4 liveness gate is stated here and in the report.

## 6. Build status (lane feature/world-liveness-1211, 2026-12-11)

| Step | Status |
|---|---|
| `livecensus` (§4) | built: `LiveCensus.cs` / `LiveCensusCore.cs`, tunable `kLiveCensus` default **off**, test-only, read-only (two NeverPersisted global alarms; NPCs only, `IsPlayerSim` = household, selected and unknown scope never counted). Lines `livecensus on`, `livecensus hour:` (every sim hour), `livecensus end:` (world quit). Selftest `tools/selftest/livecensus` (mutants: 16 killed, 1 equivalent: `off <= 0` vs `off < 0` in `RatioOk`, the counts are never negative) |
| counters | **not** in the shared counter table: `tools/registry.ts reserve fixes` refuses (maintainer blocks 0-1999 and 6000-6999 full). The census keeps its own array (`LiveCensusCore.K`, slots L0-L8 of §4 plus two peaks) and logs it. Decision for Rodney: a new maintainer block, then move L0-L8 into it |
| queue `world-liveness-abba-1211` | written and dry-run, **not armed** (see §7) |

Static review (livecensus vs §4): L1-L8 sampled as specified; L3 uses a poll every 2 sim minutes of NPCs on the household home lot (first presence per stay) instead of `LotChanged`, so a stay shorter than 2 sim minutes can be missed in both arms alike [inferred: equal in ON and OFF]; L4 keys `VisitSituation`s by identity hash (a collision undercounts by one). Venue (L5) counts NPCs on every community lot world-wide, not only the 3 toured venues.

Pre-mortem (livecensus): camera target off the household lot in one arm only (the tour script must be the same in every job); sim-days per job differ between arms (the ratio uses per-day and mean values, not sums); the hourly line before a crash is the last one read (the tool takes the last line per job); `farHeld` is 0 in OFF by construction (info only, not gated).

### 6.1 G fixes (branch feature/world-liveness-g-1211, built, not run)

Built, compiles (`build-fixes.ts --tag liveness-g` rc 0), NOT run. All switches default off:
`farsimfloor` (G1, + int `kFarSimFloorCount` = 8, placeholder until the livecensus OFF arm calibrates it),
`farsimvisitt4` (G2 live switch; `farsimvisit` stays the model switch), `npcpartyhost` (G3, hook only installed when
on, in ApplyTuned), `clubkeep` (G5). Code: `Liveness.cs`, rules `LivenessCore.cs`; edits: FarSimShadow.cs (FsVisitPm
helper split out, LgFrame call), FarSimT4.cs (wake kind -1 allowed, G5 exclusion in Ft4Facts), FarTake.cs (G5 via
LgTakeExcl), FarSimVisit.cs (FsvHhGate takes a description, FsvPush returns bool, venue push also under farsimfloor).
Deviation [inferred OK]: G1/G2 go live at the T4 placeholder spot (EA Rematerialize, past R_far and off screen, re-checked)
and route in with EA's VisitCommunityLot / VisitLot, not at a radius edge; FarTransit edge go-live not built.
G5 shape [verified, mod decompiled in scratch only]: ClubScheduler objects, schedulerData.clubOwnerId /
clubParticipantId, formalInteractions speakerID..guitaristID; the mod has no officer concept, so owner, members and
performers are all kept. G6 [verified]: festival lots are held by CloudedFestivalCore.Hold (re-cloud refusal,
CloudedFestivalLots.cs:111-139, CloudedRecloud.cs:636; frozen page-out inherits it via RcOut) and born lots by
FlDue/SpecialDue (CloudedSpecial.cs:155); held only inside venue hours (+1 h lead), not festival start-to-end. Gaps:
born lot with a festival marker but no festival sub type is never due (CloudedFestivalLots.cs:175); no re-check inside a
frozen drop (CloudedRecloud.cs:1246); `FestivalRefused` (CloudedCore.cs:988) has no callers. All three fixed 2026-12-11, §6.1.3.

Status (2026-12-11): built, gate done (selftest `tools/selftest/liveness`, mutants 23 killed / 3 equivalent, ledger
§830), NOT run. Build `ts3fixes.package.liveness-g-1211`. LgReset runs in FsReset (world quit and far-sim switch off).

Static review (diff vs §3, review agent 2026-12-11). Fixed: (a) G1 picked T3 Sims in any far state from FarHome to
VisitProposed (asleep, at work, at school, in transit, on a planned visit); G1 and G2 now pick only idle Sims (model
state FarHome or FarVenue, `LgIdle`; no model record = busy) and T3 picks are human. (b) G3 woke the party host with no
unseen re-check and outside the go-live budget; it now goes through LgT4 (NPC, off screen, past R_far of every viewer)
and the docs/325 gap plus FS-11's go-live unit; refused, EA's path runs as before G3. (c) LgT4 treated "no viewers" as
far (FsDistCm of an empty list is huge); it now refuses with no viewers or no far model. (d) LgReset was never called.
Checked, no change: household / selected / unknown scope refused on every path (LgT4 IsPlayerDesc, T3 IsPlayerSim,
push re-checks IsPlayerSim, K `player` must stay 0); all four switches off: LgFrame returns before any work, LgClubExcl
returns XNone, FsvGoneLive's push is gated as before, the NpcParty hook is not installed; G1 target capped by
`MetaAutonomyManager.GetTotalSimsRequired` and a venue with EA's `DesiredNumSims` minus going-to >= 1; T4 picks are
YA/adult only (Ft4AgeOk). G2 counts its pushes in kFsv+9/10, which FarSimVisitCheck also reads (shared, info only).

Pre-mortem: overshoot when woken Sims stall far away (pending times out after 2 sim h, then counts as missing);
`kFarSimFloorCount` = 8 is a placeholder (calibrate from the livecensus OFF arm); G2 loses a planned visit when FS-11's
go-live unit is spent that frame (plan dropped, next day draws again); Patch of the private static
`NpcParty.ChooseHostAndGuests` with out params may be refused by SwapMovesLayout (logged; CheckLiveMap `npcpartyhost`
shows it); a T4 record with no far-model row was never picked (fixed 2026-12-11, below); club scan by
reflection breaks silently on a Social Clubs update (line `clubkeep: Social Clubs not installed`); a party host refused
as seen keeps the pre-G3 behaviour (EA reads a null host.CreatedSim at NpcParty.cs:1187, as today with T4 ON) [verified, below].

T4 no-row fix (2026-12-11): a T4 record with no far-model row is idle by EA's own state (LgIdleEa, Liveness.cs:114; rule
LivenessCore.IdleEa / ShiftBusy, LivenessCore.cs:108-117): placeholder on its home lot, teen and up, no AssignedRole or
CreatedByService, and no Occupation / School whose EA schedule (Occupation.StartTime / DayLength / IsWorkDay, base -1 = no
schedule, Occupation.cs:424,549,551) has its commute window open (CloudedRhHouseholdCore.InWindow). Any throw = busy.
Player scope stays refused at every pick (LgT4 IsPlayerDesc, IsPlayerSim). Selftest +13 cases; mutants 39 killed / 3
equivalent. The liveness line is now literal pieces (LiveCensusCore.Line shape). [inferred, docs/51 I-830-6] an occupation
with no EA schedule (self-employed, some active careers) counts as free.

G3 refusal = EA's path [verified]: EA NpcParty.GetAllParticipants (NpcParty.cs:1170-1193) calls ChooseHostAndGuests
(:1183), then host = host2.CreatedSim (:1187), null -> return false (:1188-1191). Our swap ChHook (Liveness.cs:345-347)
calls the original first and returns its bool and both out params unchanged; LgHost (:328-335) on refusal only bumps
K[hostNo] and returns, so EA reads the same host2 with CreatedSim null and returns false exactly as without the hook. The
go-live unit (FarSimRingCore.TakeGoLive) is taken only when unseen (LgT4 == host implies held, no Sim, not player) and the
3-frame budget holds, so HostWake is then true: no unit is spent on a refusal. A failed wake (CreatedSim still null) also
ends at :1188. Hook off: not installed (ApplyLiveness).

G3 correction (2026-12-12, branch `bugfix/npc-party-far-1212`, compiled, NOT RUN): the hook above never saw a far host. EA's
`RemoveInvalidHosts` (NpcParty.cs:1178, :1261) runs before `ChooseHostAndGuests` (:1183) and drops every host whose CreatedSim is
null [verified], so G3 and the op `npcparty-t4` did nothing until now. New under the same switch: a hook on `RemoveInvalidHosts`
puts back the T4 records that pass EA's other tests (:1266-1316: alive, human, young adult or older, no role, home lot, no special
household, no virtual home, a pool for a pool party, the celebrity limit of a forced party) and that LgHost would wake in the same
call (LgT4: NPC, off screen, past R_far; 3-frame gap; a go-live unit left). Others stay off the list: a chosen host that cannot wake
cancels the party. A pool party skips a host whose home lot is out (its pools are not known). Service Sims never. The daycare test
needs a Sim and is not repeated. `ScheduleUniversityWelcomeParty` (:2245) also calls `RemoveInvalidHosts` and reads the first host's
CreatedSim with no choice step [verified]: nothing is put back there (third hook). The `RemoveInvalidHosts` hook goes in last and only
when both others are in; CheckLiveMap `npcpartyhost` wants 3 swaps. Guest functions [verified]: `GetGuestFromActiveHousehold` (:1494),
`GetCandidateNpcGuests` (:1657) and `NpcGuestTest` (:1612) read only the host's description, relationships and household, never its Sim.
Selftest liveness +11 cases, 9 mutants killed (LivenessCore.HostBack); Liveness.cs is now in the householdexempt sweep. Static review
against event-crowds handoff §5 point 9: matches, plus the university case and the service test. Pre-mortem: many far hosts
make a live host rarer, so each party costs one go-live; a wake that fails after the choice (counted in `errors`) cancels that party.

Queues (2026-12-11, NOT ARMED; dry-run preflight OK, only "save Baseline-BP missing in Saves/" (reach) left):
world-liveness-correct-1211 (2 x 12 min BP, far stack + G1-G5 + livecensus, fixesOn read-back, liveness hour line with
errors 0 player 0, G1 floor never short or woke a Sim; gap: no step forces an NPC party, G3 only read-back + 0-error path);
world-liveness-abba-1211 (ON adds the four G switches, OFF vanilla; the OFF livecensus near mean calibrates
kFarSimFloorCount = round(0.9 x OFF near mean)); world-liveness-s4-1211 (same pin; unloaddesimfarblock is not in this tree,
needs the far-sim-takeover lane build). Pin ts3fixes.package.liveness-g-1211 (sha 9dda42ce, builds.json).

Static review (T4 fix vs §6.1 review (a)): only T4 records get the EA fallback (T3 picks still need a row); idle needs every
condition; exemptions unchanged. Pre-mortem (T4 fix): a no-row record asleep at home is picked (EA hour demand caps the
target at night); a work-from-home occupation counts free; the InWindow lead marks a Sim busy before its shift.

### 6.1.1 Handoff (2026-12-11, context cap)
Done: tasks 3-5 (T4 fix, G3 verdict, queues), committed. Left: `node tools/selftest-all.ts --changed` and the full run,
then `node tools/harness/gate-check.ts --branch feature/world-liveness-g-1211 --json`; fix failing rows; push.

### 6.1.2 Lane handoff (2026-12-11, lane owner at the context cap)

Done (branch feature/world-liveness-g-1211 on dev, head 9aec7acd4 before this note): (1) branch pushed; (2) dev master
1fe613189 merged (d1d289432: queue.ts toward master, repros.json merged by repro id, both sides kept); (3) T4 records with
no far-model row idle from EA state (`LivenessCore.IdleEa` / `ShiftBusy`, mutants 39 killed / 3 equivalent); (4) G3 refusal
falls back exactly to EA's path [verified], §6.1; (5) queues world-liveness-correct-1211 (new), world-liveness-abba-1211
(ON adds the four G switches; OFF arm calibrates `kFarSimFloorCount` = round(0.9 x OFF `near` mean)),
world-liveness-s4-1211 (needs the far-sim-takeover build for `unloaddesimfarblock`), all pinned to
ts3fixes.package.liveness-g-1211 (sha256 9dda42ce...), dry-run preflight green, exit 2 only on "save Baseline-BP missing in
Saves/"; none armed.
Left (6): `node tools/selftest-all.ts --changed`, the full run, then `node tools/harness/gate-check.ts --branch
feature/world-liveness-g-1211 --json`; fix failing rows (re-record LivenessCore mutation if the blob changed after CRLF:
39 killed / 3 equivalent; LiveCensusCore 16 / 1 equivalent). A run of all three was started from the lane owner's
session; its results were not read. Open: G3 wake not exercised (no NPC-party force step); FarTransit edge go-live not
built; counters live in own arrays (maintainer counter blocks full, decision for Rodney); feature/world-liveness-1211
(livecensus + queues) is merged into this branch, use this branch only.

### 6.1.3 Main's decisions (2026-12-11), steps 1-3 built

1. Counters: new maintainer block 9200-9999 (`tools/registry.ts` MAINT_FIXES, docs/registry.md; 9000-9199 left to the Dalexlol
   import), `kCounterSlots` 10000. Reservation `fixes-9200` = 9200-9231: `LivenessCore.K` slot i at 9200 + i (FChecks .. Player,
   9200-9215), `LiveCensusCore.K` at 9216-9226, livecensus errors 9227, 9228-9231 spare. The cores keep their own arrays (selftests and
   mutants unchanged); `KMirror` copies them into the shared counter array: liveness each far frame while any G switch is on
   (Liveness.cs LgFrame), livecensus after each sample / poll alarm (LiveCensus.cs). Lag at most one frame / one alarm [inferred].
2. G6 festival-lot gaps fixed [verified in source]: (a) a born lot whose SeasonalLotMarker pin the born mark lifted is recorded
   (CldPinOf -> `sFlBornMarker`, cleared at world quit only) and `FlDue` without a snapshot answers
   `CloudedFestivalCore.BornDue(sub type festival, marker at mark)`, so a marker lot of another sub type pages in at once like a
   festival sub-type lot (before: never due); (b) the frozen sliced page-out re-runs `FlRefusal` after its F steps (stepped only,
   before RhRecloudGate): a window, kick or notice that opened while the lot was frozen keeps it loaded; (c) the dead
   `CloudedCore.FestivalRefused` and its census selftest line are removed (Hold(on=false) is the M4 rule). "Held only inside venue
   hours" is not a gap: EA's festival lot runs in its venue hours each day of the season (the window + 1 h lead, docs/398 speed
   lead). Selftest `tools/selftest/festivalcloud` 81/81, coverage 98/98, mutants 48/48 killed (3 new for BornDue).
3. G3 harness op `Ts3Fixes.Fixes.LivenessOp("npcparty-t4[:<h>]")` (test-only, stress, labelled): EA's own NPC party start
   (`ReadyNpcPartyHostAndGuests` -> ChooseHostAndGuests -> G3 hook -> NpcParty ctor, sNpcParty set; EA invites on its schedule) with
   candidate hosts limited to T4 records LgT4 would wake (NPC, no Sim, off screen, past R_far). Household, selected and unknown scope
   are never hosts (LgT4 refuses them); refused when EA already has a party. Repro `world-liveness-party-bp` (world-liveness-bp + the
   op ~60 s in), job `lv-g-correct-party` in world-liveness-correct-1211 (op ok woke >= 1 player 0, liveness host >= 1).
4. Defaults: the four G switches stay OFF until world-liveness-abba-1211 passes (>= 0.9 per metric); then ON with clouding
   (memory clouding-all-on-1210). Not changed here.
Build `ts3fixes.package.liveness-g-1211b` (sha256 6beb114a..., builds.json, commit e41838601); the three queues repinned to it, dry-run
preflight OK on every job (18 checks on lv-g-correct-party), only the Baseline-BP reach miss left.
Superseded 2026-12-11 by `ts3fixes.package.liveness-g-1211c` (sha256 363ad7fc..., the same switches rebuilt at f078f58db after the v0.3.4
merge); the three queues are repinned to it, dry-run OK on every job, reach 0 errors. NOT run.

5. Baseline-BP saves: backlog 32-restore-baseline-bp-saves.sh restores them at the next chain gap; dry-runs re-run after that
   (until then the only preflight miss is "save Baseline-BP missing in Saves/").

Static review (diff vs this section): mirror writes only 9200-9227 (inside kCounterSlots 10000); BornDue only widens "due" (pages
in sooner, never keeps a festival lot out longer); the frozen re-check only adds a refusal path that the non-frozen pass already has;
the op touches no household Sim (EA's own guest pick invites household Sims as in play, as any NPC party).
Pre-mortem: CldPinOf runs in other census contexts too, so a non-born lot can be recorded (harmless: FlDue is asked only for born
lots); the frozen re-check reads lot objects after FpoGlobalRelease (same as RhRecloudGate's refusal); `npcparty-t4` finds no T4 host
60 s in on a quiet save (REFUSED line, job fails loudly, not hollow); reflection on the private ctor / static field breaks on a
patch (ERROR line); counters lag the cores by one frame.

### 2026-12-12 gate merge
Merged bugfix/clouded-1208z-fixes-1212; rebuilt as `ts3fixes.package.liveness-g-1212` (asi/ini/agent = `clouded-1208z-fix-1212`), the three world-liveness queues repinned to it, dry-runs OK.
