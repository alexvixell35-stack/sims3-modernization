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
| `HhCleanupCore.Run` (`hhcleanupdup`, `Batch588Logic.cs`, household cleanup at load, 2026-12-29) | a household with a missing Proxy, a duplicate member, or folded into a larger one was disposed with its Sims | no household exemption needed: no household with Sims is disposed, the player's or any other |
| `FsPlaceOne` (`CloudedFamilySwitch.cs`, family switch, 2026-12-28) | switch refused, or EA dereferences a null active Sim | no household exemption: the player picked this family, and only a member without a Sim gets one (nothing that exists is moved), as EA's own switch needs. Home first, then the lot edge, then a loaded community lot. Last resort: any live, selectable member, away or in a role too, with a notification [not run in game; no second Sim on return inferred] |
| `FsSettle` (`CloudedFamilySwitch.cs`, family switch, 2026-12-29) | a fading or destroyed member counts as a body, EA's `ActivateSim` returns null or a dying Sim | no household exemption: ends the picked family's own fades (destroy + alarm cleanup, as `DsHouseholdTick`); claim and stash stay, so the remake returns them. Waits at most 10 ticks for Dispose; no new body before it. Run again from the `ActivateSim` hook, only for the switch we let through. |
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

| Site (later change) | Before | Now |
|---|---|---|
| `RecloudTriggerCore.Samples` (`CloudedRecloudTrigger.cs` `RtCrosses`, Rodney 2026-12-25, docs/416 sec. 9a) | household and selected Sims' long routes never sampled: every lot within their length held | sampled as an NPC's; unknown scope, carpool and service vehicles, and any doubt keep the old hold |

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

## `burnttilefloor` (Rodney 2026-12-17 rule, applied 2026-12-27 at the v0.3.7 merge)

| Site (file) | Before | Now |
|---|---|---|
| `BtPlanFailed` / `BtWithhold` (`BurntTileFloor.cs`, `BtMemo` in `BurntTileFloorCore.cs`) | household plans never teach; household Sims always get EA's answer (design 3) | all Sims, as v0.3.7 shipped: a skip, nothing moved, faked or saved (docs/277 §8.5) |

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
- PetFix.cs:417-429 (LazyDoubled load repair): rewrites a saved modifier only when it equals exactly -2 x the Lazy share on a Lazy horse with Racing. A correct value of -2 x share needs a second genuine modifier of exactly -share: cannot be told apart in code [inferred, unlikely]. It is idempotent (after the repair the value is -share). It does change a saved value for household horses (`lazyracinghh` ON), an EA bug repair; decision for Rodney. Since 2026-12-22 the repair exempts household, selected and unknown-scope horses in code, `lazyracinghh` on or off; the skill-learning half still follows `lazyracinghh`.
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

## Enforcement in code (rules-to-code L8 + L7, 2026-12-21, NOT RUN in game)

