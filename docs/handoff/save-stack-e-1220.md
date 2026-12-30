# Save stack group E (2026-12-20), branch feature/save-stack-e-1220 (from feature/save-stack-c-1220 @d8af411c32)

Methods (triage: callee-gap-triage-1220 rows 1, 2, 3, 7). Switches rhshare, crowdport, bunkmakebed, carpoolschoolskip are default ON in v0.3.6 (Instantiator k-constants; carpoolschoolskip kCarpoolSchoolSkip = true [verified]).
| Method | Fault | Fix |
|---|---|---|
| OjsRhWaitLoop + CpRhIn + OjsRhHook.WaitHook | real: OjsRhWait in WaitHook's frame and both sleeping loops (LoopIdle, Sleep(10)) [verified in source] | record in SaveHold; new OjsRhSteps/OjsRhWaitLoopT/CpRhInT keep token + start tick; lost token = leave with kGotTurn (game's wait), end line skipped. WaitHook_v035 + old helpers kept frozen |
| CpExitWait | real: CpExit local over Sleep(30) | CpExit stays in sCpExit; frame keeps the id (CpExitOf/Released/Leave); lost entry is made again |
| BkRoute / BkRouteHook.RouteHook | real: BkCase over RouteToSlotList | token in SaveHold; BkRouteT, BkWalkArgs, BkWalked; lost token after the walk = Route returns false. RouteHook_v035 + old BkRoute kept |
| CsRun (BCsHook) | real: closure over actor (RemoveAll), CsVoidFn/CsSkipFn locals | closure replaced by an index loop; delegates built and called inside CsHonk/CsSkip helpers. RunHook unchanged, so no _v035 |
No behaviour change besides where state is kept. No household exemption needed (no teleport/fake/save change introduced).

Tests run (Steam 1.67 refs via TS3_REF_DIR=<main checkout>/game-copy/assemblies, build-fixes.ts OK): waitinglocals (only SfWatch::OnFail this-own-class remains, not in my diff, check on base), hookbodies PASS (26 kept), savehold OK, savestackglue PASS, savestackmap PASS, new savestacke (model over SaveHold, CrowdPortCore, BunkMakeBedCore; 3 mutants killed). savestacka/savestackb do not exist on this base.
Waitinglocals data changed: two lines removed from known-offenders.txt, two frozen allow lines added, five closure allow lines renumbered (DisplayClass numbers shift whenever a closure is added or removed; merge: rerun and renumber).
Untested: no game run, no selftest-all, no gate, no build registered, no mutants on the real hook code (model only). CsRun not machine-checked (the discover tool does not follow helpers below hooks): fix read in source.
Merge hints for merge/v036rc5b-1220: files touched ObjShare.cs, CrowdPort.cs, BunkMakeBed.cs, Batch589Logic.cs, waiting-hooks.txt, known-offenders.txt, selftest-all.ts, selftest-pure.txt: same last two files as group C/F: take both sides. Group F methods untouched.
