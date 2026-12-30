# Save file locks: native fixes after the review of 999fa00c5

Branch bugfix/save-lock-native-1229 (from 999fa00c5). Native and native tests only. No game run, gate or selftest-all.

## What changed
- 1, 3: ClStaleLost is gone. A failed list write leaves born.<clock>.unwritten (the list itself). A load of that clock
  reads it (also born, non-paged rows), if the loaded save is not older than it. Prune counts it. The list is written again
  at the next save, at quit and on carry op 33. No record, no -3.
- 2, 4: the mark is born.<save clock>.<list clock>.<loaded clock>.<loaded save write time>.<exact>.owed, empty. Its load and
  ClReread bound the page scan with those values and keep the exact flag. Old empty marks are ignored (never shipped).
- 5: the mark is written in ClManifestPrepare, retried after the save.
- 6: op 32 is guarded; HeldWait budget is under an SRW lock.

## Managed side (not edited)
- Op 16 = -2 (already "written without its list") now also means: the owed mark could not be written. No new refusal.
- Op 33 (new): 0 nothing waits, 1 written now, -1 still failing. Optional: call every few seconds after op 16 = -2.
- Op 32: unchanged (-3 still owed, 0 nothing owed, else rows).

## Left
- Two saves at the same clock still share born.<clock>.txt (naming by save file would change the format; same in v0.3.7
  [inferred]).
- Double fault (list and record both unwritable, game killed before a retry): those lots load empty; pages get .keep marks
  and are not deleted, but the next save lists the lots as not clouded [inferred].
- Tests: selftest.exe --clouded green; on 999fa00c5 (CLT_OLD) cases f1 session, f1 next load, g, h, i, j, k fail.
- Mutant lines not run. EA build, ts3fixes, builds.json, PLAN, gate, selftest-all.
