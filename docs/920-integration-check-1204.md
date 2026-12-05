# 920. Integration check of all open contributor PRs (2026-12-04)

2026-12-04 (UTC). All 76 open PRs by alexvixell35-stack were merged into one local tree on top of upstream/main
`c72e8c62`, in PR-number order. The check looked for clashes between PRs, built the tree, ran the self-checks and
ran one combined game test. The merged tree was not pushed; it exists only to test the PRs together. This doc is
the only file on its branch.

Result in short:
- 66 PRs merge together. 13 of them are already in upstream/main and can be closed. 10 need a rebase first (§2).
- The merged tree builds (ts3fixes, ts3agent). After the fixes in §3, every gate the PR checklist names passes on
  the merged tree. Those gates are fix-repro-check, proven-fixes, swap-stack-audit, interaction-sweep-report,
  registry, ea-ini and realism.
- 16 small fixes (on 14 PRs) were pushed to the PR branches as fast-forward commits, with no code behaviour change except one
  delegate bind (§3). Two clashes need numbers from the maintainers (§4).
- Combined game run (§5): with all 54 new managed switches on, there was no crash, hang, script exception or
  new native exception on Sunset Valley or Bridgeport. The PRs' native code was not run, because it needs a CI
  build.

## 1. Method

- Merged with `git merge -X ignore-cr-at-eol`. The known shared files were resolved by tools/agent-merge.cjs rules
  plus small line-union helpers:
  - `kCounterSlots` keeps the highest value, and its notes are merged.
  - The PatchHandlers names list, registry rows, docs/index.md and the proven-fixes.txt excluded block are joined.
  - repros.json entries are matched by id and kept in front of the `sweep-*` block.
  - swap-stack-audit.csv rows are appended.
  - ts3addr rows are merged.
  - nativeExports keys are joined.
  - Instantiator one-line handler lists are joined.
- Fixes.cs is CRLF with mixed bytes, so line endings are normalized before a union. Without that, the whole file
  doubles.
- PRs already imported upstream were merged with `-X ours`. Then their leftovers were reverted: the #395 docs/548
  copy, a duplicate rewind import from #436, BlockedUse lines from #659, and residue from #750.
- Hand resolutions are listed in §1.1. Everything else was auto-resolved.

### 1.1 Hand resolutions (a maintainer merging these PRs in this order meets the same hunks)

| PR | file | resolution |
|---|---|---|
| #706 | BlockedUse.cs | Hunk 1: union of upstream's seatsnap / door-lock / seatsnaphh checks and the branch's bed-making chore check. Hunk 2: the branch's `BuPutBack` call. Inside `BuPutBack`, upstream's `HhSnap(sim, to, fwd, found && BuValid(fwd), x.Owner == 0 && HhSnapSeen(sim, to))` replaces the branch's plain SetPosition/SetForward, so the merge does not undo upstream's faded snap. |
| #707 | ts3native.cpp | Upstream moved the A10 START body into `A10StartBody()`. The branch's one added line, `RddFlush(false);`, now goes before `return DyStartEnd(A10StartBody(...))` and before the START fast path. `ApplyRouteDestroyDefer` sits next to `ApplyYieldRefuseDiag`. |
| #692 | routesnap.cpp | The write-sequence condition keeps NoPathMemo, NeighbourMemo and WaypointSnap Gather. |
| #691 | tailunlock-test.h, ts3native.ini, worldpre.cpp | Upstream's side is kept: WaterScanTable has defaulted to 1 since the #681 import, and the branch carried the old 0. |
| #671 | userdiag.cpp | Upstream op 37 is kept and ops 38/39 are added (both reserved upstream). |
| #489, #689 | discourage.cpp | Union. DrainGate (#489) and DiscYieldForeign/Own (#689) both act at forced drains and are separate switches; they compose. |
| #360 | ts3native.ini, selftest.cpp | The [Wrapper] section goes after upstream's new sections, and TestWrapper is added to selftest main. |
| #334 | monojit / monohost | Upstream already holds #334, so upstream's side is kept. |
| #898 vs later PRs | registry.md 5250-5259 | #898 edits upstream's FollowVeh row, while PRs based before it carry the old row. A union keeps both rows, so drop the old one. |

### 1.2 Conflict map (every PR, in merge order)

"clean" means git merged the PR with no conflict on top of the PRs before it.

