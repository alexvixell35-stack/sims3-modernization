# Handoff: containergiveback review fixes and undo trace (2026-12-24)

Branch `bugfix/container-giveback-static-1224`. Review passed, the trace in B is answered; ready to merge into v0.3.7.
No build, selftest or background run is alive.

## A. Review findings on 7737cd11ea: all five fixed

Code `mods/ts3fixes/src/ContainerGiveBack.cs` (`CgbMove`), test `tools/selftest/containergiveback/`, text doc 2185.
Passed: the selftest (36 cases), its 9 mutants (run with a throwaway runner over the `// mutant:` lines; not recorded with
gate-check), Steam compile (`TS3_REF_DIR` = main checkout `game-copy/assemblies`; refs-resolve-check skipped itself),
`waitinglocals` (123 no-sleep proofs not re-verified, no game-copy), `check-docs-code`.

Unproven: nothing ran in the game; **EA 1.69 is not compiled (reference DLLs not on this machine, the Lenovo must)**;
reflection on private `Inventory.RemoveInternal` is verified only in decompiled 1.67; no full selftest, no build registered.

## B. Undo and redo of a sale: answered

- Verified: undo and redo are safe, the native code re-places or hides the same object. A sold object is destroyed only when
  the undo entry is finalized (flush, new command after an undo, or past 512 entries).
- Verified: `GetOwnerLot()` returns the managed field `mOwnerLot`, still the home lot at `Dispose`.
- Inferred: `Dispose` runs before the buy-mode flag clears on leaving buy mode. If wrong, the items are lost as in the
  unmodified game.

## C. Review should-fix items (2026-12-24)

A throwing `RemoveInternal` call now falls back to `RemoveByForce` while the container still holds the item; a stack with no
list is skipped; 28825 counts only a container that gave something back. Selftest 41 cases, its 12 mutants killed by a
throwaway runner (not recorded with gate-check). No game run (Rodney's decision).

Pushing to `dev` needs the personal GitHub token (`GH_TOKEN`); the default account gets "Repository not found".
