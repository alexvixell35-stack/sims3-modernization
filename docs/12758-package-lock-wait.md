# 12758. Asking the outfit texture cache while it is being written (2027-01-02)

Status: works in game (2 January 2027: two loads with a test delay and two long runs without one), on by default. Checked outside the game with the game's own package code on real files (see Proof status). Source `native/ts3native/packwait.cpp`, self-check `TestPackWait` in `packwait-test.h`. Code claims are [verified, disassembly of the Steam 1.67 exe] unless marked otherwise.

## Release facts

| | |
|---|---|
| Key | `[PackWait] Enabled=1` in `ts3native.ini`: ON by default. `Mode` 1 (during the write) or 2 (also during the packing), `Verify`, `TestDelayMs` (test only) |
| Player gets | fewer short freezes of the whole town when a Sim's new outfit is finished |
| Builds | Steam 1.67. Retail 1.67 and EA 1.69 log `SKIP packwait`, nothing is changed |
| Hooks | entry detour `0x4A94C0`; calls at `0x4A8EAE`, `0x4A8A55`, `0x4A8A89`, `0x4A8B32`; bytes checked first |
| Readable | export `ts3native_packwait` (docs/registry.md), `packwait:` lines in `ts3native.log` |
| Save data, scripts, tuning | not touched |

## The fault

- The main thread closes a finished outfit texture record in the sim texture cache (`0x4A8E00`). That function holds the package lock (package `+0x270`) from start to end.
- In between, `0x4A8910` removes the old index entry (`0x4A8988`), packs the data (`0x4A8A55`), reserves room in the file (`0x4A8A73`), writes with a blocking `WriteFile` (`0x4A8A89`) and enters the record in the index (`0x4A8AC6`). Data that does not shrink enough is written as it is (`0x4A8B32`, then `0x4A8B5B` on).
- Every lookup of a resource asks each open package in turn, "do you have this key?" (`0x4AFFC0` calls `0x4A94C0` with no place for a record). `0x4A94C0` takes that package's lock before it looks. So a script that wants an animation waits for a texture on its way to the disk.
- Two long test logs: 62 and 54 waits of 20 ms or more at this place, the longest 407 ms (that frame took 428 ms). The game alone does the same.

Which files: `0x5EB9C0` opens `simCompositorCache.package` or, with a world name, `<name>_sims.package` as `CAS/SimTextureCache`. That the slow records in those logs went into one of them is [inferred] from the call stack (texture compositor queue). The log lines of this fix name the file.

## Why the lock is not released

Giving the lock free around the write was the first idea. It is not safe:

- The record stays in the package's tree of open records (`+0x2E8`) until `0x4A8ED9`. A commit (`0x4A7910`) on another thread takes the leftmost open record and closes it. In the gap it would close the same record a second time.
- A close, a flush (`0x4A9B70`) or a compaction would save an index without the record, move records, or close the file under the write.

So the lock stays held, and only the pure question goes past it:

- No record is wanted (`out` is NULL), and the key is not the one being written.
- The main thread is inside one of the three calls (pack, packed write, plain write). None of them touches the index or the tree of open records. The packing allocates, runs the packer and reads package `+0x20`, `+0x2E4` and `+0x390`; with a packer of its own (`+0x390` set) the package gets no window there. The writes use the file, its offset `+0x25C` and the file lock `+0x2A0`.
- The answer comes from the game's own search of the writable index, `0x4ABE50`. It and the two functions below it (`0x5E5E20`, `0x9A32B0`) only read. The index of a read-only package stores its last answer inside itself (`0x4AA470`), so a package with that kind of index gets no window (`odd index`). The game changes a package to the writable kind (`0x4A6C80`) before the record is written.
- A small lock of our own opens and closes the window, and each question is answered whole under it. No search can run while the main thread changes the index.

