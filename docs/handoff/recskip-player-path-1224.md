# RecordSkip: missing player path (design only, 2026-12-24)

## Writers of the skip list (verified by reading code and grep of mods, tools)
- Memory g_rkPick: RkIcPick op 1 (add), op 0 (reset) in clouded-recskip-ops.inl; RkLoadPick reads the file at world load.
- File lw\clouded\recskip\<world key>.txt: only RkIcPick op 2. No tools/*.ts writes it.
- Managed caller of ops 1 and 2: only RsPick (CloudedRecSkip.cs:208, :215), reached only by CloudedRecSkip("pick"/"pickold"),
  the harness op. So for a player ON indexes records and skips nothing.
- g_rkOut is "not live now", not the list.

## Design
1. Skip only: world-file records on a community lot, not active, no household; no Sim, rabbit hole, parent or slotted child;
   and unchanged since load. Today's guarantee is only "same as the .world file" (index row: start, len, hash of the WORLD
   record). "Unchanged since the last full save" is NOT available: skip runs on world-file loads only, never save loads
   (the save's script stream would orphan, docs/370 sec. 51.4). So a normal save load gains nothing.
2. Writer: the managed side, after a successful world-file (new game) measuring load: all eligible records, closed flag.
3. Invalidation: header already pins world file size + time (world patched: list dropped). Lot edited, Sim moved in, lot made
   active or residential: nothing on disk changes, so RsLotOk must be re-checked at LOAD (natively: not active, type community).
   Save-as / older save / travel / crash between saves: irrelevant while save loads never skip.
4. Gain: only the object-create time of skipped records, only when a world is first loaded from its .world file (new game,
   travel first visit), and every save pages them all back in first, which spends it again. Net: near zero.
5. Recommendation: do NOT build the picker. Sliced save-complete (docs/370 sec. 67, 212) and lazy carry-save (docs/1001)
   work on whole lots and on save loads, where the time is. Keep RecordSkip as a harness-proven mechanism.
   If Rodney still wants it, smallest first step: measure only. One new-game load with "pick" on all eligible records, then
   a second new-game load of the same world: compare load time, then time the first save (page-in cost). No shipped code.
