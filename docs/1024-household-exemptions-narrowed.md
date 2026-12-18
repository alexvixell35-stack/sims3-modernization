# 1024. Household exemptions narrowed: rule change and site audit (2026-12-17)

Branch `bugfix/household-exemption-audit-1217`. Static audit and code change; NOT RUN in game. Ledger: docs/51 §854.
ADR: docs/adr/0011 (supersedes 0006).

## 1. Rule

Rodney, 2026-12-17: the rule "Household Sims stay untouched" is dropped. Household and selected Sims, and Sims of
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
session-3 note "unknown scope loses the deadline exemption" `[verified]` in code; Rodney may override.

Counters now always 0: `hhTooLift`, `arScopeRefused`, `wxScope`, `nmScopeMiss`, `doorgen.exempt`. Dead switches for the lane handoff:
`[RouteSnap] DoorShareHousehold`, `[RouteSpeed] NeighbourMemoAll`, `[WorldPrecompute] WaterScanAll`.

Version read-back (for the lane queue): regex `^ts3native 0\.36\.351-hh1217n ` with regexCases
match `ts3native 0.36.351-hh1217n 2026-12-17 15:00:00`, noMatch `ts3native 0.36.350-v035rc1 2026-12-12 13:21:55` and
`ts3native 0.36.351-hh1217 2026-12-17 15:00:00`.

Tests: native `selftest.exe` (blocks Ds, AskLent/DoorMemoX, FglProf, PlanCand, RouteSpeed, WorldPre, own gate rewritten to the new
answers). The `*-host-test.cpp` host builds need clang (not installed here); they include the same test headers the selftest runs.
Mutants (6, each a full native build + selftest): see the gate record. No game run: a correctness queue (BP 10 min, switch
read-back, `scriptErrorsMax: 0`) belongs to the lane build.

## Pre-mortem (native rows)

- A memo answer served to a household Sim is stale: the DmxShadow/NmServe shadow compare turns the memo off for the session on the first mismatch; the 6 mutants (own gate, memo scope, door kind, mode 1 memo, seen-NPC cut, FGL memo shadow) are all killed. [verified]
- A dead switch (DoorShareHousehold, NeighbourMemoAll, WaterScanAll) is read by a stale ini and expected to act: the ini now says it is dead; retire list in the lane handoff.
- Build output committed by mistake (native/ts3native/C): removed from the index; check .gitignore on the next fold.

## 2. Managed site inventory (rows: `docs/data/hh-audit-1217/class*.tsv`, file:line, class, mechanism, switch, reason)

Classified rows (c1/c2/c3/c4 groups, 940 counted): REMOVE 209, KEEP-teleport 81, KEEP-save 48, KEEP-fake 26, KEEP 2, TEST 24, NA 542 (not
an exemption: labels, stats, probes). Applied on the lane: `UfWhyCut` (the household line dropped; `UfWhy` stays for teleports, `HouseholdLine`
in `UnseenFallbackCore.cs`), `SafeUfWhyCut`, and per-site removals in c1/c3/c4. Kept with a reason: PutDownPlace:105 (teleport),
OutfitWaitSaved:70/72 and CompatResolve:370 (persisted alarm = save), VehicleLeaks:333 (still-using not proven), BookCarry:255 (test tooling),
BirthRoute placement (`IsPlayerSim`, a jump). Rodney 2026-12-17: `UnseenOutfitNoSpin` stays ON for household Sims while unseen; `singedreacthh`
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
