# Two saves at one game clock (branch bugfix/same-clock-1229)

Fault [verified, red test]: paused game, save, view the clouded lot, Save As. Both saves use born.<clock>.txt, the later
list replaced the earlier one, and the prune then deleted the lot's page. Loading the first save lost the lot.

Fix (clouded.cpp): ClKeepPrev copies the list to born.<clock>.<its write time>.prev before it is replaced. ClOpenImpl
ranks these beside the .txt by the loaded save's write time (newest list not after the save). The prune counts them.
A failed copy is logged and the save goes on.

Test: selftest.exe --clouded, lost-lots cases g (red before the fix) and h (retry write; red without ClKeepPrev there). TMP/TEMP private.

Review [verified in code]: ClOlderCarry writes page sidecars and ClStaleCarry .retry marks, no born list, so neither needs .prev.
Lists are written before the save (.pending) or dated with it (ClSetTime), so never newer than their own save; CopyFileW keeps the time.
No managed, harness or tool code reads born.* lists by glob. Retry write over the first save's list: covered by ClKeepPrev at the failure (lost-lots case h).

Known issues, not handled:
- The earlier list is held at the load (-3), then a save: its .owed mark names the clock only, so that save follows the .txt.
- The copy fails (file held) but the replace succeeds: the earlier list is lost, as before.
- An older build does not read .prev and its prune can delete pages only a .prev names.
- A save with no list of its own clock that falls back to this clock's list reads the .txt, the later one [inferred].
- The retry path: the new list cannot be written AND the earlier one cannot be copied: the retry writes over it.
- .prev files are never removed, like the .txt lists: one per paused re-save. A cap could drop a page a kept save needs.
- A save file whose time a copy or restore moved past both lists takes the newest list, as before.

Left: builds.json, full build.cmd and EA build, mutants (two lines added), game test.
