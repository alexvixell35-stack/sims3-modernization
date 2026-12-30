# Lost-Sim list was never written with a Sim in it (2026-12-28)

Branch `bugfix/lostlist-write-1228`, from `da3b2c6d2` (save join). Native only.

**Fault [verified by reading, and by the selftest case below].** After a game save `SaveGameHook` (`CloudedBorn.cs`) runs
`PlayedSeal()`, `HmSave()`, then `LsWrite()`. `HmSave` always ends with `played: ownend`, which asked `ClSavedMark()`, and that emptied
the saved file's path (`g_swDone`). `lostsave` came next, found no path, got mark 0 and wrote nothing. With an empty list it answered 1
without a file, so only a list with Sims in it showed the fault.

- Since `ca44ce0c9` (2026-12-24, the managed half that added the calls in this order). Not in v0.3.7: the tag has neither the lost-Sim
  list nor the save mark.
- What a player gets: the notice "These Sims have no body and could not be noted down, so the game may not bring them back after
  loading", and after a load from the menu those Sims are not rebuilt. The check before the save (`lostprobe`) passes, so nothing stops it.
  Travel and town move keep the list in memory and are not affected.
- Logs: no harness log among the newest 20 has a save with a Sim on the list, so no run has shown the fault or a good write.

**Fix.** `ClSavedMark()` no longer empties the path; `ClSavedMarkPeek()` is gone. `seal`, `ownend` and `lostsave` get the same mark in
any order. The path cannot go stale: the native `SaveGameHook` empties it at the start of every save, and a failed or travel save sets none.
Older handoffs that say `ownend` uses the mark up are out of date.

**Other readers.** Saved mark: only those three. Loaded mark: `PlLoadedMark` already keeps one copy per reader (own, seal, lost).

**Test.** `TestPlayed` (`played-test.h`) sends the lines of one save in the shipped order with a Sim on the list and reads the file back.
`selftest.exe --played` runs only this part. `PlLostLine` takes the folder as an argument, so the test never writes to Documents.

**Open.** Full selftest, gate, build registration and a game run (a save with a Sim on the list, then a load) are not done. Each reader
hashes the saved world file, so every game save now hashes it a third time (cost not measured), and an empty list is written as a file
too, as `lostsim.cpp` was designed to (8 files kept per save).