- `tools/hh-lint.ts` (`--self-test`): lints added lines of mods/native `.cs/.cpp/.h`. FAIL 1: a teleport / snap / fake-result / save-write line with no `IsPlayerSim`, `HhExempt` or `HouseholdExempt` within 30 lines. FAIL 2 (exemption creep, forbidden since 12-17): an exemption token beside a cap / skip / throttle / deadline / defer / go-live / relaxed / unseen kind and no teleport / fake / save kind. `hh-allow: <reason>` in the window silences a line; the reason is the site-table row. `gate-check.ts` row 5 `household` now calls it and FAILs (was a WARN on cap/skip words). [verified: self-tests, tree-wide scan of the branch diff clean]
- Constant asserts (`hh-lint.ts --consts`, also in `--self-test`): `kSeatSnapHh` default true with the unseen-at-Sim-and-seat text (seatsnap, 11-28); `kWwCap >= 400` (long hard ceiling); no wish edit call in `Cloud*.cs` (household wishes never cancelled, 12-10). Not anchorable in code yet (no constant exists): the 5 s page-in edge wait and the "short snap only after EA's route failed" rule; the memory `household-still-valid-decisions` stays until those two have a constant or selftest. Older household memories (before 12-17) can go (Rodney 12-21).
- L7: `.claude/hooks/rule-review-stamp.ts` (SubagentStart footer; SubagentStop of `ts3-rule-reviewer` parses the last line `VERDICT: PASS|FAIL sha=<sha>` and writes `probe-out/gate/<full sha>.review.json`). `gate-check.ts` row 7 `review`: WARN on a lane, FAIL with `--full-timing` unless a PASS stamp names the head.
- Pre-mortem: lint false positives on words like `cap` in comments inside code blocks or `snap` in unrelated names (tune the word list, use `hh-allow`); a reviewer that omits the verdict line is told once by the stop hook; a doc-only commit after the review changes the head and needs a new stamp.
- Static review: diff checked against this section; no game code changed.
- Mutation and Linux check (2026-12-21, Duet, no game): `hh-lint.ts` 34 mutants killed (window edges, hh-allow scope and reason, every site and soft kind, the three constant asserts on a fake tree), `rule-review-stamp.ts` 24 killed (verdict regex anchors and sha length, FAIL stamps, footer, fail-open, commit check, stamp in the main checkout, end to end in a temp repo); 7 gate-check markers for rows 5 and 7 killed by hand on Linux (its self-check stops earlier here at the Windows-only grandchild assert, so its record needs a Windows run). Tree-wide, hh-lint flags 258 lines of master mods/native (171 site, 87 creep) and would have failed 8 of the last 40 master commits touching mods/native; most are false hits (words in trailing comments, strings, switch-name lists, counter names, `savewrite.cpp` save-phase timing, EA's own teleports copied in EA bug fixes, exemptions in a scope helper more than 30 lines away). Expect `hh-allow` lines or a narrower word list on the first lanes that touch those files. [verified: run-mutants records, hhscan]
## 3. `npcstallend`: 12 sim-hours for household Sims (Rodney, 2026-12-19)

Branch `bugfix/npcstallend-household-12h-1219`. EA 1.69 test PASS 2026-12-19 (test branch `test/npcstallend-stall-hold-1219` @379cb0b76, result commit 7beafb061, PR #3 comment 7857681528): holds forced; NPC ended at 3.2 sim-h (limit 3); household autonomous ended at 12.2 (limit 12); household player-ordered kept, last seen held at 12.79 sim-h. Not tested: Steam in game, natural stalls, ordered holds beyond 12.79 h. The queue gate was waived for `mutant-left` only. The deadline still applies to all Sims. NPC: 3 sim-hours as before.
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

## Broken Sim at a save: repair, do not remove (Rodney 2026-12-22)

| Date | Rule | Source |
|---|---|---|
| 2026-12-22 | "No don't remove broken sim. As much as possible, we fix the sim and give it a safe state." | Rodney |
| 2026-12-22 | Never-played NPCs may still be removed as a last resort. | **our reading, not confirmed by Rodney** |
| 2026-12-23 | `repairlostsim` (changes save data) ON. Asked "may it go ON once that smoke passes?", answered "Turn it on." ON on its branch; merged to master only after the smoke (queue `repairlostsim-smoke-1223`) passes; a failed smoke is fixed, not switched off. Smoke PASS 2026-12-23 in both arms (one never-played NPC, injected fault only, EA Instantiate skipped). Not tested: natural causes; household, selected or played Sims and their copy-first path; travel saves; outfit, home, career and relationships after reload. | Rodney |
| 2026-12-22 | `recreatelostsim` (`kRecreateLostSim`, DesimSave.cs `DsRecreate`, default OFF, not run in game): when the repair fails, the Sim is built again on its own record. It changes save data (outfits, job, school) of household and selected Sims **without an exemption**. No valid outfit left: changed clothes and, if needed, a changed face, with a message. Job data unreadable: no job, and the save goes on, household Sims included; career and level are kept if they still read; the message says the job was lost; the safety copy holds the old state. No own usable outfit and no clean donor (humans): random non-CC EA clothes for the age and gender, else EA's fixed default, household and selected Sims included, same message (Rodney 2026-12-23). | Rodney (decisions 1 and 2, docs/handoff/lostsim-recreate-facts-1222.md) |
| 2026-12-23 | A broken pet gets the stock non-CC EA outfit closest to the original; nothing is borrowed from another pet; a broken Sim is never removed. Open: the CC check reads only `CASPart` keys, so CC coat patterns (preset XML) or blends (`SimOutfit.Blends`) can still pass `DsPetClean`. | Rodney; open point: rule review |

- `kClearLostNpc` removes only a Sim proven never played: our played set (docs/14 section 8.6) was recorded since the town was a new game, the household is not in it, and no member has lifetime happiness or a visible life event (EA gives both only to selectable Sims). Anything else, or a failed read, keeps the save refused (`ClearNpcCore.History`).
- `DsRepair` (`repairlostsim`, DesimSave.cs, default ON, Rodney 2026-12-23; while ON `kClearLostNpc` removes nobody; a failed repair: see Refuse once below): Rodney 2026-12-22, "Repair household sims too". It covers NPCs, households played earlier, the active household, the selected Sim and unknown scope. Conditions: no working body, checked right before the repair; for every scope but a never-played NPC only after the safety copy of the save succeeded; own outfit and lot first; removal stays forbidden. Built (docs/handoff/lostsim-repair-1222.md, Agent 9); run in game only by the smokes named here (never-played NPC).
- Refuse once (Rodney 2026-12-23, `bugfix/repairlostsim-refuse-once-1223`; changes a household exemption on a save path, approved by Rodney): any Sim that cannot be repaired, household, selected, played, unknown scope and never-played alike, refuses one save with a warning; later saves are written without that Sim, never removing it. One safety copy per lost Sim, made before the first save that goes on; no copy = stays refused and the next attempt tries again. A later repair or reset of such a household Sim counts that copy. Kept per session (forgotten at quit, load, travel). Unchanged: dead Sims' records without urn, travel saves. Smoke PASS 2/2 on 2026-12-23 (build a922215269, queue `repairlostsim-once-smoke-1223`); only a never-played NPC was tested. Known limit (inferred by the reviewer): after one covered save, Save As over a different existing save writes without a copy of that file.
- The played-set stamp (`played: seal`) is written at every save whatever `repairlostsim` says; `clearnpc` needs it. It holds the sim clock and the mark of the saved .nhd; a stamp without a mark, or any other mismatch, means the set is not complete and nobody is removed.
- EA stores no played flag [verified: decompiled `Household` fields]. So a town started before this build never loses a Sim.
- [inferred, not run in the game] `GameStates.IsNewGame` is still true at world load of a new game. Limit: a save made under an older save name without the mod keeps the old set's mark; the trace check covers that.

## hh-lint false hits (F4, 2026-12-22, branch `duet/hh-lint-noise-1222`, tools only, no game run)

Asked by the Alienware (PR #3 task list, item 4), on condition that the noise still reproduces first. Full-tree run, both before and after:
`node tools/hh-lint.ts --base $(git hash-object -t tree /dev/null)` (every line of tracked mods/native .cs/.cpp/.h counts as added).

- **Reproduced on master `c24905ed4`:** 258 hits, 171 site + 87 creep, the same numbers as Duet's 12-21 scan. False site classes seen again: words in
  trailing comments (StandWait.cs:248, StandWaitLocked.cs:105), strings and switch-name lists (PatchHandlers.cs:153, Batch582cChecks.cs:71,
  CheckLiveMap.cs:751), switch constants (Instantiator.cs:167, Fixes.cs:2520), `World.SnapToFloor` height queries (RouteRelax.cs:105,
  SpawnerMapTag79.cs:113), `savewrite.cpp` save-phase timing names (17 hits there, e.g. :159 `SaveWriteResolve`, :171 `SaveWriteText`), and
  exemptions in a scope helper more than 30 lines away (CrowdPort.cs:280 via `CpScope`, UnseenFallback.cs:1748/1853 via `UfWhy`).
- **Fixes in `tools/hh-lint.ts`:** (a) `blankCode` blanks `//` and `/* */` comments, normal and verbatim strings and char literals, line numbers
  kept; site and exemption words match only code (an exemption named only in a comment or string no longer counts: stricter). (b) `siteWord`: a
  site word starts at a word or camel-case boundary, never inside a `kName` switch constant; `SnapTo(?!Floor)`; the save kind is
  `SaveWrite(Hook|Orig)` (the write and its trampoline), not the timing names. (c) `SCOPE_HELPERS` (explicit list: `CpScope` in CrowdPort.cs,
  `UfWhy` in UnseenFallback.cs): the site's own method (brace scan, innermost) calls the helper directly or through one same-file method, and the
  helper's body or one same-file callee holds the exemption token. Not by distance; `UfWhyCut` is left off on purpose (household line cut).
  Creep keeps its kind words on the raw window (comments name the kind there); only its exemption token must be code.
- **After:** 138 hits, 52 site + 86 creep. Site: (a) removed 94, (b) 22, (c) 4; one new true kind word: apex-test.h:81, a C++ line starting
  with `*(LONG*)` that the old comment-line skip hid. The 52 left all name a real teleport or the save write: 29 EA teleports kept in EA bug
  fixes or our hooks on EA's teleport interactions (Batch582c/d, Batch589, GenieBanish, ServiceLeave, SituWatch, InUseDirect, FollowVeh,
  CheckLiveMap, Fixes.cs:279), 8 in ts3agent test handlers (DanceFloor, Repro), 14 the `[SaveWrite]` hook itself in native code (savewrite.cpp,
  its selftest and Apex hand-back, install call; native `HhExempt` is gone, so only `hh-allow` can clear them), and CrowdPort.cs:214, the
  definition of `CpRhTeleport` whose caller is gated. Each needs an `hh-allow: <row>` line or a rule decision, not a narrower lint.
- **Creep** (vs `docs/data/hh-audit-1217`, exact file:line, data unchanged): 86 = 23 KEEP (14 teleport, 5 fake, 3 save, 1 plain) + 15 NA +
  17 REMOVE + 31 unclassified (one comment-only token gone: ts3native.cpp:3403). No safe lexical rule for the KEEP/NA rows (NA are labels and
  counters, KEEP sit beside soft words with no teleport word in 30 lines): left for the Alienware (hh-allow lines citing the row, or reading the
  audit rows by file:line, which drifts as lines move). StairDup82.cs:115/139 (and :170) still FAIL as creep.

**Pre-mortem:**
- The brace scan mistakes a block for a method (lambda, initializer, keyword): keywords, `new X(...) {` and `.X(...) {` are refused; a wrong
  span only matters when it calls a listed helper, and the innermost span is used, so the error makes the lint stricter, not looser.
- A listed helper is changed to drop the household line: the self-test checks every `SCOPE_HELPERS` entry in its real file and fails.
- A site method calls `UfWhy` or `CpScope` for another Sim than the one it moves: the helper rule passes it. The rule only says the method asks
  the scope question; a reviewer still reads the site. Kept to one same-file hop to keep this small.
- An unusual literal (C++ raw string, digit separator `1'000`) would derail the blanker: none in the tree today (grep 2026-12-22); add the case
  when the first one lands.
- Creep still reads kind words from comments, so a comment "no teleport" beside a new exemption hides it (unchanged from L8).

**Static review:** diff read against `c24905ed4` (tools/hh-lint.ts only, plus this section, PLAN line, fix-ledger row, mutation record); no
game, mod, ini or save path touched; `lintHousehold(path, lines, added)` keeps its signature, so gate-check row 5 needs no change. Self-test:
34 new asserts (each fix's false hit gone and true hit kept, helper depth, list, verification, other-file helper, local function, if-block,
Allman definition line, StairDup82 shape, real-tree helper check). Mutation: 56 markers (34 old, 13 retargeted to the new code text, 22 new),
56 killed, 0 survived.

### U2 follow-up: five blind spots (2026-12-22, same branch, tools only, no game run)

The Alienware's review of F4 (PR #3 comment 7951505967, item 3: PASS, follow-up welcome) named five ways the F4 rules could hide a future
miss. Each was first written as a failing case and run against `a9d965e65`: all 11 probe cases passed the site there (0 findings), now flagged.

1. **`byHelper`**: a helper call counted anywhere in the site's method. Now it must guard the site: in an `if`/`while` condition (the `if`
   exits with return/continue/break/throw, or its block holds the site), or an operand of `?:`/`&&`/`||` in the site's own statement;
   before the site; and on the same Sim (best effort: when the helper's first argument and the site's lower-case receiver or call arguments
   are plain identifiers, they must match). A bare call, a stored result, an argument of another call, a call after the site and a call on
   another Sim no longer pass. The one-hop method must itself use the helper's answer (a condition or a returned value). A site that is a
   gated same-file method (its definition line, a one-line overload that forwards to it, or a call of it) counts: that keeps
   UnseenFallback.cs:1748/1851/1853 (`UfCutRecover` -> `UfTeleport`) clean.
2. **`UfWhy` with `cut`**: `UfWhyBody(Sim s, bool cut)` has no default, so the helper's call must pass `false` (by position or `cut: false`);
   `true`, a variable or a missing argument fails; a callee whose `cut` defaults to false may leave it out.
3. **Save kind**: `SaveWrite*` is a site again except the four timing names of `savewrite.cpp` (the F4 false hits): `SaveWriteResolve`,
   `SaveWriteText`, `SaveWriteYieldToApex`, the `SaveWriteFn` typedef. `SaveWriteBlock(...)` hits.
4. **Interpolated strings**: `$"..."`, `$@"..."` and `@$"..."` keep their holes `{...}` as code (nested braces, strings and interpolations
   inside a hole); the text, `{{ }}` escapes, `\"` (plain) and `""` (verbatim) stay blank.
5. **`CpScope`: dropped from `SCOPE_HELPERS`.** `CpScope` (`CrowdPort.cs:91`) is `ShortcutOn("crowdporthh") || !IsPlayerSim(s)`: with
   `crowdporthh` on it answers "in scope" for household Sims with no household test (by design: that switch puts household and selected
   Sims in scope for crowdport's teleport skip, default off, docs/686 §19). The switch branch never checks the household, so it cannot be
   required to; the helper does not exempt anything. Verification now refuses any listed helper (or its one-hop callee) that reads a switch
   (`ShortcutOn`, `Instantiator.k*`, `HouseholdToo`) before its household token or in that token's statement, so a future helper of this
   shape fails the real-tree check.

- **Whole tree** (`node tools/hh-lint.ts --base $(git hash-object -t tree /dev/null)`): 138 (52 site + 86 creep) -> 139 (53 + 86). The one
  new hit is CrowdPort.cs:280 (`CpRhTeleport` called after `CpRhDecide`, whose scope comes from `CpScope`). It is real for the lint: with
  `crowdporthh` on, household Sims reach that teleport, so it needs a docs/1024 row (`hh-allow`) or a rule decision on `crowdporthh`; no
  `hh-allow` line added here (Alienware rule: added only by a lane that touches the line). No interpolation-hole, save-name or guard hit
  elsewhere in the tree.

**Pre-mortem (U2):**
- The guard test reads shape, not meaning: `if (UfWhy(s) == 0) return;` (exits when unseen) passes like the right sense, and an `if` with
  an exit in a sibling block before the site counts. A reviewer still reads the site.
- Same-Sim is best effort: a site whose Sim is a field, an expression or a capitalised local is not compared, and a class-name receiver
  is skipped (lower-case receivers only). A site with no plain-identifier argument passes on any guarded helper call.
- A gated callee is found by name; with overloads, any gated overload of the name counts (UfTeleport has two; the one-line one forwards).
- The switch-bypass check is stricter than needed: a switch read before the household token that only logs also refuses the helper (the
  real-tree check would then fail loudly, not silently).
- Interpolation: a format clause (`{x:F2}`) stays code; a hole's `:` text could in theory hold a site word (none in the tree).
- One prior self-test fixture moved: "if-block inside the gated method" had the helper after the site, which is blind spot 1; it now has the
  guard first, and that old layout is a new failing case. The F4 CpScope fixtures use a UfWhy-named helper since CpScope left the list.

**Static review (U2):** diff read against `a9d965e65` (tools/hh-lint.ts, this subsection, PLAN line, fix-ledger row, mutation record); no
game, mod, ini or save path touched; `lintHousehold(path, lines, added)` keeps its signature; `methodSpans` gains `pos`/`close` fields only.
Self-test: 62 -> 111 assert statements (each blind spot failing first, the guarded shapes still passing, all F4 asserts kept). Mutation:
96 markers (56 old, 6 retargeted to the new code text, 1 dropped as covered by a new one, 41 new), 96 killed, 0 survived.

**V3: three more unsafe shapes (2026-12-22, same branch, Alienware PR #3 7954082504, tools only, no game run).** All three passed the site at
`24653607f` (probe: 11 unsafe cases, 10 reported 0 findings there; `b.Sim.Teleport(p)` was caught only because the receiver read `im`); now
flagged in `useOf`/`covered`:
1. **Direct exit.** `if (UfWhy(a) != 0) { if (x) return; } Teleport(a);` counted because any `return` in the guarded block did. Now the guarded
   branch must itself be `return`/`continue`/`break`/`throw`, or a block holding one as a statement of its own (not inside a nested if/else,
   block or lambda); otherwise the site must sit inside the guard's own block. Applies to `gated` too (a gated method's exit must be direct).
2. **Reassignment.** `if (UfWhy(a) != 0) return; a = b; Teleport(a);` passed. Now a plain-identifier guard Sim assigned between the guard call
   and the site (`a =`, compound `a ??=` etc., `out a`, `ref a`, a new declaration of `a`) fails; `a == b`, `a.Pos = p`, `b = a` and a lambda
   parameter `a =>` do not count.
3. **Member-access target.** `if (UfWhy(a) != 0) return; Teleport(b.Sim);` passed (a site with no plain-identifier target passed any guard).
   Now a member access on a lower-case name (`b.Sim`, `a.Sim`, `this.Actor`, as an argument or receiver chain) never matches a guard on a
   plain identifier; the site passes only when a plain target equals the guard's Sim, or when it has no target at all (as before). A
   class-name path (`Vector3.Zero`, `Fixes.Teleport`) is no target. The receiver read now takes the whole chain (it read `im` from `b.Sim.`).

- **Whole tree:** 139 -> 139 (52 site + 86 creep + CrowdPort.cs:280, which commit B below closes); no new hit, no hit gone.
- **Pre-mortem (V3):** an exit in a nested block that always runs (`{ { return; } }`) is refused (stricter, none in the tree). A `break` or
  `continue` that leaves an inner loop before a site after that loop still counts as an exit (not one of the three shapes; open). The
  reassignment test is textual from the guard call to the site, so an assignment in a branch that cannot run before the site also fails
  (stricter). A site whose only target is a call result (`Teleport(Get(a))`) still passes any guard on the same method (unchanged).
- **Static review (V3):** diff read against `24653607f` (tools/hh-lint.ts, this paragraph, PLAN line, fix-ledger row, mutation record);
  `lintHousehold` keeps its signature. Self-test: 28 new asserts (16 flagged, 12 guarded or
  target-less shapes that still pass). Mutation: 116 markers (96 old, 2 retargeted to the new text, 20 new), 116 killed, 0 survived.

## Kept teleport sites (managed, rows added by the lane that touches the line)

The Alienware's answer on PR #3 (7954082504): "`CrowdPort.cs:280`: yes, keep the household exemption. `CpRhTeleport` is a teleport, so
`!IsPlayerSim` stays there whatever `crowdporthh` says."

| Site (file) | Before | Now |
|---|---|---|
| `FsbHeld` / `FsbEmpty` / `FsbPlace` (`FarSchoolBus.cs`, our ambient bus being removed) | EA's `Car.GetOut` for every passenger, retried each second for ever | Rodney 2026-12-24, this bus only: "We can page it out if we can't identify the sim. We only mind household sims". A positively known household or selected Sim aboard keeps the whole bus (NPC riders too), nobody moved, nothing destroyed, every drop path. Unknown scope is handled like an NPC: after 5 failed passes (at once at a save) moved to a routable spot, never a clouded lot; no spot = bus kept. Shared predicates unchanged. Decided by Rodney 2026-12-24: a distant stuck school bus with a Sim aboard that cannot be identified MAY be cleared; a known household or selected Sim aboard keeps the whole bus, NPC riders included. A held bus ends by option B (pool driver kept, ride resumed, EA exit at its end), with every switch off too; no driver or bus gone: EA exit, then EA reset of the Sim in place, then a player notice. |
| `CpRhIn` -> `CpRhTeleport` (`CrowdPort.cs`, rabbit hole going in; was :280) | scope from `CpScope` = `ShortcutOn("crowdporthh") \|\| !IsPlayerSim(s)`: with `crowdporthh` on, a household, selected or unknown-scope Sim was faded and set on the enter slot | `if (IsPlayerSim(s))` right before the teleport (plain player-Sim test, not HouseholdToo-aware): counted in `kCpExempt` (4558), returns `kGotTurn` (the game's wait follows); `crowdporthh` still puts household Sims in scope for the elevator skip (`CpScope` :130) and the exit pacing (:342) and for crowdport's own wait, unchanged here |
| `CpElevatorLine` -> the game's elevator teleport skip (`CrowdPort.cs`, elevator line; was :131, now :139) | scope from `CpScope`: with `crowdporthh` on, a household, selected or unknown-scope Sim in a crowd (3 Sims) or after 1 sim-minute was answered "timed out" at once (`kGo`, the game's caller then fades it and sets it into the car) or had its 15 sim-minute line timeout cut (`kWait` / `kKeep`, the same skip sooner) | `!IsPlayerSim(a)` is the scope handed to `CrowdPortCore.Elevator` (plain player-Sim test, not HouseholdToo-aware): `kExempt`, counted once a wait in `kCpExempt` (4558), the game's line and timeout unchanged; `crowdporthh` now reaches only crowdport's own rabbit hole wait (`CpRhDecide`) and the exit pacing (:359), unchanged here |

**Held bus (farschoolbus, 2026-12-24, NOT RUN).** A held bus keeps its pool driver through the save; after a load it is adopted and EA's `Car.GetOut` lets household riders off at the ride end. Reload: `FsReset` on world quit nulls the far driver, the new one re-arms the adopt [verified in our source; inferred that `load_save` fires world quit]. Accepted limit: a mod that drives EA's own bus class (`CarBusSchool`, `HoverCarBusSchool`) with a pool driver and a household rider is adopted too; no sidecar file for it. Pre-mortem: queue reset may not stop EA's route; the pool driver or rider posture may not survive the load; EA's household carpool may take the child before the test boards it (HOLLOW).

**Pre-mortem (CrowdPort row, 2026-12-22, branch `duet/hh-lint-noise-1222`, [not compiled] against the EA DLLs, no game run):**
- With `crowdporthh` on, a household Sim still waits in crowdport's loop (`kCrowdPortWait`, 1 sim-minute at most; a cancel, a free slot or a
  hand-over ends it), then takes the game's wait instead of the teleport: one extra sim-minute behind a crowd at worst, never moved.
- `CpRhIn` sleeps in that loop and shipped in v0.3.5: its body changed, so a Sim asleep in it at save time restarts once on the first load
  after the update [inferred, docs/242 §2]; only with `crowdport` on (default off). `CpRhIn` is not a hook entry, so hookbodies passes.
- `kCpExempt` now also counts household Sims stopped at the teleport (same meaning: a crowd would move the Sim, its scope says no).
- `crowdporthh` still lets household Sims take the game's own elevator skip (:130) and the exit pacing (:342); those are outside this
  answer (open for the Alienware: the elevator skip is the game's teleport).

**Static review (CrowdPort row):** diff read against `7baeea503`: one comment, one `if` before the only `CpRhTeleport` call, one header
comment sentence, six mutant markers; no switch, hook class or method added, removed or renamed; nothing written to a save.
`cscdiff` 0 head-only errors. Self-test: `tools/selftest/crowdport/run.ts` source pin (2 checks: one call site; `IsPlayerSim(s)`,
counted, `kGotTurn`, right before it); 51 core checks unchanged. Mutation: 6 markers on the changed line, 6 killed. hh-lint full tree
139 -> 138 (CrowdPort.cs:280 gone; :215, the definition of `CpRhTeleport`, stays as before).

**Pre-mortem (elevator row, 2026-12-22, Alienware PR #3 7955315004, branch `duet/crowdport-elevator-hh-1222`, [not compiled] against the
EA DLLs, no game run):**
- With `crowdporthh` on, a household, selected or unknown-scope Sim at a crowded elevator now stands in the game's line with the game's
  15 sim-minute timeout, as with `crowdporthh` off; the game's own skip after that timeout (vanilla) is untouched. Elevskip
  (`EskLineAsk`, asked first, its own `elevskiphh` / `elevskiphhunseen` opt-ins) is a separate switch and not changed here.
- `CpElevatorLine` is called from `LdsQueueHook.WaitHook` before the game's body (`WaitOrig`) and returns before any sleep: it never sits
  on a saved stack, and the hook method's IL is unchanged (hookbodies rule). `CpRhIn`'s sleeping loop is not touched.
- `kCpExempt` now also counts household Sims at elevators (same meaning). `CpScope` stays for `CpRhDecide` and the exit pacing.
- Exit pacing (:359) with `crowdporthh` on [inferred from docs/613 §2, `CanSimSkipExitWait` = `IsSelectable`]: selectable Sims (the
  selected Sim, active-household members) skip the game's pacing before our code asks, so no change for them; a player-scope Sim that is
  not selectable (an `IsNeverSelectable` member, a household-less Sim, any Sim while none is selected) enters our burst wait and can
  leave with a crowd of NPCs before the 15 sim-minute pacing ends: no teleport, the door's exit slots still pace it. Not changed (not asked).

**Static review (elevator row):** diff read against `d3651a943`: one argument changed (`CpScope(a)` -> `!IsPlayerSim(a)`), two comment
lines, four mutant markers, two header comment sentences; no switch, counter, hook class or method added, removed or renamed; nothing
written to a save. `cscdiff` 0 head-only errors. Self-test: `tools/selftest/crowdport/run.ts` source pin 2 -> 4 checks (`CpElevatorLine`
asks neither `CpScope` nor `HouseholdExempt`; its only `Elevator` call passes `!IsPlayerSim(a)` right before the `kGo` branch); the pin
fails on the `d3651a943` source (2 FAIL); 51 core checks unchanged. Mutation: 10 markers in the file, 10 killed (4 new). hh-lint full
tree 138 -> 138 (the site had no lint hit: the skip is the game's, called from its own caller).

## Save write gate

The save writer in `CloudedSaveBarrier.cs` refuses (code 11) or writes the whole save for every Sim alike. Nothing is teleported, faked or changed, so it carries no household exemption.

## Own interaction swap

`SaveOwn.cs` swaps our queued interactions for EA's (or leaves them out) around EA's save write, for every Sim, household and selected included, and puts them back. It changes what the file holds, so it is a save-changing path without an exemption: an exemption would write our class into the save, and without the mod the save still loads, our object reads as null and that Sim loses that trip and its queue ([verified, EA 1.69 IL] loader steps; [inferred, not run] outcome). Rodney, 2026-12-28: agreed; an exception to the household exemption for this fix only, unknown scope included.

| Site (file) | Before | Now |
|---|---|---|
| `SoOut` / `SoStand` (`SaveOwn.cs`, our queued interactions at the save write) | household exemption unconfirmed for a save-data change | Rodney 2026-12-28, this site only: applies to household, selected and unknown-scope Sims; a queued trip whose lot is still clouded is left out and logged | A waiting trip whose lot is still out is dropped from the file.

## v0.3.6 candidate gate notes (2026-12-21)

Pre-mortem: the only code change in the release-evidence fold is two `// mutant:` comment lines in `tools/claude-clear-probe/driver/drive.ts` (mutation-gate data, no behaviour). Failure mode would be a comment that breaks the script; none, the line is a plain comment.

Static review: diff vs `da18840e91` is PLAN.md plus those two comment lines; no game code, no Sim path, no household exemption touched. Not run in game.

## Lot page-out: household leftovers (Rodney 2026-12-24, branch `feature/household-leftovers-1224`)

Approved: a lot whose objects have an unknown owner may page out; the household's own things are sent back to it and its trash is
deleted (`cloudedleftovers`, default ON, docs/2016 part 3). With the switch off the older hold stays (unknown counts as household). This moves household objects on purpose; graves, vehicles, plants and
anything in doubt stay. No new exemption: household-owned things still hold the lot when they cannot be resolved.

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