A question that comes before the window is open waits for it on our side, and not in the game's lock, where it would sit through the write as well. The main thread wakes it when a window opens and when the record is done, whatever happened. Just before a record starts, a question for a package known as such a cache tries the lock for up to 2 ms and looks again in between; then it blocks as in the game. If a record starts after that, the question waits for all of it; the totals count it as `late`.

A wait on our side keeps two things that the game's lock wait has with our other hooks:

- With `[RouteAsync]`, the thread that starts route jobs runs the route worker's script calls while it waits for any lock (`LockAcquireAsync`). It does the same here, looking once a millisecond, outside our small lock.
- With `[HitchAttr] Holders`, the time still gives a `lock holders:` line with the same two addresses, and counts as `otherlock` in the `hitch:` lines.

A record keeps the mode it started with, also when a test switches the mode meanwhile.

## What the others see

| Who, during the window | Before | Now |
|---|---|---|
| Asks for another key | waits | gets the same answer at once |
| Asks for the key being written | waits, then "yes" | the same |
| Wants a record itself | waits | the same |
| Second writer, commit, close, flush, compaction, index change | waits | the same, the lock is held |
| A failed packed write | the game gives the room back (`0x4A8ADC`), reserves new room and writes the record unpacked (`0x4A8B09` to `0x4A8B32`); that one can land | the same, with a window for each of the two writes, closed before the room is given back |
| A failed unpacked write | the game gives the room back (`0x4A8B87`), nobody sees the record | the same; the window is closed first |

The reserved place can't move, because nobody else gets the lock. The bytes, their place and their order are the game's.

**No deadlock.** The small lock is a leaf: inside it runs only the search. A waiting asker holds no more than it holds in the game's code at the same point, and it waits for the same event or an earlier one. The route worker is served meanwhile, as above. It can't hold the package lock itself: while a record is marked as being closed, the main thread has that lock. A throw in one of the calls still closes the window and wakes all.

## Limits

Only the two files above, only records closed by the main thread. Saves, `.sims3pack` and mod packages and the other caches keep the game's behaviour. They do pass through our hooks: each lookup gets one comparison at the start of `0x4A94C0`, and each record that is closed in any package, on any thread, gets one check of the package's file name before the game's function runs.

`docs/39` calls `0xFB24F8` one global package lock. It is the time limit "for ever" that every caller passes; the lock itself is per package, at `+0x270` [verified: `0x4E16F0` takes the lock in `ecx`].

## Log

- `packwait: mode 1, <file>: packed in N us, N bytes written in N us, N questions answered meanwhile`: records of 20 ms or more, or with answers.
- `packwait: mode 0, thread N (sim) waited N us for the outfit texture cache (it came while the main thread was packing), it only asked for another key`: waits of 20 ms or more. Other endings: `wanted the record`, `asked for the key being written` (both wait by design in every mode) and `(late: already in the game's lock)`.
- `packwait: record <type>:<group>:<instance>, N bytes at N: written <hash>, read back <hash>, same`: with `Verify` (a difference is always logged).
- `packwait: totals of mode N at ...` and `packwait: more of mode N`: everything counted while that mode was on, since the start of the game. Written at world load, at world quit, after every 25 records and when the mode changes (for the mode just left, at the next question or record).

Each of the first three kinds stops after 60 lines per mode and says so once; the totals go on counting. So judge a run by the totals, not by missing lines.

Every call of another thread for one of the two files is timed by the same rule in every mode: 1 ms or more behind a record of the main thread, or `the lock was held for something else` (a long read, a flush), which is kept out of the comparison.

## Game test with one load (not run in this form)

Repro `packwait-outfit`, one load, job ini with `[PackWait] Enabled=1`, window of 3 minutes or more:

