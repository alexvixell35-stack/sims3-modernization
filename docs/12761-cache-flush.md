# 12761. The texture caches are forced to the disk at their close, not in play (2027-01-02)

Status: works in game (2 January 2027, with a test delay); off by default. Checked outside the game with the game's own package code on real files (see Proof status). Source `native/ts3native/cacheflush.cpp`, self-check `TestCacheFlush` in `cacheflush-test.h`. Code claims are [verified, disassembly of the Steam 1.67 exe] unless marked otherwise.

## Release facts

| | |
|---|---|
| Key | `[CacheFlush] Enabled=0` in `ts3native.ini`: OFF by default until a gain in ordinary play is measured. `Mode` 1 (flush left out until the file is closed) or 0 (only measure), `TestDelayMs` (test only) |
| Player gets | the short freeze of the whole town about 3 seconds after several Sims changed clothes, and during it once the town's texture cache is full, goes away [expected, not measured] |
| Builds | Steam 1.67. Retail 1.67 and EA 1.69 log `SKIP cacheflush`, nothing is changed |
| Hooks | calls at `0x4A9BF7`, `0x4A852C`, `0x4A8537`, `0x4A8EEF`, `0x4A94E7`; package vtable slot `0xFB2618`; bytes and targets checked first |
| Readable | export `ts3native_cacheflush` (docs/registry.md), `cacheflush:` lines in `ts3native.log` |
| Files | one small marker file next to each open cache, removed at its close. After a power cut the cache itself is deleted |
| Saves, scripts, tuning | not touched |

## The fault

- Each new outfit or object texture sets a timer: flush this package in 3000 ms (`0x735E69`). The main thread then calls the package flush `0x4A9B70` (`0x736D70`).
- A full cache (`0x5BB970`) deletes old textures, flushes (`0x5BBA8A`), and does so again until one gap is large enough. Full is ordinary: the limit is 500 MB.
- `0x4A9B70` takes the package lock (`+0x270`), writes the index and the header, and calls `FlushFileBuffers` (`0x4A9BF7` to `0x4A7630` to `0x4DB8E0`). It gives the lock back at `0x4A9C24`.
- Every lookup of a resource asks each open package "do you have this key?" and needs that lock (`0x4A94E7`). So the simulation waits for the disk together with the picture.
- About 1,400 test logs since 20 December: 1,412 waits of 20 ms or more at this place, 147 s in all. In 113 of the logged hitches the main thread stood inside the flush itself. Median of the stalls long enough for a log line 184 ms, 90 percent under 437 ms, longest 2.9 s. On a quiet SSD they are rare.

## What the flush protects

- These caches are opened with the options `0x12`. Bit `0x10` puts the space of a deleted record on a second list (`+0x368`), and a new index always goes to a new place. After the flush, `0x4AC730` adds that list to the free space (`+0x344`).
- So an index on the disk never names space that was already given to another record. That is the whole purpose: protection against a **power cut or a crash of the system**.
- A crash of the game alone loses nothing with or without the flush: what was written is with the system.
- The protection has a hole in the game itself: index and header go out with no flush in between, so a power cut during the flush can leave a header that names an index which is not there.
- **The game cannot see such damage.** At the opening it checks the header (`0x4A7AD0`: signature, version, the index lies inside the file) and the shape of the index. An index entry is place, packed size, size and kind. There is no checksum for the index or for a record, so a wrong texture or worse would be read. A missing or empty file is no problem: it opens with `OPEN_ALWAYS`, and an empty file gets a new header (`0x4A7B80`).

So simply leaving the flush out would be a real, if small, new risk. It needs a replacement.

## Why not a helper thread

- The game opens the file for synchronous use and shares it for reading only (`0x4DB4C0`).
- A copied handle is the same file object. Windows lets one call at a time into a synchronous file object, so the main thread's next read or write of the cache would wait for the flush, with the package lock held. The wait would only move. [known behaviour of Windows, not tested here]
- A handle of its own needs write access for a flush, and the game's sharing refuses that.
- Under Wine it would work, but that is no reason to build it for the others.

