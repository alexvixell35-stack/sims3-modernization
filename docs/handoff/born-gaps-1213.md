# Handoff: born-gaps-1213 (gaps of the review of 21e31b3ac)

State 2026-12-14: gaps 1 to 5 compile for Steam 1.67 and EA 1.69 (managed and native). Steam `selftest.exe --clouded`, `cslreader`,
`bornensure`, `saveguard` and `householdexempt` pass; no mutant survives (`CloudedSaveGuard.cs` 140, `clouded.cpp` 20, `savewrite.cpp` 2).
The EA native build has no self-test run (`noselftest`). Steps 1 to 3 below are done except `rhcloud` (its old pin is corrected in
`merge/fold-next-1213`). No game run yet. Parts 6 and 8 are not started.

| Gap | Written |
|---|---|
| 1 half loaded lot | `CslKeepLoaded`: the row ends only when the objects on the lot equal `DeferRow` what 5 (new, `CL_IC_VERSION` 19; 18 is dive lots). Else `sSgPartial`, false. Native before 19 or no id line = unknown = out |
| 2 travel save | `SwMarkFile(g_swTravel, ..)` in `savewrite.cpp`: no mark. docs/15 table, step 7 [verified there]: a travel save stops before the copy to `Saves`. Flag 2 (`traveling`) also gives no mark: a normal save made abroad then never defers (safe, no gain) |
| 3 page-in without reader | `CslBlindIn` -> `sSgNoScript`; `SgOutRefuse` adds these lots to the caller's list, `SgHold` stops a second load. Until the world is loaded again |
| 4 load-now | `ClLoadNowRc`: bound 0 or not all = -24, one ERROR line, the row stays. Managed `CslLoadNowLeft` marks such a lot `sSgNoScript`. A row with 0 objects is exempt |
| 5 tests | `cslreader` (16 new mutants), `saveguard` (6), `clouded.cpp` (5), `savewrite.cpp` (2), wiring checks in `bornensure` |

Risk of gap 4 [inferred]: if the game binds the rows itself after load-now (the host +0x3C check in `ClLayerPost` skips our bind), every lot
reads "bound 0 of 0" and all saves are refused in that session. Game check A decides this before any release.

Next, one at a time through `capped.ps1` (copy the `bd-*.sh` scripts of the scratchpad, change the worktree path):
1. `cslreader`, `saveguard`, `bornensure`, `keepidentity`, `rhcloud`, `householdexempt`, `cloudedsaveloadgroups`, `savebarrier`, `savekept`.
2. Steam 1.67 and EA 1.69 (managed and native), `selftest.exe --clouded`.
3. Mutants: `gate-check.ts --run-mutants` on `CloudedSaveGuard.cs` (check `saveguard`), `clouded.cpp` and `savewrite.cpp` (check `native-check.ts`).
4. EA queue, not started, with regex cases. A: change the guid in the head of the defer file, keep the mark, load: `bound N of N`, N > 0,
   noscript=0, one mailbox per lot. B: save, load the same save: no `defer list dropped`. E: travel, quit abroad, load the old save:
   `defer list dropped`. Plus two games of the same world, loaded one after the other.
5. docs/370 sec. 233 (what 5, version 19, the no-script rule), docs/51 (the risk above).
6. Merge later commits of `bugfix/born-double-mailbox-1213` (none at the time of writing: see `git log 21e31b3ac..`).

## Review fixes, 2026-12-14 (only point 4 is done)

- Done: 4, `CslKeepLoaded` marks every lot kept without a reader (`cslreader` 34 cases, 33 mutants; `bornensure` passes). Not compiled into ts3fixes yet.
- Open: 1, 2, 3, 5 (their cases), 6 (`CL_IC_VERSION` 21). No native line changed.
- [verified, disassembly, Steam 1.67] Managed `EndLoadObjects` has one native caller found, `0x94F109`. It is reached only after the gate (+0x3C)
  read false at `0x94EFEA` and after EA's bind loop `0x94F030`-`0x94F0F7`. With the gate closed the drain skips both. So in our hook EA has
  already bound, and the gate was open just before. V-695-4 is right about the jump; "on every saved-game load" does not fit a hook that runs.
- [verified, same] With the gate closed `0x950280` treats every index as -1 (`0x950393` -> `0x95039D`): no row is queued, objects get fresh logic.
  So native has no rows to report then, and a proxy alone does not prove the saved script: compare with the reader's objects.
- [inferred] After EA's body the reader is disposed, so nothing binds later: judge there (or after `CslHold`), with the reader's objects noted before it.
- Point 2: eligible = object found, component there, `c & 1` clear. When `ClRemapBindRows` returns < 0: eligible = n, bound 0 (refuse).
