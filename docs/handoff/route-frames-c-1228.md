# Handoff: route-frames-c-1228 (group C, branch bugfix/route-frames-c-1228, base 73326d37b)

Stopped at the context limit. Not pushed.

Done (one commit each): `RheEnterHook.EnterHook` (static tables by task id, cached static delegate), `DfFind`/`DfGuard`
(game delegate `WaitForSim.WaitForSimDelegate`, `DfRouteFn` kept declared), `SwfCycle` (`SwfPlan`/`SwfProbed`/`SwfPushStep`,
state refetched after `Replan`), `BPdHook.RunHook` (`PdEndAsNobody`, shim struct kept declared), strict list in
`tools/selftest/waitinglocals/run.ts`, regenerated `CheckLiveMap.cs`.

Run: 1.67 build OK, waitinglocals OK (frames checked in the built IL, direct callers CycleHook / DfGuard / DfFind included).

Finished 2026-12-28: EA 1.69 build; waitinglocals fails on the 73326d37b bodies and passes now; allow.txt lines;
ledger rows; saveaudit, householdexempt, standwait*, dancefloorlistdiag, rabbithole*, rhhousehold pass.
Open: hookbodies fails on 10 RouteBackoffHook bodies (file untouched by this branch). Junction game-copy in this
worktree: remove only with tools/worktree-clean.ts. No game run.

Behaviour notes:
- EA gets `Delegate.Combine(RheMark, its own delegate)`: an entry resumed from a save runs EA's callback and goes in
  (EA's false path walks the Sim back outside and returns false, so answering false was worse than the old closure).
  The save writes the whole invocation list (target plus MethodInfo per entry, so `Ts3Fixes.Fixes.RheMark` is named);
  without the mod that entry is skipped and EA's survives [verified: IL, docs/1016; not run in game].
- An entry resumed from a save now always counts as acted (`RhEntry627.cs`, `RheActed`), so it never gets the relaxed
  entry; accepted.
- The live check of `prankditchempty` tests `sPdDoor` through a `// live-handle:` line.
