# Lot repair: third review fixes (branch bugfix/lot-repair-followup4-1228, from ea301ec69)

State: native compiles and `selftest.exe --clouded` passes. Managed code NOT compiled or tested. No proof yet that any test
fails without its fix. Not pushed.

Done
- Findings 1, 4, 5, 6 edited (see the WIP commit 4036d0d0b). Compile fixes: g_clOlderIn/g_clOlderOk declared before
  clouded-carry.inl; a lost line in TestClPend restored; the `.keep` assert now names the damaged page (generation 3).
- Finding 3: a whole behind load is not judged by the newest census; a short (-21) behind load now goes the older-page way
  (warn, full copy, never refused). It used to be a plain short entry, which the newest census could never match and which the
  refuse switch could refuse. SaveGuardTest expectation changed with it (not run).
- Native built for Steam 1.67 and EA 1.69 (probe-out/lot-repair-followup4-1228-st.cmd / -ea.cmd, rc 0). Not registered.

Design left open (finding 3): the only judge of an older page is native's count against that page's own count.
A (recommended): keep it. B: compare object ids with the page's `.ids` list; catches a same-count swap, but a re-drawn id on
collision would read as a loss [inferred, I-1074-4].

Left
- Managed compile 1.67 and EA 1.69; then on one commit, no edits meanwhile: saveguard, saveaudit, cloudinggates,
  `page-files.ts --self-test`, full native selftest (only --clouded ran).
- Show each test fails without its fix (none done).
- Finding 2: build + register ts3fixes 1.67 and EA 1.69 (TS3_REF_DIR=game-copy/assemblies-ea169, absolute TS3_BUILD_DIR),
  rebuild and register both ASIs (lotrepairstale1228 rows are stale). Version bump.
- PLAN.md line; docs/1074 note for items 1, 4, 6.

## Review of ea301ec69..2fd85d6f7 (FIX FIRST), 2026-12-28
Fixed: older mark with no loaded save clock (0e5b9087c), loaded clock dropped after 16 saves (62028233c), whole behind load
had no full copy (7d0bbca4f). The "Left" list above is superseded by this:
- Managed 1.67 and EA 1.69 compile, 0 unresolved, on 7d0bbca4f.
- On 7d0bbca4f: saveguard (497/497, sepsave 1004, shape 41), saveaudit, cloudinggates, `page-files.ts --self-test` pass.
- Full native selftest on 7d0bbca4f: "selftest ok" (about 20 min, slow with another worktree's selftest running). One earlier
  `--clouded` run hung over 6 min; 8 later runs passed (about 20 s). Cause not known.
- Proof that each test fails without its fix: NOT run for this round. Script ready and untried:
  `python probe-out/lot-repair-followup4-proof.py` (3 managed, 11 native undos, restores each file; end line PROOFDONE).
- Finding 2 (ts3fixes and ASI builds) dropped: the merged release build makes its own packages. PLAN.md line open.

## Proof that the tests fail without their fixes (2026-12-28)
Script `probe-out/lot-repair-followup4-proof.py <names>` (untracked; restores each file; a compile error is NOPROOF;
native undos run with `TS3_CL_NO_RANDOM=1`). "line" = `clouded-test.h` assert line, before the three tests added below.

| undo | result |
| --- | --- |
| behind-whole-no-copy, behind-load-census | failed: "a whole behind load: not judged by the newest census ..." |
| twice-unsaid | failed: "... objects may appear twice" |
| new-town-guard / clock-at-open / drop-loaded-clock | failed: lines 509 / 489 / 519 |
| older-any-save / retry-any-save | failed: lines 500 / 556 |
| no-filter-unsaid / older-in-unsaid | failed: lines 523 / 525 |
| older-not-carried | was hollow (test called ClOlderCarry itself); test added at the manifest write; rerun pending |
| other-game-damaged | was hollow; test added (another game's newer page keeps its place); rerun pending |
| damaged-released | was hollow (no case reached found==3 with a damaged page); test added; rerun pending |
| marks-not-pruned | not finished yet (compiler starved, machine at 100% CPU); rerun pending |

The "hang over 6 min": not a test hang. Seen again as a slow compile (cl /O2) and then `TestClCacheRandom` still walking
(stacks sampled: ClFindLotIn, ClCollect, ClLmPlay) on a loaded machine; the test's own comment says the same.

## Review follow-ups
1. `ClOlderAt` unbounded `drop` loop: not done yet (waits for the proof run to restore `clouded-stale.inl`). Fix
   `while (drop < k - 1 && v[drop] == ticks) drop++;` plus a damaged-`.older` case (seal + 15 equal clocks).
2. Failed full copy for a whole behind lot (read only). This lane: `CloudedSaveGuard.cs:1115` never refuses an older entry,
   `:1119` asks for the copy, but with `strict` (`:1183-1185`, game save and Separate) a copy that cannot be armed returns 11
   (`:1208`) and a failed armed copy fails the info step. 6a (lot-list-norefuse-1228, c2f78b200): same entry at `:1149/:1153`,
   `strict` only when `SgNewNameFollows(kind)` (`:1218-1221`), so the save then goes to a new name; with no new name it is
   written and warned (`:1229-1230`, `:1283`). So 6a already lets it go ahead with a notice [inferred: SgNewNameFollows and the
   new-name write not read]. No fix to build here; the merge must keep 6a's `:1218`.
