# 1024. Household exemptions narrowed: rule change and site audit (2026-12-17)

Branch `bugfix/household-exemption-audit-1217`. Static audit and code change; NOT RUN in game. Ledger: docs/51 §854.
ADR: docs/adr/0011 (supersedes 0006).

## 1. Rule

the owner, 2026-12-17: the rule "Household Sims stay untouched" is dropped. Household and selected Sims, and Sims of
unknown scope (they count as household), are exempt **only** from:

- teleports (any position change that skips the walk, unseen-fallback jumps, snap to destination),
- faked results (a value, motive, outcome or state the Sim did not earn by running EA's code),
- paths that change save data (what the save writes, page-out without page-in, de-sim, born-paged descriptions).

Throttles, caps, deadlines, skips, relaxed or unseen routing, cached or worker-computed answers, go-live paths and EA
bug fixes apply to all Sims. The old rule came from the first routing fixes, when confidence was low.

Gone-Sim and born-urn ownership rules still decide who counts as household where an exemption remains.

`[Experimental] HouseholdToo` (docs/271) lifted the exemption only on realistic sites (cached or worker answers, the
exact go-live path) and never on teleports, fakes, cuts or save changes. Those realistic sites lose their exemption
here, so the switch no longer changes anything; the shared predicates (`HhExempt` native, `Fixes.HouseholdExempt`
managed) stay in the code, and the switch's code is removed in a later change.

## Native rows (branch `bugfix/hh-audit-1217-native`, ts3native `0.36.351-hh1217n`, built, selftest ok, NOT RUN in game)

Scope now comes from ts3fixes `KdScopeOp(why)` fed by `UfWhyCut` (managed lane): unseen household = 2, seen household = 3, scope 1 =
unknown / gone / not live only. The native sites below no longer test it.

| Site (file) | Before | Now |
|---|---|---|
| `DsMayTake` (`doorshare-core.h`, `doorshare.cpp`) | household / unknown / selected-Sim command refused (`DS_NO_SCOPE`, `DS_NO_COMMAND`) | takes shared answers for every job; enum slots kept for the counter layout; `[RouteSnap] DoorShareHousehold` DEAD |
| `DoorMemoX` (`hostcalls.cpp`) | memo served to NPC scopes only (`doorgen.exempt`) | every scope; `doorgen.exempt` always 0 |
| FglMemo (`fglprof.cpp`) | memo answer only `HhExempt(true)` false | every scope (`g_fglMemoHhTest` gone) |
| `PccScopeCuttable` (`plancand-rule.h`) | scope 2/3 only | scope 0..3 |
| `NmScopeOk` (`routespeed.cpp`) | NPC routers | every router; `[RouteSpeed] NeighbourMemoAll` DEAD |
| `WxScopeOk` (`worldpre.cpp`) | NPC routers | every router; `[WorldPrecompute] WaterScanAll` DEAD |
| `ArOwnGateOk` (`ts3native.cpp`) | scope refusal unless `HhExempt` | scope part gone (worker runs the game's own IC, exact); prerequisite and guard refusals stay |
| `HhExempt` (native) | shared predicate | removed, no native caller left; `g_hhToo` stays (q 14 to ts3fixes) |

Kept on purpose: `KdExempt` (`plandeadline.cpp`) is UNCHANGED. A KindDeadlines cut aborts the plan into a no-path, and ts3fixes then
runs its unseen-only recovery (teleport, no-retry window): a cut ends in a teleport = a faked result, so household and unknown
scope (0, 1) stay exempt (hard rule: unknown = household) and seen NPC (3) keeps its 2 s ceiling rule. This overrides the lane
session-3 note "unknown scope loses the deadline exemption" `[verified]` in code; the owner may override.

Counters now always 0: `hhTooLift`, `arScopeRefused`, `wxScope`, `nmScopeMiss`, `doorgen.exempt`. Dead switches for the lane handoff:
`[RouteSnap] DoorShareHousehold`, `[RouteSpeed] NeighbourMemoAll`, `[WorldPrecompute] WaterScanAll`.

Version read-back (for the lane queue): regex `^ts3native 0\.36\.351-hh1217n ` with regexCases
match `ts3native 0.36.351-hh1217n 2026-12-17 15:00:00`, noMatch `ts3native 0.36.350-v035rc1 2026-12-12 13:21:55` and
`ts3native 0.36.351-hh1217 2026-12-17 15:00:00`.

Tests: native `selftest.exe` (blocks Ds, AskLent/DoorMemoX, FglProf, PlanCand, RouteSpeed, WorldPre, own gate rewritten to the new
answers). The `*-host-test.cpp` host builds need clang (not installed here); they include the same test headers the selftest runs.
Mutants (6, each a full native build + selftest): see the gate record. No game run: a correctness queue (BP 10 min, switch
read-back, `scriptErrorsMax: 0`) belongs to the lane build.

## Snap sites, household decision (managed, 2026-12-19, docs/626 §8)

| Site | Decision |
|---|---|
| ReachAssist step 5 / slot snap, blockeduse snap, reachuse slot chores (`RaScope`, `SnapRun`) | household / selected / unknown-scope snap only after EA's route failed and only with the twin ON (`reachuse2hh`, `blockedusehh`, `reachusehh`; ON); seen snaps fade; limits 1.5 / 2 m unchanged. the owner 2026-12-19 |
| FireReach.cs:162 (`firecliphh`, ON) | same: after EA's put-out failed; seen or unseen (fade) |
| seatsnaphh, movefinishhh (OFF), other teleports | unchanged, exempt |
| `containergiveback` (`ContainerGiveBack.cs`, `kContainerGiveBack`, docs/2185) | ON in Steam and EA builds, household containers included, **no household exemption**, no game test of the item move (the owner 2026-12-25). It changes save data (stored items move to the family inventory); this decision stands against the exemption rule for that site. |

## Pre-mortem (native rows)

- A memo answer served to a household Sim is stale: the DmxShadow/NmServe shadow compare turns the memo off for the session on the first mismatch; the 6 mutants (own gate, memo scope, door kind, mode 1 memo, seen-NPC cut, FGL memo shadow) are all killed. [verified]
- A dead switch (DoorShareHousehold, NeighbourMemoAll, WaterScanAll) is read by a stale ini and expected to act: the ini now says it is dead; retire list in the lane handoff.
- Build output committed by mistake (native/ts3native/C): removed from the index; check .gitignore on the next fold.

## 2. Managed site inventory (rows: `docs/data/hh-audit-1217/class*.tsv`, file:line, class, mechanism, switch, reason)

Classified rows (c1/c2/c3/c4 groups, 940 counted): REMOVE 209, KEEP-teleport 81, KEEP-save 48, KEEP-fake 26, KEEP 2, TEST 24, NA 542 (not
an exemption: labels, stats, probes). Applied on the lane: `UfWhyCut` (the household line dropped; `UfWhy` stays for teleports, `HouseholdLine`
in `UnseenFallbackCore.cs`), `SafeUfWhyCut`, and per-site removals in c1/c3/c4. Kept with a reason: PutDownPlace:105 (teleport),
OutfitWaitSaved:70/72 and CompatResolve:370 (persisted alarm = save), VehicleLeaks:333 (still-using not proven), BookCarry:255 (test tooling),
BirthRoute placement (`IsPlayerSim`, a jump). the owner 2026-12-17: `UnseenOutfitNoSpin` stays ON for household Sims while unseen; `singedreacthh`
stays OFF (new behaviour, not an EA fix).

Dead switches (code no longer reads them; retire at the next fold from Instantiator tuning, harness switch tables and docs): rhskiphhunseen,
bookskiphhunseen, slidehanghh, goalhhexempt (teleport only now), carpetfailmemohh, celebwaitreacthh, autographfanhh, celebimpresshh,
stairwaitendhh, alarmteardown2hh, autonomyfailcooldownhh, stairwaitendhh; native DoorShareHousehold, NeighbourMemoAll, WaterScanAll. Unused
counters: [1049] [1317] [4231] [1395] [1269 household part] [5738].

## Static review (managed)

Diff of `mods/ts3fixes/src` vs the branch base read against §1: every removed line was an exemption outside teleports, fakes and save
paths; the 24 hook bodies whose source changed (tools/selftest/hookbodies/allow.txt, one line each) only lost or moved such a test, they
gained no logic. BirthRoute :221 is a trailing comment word (gate false positive), reworded; the placement jump at :349 keeps `IsPlayerSim`.

## Pre-mortem (managed)

- A Sim asleep in one of the 24 changed hook bodies resets once on the first load after the update (same cost as any hook body change) [inferred].
- A household Sim now gets cuts, deadlines and skips the old code spared: ends in a teleport only where `UfWhy` (not `UfWhyCut`) is still used, so a cut
  never fakes a result for a controlled Sim [verified in the c1/c3/c4 diffs]; selftest `unseenfb` + 6/6 `HouseholdLine` mutants killed.
- A stale ini sets a dead switch and expects an effect: listed above for retirement; harmless until retired.
- Counter slots left unused read 0 in dumps; registry cleanup at the fold.

## 3. `npcstallend`: 12 sim-hours for household Sims (the owner, 2026-12-19)

Branch `bugfix/npcstallend-household-12h-1219`, NOT RUN in game. The deadline still applies to all Sims. NPC: 3 sim-hours as before.
Household, selected or unknown-scope Sim (`IsPlayerSim`; `HouseholdExempt` is never wider): 12 sim-hours for an autonomous head
interaction, never for a player-ordered one; an unreadable priority counts as ordered. Reason: 8 household cuts in the rc1219
logs, all ordinary autonomous activity (work from home 7, painting 1), none a hang.

Ordered = priority level UserDirected or above, or EA's `InteractionFlags.UserDirected` flag. Evidence [verified, decompiled EA 1.69
`Sims3GameplaySystems`, a local `Sims3GameplayObjects` whose edition was not checked]:
- `PieMenu` creates every order with level UserDirected and the UserDirected flag. `InteractionInstance.UpdateLoop` (fun exit) sets only
  `mPriority.Value` to the minimum; the level stays UserDirected. The flag is never removed from a running instance.
- `InteractionUtil.CreateInstance(trigger, ...)` (used by `TryPushAsContinuation`) copies priority and flags. `PushAsContinuation` with a
  definition takes the head's priority or the caller's, and `SetAsContinuation` copies the UserDirected flag from the trigger or the head.
- Work from home is one instance for all three stages (indefinite, 2 h, 4 h); a 2 h or 4 h stage ends it. Computer posture retries push the
  same instance again. Painting continues with `GetPriority()`. WorkOut and training use `InheritedPriority()`.
- The Autonomous flag is not usable: `PlayCatchObject` pushes its social with `isAutonomous: false` even when autonomy started it, and
  `SocialInteraction.CreateSocialB` raises the partner of an autonomous social to NonCriticalNPCBehavior. The first version of this branch
  read both as ordered and would never have ended them; the level limit is now UserDirected and the flag is UserDirected.
- The `Nick Alto` cuts (7 in the rc1219 EA logs) all read `prio Autonomous autonomous`: autonomy started them, not an order.

[inferred] A child pushed outside the continuation path with a hard-coded Autonomous level (32 call sites create such instances) loses the
order; novels and invention were not read separately and rely on the shared rules above. A script push at UserDirected or above is kept.

Log lines end with `; household|NPC, priority <level>[ autonomous][ userflag], limit <n> h`. Counter 4101 now counts ordered household
interactions kept past 12 h. Between 3 and 12 h nothing is counted or logged and the start time is kept.

## v0.3.6 scope pass (bugfix/hh-scope-partner-stage-1219, 12-19)

Changed (compiles; no game run):
- `showstagereleasehh` no longer lifts the owed show death: ShowStageRelease.cs `allowed = !markedHousehold && on`. The death is a save change, so a household, selected or unknown-scope performer is never killed by this path. [verified in code: the 1-minute alarm fired `s.Kill` for a marked household Sim when the switch was on]. The stage release itself stays for every Sim (EA bug fix).
- `CpScope` (CrowdPort.cs:91) is `!IsPlayerSim(s)`: `crowdporthh` was the only thing keeping elevator, rabbit-hole-in and rabbit-hole-out teleports (`SetPosition` in CpRhTeleport) off household Sims, now an in-code exemption. [verified]
- SinkFree.cs:310 scope = `!IsPlayerSim(a) && !IsPlayerSim(to)`: handed-in or merged dishes are destroyed and credited (`kWashedOneDish`, `kCleanedObject`) to a washer who did not wash, a faked result, so neither the hander nor the washer may be a household, selected or unknown-scope Sim. `ShlScope` is always true since 12-17, so `sinkfreehh` was dead. Sink choice (SinkFree.cs:160) stays for every Sim (routing).

Left as is (decided from code):
- PartnerPull.cs:166 literal `true` is the 12-17 change (commit 6dd5dd46f5, "a deadline for every Sim"); ending a partner's autonomous action is a deadline, not a teleport, fake or save change. `partnerpullhh` is dead on purpose. the owner's 11-29 decision is overridden by the 12-17 rule; say if it should return.
- ReachAssist (`reachprophh`): `RaScope` passed player=false, so the faded snap (HhSnap, SetPosition) hit household Sims with only `reachprop` on. Fixed on bugfix/reach-snap-household-1219 (b55a9583de), not here.
- FoodFix.cs:508 (`ingrpickfirst`): no double removal. FoodDataCore.Assign marks each item `used`; `UseHook` returns the picked path directly and only calls `UseOrig` when no pick was made; the cost-failure (`int.MinValue`) return happens before any `RemoveByForce`. [verified]
- PetFix.cs:417-429 (LazyDoubled load repair): rewrites a saved modifier only when it equals exactly -2 x the Lazy share on a Lazy horse with Racing. A correct value of -2 x share needs a second genuine modifier of exactly -share: cannot be told apart in code [inferred, unlikely]. It is idempotent (after the repair the value is -share). It does change a saved value for household horses (`lazyracinghh` ON), an EA bug repair; decision for the owner.

Dead `*hh` switches (ShlScope always true) whose path fakes or teleports, not fixed here:
- `rhexitsharehh`: FIXED in v0.3.6 rc3: RhExitShare.cs:177 now uses `RhExitShareCore.Scope(hh, IsPlayerSim)`; the base `rhexitshare` exempts player Sims by its own scope (the exit is `SetPosition` on the slot, a teleport), `rhexitsharehh` is OFF.
- `showerpeehh` / `showerpeeplanhh` (ShowerShare.cs ShpNote and ShpPush; fixed on bugfix/showerpee-household-1219, scope now `ShowerShareCore.PeeScope`): the shower refills the bladder motive in place of a toilet visit, a faked result for household Sims. **Explicit exception (the owner 2026-12-19): both switches are ON by default in v0.3.6**, so household, selected and unknown-scope Sims do get the faked bladder fill (the base switch only after a failed or unreachable toilet). The PeeScope code and exemption stay; switching the pair off restores the exemption. `showerpeeplanhh` acts only together with `showerpeeplan` (ON since rc3, the owner 2026-12-19).
Other ShlScope callers (ClipWait, FacilityPlan*, FridgeShare, LadderKeep, LaneWaitSpot, LineStale, ObjShare:171/319, ReactOverlay, ShareLanes, ShowerShare:208, Stair*, UnseenSkip:189) plan, wait or route only [read, not every body to the last line].

## `fertilitybuff` household Sims back to EA's body (duet/sibhits-household-trait-1220, 12-20)

Changed (NOT RUN in game, [not compiled] against EA DLLs): class3 row SibHits.cs (was REMOVE at :258, now KEEP-save at :270). With
`buffstate` off, the per-Sim fertility path added the Fertility Treatment trait to household Sims and the record that removes it is
not saved, so a household save kept the trait. Household, selected and unknown-scope Sims now run EA's own `OnAddition`
(`IsPlayerSim`, not `HouseholdExempt`: HouseholdToo never lifts a save change); counter 6435. `fertilitybuffhh` joins the dead
switches. Shipped `buffstate` on: unchanged. Details, after-load open item: docs/967 §6.1.

## v0.3.6 final candidate: regression fixes and snap-out cut (merge/v036-candidate-1220, 12-21)

Compiled, offline selftests only, NOT RUN in game. Four regressions against v0.3.5, each found by reading the code and fixed in one commit (bugfix/v036-hh-regressions-1221):
- `showstagerelease` (ShowStageRelease.cs): a household, selected or unknown-scope marked performer's stage is released but the kill reference is cleared without killing (v0.3.5 never released that stage; v0.3.6 did and left `mSimToKillAfterShow` set, so a later show's end could kill that Sim; the last step is inferred). Mutant: released stage keeps a household reference.
- `boatroamcap` (BoatRoamCap.cs): a player-ordered boat run is never cut, for every Sim (ordered detection is npcstallend's); autonomous runs are still cut. Counter 1395 counts the ordered runs left alone (registry row `BoatRoamCap.cs`).
- `outfitwaitend` (OutfitWait.cs): the wait's end is EA's instant outfit switch, a faked result, so a live household, selected or unknown-scope Sim keeps EA's wait; the minute poll stays for everyone.
- `celebwaitreact` (CelebrityFans.cs): the saved waiting-to-react list is edited for NPC pairs only; household, selected or unknown-scope pairs are exempt (save data). `autographfan` follows its base switch. The released `CfGo` signature is kept (hookbodies).

Left out, undecided: the fifth commit of that branch, `objfailmemo` (a household Sim's failure at a toilet, bed or fridge is never recorded; 13a674eca6). v0.3.5 exempted household Sims fully; a skip for household goes against the 12-17 rule, so the owner decides. `objfailmemo` keeps the code of the candidate before this fold (applies to every Sim).

Snap-out cut (release rule 12-21): `kBlockedUseHousehold`, `kReachUseHousehold`, `kReachUse2Household` are OFF in v0.3.6 (Instantiator.cs and build-fixes.ts). The walls test was HOLLOW (cap and wall case never reached) and one check failed on a repro error, so the household part is not proven. `kBlockedUse` stays ON. Branch bugfix/blockeduse-snapout-walls-1220 is not folded.

## HouseholdToo (moved from CLAUDE.md, 2026-12-20)

`[Experimental] HouseholdToo` (ts3native.ini, default 0, docs/271) only ever lifted realistic sites, which no longer have an exemption, and it never applied to teleports, fakes or save changes, so it now changes nothing; its code is removed later.

## v0.3.6 candidate gate notes (2026-12-21)

Pre-mortem: the only code change in the release-evidence fold is two `// mutant:` comment lines in `tools/claude-clear-probe/driver/drive.ts` (mutation-gate data, no behaviour). Failure mode would be a comment that breaks the script; none, the line is a plain comment.

Static review: diff vs `da18840e91` is PLAN.md plus those two comment lines; no game code, no Sim path, no household exemption touched. Not run in game.

## `inusesweephh` edits household use lists (the owner, 2026-12-24)

| Site (file) | Decision |
|---|---|
| `inusesweep` release (InUseSweep.cs `IusHold`) | Applies to household, selected and unknown-scope Sims, default ON. EA bug fix: it edits a saved use list, but only to remove a hold that EA's own cleanup should have released. Conditions: the use-list version check and an idle Sim (no interaction at all, `IusActing`) (docs/961). |

## 4. Save-changing sites with no household exemption (approved per site)

| Site | Switch | What changes in the save | Approval |
|---|---|---|---|
| `AgeUpAbort.cs` `AgeUpAbortHook.PreHook` | `ageupabort` (ON) | a caught abort clears `SimBuilderTaskDeferred`, so the Sim does not age twice | Rodney 2026-12-23 |
| `EaFixes.cs` `AgeUpOutfitHook.SwapHook` | `ageupkeepoutfits` (ON) | partial next-age outfits of a failed build are dropped, so the age is not set with old outfits | Rodney 2026-12-23 |
| `AgeUpAbort.cs` `AgeUpAbortHook.PreHook` (leftover alarm) | `ageupabort` (ON) | the leftover aging alarm after a deferred age-up is cancelled, so it is not saved; all Sims, household included (EA bug fix) | Rodney 2026-12-25, on condition that EA code arms the next valid aging alarm after the cancel: met (static reading of EA code, 1.67 and 1.69; not run in game) |

## 5. `autonomyfailcooldownimm` on (2026-12-29)

EA's `Sim.DrinkPuddle` and `Sim.PlayInPuddle` offers push the first valid puddle of the lot and never ask whether the pet can get
there. Autonomy keeps no memory of the failed route, so the pet goes for the same puddle again. `Sim.MopPuddles` and
`Sim.MopBurntTiles` work the same way.

Seen in natural play on Bridgeport (household dog, one puddle at 1253.4,69.6,1729.5 on the upper floor, 300 s at ultra speed): 58
failed `DrinkPuddle` routes of 89 failed routes in all, about 50 ms of planning each.

The switch was built on 2026-12-05 and stayed off because it was not tested in game. It counts the follow-up's failed route on the
Sim's own offer: two within 60 sim-minutes, and autonomy does not offer it again for 120. Player orders are never refused. Since
section 2 the household has no exemption. A locked door still never starts a cooldown (the only toilet may be behind it).

Forced: `petpuddlecooldown-force` puts a puddle at that point, sends the household's dog there twice as its own pick, then asks EA's
`InteractionObjectPair.TestAndCalculateScore` for the next offer. EA's own test must still pass, so a zero can only be the cooldown.

| Run (2026-12-29, simler90's core loaded) | Off | On |
|---|---|---|
| Forced, two game loads | offer still scores after two failed routes | offer scores 0 |
| Forced, 10 more times in one game (cooldown cut to 10 sim-minutes) | not run | 10 of 10 score 0, two failures counted each time |
| Natural, Bridgeport, 300 s at ultra speed | 58 failed puddle routes | 0 and 5 (two runs), the cooldown started after the second failure |

The natural runs are separate runs, not a paired comparison: the dog does not meet such a puddle in every run. Sunset Valley, 300 s:
2 failed `MopPuddle` routes, no loop to stop. Not seen in game: the `PlayInPuddle` offer.
