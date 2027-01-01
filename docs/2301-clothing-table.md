# 2301. Every piece of clothing is decoded again in every session

Status: `[CasCache]` (`cascache.cpp`), on by default. Steam 1.67 only. Tested in game (section 3).

## 1. What is wrong

`CASPartCacheService::Init` (`0x5AEDF0`) builds the table of all clothes, hair and accessories once per session, at the first world load or
Create a Sim. EA made lists for it (type `0x06D6B112`) that the packages bring along, so that only parts from elsewhere need to be read. But
the 24 lists in the game's packages are empty: each has the checksum of an empty list. [memory of a running game] So the test of the lists
(`0x5AE8E0`) fails at the first part, and the game opens and decodes all parts of all packages (`0x5AEC60`), 7,279 on the test PC, and keeps
nothing of it: parts that are on no list are never written to `CASPartCache.package`. [disassembly] This takes about 3 s of the world load
there, and grows with each piece of custom content. [measured]

## 2. The fix

After the game's own work both tables go into `<user folder>\ts3native\casparts.bin` (64 bytes per part: key, flags, a number, two more keys; no
pointers). The next session puts them back with the game's own function (`0x5A4270`) and does not decode. The file counts only when its
signature is the same: every registered package that holds parts (path, size, time, keys, order; the function of `[TuneCache]`, docs/2300)
and the installed packs. Size and checksum are tested too. In every other case the game does its work as before, and the file is written anew.

The game's function puts an entry in front of its slot, so the entries of each slot then get their old order back.

Nothing goes into the save. Deleting the file is safe.

## 3. Test

`selftest` (`cascache-test.h`): what was written comes back entry for entry; another signature, one changed byte or a cut file does not; an
empty or damaged table is not written. 

In game, each start a new process of the game: 2,875 ms in the first one, in which the game decodes and the file is written; 0 to 16 ms in the
starts after it (log line `clothing table:`). The kept table and one that the game decoded itself in another session, with this switched off,
were read from memory and compared: 7,279 of 7,279 entries are the same, byte for byte. After reading
back they are in the same order as well. Create a Sim itself was not opened.

## 4. Not covered

- The EA app and disc builds (addresses 0: off there).