## What happens now (`Mode=1`)

1. **Before such a cache is opened**, a marker file `<cache>.unflushed` is written next to it and forced to the disk. That is during a load or at the start of the game. No marker on the disk means that no flush is left out.
2. **In play** the flush writes index and header as before and skips only the disk call. The answer is "yes", so the free space is joined as before.
3. **Before the file is closed** the real flush is done. Only if it succeeds is the marker removed.
   - The close function `0x4A8500` (calls `0x4A852C` and `0x4A8537`) does not hold the package lock at that point.
   - The third call, `0x4A8EEF`, is inside the lock (taken at `0x4A8E1D`, given back at `0x4A8EF8`). Only a package with byte `+0xD` set gets there. The constructor clears that byte (`0x4A8FA8`) and no other write to it was found in the package code, so these caches should never come that way. That hook is a safety net.
   - If the game cannot open the file at all, a marker written for that opening is removed again. One that was there before stays.
4. **A marker at the next opening** means that the cache was not closed in order:
   - The system has run on since: nothing is lost, the cache is used as it is. This is the case after a crash of the game.
   - The system was started anew: the cache file is deleted before the game opens it, and the game builds it again. This covers the game's own hole as well.

"Started anew" is the boot id of the Linux kernel under Wine, else the start time worked out from the system clock, which the marker stores. Without boot ids, start times more than two minutes apart count as two starts, so a clock that was set by more than that only costs the cache. A new start is missed only if the clock was set back so that both start times fall within two minutes of each other. `Mode=0` looks at old markers too, but writes none.

**The price:** after a crash of the game followed by a restart of the computer, the cache is deleted although it was probably fine. The outfits of the town are then put together again, as in a new town. The same would happen after every normal quit that leaves a cache open: the marker stays, and the next start of the computer costs a healthy cache of up to 500 MB. **That a normal quit closes all of them is not shown yet.** Leaving the town closes the town's caches, but the game opens `simCompositorCache` again for the main menu (`0x5EB9C0`), so only a quit to the desktop can answer it. If the switch is turned off while an old marker lies there, nobody looks at it.

Limits: only `simCompositorCache`, `compositorCache`, `<world>_sims` and `<world>_objects` (`.package`) with those options, and only flushes of the main thread. Saves, mods and all other packages get one check of name and options at a flush, an opening for writing and a close. Each lookup in another package costs four compares at `0x4A94E7`. Writing the index stays under the lock.

With `[PackWait]` (docs/12758): same package class, other addresses. Either can be on alone. PackWait answers questions while a record is written; its table lists the flush among the cases that still wait.

## Log

- `cacheflush: <file> open, mode 1, marker on the disk`
- `cacheflush: mode 0, <file>: forced to the disk in N us` or `cacheflush: mode 1, <file>: flush left out until the file is closed (N so far)`
- `cacheflush: mode 0, thread N (sim) waited N us behind a flush`: 20 ms or more
- `cacheflush: <file> closed, N flushes had been left out: forced to the disk in N us, marker removed`
- `cacheflush: <file> was not closed in order, but the system has run on since ...` or `... was open when the system stopped: deleted, the game builds it again`
- `cacheflush: <file> was not opened by the game: its new marker is removed`
- `cacheflush: totals of mode N at ...`: everything since the start of the game. Written at each of the first 20 flushes, then at every fifth, at world load, at world quit and at the exit of the game
- At a normal exit: `cacheflush: exit: every cache was closed`, or `cacheflush: exit: <file> was never closed, its marker stays` for each one

The flush and wait lines stop after 60 per mode and say so once; the totals go on. A wait counts when a flush of that package reached the disk call while the thread waited, so one that began during the index write counts too, in both modes. The waits behind one flush show in the totals of the next.

## Game test (still to do)

Repro `cacheflush-outfit`, two loads of one build; the mode is an ini key, because a cache that is already open has no marker:

