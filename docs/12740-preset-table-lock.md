# 12740. The table of parsed preset templates gets a lock, and a count of released resources (2027-01-01)

Status: run in game on 1 January 2027 without harm, but only one thread used the table there; the fault itself was only made outside the game. Source `native/ts3native/eafix.cpp` (`PresetTableLock`) and `native/ts3native/condemned.cpp` (`[CondemnedCount]`), self-checks `TestPresetTableLock` and `TestCondemnedCount` in `eafix-test.h`. Code claims are [verified, disassembly of the Steam 1.67 exe] unless marked otherwise.

## Release facts

| | |
|---|---|
| Keys | `[EaCrashFixes] PresetTableLock=1`, on by default, 0 = the game's own behaviour. `[CondemnedCount] Enabled=0`, a count only (§2). Both read once at start |
| Player gets | no clothes, hair or make-up preset with missing parts and no crash from two threads in this table at once [expected from the code; how often it happened is not known] |
| Builds | Steam 1.67. On the others nothing is changed. Retail 1.67: `PresetTableLock` logs `SKIP`. EA 1.69: the EA ini sets the key to 0, so there is no line; with the key at 1 it logs `SKIP`. `CondemnedCount` logs `SKIP` on both only when it is turned on |
| Hooks | entries of `0x5BAFC0` (insert) and `0x5B8870` (clear), and `0x5BB01F` inside the lookup `0x5BB000`; bytes checked first |
| Readable | exports `ts3native_presettable`, `ts3native_condemned` (docs/registry.md), `ea fix: PresetTableLock` and `condemned:` lines in `ts3native.log` |
| Save data, scripts, tuning | not touched |
| Proof | offline only (see Proof status); no game run, no speed measured |

## 1. The fault

- The game parses a preset ("CAS/Complate") once and keeps the result in one hash table at `0x11559C0`: `+4` buckets, `+8` their number, `+0xC` entries. A node is a 16-byte key, the template at `+0x10` and the next node at `+0x98`.
- Lookup `0x5BB000`: find (`0x5B7350`), then copy of the found template (`0x5BAE60`). Not found: the resource is loaded, parsed, and inserted by `0x5BAFC0`.
- The insert links an **empty** node into its bucket (`0x5B85DF`, in `0x5B8550`) and fills it afterwards (`0x5BAFF2`). When the table is full, `0x5B7010` first moves the nodes one by one into a new bucket array and frees the old one (`0x5B70B3`), before it stores the new pointer.
- No lock anywhere in it, and none on the way there. Two threads arrive by direct calls: the script thread (`ApplyPresetToPart 0x5AB440`, `InjectHairColors 0x5AB810`, `InjectEyebrowColor 0x5ABB90`) and the main thread (`0x5F1140` in the SimService update, `0x5EEFB0`, `0x5E8770`), both through `0x5BE6B0`.
- So a lookup can copy an empty or half-filled template, walk a vector that is being changed, read a freed bucket array, or follow a node that is just being moved. No crash log of a player is tied to this.

## The fix

One lock:

- over the whole insert `0x5BAFC0`;
- over find, compare and copy in the lookup. A jump at `0x5BB01F` leads to a stub that does these three steps as the game does and goes on at the game's own "found" (`0x5BB049`) or "not found" (`0x5BB056`) code. So the lock is left before anything is loaded or parsed;
- over the clear `0x5B8870`, which frees every node.

Results, order and the code around it stay the game's.

## Questions settled before building