| PR | state in the combined tree | conflicted files | resolution |
|---|---|---|---|
| #300 | excluded | not merged | native Ts3nCounters fields at offsets upstream now uses (v910-v912 and later); sizeof asserts in ~40 *-test.h differ: rebase on main and take new counter versions |
| #301 | excluded | not merged | same as #300 (native counter offsets / sizeof in *-test.h) |
| #302 | excluded | not merged | same as #300 |
| #334 | already upstream (merged -X ours) | monojit-exits-handoff.md, monohost-jit.cpp, monohost.cpp, monojit.cpp, 1 *-test.h | upstream already imported #334 (comments name PR #334); kept upstream side |
| #336 | excluded | not merged | same as #300 |
| #342 | excluded | not merged | same as #300 |
| #360 | merged | 530-wrapper-design.md, selftest.cpp, ts3native.ini | union (both status paragraphs; TestWrapper added to selftest main; [Wrapper] section appended after upstream's new sections) |
| #363 | excluded | index.md, Fixes.cs, ts3native.cpp, userdiag.cpp | UserDiag op 40 (upstream doorshare DsClassOp) and ts3fixes slots 2150-2155 (upstream SeasonsWeather 2149-2156); exit hook AdExit vs WrExit: rebase with a new op and new slots |
| #367 | merged | clean | - |
| #395 | already upstream (merged -X ours) | swap-stack-audit.csv, index.md, registry.md, DoorMirror.cs, DoorMirrorCore.cs, doorfast.cpp, hostcalls.cpp, selftest.cpp +8 more, 49 *-test.h | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #436 | already upstream (merged -X ours) | queue.ts, rewind-smoke.ts, rewind-selftest.inl | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #489 | merged | registry.md, discourage.cpp, selftest.cpp | union (new export section; DgPoll/DrainGate added next to upstream's DiscDrainBb, PfaProbeCheck and uof-defer log; selftest blocks both) |
| #493 | excluded | swap-stack-audit.csv, index.md, registry.md, Fixes.cs, Instantiator.cs, RouteBackoff.cs, a10.cpp, discourage.cpp +3 more | ts3fixes slots 3427-3445 overlap upstream 3424-3445 (spawnerskip, maptagtaskalive, lotmgrcallbacks, fireplaceherb, rummagebcast); RouteBackoff.cs watchdog start path rewritten upstream (docs/662 §3): rebase with new slots |
| #496 | merged | swap-stack-audit.csv, registry.md, Fixes.cs, Instantiator.cs, VehicleLeaks.cs | union (appended rows, Apply calls, switch cases, tunables, world-load calls); registry row already upstream |
| #542 | merged | clean | - |
| #583 | merged | repros.json, proven-fixes.txt | union of live-map cases and selftest rows; Instantiator WorldLoadFinished one-liner: upstream line + LotEntryPetWorldLoad try-block (hlines.py) |
| #584 | merged | fix-repro-check.ts, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #614 | merged | swap-stack-audit.csv | union + handler line |
| #619 | merged | registry.md, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #620 | merged | swap-stack-audit.csv | union next to #619 travelcarnew; repros.json entry added by id |
| #659 | already upstream (merged -X ours) | clean | - |
| #669 | already upstream (merged -X ours) | clean | - |
| #671 | merged | registry.md, PatchHandlers.cs, Fixes.cs, selftest.cpp, ts3addr-ea169.h, ts3addr-retail167.h, ts3native.cpp, userdiag.cpp +4 more | NoPathMemo next to SwarmGuard/DirWatch tests, PlanCand/WorkerHold/WorldPre includes); ts3addr-ea169.h / -retail167.h (row merge, 2 zero rows + 3 unresolved notes, count +2); userdiag.cpp (upstream op 37 kept, ops 38/39 added, reserved upstream); native-swit... |
| #684 | merged | PLAN.md, index.md | both entries kept |
| #687 | excluded | PLAN.md, registry.md, plancand.cpp, selftest.cpp, ts3addr-ea169.h, ts3addr-retail167.h, ts3native.cpp, ts3native.ini +4 more, 1 *-test.h | FloodMemo hooks the cell A* loop stub in plancand.cpp, which upstream rewrote after the #681 import (7 hunks, no common base): rebase floodmemo.cpp entry points onto the current plancand.cpp |
| #688 | merged | 670-lock918-syncplan.md, stuck-log.md, index.md, ts3addr-ea169.h, ts3addr-retail167.h, ea-ini.ts, native-switches.ts, repros.json | upstream keys + steerwait/obstructat/blocker2dro/landcheckro + shadow offsets, theirs' comment and self-check kept) |
| #689 | merged | 670-lock918-syncplan.md, index.md, registry.md, discourage.cpp, selftest.cpp, native-switches.ts, repros.json | DrainGate #489 + DiscYieldForeign/Own ini reads), selftest/native-switches/docs auto |
| #691 | merged | PLAN.md, registry.md, selftest.cpp, ts3addr-ea169.h, ts3addr-retail167.h, ts3native.cpp, ts3native.ini, worldpre.cpp +3 more, 1 *-test.h | CellIndex log/include/install next to upstream PfRetryNote/DoorFast); tailunlock-test.h, ts3native.ini, worldpre.cpp -> upstream (WaterScanTable default 1 since the #681 import; branch carried the pre-import 0); rest auto |
| #692 | merged | routesnap.cpp, selftest.cpp, ts3addr-ea169.h, ts3addr-retail167.h, ts3native.cpp, ea-ini.ts, native-switches.ts, repros.json +1 more | NoPathMemo + NeighbourMemo + WaypointSnap Gather all kept), ts3native.cpp (union of install calls); rest auto |
| #694 | excluded | not merged | stacked on #687 |
| #695 | excluded | not merged | stacked on #687 |
| #696 | merged | selftest.cpp, ts3native.cpp, native-switches.ts, repros.json, ini-sections.json | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #706 | merged | BlockedUse.cs | hunk 1 union (upstream seatsnap/door-lock/seatsnaphh checks + the branch's bed-making chore check); hunk 2 the branch's BuPutBack call, with upstream's HhSnap(..fade when seen..) ported into BuPutBack in place of the branch's plain SetPosition/SetForward (e... |
| #707 | merged | 67-crash-triage.md, selftest.cpp, ts3native.cpp | upstream moved the A10 START body into A10StartBody(); the branch's one added line RddFlush(false) placed before upstream's return DyStartEnd(A10StartBody(..)); rest auto |
| #711 | already upstream (merged -X ours) | clean | - |
| #712 | already upstream (merged -X ours) | clean | - |
| #713 | already upstream (merged -X ours) | clean | - |
| #729 | already upstream (merged -X ours) | clean | - |
| #741 | already upstream (merged -X ours) | clean | - |
| #750 | already upstream (merged -X ours) | clean | - |
| #752 | already upstream (merged -X ours) | clean | - |
| #784 | merged | 686-stand-wait-mutual.md, PatchHandlers.cs, fix-repro-check.ts, selftest-all.ts, build-fixes.ts | upstream lines (nextplan etc. now True upstream) + linestale/linestalehh/linestalelog names, repro notes and kLineStale* tunables; docs/686 + selftest-all auto |
| #785 | already upstream (merged -X ours) | clean | - |
| #808 | merged | ini-sections.json | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #813 | merged | ini-sections.json | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #825 | merged | PatchHandlers.cs | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #827 | merged | index.md, registry.md, PatchHandlers.cs, Fixes.cs, Instantiator.cs, fix-repro-check.ts, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #842 | merged | clean | - |
| #844 | merged | proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #846 | merged | proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #847 | merged | proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #848 | merged | clean | - |
| #850 | merged | registry-reservations.json | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #851 | merged | clean | - |
| #852 | merged | repros.json, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #853 | merged | clean | - |
| #854 | merged | clean | - |
| #855 | merged | PatchHandlers.cs, Fixes.cs, Instantiator.cs, build-fixes.ts | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #856 | merged | index.md | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #857 | merged | swap-stack-audit.csv, index.md, PatchHandlers.cs, Fixes.cs | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #858 | merged | index.md | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #860 | merged | index.md, PatchHandlers.cs, Fixes.cs, repros.json | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #887 | merged | clean | - |
| #888 | merged | index.md | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #889 | merged | registry.md, PatchHandlers.cs, Fixes.cs, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #892 | merged | clean | - |
| #893 | merged | index.md | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #894 | merged | proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #895 | merged | registry-reservations.json, swap-stack-audit.csv, index.md, registry.md, PatchHandlers.cs, Fixes.cs, repros.json, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #896 | merged | swap-stack-audit.csv, index.md, registry.md, PatchHandlers.cs, Fixes.cs, repros.json, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #897 | merged | swap-stack-audit.csv, index.md, registry.md, PatchHandlers.cs, Fixes.cs, repros.json, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #898 | merged | Fixes.cs | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #899 | merged | proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #900 | merged | index.md, ts3addr-ea169.h, ts3addr-retail167.h | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #901 | merged | swap-stack-audit.csv, index.md, registry.md, PatchHandlers.cs, Fixes.cs, fix-repro-check.ts, proven-fixes.txt | auto: agent-merge rules + line union (kCounterSlots max, name lists, registry rows by range, repros by id) |
| #902 | merged | clean | - |

