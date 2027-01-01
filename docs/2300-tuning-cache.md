# 2300. One tuning mod turns the tuning cache off for good

Status: `[TuneCache]` (`tunecache.cpp`), on by default. Steam 1.67 only. Needs ts3fixes (`TuneCacheAsk.cs`). Tested in game
(section 4).

## 1. What is wrong

`scriptCache.package` keeps what the start reads from thousands of XML files: `[Tunable]` values, interaction tuning, wish parts and wish
trees (`ScriptCore.CacheManager`). Its signature is made of the assemblies and of size, checksum and number of records of `GameplayData`.
Other packages are not in it, so the game does not use the cache at all when one record of `GameplayData` is replaced by another package
(`0x73C6C0`). [disassembly] Nearly every modded game has such a package. The cache is then emptied and never filled.

## 2. One part of the cache is wrong

The part with the `[Tunable]` values (`TuningControl`) does not give back what the XML gives. Compared in game, 22,134 values: [measured]

- It knows a class by its full name only (`PersistedClass.mFullName`), without the assembly. Mods that share a class name share one entry. 91
  custom content loaders (`CCLoader.Data`) and two NRaas modules had their default value, and 14 values of the Store's baby dragon, which
  two packages bring along, came from the wrong one.
- A tuning object that holds more values is not restored whole: the resort towers' `kResortTuning` (4 classes) was different, and a yoga mat
  mod had `null` in its place.
- On that way EA also leaves out `Simulator.OnAssembliesLoaded += TuneAssemblies`.

So that part is not used. The other three, interaction tuning, wish parts and wish trees, came back the same.

## 3. The fix

- The test is skipped (`0x73C75B`).
- The packages that the signature did not see go into it (`0x73C7C0`): of every registered package that holds tuning, wish or script records
  the path, size, time of the last change and keys, in the game's own order, because the first package wins. Packages without such records
  (pictures, caches, the loading screen that some mods write anew at each start) do not count.
- The first question of a start gets no signature, so no cache. It comes from `TuningControl`, which then reads the XML and notes nothing.
- EA keeps that answer for the whole session. `Fixes.TuneCacheAsk` runs while `TuningControl` reads the XML (that is what starts ts3fixes) and
  makes the game ask again. Without ts3fixes the cache stays off, as before.
- It asks twice when the signature is new: the first answer empties the cache and writes the signature, the second is a yes. So the first
  start after a change of mods fills the cache already, and the second one is quick. In EA's way it is the third.
- With more than 4,096 packages there is no signature and the cache stays off.

## 4. Test

`selftest` (`tunecache-test.h`): other keys, another order, a missing package and a changed file each give another signature; a package without
tuning does not; the first question is refused.

In game, each start a new process of the game, 290 packages in Mods, NRaas mods and our build of the core loaded, `[StartSplash]` on:

| start | seconds to the main menu |
|---|---|
| without this (5 starts) | 29.6 to 30.1 |
| first start after a change of mods | 35.2 |
| later starts | 25.4, 25.3 |

A test command made one number each of all 4,481 interaction tunings, 2,910 wish parts and 22,134 tunables: the same with the XML and with the
cache. For the 498 wish trees only the order of the nodes inside a tree's dictionary can be another; the values of all 127 fields are the same.

## 5. Not covered

- The EA app and disc builds (addresses 0: off there).
- A tool that changes a package and sets size and time back to the old values.
