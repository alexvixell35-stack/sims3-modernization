# 12637. An index in front of the scene object map (`[SceneFind]`, 2026-12-31)

Status: **proven in game (2026-12-31).** Native only (`ts3native.asi`), default on.

## What it is about [verified disassembly, Steam 1.67]

The drawing side of the engine keeps its objects in a map from the 64-bit object number to the scene object. `0x6FDFB0` looks one up:
low half of the number modulo 1,033, then along a chain. With 11,000 to 12,000 objects a chain holds about 11 entries, each somewhere
else in memory, so most of the time goes into waiting for memory. In a profile of Isla Paradiso (90 s, 999 samples a second) this one
function was 3.8 % of the main thread, nearly all of it on the instruction after the read of the next entry.

| Function | Role |
|---|---|
| `0x6FDFB0` | lookup (56 callers, all in the manager's own code) |
| `0x6FE1F0` | insert, one caller (`0x700CB0`) |
| `0x6FDF40` | erase, callers `0x7033A0` and the destructor `0x702B40` |
| `0x703510` | constructor |

The map has no lock. Inserts and erases come from the main thread as far as the callers show.

## The index

`native/ts3native/scenefind.cpp`: open addressing, 8 bytes a slot, at most half full, built from the game's map at the first lookup and
kept by detours on insert and erase. The game's map stays as it is.

What makes it safe where something is not proven:
- only the main thread uses it; a lookup on another thread takes the game's way;
- an insert or erase on another thread switches the index off for good before the map changes;
- on every lookup the number of entries is compared with the game's own count; a difference means a rebuild, and after 64 of them the
  index is switched off;
- a hit counts only when the object still carries the number; "not in the index" is checked with the game's own search;
- it stands down for Apex Radiance's ObjectLookupIndex.

`[SceneFind] Enabled`: 1 on (default), 2 = the game answers, both are compared and timed, 0 off.

## Result of the comparison (Enabled=2, Isla Paradiso, 31 December 2026)

| | |
|---|---|
| lookups compared | 17.5 million (17,503 K found, 11 K not there) |
| wrong answers | 0 |
| objects | 11,896; 28,058 inserts, 16,162 erases |
| rebuilds because the count differed | 0 |
| lookups on other threads | 0 |
| average steps in the game's chain | 5.4, longest 20 |
| cycles per lookup | index 247, game 2,018 (each side timed when it runs first, 137,000 samples each) |

The first caller pays for the memory of the object itself in both cases, so the gain in a frame is smaller than the ratio suggests.

## Tests

- `scenefind-test.h` (`TestSceneFind`): random inserts and erases in all modes, growth, a crowded chain, a change without the hooks, a
  changed number, a second map, the destructor's order, another thread, a wrong count.

## Result (2026-12-31, runs ar-ef1 and ar-ef2)

| Run | Lookups | Wrong |
|---|---|---|
| Compared with the game's answer | 17.5 million | 0 |
| Index answering | 20.5 million | 0 |

The game's own function took 3.7 % of the main thread's samples in the compared run. With the index answering it is no longer among the 44 largest entries (the smallest of them has 0.37 %).

Not measured: frame times. Apex Radiance has its own faster lookup for this; this one stays off when Apex's is on.
