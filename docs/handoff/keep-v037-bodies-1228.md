# keep-v037-bodies-1228 (bugfix/keep-v037-bodies-1228, from ef909e57f, not merged, not pushed)

Done: merged oldframes v0.3.7 base (74157c74f); kept released v0.3.7 bodies as _v037 for BDlHook.RemoveHook, DoorGenHouseholdHook.AddHook, BDvHook.DisposeHook, CbLotHook.MoveInHook/MoveOutHook, DrPlDestroyHook.DestroyHook; hookbodies compares v0.3.5, v0.3.6, v0.3.7 and fails on an unlisted release tag; four #locals@v0.3.7 lines (false matches, checked).

Notes [verified by source comparison]: the old copies call only helpers that exist with the same signature. CbFirst changed (more thorough page-in) and is correct to call; The copies skip what HEAD added around the call (FsnTouch, UdHouseGone, MgLot/HlPageSync/RsMoveIn, destroy diagnostics), as the released body did.
GhostHook: fixed by restoring its released IL (section below), no copy.
Seen, not changed: DoorGenHouseholdHook.AddHook at HEAD calls FsnTouch twice.

## Acceptance lines (allow.txt)
Rodney 2026-12-28, relayed by the coordinator: one transient restart is accepted for v0.3.7 saves. Added 41 restart lines and 52 technical lines carried from v0.3.6 (cannot sleep, stub, lands by name).
LsfGhostHook.GhostHook needs no line now.

## GhostHook (2026-12-28): released IL restored
- Only change since v0.3.5 was its catch body (7acfb1087 line of work: sLsfErrors++ became LsfCount). Counting moved into LsfMarry (own try/catch); the hook's catch is sLsfErrors++ again.
- BfxSingedHook.AddHook also back to its released IL (unused slot removed, its hookbodies allow line removed): equal checksums, as released. With only GhostHook restored, a released BfxSinged frame found by checksum alone would land in GhostHook.
- Matching: own name plus checksum first (EA's TaskStateCollection.Read); else SsRemap by checksum alone, and two of our methods with one checksum are refused (SsRemapCore.cs Add). So never cross-resumed. SavedStacks.cs:15-16 says a hook not deriving from the game class is not found by name: if so, v0.3.7 itself drops these frames, and HEAD behaves the same [inferred, not seen for these two hooks].

DoorGenHouseholdHook.AddHook's second FsnTouch: redundant merge leftover, harmless (the second sees the Sim awake); only with farsimnraas off or a wake conflict it counts and logs twice.

## Not checked
No game run, no selftest-all, no gate. oldframes needs cwd = a checkout with game-copy (run the worktree script from the main checkout with TS3_REF_DIR). Effects of the 41 accepted restarts: taken from bodies.md and the 2026-12-26 harm review, not re-reviewed.