| | Load A | Load B |
|---|---|---|
| ini | `[CacheFlush] Enabled=1 Mode=0 TestDelayMs=300` | `[CacheFlush] Enabled=1 Mode=1 TestDelayMs=300` |
| Must show | `totals of mode 0`: 3 flushes or more, all to the disk, longest 300000 us or more; others that waited 20 ms or more: 1 or more on the sim thread | `totals of mode 1`: 3 left out or more, 0 to the disk, 0 without a marker; nobody waited 20 ms or more |
| Void if | fewer than 3 flushes, or nobody waited | fewer than 3 flushes |

- Move the two Sim caches away before each load, else the outfits come from them and nothing is written. Put them back afterwards and remove every `*.unflushed` file: the run is closed hard, so the markers stay.
- Third load, right after load B with its caches and markers left in place: `was not closed in order, but the system has run on` for each, the town loads, outfits are right.
- **Normal quit (required before the switch may go on by default).** `Mode=1`, load the town, leave it to the main menu, then quit to the desktop with the game's own button, never a kill. It must show:
  - one `<file> closed, ... marker removed` for every `<file> open, mode 1, marker on the disk`, with the same file names;
  - `exit: every cache was closed`; an `exit: ... was never closed` line is a fail. No `exit:` line at all means that the game did not end through its normal exit, then the files below decide;
  - no `*.unflushed` file left in the game's folder in Documents.
- Void unless `simCompositorCache` and the town's `_sims` cache each have an `open, mode 1, marker on the disk` line; the numbers in the `exit: every cache was closed (...)` line show how many were opened.
- The same once more with a quit straight from the town to the desktop.
- Live comparison in one load (`--ab cacheflush`): only after a start with `Mode=1`. After a start with `Mode=0` the open caches have no marker, mode 1 flushes for real as well, and the two arms are alike: void. `without a marker` in the totals shows it.
- Full cache (not needed for the proof): `SimWorldCompositorCacheSize = 16777216` under `[CAS]` in the test copy's `Game/Bin/Default.ini` [inferred: read at `0x5EBA4C`]. Mode 0: several flushes per burst.
- Gain in ordinary play: both loads without the delay, with Apex on.

## Proof status

In game:

| 2 January 2027, Sunset Valley, each flush made 200 ms longer | `Mode=0` (as the game does) | `Mode=1` |
|---|---|---|
| Flushes of a texture cache in play / really done then | 12 / 12 | 12 / 0 |
| Questions of other threads that waited behind them 20 ms or more (all on the sim thread) | 5 | 0 |
| The longest such wait | 202 ms | none |

Two loads (multi-cf0, multi-cf1), six rounds of outfit changes for 14 townies at a time, the sim caches moved away before each load and put back afterwards. The 200 ms were added by the test.

The `Mode=1` game then left the town and ended by itself: 5 caches opened, 5 markers written, 5 flushed at the close (9 ms in all), `exit: every cache was closed`, and no `*.unflushed` file was left. So an ordinary end costs no cache. This was one quit, started by the test, not with the game's own button.

Still not shown: the gain in ordinary play, and a real power cut.

Offline:

- Self-check: file names and options, the real flush with somebody waiting, a mode switched on while the cache is open (no marker, nothing left out), flushes left out, another thread, a mode switched off again, the order flush then close then marker, a failed last flush, a marker of the same and of an earlier system start, a foreign file under the marker's name, no marker possible, a file the game cannot open (new marker removed, old one kept), the exit with a cache open and with none, and the rule for "started anew", with a clock set back and a new start after half a minute.
- The game's own package code from a local exe, in a small test program that is not in the repository: real lock, index, flush, close and file, a second thread asking without a pause. 72 records, 6 deletions and 6 flushes with the hooks absent and in modes 0 and 1: the files are byte for byte the same after the close, and opened again they give the same 21 records.
- With 100 ms added to each flush: longest question 100.7 ms in mode 0, 0.8 ms in mode 1.
- There too: with a marker of an earlier system start the old file is deleted, the game's code makes a new one, writes into it, and reads it back after another opening.
- The same program with `[PackWait]` installed as well, in both orders: same files, no wrong answer.
- Not shown: **that a normal quit closes every cache and removes all markers**, the caches and the timer in the running game, the gain in play, and a real power cut.