The files that conflict most often across PRs: docs/index.md (18 PRs), proven-fixes.txt (16), Fixes.cs (14),
docs/registry.md (14), repros.json (12), PatchHandlers.cs (12), native selftest.cpp (10),
swap-stack-audit.csv (10), ts3native.cpp (8) and native-switches.ts (7). All of these are append-style conflicts,
so the agent-merge rules resolve them.

## 2. PRs not in the combined tree

| PR | why | what it needs |
|---|---|---|
| #300, #301, #302, #336, #342 | Native `Ts3nCounters` fields sit at offsets upstream has since used (v910-v912 and later), and the `sizeof` asserts in about 40 `*-test.h` differ. | A rebase on main with new counter versions. |
| #363 | UserDiag op 40 clashes with upstream doorshare (`DsClassOp`). ts3fixes slots 2150-2155 overlap upstream SeasonsWeather 2149-2156. The exit hook is AdExit vs WrExit. | A rebase with a new op and new slots. |
| #493 | ts3fixes slots 3427-3445 overlap upstream 3424-3445 (spawnerskip, maptagtaskalive, lotmgrcallbacks, fireplaceherb, rummagebcast). Upstream rewrote the RouteBackoff.cs watchdog start path (docs/662 §3). | A rebase with new slots. |
| #687, and #694, #695 stacked on it | FloodMemo hooks the cell A* loop stub in plancand.cpp, which upstream rewrote after the #681 import (7 hunks, no common base). | A rebase of the floodmemo.cpp entry points onto the current plancand.cpp. |

