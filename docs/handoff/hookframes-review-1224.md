# Handoff: third-fold hook frame review fixes (2026-12-24)

Branch `bugfix/third-fold-selftests-1224`. Stopped at the context limit.

## Done
- Item 1 and 2: compared the IL of the v0.3.5 and v0.3.6 builds with this head (checksum and local types per method, including where SsRemap lands a dropped frame) [verified by build and script; no game load].
  - 9 RhHh hooks (LocHook, WorklotHook, 2x GradHook, ReqHook, SetupHook, TargetHook, DoneHook, CostHook) had a list local in the release and a long now with equal checksum. `RhHhUnlend(l, 0)` changes the opcodes; the old frame drops.
  - v0.3.5 `CrSwe0.StartHook` frames would have resumed in `HbwHook.WaitHook_v035` (same checksum, other locals). That kept body is removed; both restart once.

## Open
- v0.3.6 `LsfGhostHook.GhostHook` checksum equals head `BfxSingedHook.AddHook` (other signature). Harmless only if `Urnstone.GhostToSim` never sleeps [inferred, not checked].
- `CloudedAdvKeysDrop`, `CbAdvKeysLoad`: local type renamed (SpKeyRec to CloudedSpecialCore.Rec); not checked for sleeping [inferred: they do not].
- Evaluation-stack types are not compared.
- No selftest yet for "same checksum, other locals against a released base". Sketch: build the base and head DLLs as in `tools/selftest/ssremap --old`, use `il-checksum.ts` and `methodLocals`.
- Allow.txt reasons for other locals-only entries and the "nothing under it yields" claims: not reviewed. MtHooks and MtShellHooks reasons unchanged.
- Review items 3 (PlayWait.cs:44), 4 (InstProbe.cs:446), 5 (SaveHold.cs:28), 6 (docs/index.md lines): not started. Add this file to docs/index.md too.
- Checks not run on the final head: maptag, clearnpc, playwait, probe tests, rhhousehold/savehold if not reported.

## Old-frame IL compare (branch `bugfix/old-frame-check-1224`, stopped at the context limit)

Tool: `tools/old-frames.ts <base ref> --asm <assemblies dir>` with `TS3_REF_DIR` set. It builds the base and the working tree
with each ref's own build script, finds where a saved frame lands, compares locals, evaluation stack under calls and callee names and
return types, and filters by the call graph (`waiting-hook-sleep.ts`; class `no` = dropped from the list; newobj callees not followed).

Results (build and script, no game load):
- v0.3.5: 3418 same, 22 FAIL (18 `can sleep: yes`, 4 unknown), 456 dropped.
- v0.3.6: 3946 same, 9 FAIL (7 yes, 2 unknown), 351 dropped.
- Case 1 is NOT harmless: v0.3.6 `LsfGhostHook.GhostHook` is `can sleep: yes` by call graph and lands in `BfxSingedHook.AddHook`.
  Not fixed yet. Fix idea: change AddHook's opcodes (no behaviour change), after checking AddHook frames of both releases.
- Case 2: `CbAdvKeysLoad` renamed local, class `unknown` (not proven either way). `CloudedAdvKeysDrop` is not in the FAIL list.
  Why it is absent (class `no`) is not checked separately [inferred].
- `can sleep: yes`, v0.3.5: AgeUpSwapCheck LiveMeta DirectB14 DefCmpObj FlipCheck PickDueSims EnvScopeOf CcPlan FarHubEnsure
  LhEnsureTask OutfitWaitCheck SwFinish UfStuckDefer UfSiteWhy WpWhy RouteBackoffHook.AsyncKindStart MtHooks.WinHook FtaHook.BringHook.
- v0.3.6: AgeUpSwapCheck FarHubEnsure LhEnsureTask OutfitWaitCheck MtHooks.WinHook FtaHook.BringHook LsfGhostHook.GhostHook.
  Most differ only in callee names (same opcodes, another callee); each needs a read: harmless rename, or changed frame.
  `MtHooks.WinHook` contradicts the allow.txt reason "nothing under it yields" (read the witness first).

## Next
1. Read the full lines (`build/of-v0.3.x.txt`, rebuild with the tool) and the witness path for each `yes`; fix or justify. Fix case 1.
2. Wire `compareFrames` into `tools/selftest/hookbodies/run.ts`: key `Class.Method#frame[@ref]` (extend the `parseAllow` regex),
   a known bad pair in the self-check (literal `M` objects are enough), SKIP line without `TS3_REF_DIR` assemblies.
3. Case 4: allow.txt reasons (Mt*Hooks "nothing under it yields"), checked against the call graph.
4. Dropped frames are listed as a count only (`r.dropped`); v0.3.5 and v0.3.6 are treated the same. No decision taken.
5. Run compile, hookbodies (both bases), waitinglocals, householdexempt, rhhousehold: none run on this branch yet.

## Triage of the old-frame FAILs (2026-12-24; replaces "Next" items 1 and the two open cases above)

