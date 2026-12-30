# Dropped released frames: what stays waived (2026-12-24)

Branch `bugfix/hookbodies-oldframes-1224` from a2e4a11430. No shipped code changed, no build made. Decision (Rodney 2026-12-24, relayed
by the main agent): a frame that drops only once, on the first load of an older save, is left. No fix, no mechanism.

## Counts (tools/old-frames-table.ts, full list docs/data/old-frames-drops.tsv)
- 531 released methods (103 hooks, 428 helpers and lambdas) drop and are not proven sleep-free. hookbodies compares hooks only.
- 71 (22 hooks) landed on master 20b72d2f94 and drop since the third fold. 125 (21 hooks) are v0.3.5 frames that v0.3.6 already drops.
  The other 335 (60 hooks) drop on master too, but not in v0.3.6. Clouding or not was not split per commit.
- The paths over-approximate virtual calls: "may be in a save", not "is".

## Once or on every reload: NOT confirmed for all hooks
- Normal case [read in code]: ReadTask loads by name + checksum; SsRemap (SavedStacks.cs) only handles entries the game dropped. A new
  save holds the new body's checksum, so it lands. Loading the old save again drops the frame again.
- Exception [inferred, docs/242 line 27 + SsSumTable.Add]: a hook class that does not derive from the game class is not found by name,
  and SsRemap refuses a checksum two methods share. Such a frame would drop on every reload of a NEW save.
  250 patch-table hooks fit offline (plain class, shared checksum, sleep not ruled out). It is a candidate list, not a run-time proof.
  The offline check leaves out the stubs, whose checksums win over ours, and matches `class X` by text.
- Six waived hooks are in it; their rows say OPEN, not "once": MtShellHooks.NameHook, MtShellHooks.AddrHook,
  RhHhCareerHook.LeaveHook, RhHhSchoolLeaveHook.LeaveHook, PoolNoLaneHook.TestHook, PoolNoLaneHook.DTestHook.

## Possible permanent harm (picked by hook name and purpose; bodies and cleanup NOT read; all other hooks: not checked)
LsfGhostHook.GhostHook, OccWolfRevertHook.RevertHook, RouteBackoffHook.BtStart, RouteBackoffHook.UfPre / UfArrive / UfGhostCut,
HbwHook.WaitHook, CbLotHook.MoveInHook / MoveOutHook, RhHhOppMgrHook.DoneHook, RhHhSimHook.GradHook, RhHhStaticHooks.GradHook,
DrPlDestroyHook.DestroyHook, BDvHook.DisposeHook, CbStoneHook.SpawnHook; helpers Fixes.CpExitWait (rabbit hole exit), Fixes.RaFinish (fade).

## Open
- hookbodies --base=v0.3.6 FAILs: 113 changed bodies and 1 local type (before this branch too, same allow rows). Rows are tagged
  @v0.3.5; not added for v0.3.6, because each needs the once-only answer first.
- Settle the exception: how the game resolves a plain hook class by name (native table read), then the 250 candidates.
- RouteBackoffHook.UbwPreSim and SteadyGigHook.MissedHook already said "frames land"; the four other landing rows are corrected.

## Settled: which hooks drop on EVERY reload (2026-12-24; replaces "Once or on every reload" and the 250 list above)
Per hook shape, for a save made and loaded with the same build. No game run on this; per-hook results are [inferred, script on built DLLs].

| Shape | Drops on every reload | Evidence |
| --- | --- | --- |
| Hook class derives from the game class that holds the target | no | reader looks the name up with FlattenHierarchy [verified in code] |
| Plain class, one target class, no other methods | no | `swapdelegates` (SwapDelegates.cs SdSync/SdEligible, in v0.3.5 and v0.3.6) maps the hook class to the game class, so name and checksum match [verified in code] |
| Plain class left alone by `swapdelegates` (two target classes, or a helper or lambda), checksum unique | no | SsRemap finds it by checksum [verified in code; counter 760 in docs/242] |
| Same, but another installed target or stub has the same checksum | YES | SsSumTable.Add stores zero, SsRemap skips, ReadTask returns null, the task restarts [verified in code] |

- Name written: the hook's class + the game's method name + parameter types + IL checksum (PersistWriter MethodInst case; SwapMethod copies the class word, keeps the name) [verified in code].
- Run evidence for the YES row: docs/242 §7 has two entries refused on saves of the same build, 55B40D0E and CC5013C0, "name unknown". In that
  package (game-copy/swapfix) three hooks share each of them; CC5013C0 is in none of the ten game assemblies on disk [verified by script]. That was before
  `swapdelegates` (2026-11-18). That these hooks caused the refusals is [inferred]; NRaas DLLs were not hashed.
- Counts of tied, plain, not proven sleep-free hooks (mapped / left alone / target class not read by the script): v0.3.5 103 / 38 / 52,
  v0.3.6 121 / 49 / 64, this head 126 / 64 / 64. Of the 64 left alone 35 have a call path to a sleep. Switches on or off: not checked.
- Interactions among them: PbHook.RunHook (TakePhoto), PpHook.RunHook (PaintPortrait), RideRunHook.DismountHook and BeingDismountedHook, all since v0.3.5.
- Third fold, tie new against 20b72d2f94, left alone, path to a sleep: LtwBsHook.TopHook / AllHook, MvfObjHook.LastHook / GiveHook, OccBiteHook.WolfHook,
  OccZombieHook.ZombieHook / PermaHook, PenPickHook.Hook, PenWkPickHook.Hook, SclHook.DisposeHook. Not read: TrsJogHook.GoHook / HereHook.
- Waiver rows: RhHhCareerHook and RhHhSchoolLeaveHook are mapped, now "once". MtShellHooks.NameHook / AddrHook are left alone and tied: stay OPEN.
  PoolNoLaneHook.TestHook / DTestHook: target class not read, stay OPEN.
- Also open: stubs. A frame in a stub is found by checksum only; 42 checksums are shared by two or more hooked game methods on this head. Not listed per hook.
- Proposed fix (not built): give each left-alone tied hook its own class per target class, helpers moved out. `swapdelegates` then maps it. Bodies stay the same;
  no new mechanism. Start with the four interaction hooks.
- Scripts were local (build/er/tie.ts, new.ts, map.ts), not committed.
