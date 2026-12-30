# fhalarm-v035-body-1223: continue here (SaveHook_v035 fix, 2026-12-23)

**Compiled against EA 1.69 on 2026-12-23: `_kept-sums.mjs` exit 0, `_v034` 14 of 14, `_v035` 19 of 19 (SaveHook_v035 0xcf61b3bd, SimHook_v035 0x7c4d439a). recloud: 294 checks and the mutants ran; hookbodies PASS.** Step 1 is done; step 3 state: see the lane handoffs. The older text below still gives the lanes, SHAs and slot rules; its lane HEADs are unchanged.

- Done on this branch: `RecloudSavePageIn` (int) is now `RecloudSavePageInCount` (CloudedRecloud.cs, CloudedSaveBarrier.cs, selftests recloud, savebarrier, savekept). A new empty `static void RecloudSavePageIn()` is called by `SaveHook_v035` only; the save barrier inside SaveOrig does the page-in.
- The int version came with 505afeb0b (2026-12-11), the kept body with 821a7ebdf (2026-12-16).
- Selftests: savekept, savebarrier and hookbodies (exit 0) ran; recloud: base checks and mutants 1-83 as expected, run not finished at the commit (kb-recloud.log).
- `_kept-sums.mjs` on the OLD wide DLL: 14 of 14 `_v034` ok, 18 of 19 `_v035` ok; SaveHook_v035 is the only bad one.
- v0.3.6 (origin/release/v0.3.6, dev/merge/v036-final-1220) and dev/master: SaveHook source equal to v0.3.5, callee still void, no kept body needed there: no such fault. The clouding fold has it (dev/merge/clouding-fold-1221, dev/merge/v036-into-fold-1222) and needs this branch.

Lanes merged, built and pushed 2026-12-23 (replaces the state table and the SHAs below):
| Lane | HEAD | fixes package (EA 1.69) |
|---|---|---|
| narrow | a9de7c932 | `ts3fixes.package.far-take-child-beeper-1222c-ea169` 36a6f1f262cb |
| wide | ed9df21e2 | `ts3fixes.package.far-take-child-beeper-wide-1222c-ea169` 16b4c5ae5e5b |
| nraas | 13e99a490 | the wide package (builds.json row copied) |

- Per lane, exit 0: hookbodies, `_kept-sums.mjs` (33 of 33), `queue.ts --dry-run` of every queue, savekept, savebarrier, `selftest-all.ts --list --changed --base <base>` with 0 UNLISTED. The recloud selftest ran on this branch only.
- `CloudedRecloud.cs` has CRLF line ends in the three lanes and LF here: git reports a whole-file conflict. `C:/ts3wt/_selftest-logs/_kbmerge.mjs <worktree>` merges it as LF and writes the lane's line ends back. The fold will meet the same conflict.

Open: (1) permanent checksum check: recorded sums (tag, method id, sum) compared and tested for uniqueness by a check that build-fixes.ts calls after refs-resolve-check; first check that the Steam and EA v0.3.5 packages (`ts3fixes.package.v035-final4-1215-{ea169,steam167}`) give the same sums. (2) The slots below, with the SHAs of this table.

---

# fhalarm-v035-body-1223 handoff

Branch `bugfix/fhalarm-v035-body-1223`, worktree `C:/ts3wt/fhalarm-body-1223`, base 834bfa153. Merged into the three lanes below; all pushed, all worktrees clean. No game run.

## State (2026-12-22T18:44Z)
| Lane | Worktree, branch | HEAD | fixes package (EA 1.69) | selftest/gate base |
|---|---|---|---|---|
| narrow | `C:/ts3wt/fcbt-1222`, `feature/far-take-child-beeper-build-1222` | 28717fc06739bd10ac524a470f2e0516d133921d | `ts3fixes.package.far-take-child-beeper-1222b-ea169` 402bcc3c3e05 | bbd982043 |
| wide | `C:/ts3wt/fcbt-wide-1222`, `feature/far-take-child-beeper-wide-1222` | d39bd5676367f9fed8c43dc6c2a741ea1cdf1033 | `ts3fixes.package.far-take-child-beeper-wide-1222b-ea169` 34459b57402a | bbd982043 |
| nraas | `C:/ts3wt/nraas-careers-repro-1222`, `feature/nraas-careers-repro-1222` | a477df98643906c3de745eaac34b7ed29da30c1f | the wide package (builds.json row copied, wide not merged) | 4cc08750f |

- Per lane, exit 0: hookbodies, `queue.ts --dry-run` of every queue, `selftest-all.ts --list --changed --base <base>` with no UNLISTED. Pins OK; nraas has only the known `nraas-careers MISSING` mod-set line, which its slot allows. hookbodies ran before the last commits (builds.json, queue and docs only) of each lane. Agent packages unchanged.
- Old slots ended: fcbt3 (HEAD moved, wanted), fcbtwide3 and nraascb2 (selftest: hookbodies was the only FAIL, fixed by this merge), epvenue4 (STOP "head moved or not clean", not our worktree). routedest3 had its turn and was at its dry run at 18:43:41Z.

## IL checksum proof
- `FhAlarmHook.SimHook_v035`: 0x7c4d439a in both new DLLs, equal to v0.3.5 `SimHook`, shared by no other method [verified].
- `ssremap/run.ts --dll --old` itself exits 1 against the v0.3.5 DLL: it compares every kept body, also the `_v034` ones, with that one DLL and stops at the first (`AlRoomHook.RoomHook_v034`). `C:/ts3wt/_selftest-logs/_kept-sums.mjs <worktree> <new dll> <old dll>` does the same checks per release tag. Old DLL: `C:/ts3wt/fcbt-1222/build/v035-ea/Ts3Fixes.dll`, taken from 78e88cc97f3c.
- **Open, found by it:** `DisposeSaveHook.SaveHook_v035` is 0xf2b73e1b, v0.3.5 has 0xcf61b3bd. The previous narrow package has the same fault, so it is older than this branch. Source text is equal, but its callee `RecloudSavePageIn` went from void to int, which adds a `pop` [inferred: the only callee with a changed return type]. An old save with a frame in SaveHook does not land on the kept body. hookbodies compares source text and cannot see this. Likely fix: let the kept body call a void method again, with an allow for the text difference; every package then needs a rebuild. Decide this before the slots if one rebuild is preferred.

## Next: slots, none written or started
Order: routedest3 > fcbtwide4 > fcbt4 > nraascb3 (fcbt3 and epvenue4 are gone; check whether an epvenue5 exists and put it in the order).
1. Copy fcbtwide3, fcbt3 and nraascb2 `-all.cjs`. Change SHA (table; nraascb2 has it inside a rev-parse), own file name in `--go`, the `lane-<name>-` logs, header, and the self regex (`fcbtwide[4]`, `fcbt[4]`, `nraasc[b]3`: written so that the file does not match itself). Keep WT, BR, NEW, QS, bases; wide keeps its two queues and `--stop-on-fail`.
2. LIST of all three has `routedest3`; fcbt4 adds fcbtwide4; nraascb3 adds both. Every header names the later slots. busy(): a waiting slot blocks us when it is in LIST or when its file does not name us. routedest3 does not name them, so it goes first.
3. Check `--probe`, `--chains` and a copy of `_routedest3-graph.cjs`, start through detach.ts with a relative path as epvenue4 did, confirm the pid and the blocker in `.out`. No commit in a worktree after its slot started.

## Not proven
No live save with a frame asleep in SimHook has been seen. routedest and epvenue get the fix by merging this branch before the fold.