Already in upstream/main, safe to close: #334, #395 (now docs/269), #436, #659, #669, #711, #712, #713, #729,
#741, #750, #752, #785.

## 3. Clashes fixed on the PR branches (fast-forward commits, pushed)

The gates were run on each branch alone and on the merged tree. Each fix is the smallest change that makes the
gate pass. None of them changes game behaviour, except #614's delegate bind, which behaves the same for the
concrete method it binds.

| PR | branch | commit | fix | gate that failed |
|---|---|---|---|---|
| #583 | `bugfix/ea-bugs-500` | `e106c154` | proven-fixes, repros: list the docs/500 switches as not proven yet; repros before the sweep block | proven-fixes, interaction-sweep-report |
| #584 | `bugfix/watchdog-ocean-failcap` | `049861f2` | proven-fixes, fix-repro-check: list watchdogocean / watchdogfailcap (not proven yet, no forced repro) | proven-fixes, fix-repro-check |
| #614 | `bugfix/busyflag-1120` | `d4e34917` | proven-fixes: list busyflagreset, dollhouseslots as not proven yet; one shared 2110-2123 reservation row | proven-fixes; registry rows overlap with #614/#619 |
| #619 | `bugfix/travel-newcar` | `7084b668` | proven-fixes: list travelcarnew as not proven yet; one shared 2110-2123 reservation row | proven-fixes; registry rows overlap with #614/#619 |
| #620 | `bugfix/sandbox-tns` | `0055712c` | proven-fixes: list sandboxtns as not proven yet | proven-fixes |
| #808 | `post/loddrain-1130` | `fffef28b` | ini-sections: [LodDrain] (thumbstall.cpp) | ea-ini |
| #813 | `post/lodprefetch-1201` | `38e05306` | ini-sections: [LodDrain] and [LodPrefetch] (thumbstall.cpp) | ea-ini |
| #844 | `fix/ea-errors-1203` | `16de38c6` | proven-fixes: list boatexitbusy, sitonsimseat, snowcatchnosm as not proven yet | proven-fixes |
| #846 | `fix/afc-household-1203` | `6ab6c0bb` | proven-fixes: list autonomyfailcooldownhh as not proven yet | proven-fixes |
| #847 | `fix/npc-noexit-1203` | `daf0bccd` | proven-fixes: list chessstage as not proven yet | proven-fixes |
| #852 | `fix/career-beeper-1203` | `bffadd37` | proven-fixes, repros: list careerbeeper as not proven yet; careerbeeper-check before the sweep block | proven-fixes, interaction-sweep-report |
| #858 | `post/firelag-1203` | `ce3cab88` | realism: gameplay-preconditions row for the ff_emergency agent command | realism |
| #894 | `fix/jam-exit-1204` | `922cf621` | proven-fixes: list jamexitstuck, jamexitstuckhh as not proven yet | proven-fixes |
| #899 | `fix/dognospot-1204` | `2ad55357` | proven-fixes: list dognospot, dognospothh as not proven yet | proven-fixes |
| #614 | `bugfix/busyflag-1120` | `fb6337c1` | swap-stack-audit: rows for the busyflagreset / dollhouseslots swaps; BfStart binds through Fixes.Bind | swap-stack-audit |
| #620 | `bugfix/sandbox-tns` | `0fca1046` | swap-stack-audit: row for the sandboxtns swap | swap-stack-audit |

