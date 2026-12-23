# 2059. The sweep that walks a free list for every emptied block

Status: `[GcUnlink]` (`gcunlink.cpp`), on by default, runtime switch `gcunlink`. @@STATUS@@

## 1. What is wrong

The game's collector (Boehm) keeps its free lists from one collection to the next. When nothing lives any more in a block of small objects, the
block goes back to the heap. Its free slots must leave the free list first. `0xE50070` calls `0xE4FF00` for that, and `0xE4FF00` walks the list
from its head until it has met every slot of that one block. [read in the binary]

So the cost is the number of emptied blocks times the length of the list. Usually both are small and the cost is about nothing (0.0 ms a second in
1,700 s of play). When many objects die at once, both are large:

- One save on Icopolis: 7.2 s of the sim thread in this loop. [measured, stack samples]
- Play: stall traces with the sim thread inside this loop for 0.48, 0.9 and 1.3 s. [measured]
- Forced collections usually took 150 to 200 ms, and a few took 0.8 to 4.2 s. This loop is the likely cause. [inferred]

The sweep has a time limit, but it looks at the clock between two blocks only.

## 2. The fix

Three call sites. The walk itself (`0xE500FF`) counts the entries it passes for one size of slots. Up to `BatchAfter` (4096) it does what the game
does. After that the emptied blocks of that size wait. One walk then takes the slots of all of them off the list, and the blocks go to the heap
(`GC_freehblk 0xE49730`). That happens when the sweep comes to another size, when 32,768 blocks wait, or when the sweep ends (`0xE49F81`).

The result is the same list in the same order, and the same freed blocks.

Between two time slices of a sweep the game may use a free slot of a block that waits. The allocator then writes the number of the running
collection into the block's header (`+0x18`). The module looks at that number again before it frees, and such a block stays.

## 3. Test

`steerro-test` runs the game's own sweep `0xE50380` on 3,000 synthetic blocks, 24 times, with the game's walk and with ours:

- The free lists (order included), the block headers and the set of freed blocks are equal.
- With random time slices, and slots taken by the game's own allocation code in between: no block in use is freed, no block is freed twice, and no
  free list points into a freed block.
- Time for the 24 sweeps: 25.0 s with the game's walk, 0.28 s with ours.

## 4. In game

@@GAME@@
