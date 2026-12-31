# 12636. The search for a way over water keeps its queue in order (`[WaterQueue]`, 2026-12-31)

Status: **run in game (2026-12-31), very small gain.** Native only (`ts3native.asi`), default on. Origin: a read of the engine's path search for wrong answers.

## The mistake [verified disassembly, Steam 1.67]

`0x620560` searches the way of boats, houseboats and swimmers on a grid of cells (called by the water planner `0x671930`). Cells still
to visit wait in a heap of {cell, priority}. When a cheaper way to a waiting cell is found (`0x62093F`):

| Address | What it does |
|---|---|
| `0x620956` | copies the whole heap (copy at `esp+0B8h`) |
| `0x620972` | looks for the cell in the copy |
| `0x620999` | writes the better priority **into the copy** |
| `0x6209B6` | sorts the **original**, where the cell still has the old priority |
| `0x6209ED` | frees the copy |

The new cost and the new predecessor are stored, but the cell stays where it was in the queue. It is visited later than it should be. A
visited cell is never opened again, so a neighbour that was finished in the meantime keeps its longer way.

What the player sees: a boat or a swimmer sometimes takes a detour. The way is still a valid one.

How often: not measured in the game. In a model of the search (our own rewrite, random maps of 40 x 40 cells) 1 to 6 % of the ways were
longer, by 2 to 5 % in the middle and 52 % at worst; with the queue in order no way was longer than before.

## The fix

`native/ts3native/waterqueue.cpp`: 35 bytes at `0x62098C`, same length, in place. The priority is written into the original heap at the
index found in the copy (both have the same order). The copy is still made. The bytes hold no address, so they are searched between two
mapped places (`0x6207FB` and `0x620CC0`) and must be there exactly once, else nothing is installed. `[WaterJps]` replaces a call in the
same function and shares no bytes with this.

`[WaterQueue] Enabled`: 1 on (default), 0 the game's behaviour.

## Tests

- `waterqueue-test.h` (`TestWaterQueue`): the old and the new bytes run on a stand-in stack frame with a heap and its copy.
- In game: the length of the same ways over the sea, off and on.

## Result (2026-12-31, runs ar-ef0 off, ar-ef4 on)

| 60 ways over the sea, same start and end | Off | On |
|---|---|---|
| Swimming, all together | 71,724 m | 71,709 m |
| By boat, all together | 71,714 m | 71,700 m |
| Shorter / same / longer (swimming) | | 9 / 46 / 5 |
| Largest differences | | 17.7 m shorter, 6.6 m longer |
| Failed | 0 | 0 |

One run each. The mistake in the code is certain, but on open sea it hardly shows. Narrow water with many obstacles was not measured.