On the merged tree only, so not pushed:
- [Wrapper] was added to ini-sections.json. #360 predates that file; when #360 is rebased it needs the same line.
- The upstream FollowVeh row was dropped (see #898 in §1.1).
- #496's switches were added to the names list and the excluded block, and given EXEMPT entries (see §4).

All of these gates now pass on the merged tree: fix-repro-check, proven-fixes, swap-stack-audit,
interaction-sweep-report, registry, ea-ini and realism.

The other `tools/selftest-all.ts` failures on the merged tree fall into two groups. Some also fail on a clean
upstream/main checkout run on the same machine at the same time. The rest are the new per-fix selftests (eabugs500,
choicecard, linestale, loophunt, owidlehome), which need the Windows csc.exe; this Linux machine does not have it.
Run one by one, every listed check other than the csc ones passes. The single real gap is
`tools/hook-sites.ts --check`: `0x004D7550` is not in docs/68.
That address comes from #900 [S3SSCrashLog], a crash-logging hook inside Sims3SettingsSetter.asi (S3SS), not the
game exe. #900's branch was still being worked on, so it was left to its owner: #900 needs a docs/68 row.

## 4. Clashes that need numbers from the maintainers

- **#496 counter slots.** fakemetaseen / fakemetabackoff / placeholderunseen use slots 3720-3731, inside upstream
  LoopSkip632's 3700-3739. The code writes 3723-3725 in both. This is a real counter clash: with both switches on,
  the LoopSkip632 counters are wrong. No crash or behaviour clash. #496 needs a new slot block (the contributor
  ranges are full, per pr-preflight). Its branch also lacks the PatchHandlers names, a repro or exemption, and the
  excluded-block entry, because its base predates those gates.
- **#489 doc number.** docs/851-drain-gate.md uses 851, which upstream already has (docs/851-boattaxi-nopath-memo).
  It needs a new number.
