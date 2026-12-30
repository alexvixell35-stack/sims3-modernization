# spawnclear-late-1230: a refused re-cloud destroyed objects (2026-12-30, compiled, NOT RUN, not registered)

Fault [verified in code]: `CloudedRecloud.cs` ran `SgClear` before the page write and before the later refusal points
(pageset, sliced walks, census / stale / NPC checks, festival, owner, task, rabbit hole, ids release, alarm running,
keep register, native begin, seed, keep arm, write). The log of 2026-12-30 shows 3 meteor rocks cleared, then a refusal.

Design: the re-cloud calls no clear. The page holds every object. At the commit (row written) the lot goes on `sSgDue`;
`RcFinish` runs `SgClear` for it after the census / identity compare, before the catch-up. Same object list, same household exemptions. No new switch.

Alternatives not taken: clear just before the write (the write can still fail); clear after the write with the objects
left out of the page (native omit needs a keep row and a native change, and the spawner sets would point at missing records).

## Static review
- No clear, no yield and no refusal between a destroy and the commit: there is no destroy before the commit.
- The census, pose and refs are no longer retaken; they are taken with the spawns present, and the page holds them.
- A keep op no longer re-reads its drop list: nothing was destroyed.

## Pre-mortem
- Session-only list: after a quit, or a save that carries the page content without a page-in, the objects stay (kept, never lost).
- The page set and the refusal walks now see gated spawns: a lot may be refused where it clouded before [not verified].
- A spawner off the lot loses the set entry when the drop destroys its spawn; after the page-in it may spawn one extra before the clear [inferred].
- The page-in that ends a session save clears too, as the old order did.

## Other early side effects
- OPEN, same class, `CloudedBorn.cs:782` (born mark at a new game's first load, not a re-cloud): `SgClear` runs before
  `CbShellExt` can keep the lot, before `HbMarkUnits` can find a unit not whole, and before `Mark` can refuse. Not changed:
  the row's census is taken after the clear, so moving it needs a dry count or a second mark.

## v0.3.7
Not affected [verified at tag 790682275a]: no `SgClear`, `CloudedSpawnGate.cs` or `CloudedRecloud.cs` in the tree.

## Second session (2026-12-30)
- EA and Steam compiled clean before the two changes below; EA compiled again after both. Steam not recompiled.
- Rocks stay at a clear (Rodney 12-30); `SgStep` unchanged for a rock landing on a clouded lot. `Meteor` is in kOneShot, so a meteor made
  inside a clouded lot is destroyed and likely leaves no rock at all [inferred]. Keeping a landing rock: drop `SgSpaceRock` from SgStep;
  the create detector would then page the lot in once per impact [inferred], or a session list re-created at page-in (more code, lost on quit).
- Not checked: a stored rock's collected flag, guid, weight, value, name after cloud, page-in, save, reload. The queue object compare must show it.
- Born-world replay (`CloudedWorldTypes` meteor step) still destroys uncollected rocks at world start (EA's own dispose); not changed.
- (a) per-object exemption (`SgRefHh` IsPlayerSim, InUse, inventory, parent) now runs after script init. OPEN: the lot may be the
  active household's by then (move-in pages it in); only objects a household Sim references are skipped. Consider skipping such a lot.
- (e) NOT DONE: which refusal checks (RcRefsWhy walks, pageset) see standing spawns and could refuse a lot for good. Check before release.
- Step 3 (CloudedBorn.cs ~782) not changed; step 4 (other early side effects from `recloud begun`, CloudedRecloud.cs ~1760-2040) not done.
- game-copy junction exists in the worktree (unlink first on removal).

## Left to do
EA and Steam ts3fixes builds + `tools/builds.ts add ... --commit`, fix-ledger row, PLAN.md line, index line, queue.
Queue: copy of `stereo-keep-savematrix-rerun3-1230-ea.json` (worktree matrix-lot-compare-1230) on lot 0xF5900033F11ED680:
one attempt refused after `recloud begun` (no `spawngate cleared` line, objects on the lot unchanged), then one that succeeds
and is paged in (`spawngate cleared ... via=recloud` after the page-in).
Rocks: expect no missing Rock on lot 0xF5900033F11ED680 (163 objects before clouding, native-drop=0 for rocks); no expected-removal rule for rocks.
Cherry-pick 206a22fd9c and b4f49746d7 (tools/harness/save-matrix.ts only); forbid an ON-load failure hidden by the OFF load (queue.ts reloadFinal).

## Queue and gate docs session (2026-12-30): stopped at the context cap, queue NOT written

Done: 206a22fd9c and b4f49746d7 cherry-picked (clean, not re-tested).

Findings for the next agent (read in code, not run):
- Lot compare (`lotObjectCheck`, reload ON) is not in this branch. It is commit 02979e52a5 (with abcefb27a8) on the branch in
  worktree `matrix-lot-compare-1230`; cherry-pick both. It fails on every missing non-moving object, so the clear's removals need
  a rule: allow at most `sum=` of the `spawngate cleared ... lot=<lot> via=recloud` line missing, never a `Rock` (type =
  `GetType().Name`; MOVING_OBJECT does not match "Rock"), extra and doubled still fail.
- Queue `logForbid` reads only ts3native.log copies, not save-matrix stdout, so forbidding `clouded lot objects:` there does
  nothing. An ON-load FAIL line does reach `reloadFinal` as `reload on: ...`; prove with a save-matrix self-check or ask Redemptor.
- `--recloud-first` picks the lot itself; lot 0xF5900033F11ED680 needs a save-matrix option (op `recloud:0xF5900033F11ED680`,
  accept line for that lot).
- (a): no existing command refuses after the old clear point. `recloud-scripttask-sv` and walk-stale refuse before it (also on
  old code, so they prove nothing). `recloud-askhold` holds after it but does not refuse by itself. Proof therefore: a
  by-itself refusal (not guaranteed). Order rule for (a) and (b): a save-matrix check that every `spawngate cleared lot=X
  via=recloud` follows `recloud in lot=X census=equal` of the same cycle (queue rules cannot express order).

Left: the above, queue `spawnclear-late-1230-ea.json`, PLAN.md, fix ledger, docs/370 pre-mortem and static review, index line,
checks (save-matrix --self-check, check-docs-code, gate-check docs, test-audit --at gate).

## Gate docs session (2026-12-30)

Queue `spawnclear-late-1230-ea.json` written (packages registered, `--lot` and the lot compare are in the branch); this replaces "Left to do"
and "queue NOT written" above. Design, pre-mortem, static review: docs/370 §106.1. No expected-fail control: the old package fails only if
the baseline lot holds a rock (not verified), and an expectFail job that passes fails the queue.
Open: not run; the queue does not require a `spawngate cleared` line nor force a refused attempt; born-path `Mark` / `CbStateMk` loss.

## Gate slot spawnclear180 fails (2026-12-30)
80 PASS, 3 FAIL, all three stale test shapes, no product fault: `cloudedalarmcarry` (RcFinish tail stubs lacked the owed clear),
`frozenpageout` (a `return` inside a delegate counted as an iterator return), `rhcloud` (expected two trimmed re-censuses, the
lane removed the one after the old clear). Each new shape fails on a scratch break of its rule. Tests only: packages
spawnclear-late-1230a and the queue pin stay valid.
