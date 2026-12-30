# Handoff: move-in and family switch always go through (2026-12-28)

Base ebdecdca7, branch `bugfix/movein-switch-go-1228`. No game run, no push, no gate-check or selftest-all.

## What the player gets (read and offline-tested, nothing run in game)
- Lot coming in: waited for up to 20 s, one "The house at X is still loading." notice at 2 s (move dialog, Edit Town, switch, picker).
- Lot stuck (two counted refusals) or 20 s over, move-in: full copy of the loaded save (`KeepFrom` + op 19), one notice, EA's Apply. A failed
  or impossible copy says so (`kLoadedNotCopied`) and still goes on. Only a quitting world drops the move.
- The lot is added to `sFsAccepted`, so the next save warns, copies and writes instead of refusing once.
- Family switch: same wait, "Switch anyway?" is the only dialog. A running save is waited out (ceiling 10 min, then "switch not made" notice).
  Placement: lot position, lot entry point, then a community lot; a notice when not at the lot position.

## Checks
- cloudedmovein (35/35 mutants), playpick (31/31), movefix (44/44), switchdialog: exit 0. The move-in exit 1 seen at 5b4528e17 does not show here.
- `tools/setup/build-fixes.ts` with 1.67 and `TS3_REF_DIR=game-copy/assemblies-ea169`: both build. Build not registered.

## Static review
- `CmiLetGo` changes no save data itself; it only copies, and marks the lot accepted until the next world load (`SgShortReset`).
- Prune: `ClPrunePages` keeps every page a `born.*` manifest or live row names, manifests are never pruned, `.keep-` copies are never
  written over. [verified, clouded.cpp and savewrite.cpp]
- `CmiLotIn` and `FsMayLeave` sleep with no delegate in their own frame.

## Pre-mortem
- The house stays out while the family lives there (`CbClearEnsure` -7, household lot). Expected, told to the player once, not on later loads.
- A lot re-clouded after the last save: the copy holds the older house; the newer page is protected only while the live row names it.
- The loading notice may not show under the Processing dialog. [inferred]
- The next save still needs native to arm its own copy; if it cannot, the guard's "no copy, no save" path (lots in `ouNew`) applies.
  Whether an accepted lot reaches it was not traced. [inferred]
- Save wait in the switch: whether a sleeping task resumes cleanly after an in-game save is not run. [inferred]

## Merger must do
1. Older-page retry: take native mark op 20 from `bugfix/separate-save-load-1227` @5995ee896 and call it once in `CmiLetGo`'s path, before the copy.
2. Check `CloudedSaveGuard.cs`: an accepted lot (`sFsAccepted`) must never end in "refused, no full copy could be armed" while the loaded save
   is intact, and no path may drop its live row before a manifest names its current page.
3. Register the build.

## Queue (written 2026-12-28; not armed, not run, not pinned)
`tools/harness/queues/clouded-movein-1227-ea169.json` (rewritten; the refused-move jobs are gone):
- `sv-movein-go` / `clouded-movein-go-sv`: clouded before the move (else HOLLOW), lot in, object census, save, reload, census.
- `sv-movein-go-out` / `clouded-movein-go-out-sv`: kept out, move applied, one move line, byte-identical copy (`save_check keep`), next save
  written, reload, copy still there. HOLLOW if not clouded at the move or if the lot came in.
- `sv-famswitch-yes-save`: the family-switch repro, unchanged.
At pinning: build `*.movein-go-1228-ea169` (asi, ini, fixes, agent packages), regexCases/dry-run. The notice is not readable by the agent
(one `move goes on` line plus a screenshot). That `LoadFileName` follows Save As is [inferred]; the `game_state` step fails if it does not.

## For the merger
- `CloudedSaveGuard.cs`, when `separate-save-load-1227` comes in: its `sep` predicate in `SgOutRefuse` bypasses `SgOutLetGo`, so an accepted
  lot would still be refused. Use `sep ? !sFsAccepted.Contains(o) && !(...own == sSgName) : !SgOutLetGo(o, asked)`, keep the half-in
  exclusions (`sSpiFlight`, `sCbNow`, `sRcSlice`) and keep accepted lots out of `SgSepRule`.
- Keep `sFsAccepted.Remove` in `SgOutForget` and `sFsAccepted.Clear()` in `SgShortReset`.
- `lot-source-keep-1227`: call `SgMarkBad(id, true)` in `CmiLetGo` and on a switch "Yes" (`FsNote`) so the source pages survive a reload;
  check that nothing clears the mark while the lot is out.
- Native op 20 is used by both branches [verified, git grep]: `separate-save-load-1227` `clouded.cpp:3078` (`ClSourceAsk`, older page) and
  `lot-source-keep-1227` `clouded-carry.inl:436` (`ClBadSet`, ops 20 and 21). One needs a new number (24 and 25 are taken by step 4 and Save As).

## Not done
- Objects placed after "Yes" blocking page-in until a reload: not fixed. The fix is `CbClearEnsure` marking what stands there
  (`CloudedIc.Mark(5, ...)`) and loading beside it; not small (second mailbox, walls around Sims, half-load census). Needs a game run.
- Edit Town merge/split has no agent step.