1. Start with an empty sim texture cache, else nothing is written.
2. The steps set `packwait` 0, 1, 1, 0 with `packwaitdelay` 200 and `packwaitverify` 1. The first switch prints what was counted since the world loaded, so the marks are taken after it. Up to twelve townies get another outfit per step (athletic and formal, then sleepwear and swimwear, in both modes) while the town walks. A last switch to 1 prints the totals of mode 0.
3. Mode 0 must show 2 records or more, questions for another key that waited 150 ms or more, some of 20 ms or more on the sim thread, and no answers. If not, the run is void.
4. Mode 1 must show 2 records or more, answers, at least 150 ms spared (so that a question really met a delayed write), and no question for another key that waited 150 ms or more; at most 5 `late` ones. Real reads and questions for the key being written still wait the full delay.
5. `read back` at least 1, `bad` and `failed writes` 0. That is the byte comparison: what the game gave to the write against the same place in the file, and the index entry against that place. Unpacked writes are not read back.
6. A second load without the delay, mode 0 against 1 and 2, shows how much is won in ordinary play, and whether mode 2 is worth it.

## Proof status

In game:

| 2 January 2027, Sunset Valley, each write made 200 ms longer | `Mode=0` (only measures) | `Mode=1` |
|---|---|---|
| Outfit records written / with a failed write | 275 / 0 | 325 / 0 |
| Questions for another key that waited 20 ms or more (on the sim thread) | 139 (121) | 0 (0) |
| The longest such wait | 802 ms | 19 ms |
| Questions answered during a write | 0 | 6704 |
| Packed records read back / different from what the game gave | 273 / 0 | 323 / 0 |

Two loads of one game build (multi-pw0, multi-pw1), six rounds of outfit changes for 14 townies at a time, the sim texture caches moved away before each load and put back afterwards. The 200 ms were added by the test, so the lengths of the waits are not what a player sees.

| 2 January 2027, Appaloosa Plains, two runs of 7.5 game days, every engine fix on, no test delay | `Mode=1` | `Mode=2` |
|---|---|---|
| Outfit records written / with a failed write | 1150 / 0 | 900 / 0 |
| Packed records read back and different from what the game gave | 0 | 0 |
| Longest single write | 400 ms | 9 ms |
| Questions for another key that waited 150 ms or more | 0 | 0 |
| ... 20 ms or more (on the sim thread) | 59 (51) | 66 (58) |
| The longest such wait | 37 ms | 43 ms |

The 400 ms write in the first run would have stopped every script lookup for that long; nothing waited longer than 37 ms. The waits that are left are behind the packing. `Mode=2` was meant to remove them and did not (one run each, other days in the town), so `Mode=1` stays the default. There is no run of the same days without the fix, so no total gain is claimed.

Offline:

- Self-check: file names, answers during the write, the unpacked write and the packing while the lock is held, own key and real reads wait, mode 0, a mode switched inside a record, the lock held for something else, a script call of the route worker served during the wait, an index of another kind, a failed packed write with its unpacked second try, both failed, `Verify` with a spoiled byte, the line limit per mode, another thread, and 20,000 records against three asking threads with no search during an index change and no wrong answer.
- The game's own package code from a local exe, in a small test program that is not in the repository: real lock, packer, index and file, two threads asking without a pause. 401 records (357 written packed, 44 unpacked) with the hooks off, and in modes 0, 1 and 2: the four files are byte for byte the same, and so are the records unpacked again by the game's reader.
- Longest question in that run, no delay added: 2.7 ms in mode 0, 1.2 ms in mode 1, 0.06 ms in mode 2. There the packing takes most of the time and the writes are quick, so mode 1 gains little; it is for writes that the disk holds up. Waits of 1 ms or more: 96, 5 and 0.
- With 100 ms added to each write (11 records): 101 ms in mode 0, 0.9 ms in mode 1, 0.2 ms in mode 2. This shows that the window works, not what a player gains.
- In that program the package was neither flushed nor closed (the game's index save did not run there). A close or flush during the window is settled by the held lock, not by a test.
- Not shown: how much time this saves in play, and that the slow writes in the logs are these two files.