- Not clashes, noted for the maintainers:
  - #614 and #619 both edited the same reserved row 2110-2123. Both now carry the same row text, so they merge
    into one row (§3).
  - #619 uses slot 2751 (newcartest's errors slot) on purpose.
  - Docs 643, 883 and 901 appear twice only because of PRs stacked on each other.
  - Within each ini section, no key is duplicated.
  - No two PRs claim the same PatchHandlers slot.
  - The Sim.LoopIdle double hook (#711 / #752) is already handled upstream.

## 5. Combined game run

Runs s1570 (Sunset Valley) and s1571 (Bridgeport) were made on 2026-12-04 with one game at a time, under the game
lock. Each arm was a new load with a 20 min idle phase of natural play.
- Native: the upstream main CI build ci-47297137303 (0.36.311-m1203m, `c72e8c62`) with its shipped ini.
- Managed: the merged tree's own ts3fixes and ts3agent (merged-tree commit `0e4bec4b`).
- **def** arm: every switch at its default, so all new switches are off.
- **on** arm: def plus all 54 new managed switches of these PRs, turned on from the main menu before the world loads.
  All 54 were accepted (the earlyfix answer lists 54 `true`).

This build has none of the PRs' native code. CI builds only upstream branches, and a clang build is not run in the
game. So the native switches of #360, #489, #671, #684, #688, #689, #691, #692, #696, #707, #808, #813, #856 and
#900 were **not run** here. Each needs its own CI build (see §6 step 4).

| world | arm | crash | hang at exit | script errors (ErrorTrap) | first-chance native exceptions | new-switch log lines |
|---|---|---|---|---|---|---|
| Sunset Valley | def | none | none | 0 exceptions (1 load-time correction log, 10 entries) | 2 (E06D7363, C++ throw at startup) | - |
| Sunset Valley | on | none | none | 0 exceptions (the same correction log) | 2 (the same) | petfloor 37, reachcensus 28, reachskip 18, linestale 7, chessstage 5, wildstuck 2 |
| Bridgeport | def | none | none | 0 exceptions (correction log, 4 entries) | 18 (16 AV at the same 0x77A537C7 / C7CE / D5 module sites + 2 E06D7363) | - |
| Bridgeport | on | none | none | 0 exceptions (the same) | 19 (17 AV at the same sites + 2) | petfloor 4, reachskip 3, reachcensus 2, linestale 2 |

What the table shows:
- Every arm, the def arms included, logs one heapcall C0000005 at `eip F6xx504F` right after the last snap, during
  quit. 25 of the 30 other phase runs on this machine that day logged the same line. It is an exit-time fault and
  not from these PRs.
- `low address space` lines: 11 in every arm.
- Free address space at the end: SV def 1217 MB / on 1200 MB, BP def 1076 MB / on 1091 MB. No difference beyond
  noise.
- ts3fixes log line counts by kind (def → on) show no new failure kind:
  - routefail: SV 113 → 165, BP 175 → 98. These go in opposite directions, so it is one-load variance.
  - gohere: SV 1614 → 1765, BP 1521 → 1550.
  - The new switches' own lines show up only in the on arms.
- **Hitches were not measured.** This run type (phasesoak, NOSNAP) logs no hitch_watch frames with the shipped ini,
  so there is no hitch number to compare. With one 20 min load per arm, a hitch claim would not hold anyway.
- **Verdict:** no crash, hang, script exception or new native exception from turning all 54 managed switches on
  together, on two worlds. This is a stability smoke test, not proof that any single fix works. Each fix keeps the
  proof status in its own PR.

## 6. Suggested merge order

Merging in this order (PR-number order within each step) gave only the conflicts in §1. Every gate passes after
each step's last PR.

1. Close as already upstream: #334, #395, #436, #659, #669, #711, #712, #713, #729, #741, #750, #752, #785.
2. Docs, harness and logging only, with no game code. These merged clean: #367, #542, #842, #848, #851, #853,
   #854, #887, #888, #892, #893, #902.
3. ts3fixes, default-off switches: #583, #584, #614, #619 → #620 (adjacent lines), #706, #784, #825, #827, #844 →
   #847 (EaFixes.cs Apply calls), #846, #850, #852, #855, #857, #858, #860, #889, #894, #895, #896, #897, #898
   (§1.1 registry note), #899, #901.
4. Native, after a CI build of each:
   - #489 → #689 (discourage.cpp)
   - #671
   - #684
   - #688
   - #691 → #692 → #696 (ts3native.cpp install lines)
   - #707
   - #808 → #813 (ini-sections LodDrain line)
   - #856
   - #360
   - #900, after its docs/68 row
5. After a rebase: #300, #301, #302, #336, #342, #363, #493, #687 → #694 → #695. Also #496 (new slots) and #489's
   doc number. #489 can merge in step 4 once it is renamed.

## 7. Reproduce

Merge order and resolutions: §1. Gates: `node tools/selftest-all.ts`. On the merged tree, run
`node tools/harness/fix-repro-check.ts --self-check`, `proven-fixes.ts --self-check`,
`tools/swap-stack-audit.ts --self-check`, `interaction-sweep-report.ts --self-check`, `tools/registry.ts
--self-check`, `tools/ea-ini.ts --self-check` and `tools/harness/realism.ts --self-check`.