Run: `node tools/old-frames.ts <base> --asm <assemblies>`. Before the fixes: v0.3.5 22 FAIL, v0.3.6 9. After: 17 and 6, all in the
harmless rows below. "Sleep" is the call-graph witness for the released body (build and script only, no game load).

### Dangerous, fixed (frame now dropped)
| method | releases | difference | sleep witness |
| --- | --- | --- | --- |
| LsfGhostHook.GhostHook | 3.6 | resumed in BfxSingedHook.AddHook (other signature and body) | by call graph (see step 1) |
| CcPlan | 3.5 | parameter Predicate<GameObject> is now GameObject, same checksum | CcGrace > Simulator::Sleep |
| CcNextBlocker | 3.5 | same parameter change | unknown: delegate invoke |
| CcNearDoors | 3.5 | same parameter change | unknown: delegate invoke |

### Unclear, fixed (restart accepted)
| method | releases | difference | sleep witness |
| --- | --- | --- | --- |
| CbAdvKeysLoad | 3.5, 3.6 | local #8 SpKeyRec is now CloudedSpecialCore.Rec<ObjectGuid> | unknown only: native call without a body |
| MtHooks.WinHook | 3.5, 3.6 | released static WinHook(MapTagWin), head instance WinHook(); same opcodes. A resumed `finally` would also take sMtWin below 0 | MapTagWin::Update > ... > OutfitUtils::SetOutfit > Simulator::Sleep (conservative) |

GhostHook: BfxSingedHook.AddHook passes an unused slot to BfxSingedWitnesses (4eb042bb to fdde26ef), so its own released frames
drop too. The other five call the empty `Reframe(0)`. Built IL: no released or head method shares any of the six new checksums.
hookbodies needs one new allow line, BfxSingedHook.AddHook.

### Harmless (locals and stack under calls identical; only the named difference)
| method | releases | difference and why it is safe | sleep witness |
| --- | --- | --- | --- |
| AgeUpSwapCheck, FarHubEnsure, LhEnsureTask, OutfitWaitCheck | 3.5, 3.6 | callee Simulator.GetProxy (IScriptProxy) is now GetTask (ITask): the result is only compared with null, neither call sleeps, no local or stack slot holds it | TimeTravelerSim chain or AddObject > AcquireDriver > Simulator::Sleep |
| LiveMeta, DirectB14, DefCmpObj, FlipCheck, PickDueSims, EnvScopeOf | 3.5 | callee SafeUfWhy is now SafeUfWhyCut: same `int (Sim)`; the resumed body runs head's intended rule (docs/1024) | UfWhy > ... > Simulator::Sleep |
| UfStuckDefer, UfSiteWhy, WpWhy, RouteBackoffHook.AsyncKindStart | 3.5 | callee UfWhy is now UfWhyCut: same `int (Sim)`, same reason | same chain |
| FtaHook.BringHook | 3.5, 3.6 | FtaNoChaperone is now FieldTripAdultCore.NoChaperone, same body | Situation::Exit > ... > RequestState |
| FtaHook.CarpoolHook | 3.5, 3.6 | FtaCarpool is now FieldTripAdultCore.Carpool, same body | unknown: stub without a Patch site |
| SwFinish | 3.5 | lands in SyncWaitHook.SwFinish, the frozen copy: same signature, locals and callees | SwWho > ... > Simulator::Sleep |

CloudedAdvKeysDrop: local types differ, but the call graph says nothing under it sleeps (class `no`), so it is never on a stack.

## Old-frame selftest (2026-12-24)

- Merged `bugfix/third-fold-selftests-1224` @ 72f85ae826 (no conflicts).
- New `tools/selftest/oldframes/run.ts` + `allow.txt`: v0.3.5 17 differ / 17 allowed, v0.3.6 6 / 6, 0 FAIL, 0 unused lines.
  An allow line pins the changed elements with their count. Without assemblies or call graph it prints SKIP; selftest-all lists it
  as local-only when `game-copy/assemblies` is absent (also when only `TS3_REF_DIR` is set, as for waitinglocals).
- `hookbodies/allow.txt`: every v0.3.5 "does not yield" claim that the call graph does not support is reworded. All those frames are
  dropped on load, except FtaHook BringHook and CarpoolHook (pinned in oldframes). Call-graph `yes` is over-approximate.
- Open, not checked: several dropped v0.3.5 bodies are lend hooks (RhHhCareerHook.LeaveHook, RhHhManagerHook Job/School,
  RhHhSchoolHook.AssignHook, RhHhCostHook, RhHhOfficeHook, RhHhCarMenuHook). A dropped frame never runs its unlend. Whether a
  v0.3.5 save can hold lent household state, and whether load cleanup removes it, needs a read.
- `tools/pr-preflight.ts` dies with `spawnSync git ENOBUFS` on `git diff -U0 <base> HEAD` (line 181), so the pre-push hook's
  "pr-preflight warns" text is empty and no preflight check ran. Fix: larger `maxBuffer`.
- Not run on the final head: compile, waitinglocals, householdexempt, rhhousehold, saveaudit, savehold, playwait, maptag,
  clearnpc. Run: hookbodies PASS, oldframes PASS (both bases).
