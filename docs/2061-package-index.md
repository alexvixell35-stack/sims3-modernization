# 2061. A search for a resource asks only the packages that can hold it

Status: `[PackageIndex]` (`pkgindex.cpp`), on by default, runtime switch `pkgindex`. Tested in game on 2026-12-23 (section 4).

## 1. What is wrong

`0x4AFFC0` finds the package that holds a resource. It walks the list of all open packages (EA's own files and every `.package` in Mods) and asks each
one "do you hold this key?" until one says yes. Each question takes two locks, a division and a walk of the package's own hash table. A
key that no package holds is asked of all. [read in the binary]

With 290 packages this is slow enough to see. Each texture and model of a lot or a Sim that comes into view starts such a search on the main thread. While a
lot loads, about a third of the extra time of its slow frames was this walk. [measured] Apex Radiance remembers the answer for a key that was asked before. The first
question for a key stays the full walk.

## 2. The fix

One table holds the keys of all read-only packages. The game's walk stays, with its order and its locks. Before each question it moves on to the next
package that can hold the key.

- The keys come from the tables the game itself answers from: the key set of a closed package or the index of an open one.
- Packages that can be written, and packages whose keys are not in the table yet, are always asked.
- A package leaves the table when its file changes, when it gets another file and when it is destroyed.
- The table is filled by a worker below normal priority. No thread waits for a package's lock: when a lock is taken, the worker tries again later.
- An entry is 4 bytes: 21 bits of the key's hash and the package. Two keys with the same bits cost one question too many, never a wrong answer.
- Memory: 8 MB. When 1.4 million keys are in, the packages left over are asked as before.

Steam 1.67 only: the addresses of the other builds are not known, and there the module stays out.

## 3. Test

`selftest` (`pkgindex-test.h`): on a made-up list of 60 packages the walk finds the same package as asking every one. This also holds while packages wait for their keys,
after the order changed, after a file changed and after a package died. Mode 3 reports a key that the table does not know.

## 4. In game

One run of 24 minutes on Icopolis with a moving camera, 273 read-only packages with 1,149,038 keys, 2026-12-23. The world loaded in mode 3 (ask all and compare);
then the switch was flipped every 3 minutes.

| | on | off |
|---|---|---|
| packages asked per search | 18 | about 250 |
| time of the walk on the main thread, per second of play | 2.5 ms | 7.3 ms |
| walks of 4 ms and more in one go, per minute | 1.4 | 8.3 |

Mode 3 compared 60,318 found keys: 0 wrong. No crash or script error. Apex Radiance was active with its own lookup cache, so the gain is what is left after it.
Not measured: the time to load a world.