- **Calling conventions.** Insert: cdecl (key, template), no result. Lookup: thiscall, key on the stack, `ret 4`, answer in `al`. Find: thiscall (pair, key), `ret 8`. Copy: thiscall (source), `ret 4`. Clear: no argument.
- **Callers.** Insert: one (`0x5BB1A1`, in the lookup). Lookup: three (`0x5C02E8`, `0x5C0745`, `0x983F39`), all read only `al`. Find, `0x5B8550`, `0x5B7010` and the clear: one each. Copy: two (`0x5BAFF2`, `0x5BB044`). No pointer to any of them in the exe and no branch into the replaced bytes (whole file scanned).
- **Who else touches the table.** Every reference to its four words was listed: lookup, insert, clear, and the destructor at program exit (`0xF91A10`, not hooked). The clear is called by `0x5F0D50` only: from the SimService shutdown (`0x5F0DF0`) and from its handler of message `0x38E3C6C`, which the game sends when a world is shut down. So it runs at every change of world and not only at quit. On which thread was not followed; that is why it is under the lock too.
- **What runs inside the lock.** All functions reachable from insert, find, copy and clear were listed by script, and the calls through pointers were resolved by hand (the template's own reset `0x5B7240` and destructors of its parts). They end in two places only: the string pool (`0x5F50E0`, `0x5F5230`), which takes its critical section `0x11CE778`, and the EA heap, which takes its own.
- **The order of locks cannot turn round.** It is always table, string pool, heap. The pool's critical section is used in four functions; nothing they call reaches the table. The heap calls out in two cases: an "out of memory" callback, which is set for three other heaps but not for the main heap used here (`[0x11CB864]`), and a list of hooks (`[0x11CB860]`) that nothing in the exe ever fills. Our own heap hooks never use the table. A thread stopped by the garbage collector inside the lock goes on afterwards; the collector does not use the table.
- **Nested in itself: no.** Nothing the insert calls leads back to lookup or insert. The lock could be entered again by its owner anyway.
- **Two threads that both miss.** Both load, both insert. The second insert finds the key and does nothing; each caller goes on with its own parsed copy. Nothing leaks. This stays so and is counted (`twice`).

## The siblings are left out

The map `0x1157EB4` and the vector `0x1157ED4` (names of preset values to one-byte numbers) have the same fault, and their two threads are shown: the three script calls above and `0x5E8770` on the main thread all call `0x5BFAB0`, `0x5C1B30`, `0x5C1CA0`, `0x5B9BE0`, which leads to the insert `0x605600`. No lock was seen in the functions of that path.

They are not fixed here because three hooks would not do. About a dozen functions between `0x6039D0` and `0x605A00` search the map inline, more than twenty places read the vector directly, and some keep a pointer into it while they call other functions. `0x605600` also takes other engine locks further down. This needs its own fix: reserve the vector once for its 255 entries, and cover each inline search.

## Log and counters

`ts3native_presettable`: `on`, `finds[3]`, `hits`, `inserts[3]`, `twice`, `clears`, `waitFind[3]`, `waitInsert[3]`, `waitClear`, `clash`. `[3]` = main, script ("sim") and any other thread. Lines, the first 20 of each kind:

- `insert on thread ...`: thread, key, size of the table. Who fills the table.
- `... waited for ... on thread ...`: two threads met and at least one of them was inserting or clearing. Without the lock this was the fault's window. Two lookups that meet are counted but get no line, because they do no harm.
- `... was in the table already`: two threads had loaded the same template.
- `the game cleared the table`.
- `PresetTableLock totals at world load / world quit`: all counters, up to 50 times.

`clash` above 0 proves that the race is real in the game. 0 in a long session means it is rare, not that it cannot happen.

## 2. CondemnedCount

A count, off in the shipped ini, to decide whether a second missing lock is worth a fix.

- When a model, vertex buffer or index buffer loses its last reference off the main thread, the game does not destroy it there. `0x6E3BF0` appends it to a vector of the render system (`[0x11D1530]`, `+0x228` / `+0x22C` / `+0x230`); on the main thread it answers false and the caller destroys it at once. The main thread walks and shrinks that vector in `0x6E3540`, each frame (`0x6E36AA`) and in two flushes. Neither side takes a lock, and the end is raised before the slot is written.
- Not known from the code: whether anything really gives up a last reference off the main thread.
- `Enabled=1` counts pushes on the script thread and on others, groups them by caller (the last-release slot, the code that gave up the reference, and the next code address on the stack above, which is a hint and can be an old value), and keeps the largest vector at a drain and at a flush. Lines: the first 20 pushes, and totals at each world load and quit.
- The shared Release `0x731D40` is stepped over: all four slots sit at vtable `+0x14` of classes whose Release it is (`+4`, in three of them through the jump at `0x5B07A0`), and it calls them at `0x731D89`. So the slot's own return address would be `0x731D8B` for every push; `released from` in the log is the return address of that Release instead.
- Reading it: no pushes in long sessions with travel, lot changes and many outfits = no fix needed. Pushes there = build the fix (a list of our own with its own lock, handed over on the main thread before each drain).

## Other builds

All exe files on the build machine are Steam 1.67. The functions can't be proven on retail 1.67 and EA 1.69, so their rows in the address tables are 0 and both parts stand down. `tools/ea-ini.ts` writes `PresetTableLock` as 0 for EA, so the EA build has no line for it as shipped; which line comes when is in the row "Builds" above.

## Proof status

Two game runs in Bridgeport on 1 January 2027, lock on, both without a crash (repro `devlist-age-outfit` with many age-ups and outfit changes; then `store-cas-browse`, Create-a-Sim opened and seven categories shown, followed by the first one again):

| Run | Lookups main / sim / other | Inserts main / sim / other | Waits | Clears |
|---|---|---|---|---|
| multi-13preset | 0 / 19,147 / 0 | 0 / 247 / 0 | 0 | at most one, when the world was left |
| multi-13cas | 0 / 23,066 / 0 | 0 / 267 / 0 | 0 | one, on the main thread, when the world was left |

**The lock does no harm, but it was never needed.** Only the sim thread used the table while playing. The calls from the main thread are in the code, but neither run reached them, so a real clash has not been seen. This stays a draft until a run shows the main thread at the table.

`CondemnedCount` in the same runs: no push off the main thread (asked 6,618 and 9,935 times, all on the main thread). No fix is needed for that vector as far as these runs go.

Offline:

- Self-checks: the stub's two ways out with registers and stack kept, a second insert, the clear, a wait counted for its thread, two threads one at a time with whole templates; for the count: the answer passed on, threads, callers, the shared Release stepped over, largest sizes.
- The game's own code, read from a local exe into a small test program at its own addresses (not in the repository), was run by two threads that look up, miss and insert the same 400 keys in a fresh table. The heap was replaced by `malloc`, and the resource manager by one that has nothing; the templates were made by the test with the game's own functions. **Without the lock** none of seven runs got through: four crashed (two at `0x5B86A3`, the copy; one at `0x5B7250`, the reset; one outside the game's code), one reported a hang, two gave no answer until the time limit. Up to 524 lookups before the crash returned a template with missing parts. **With `PresetTableLock`** on the same bytes three runs of 250 rounds (600,000 lookups each) ended with every template whole and the right number of entries each round.
- The same program gave up the last reference of five resources through the game's own shared Release (two of them through the jump at `0x5B07A0`), slot `0x6D8BA0`, push and drain with the count on: five counted, each with the place in the test program that called the Release, five released.
- This shows the fault and the fix in the functions themselves. It does not show how often two threads meet in the game.
