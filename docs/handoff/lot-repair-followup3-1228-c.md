# Lot repair follow-up 3, lane 6d (stopped on context limit)

## Done
- dc2b10b22's three gates reverted: `SgWriteJudge` sets `sSgWrite` around every check, the only other caller
  (`SgKeepsOld`) has no caller in the mod (dead, can be removed with its tests). `RefuseAllowed` stays for the
  town-move fix in `SgKeepWrite`.
- Tests for the town move and the no-older-copy notice; each fails with its fix removed.
- saveguard 485/485, sepsave 1004, source shape 41.

## Left
1. `SgManifestWrite` rule gap (design, not built). A save without the list still loads: `ClOpenImpl` takes an
   earlier manifest, or reports pages-missing (-2); lots clouded since then may come up empty, pages stay on disk.
   So it must not be refused. Fix in `CloudedSaveManifest.cs`: on `res == -1` (nothing written, old file whole)
   copy the old save (`CloudedIc.KeepFrom(sSgName + ".sims3")`, `Carry(19,0,0)`, best try, sSgName not empty),
   then `Carry(15,0,0)`, `w = ea()` again, `res = Carry(16,0,0)`. The second write returns -2 and `kWarned` is told.
   A failed copy does not stop the write. `kRefused` and the mutant "a normal save is not refused" then go;
   update `ListCases` (SaveGuardTest.cs, about line 749-771) and grep householdexempt for the text.
2. Build ts3fixes 1.67 and EA 1.69 (not built).
3. Run saveaudit, cloudinggates (600 s+, background), householdexempt, travelhold, savekept, singly.

## Left 1 done (lane 6e): list of clouded lots cannot be written
`CloudedSaveManifest.cs`, now inside `SgKeepWrite` in `CloudedSaveBarrier.cs`: tried again once, then full copy and written without
the list (warned, lots named), no copy: new name through `SaveHook`, no `SaveHook`: refused. Trips: native's two prepare tries, warned.

Load side gap [verified in `ClOpenImpl`]: a load takes this save's list or the newest earlier one. Lots not in that earlier list
(clouded since) are not in the set: they load empty, no log, no notice, no repair. Only a wholly missing or unreadable list is
reported (-2 pages-missing). A later save of that load may prune their pages (`ClPrunePages`) [inferred; docs/51 not updated].
To close: native needs a record, outside the list, of which lots this save clouded (or must keep pages no list names).
