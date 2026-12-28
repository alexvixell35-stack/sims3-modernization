# 2983: posts of a stilted deck stay after the deck is taken away

`[StiltKey]`, default 1. Native, `native/ts3native/stiltkey.cpp`. Issue #1016.

## What the player sees

A lot with a stilted foundation is placed from the Library, or turned or moved in Edit Town. Later the player takes the foundation away:
the
floor goes, the posts stay. No tool removes them, and they are saved with the lot. Players have reported this since 2015.

## Cause

[verified, capstone] Every post has a key. `0x00C1AB00` makes it from the grid point the post stands for (in steps of 1/8 tile). A deck
that is taken away, or built over, collects its posts by the keys of the grid points in the rectangle (`0x00C1F810`, `0x00C1E9E0`).

`0x00C1DF40` reads the posts of a lot that is placed. For each post it

1. turns the grid point (`0x00CB32B0`) into the locals `[esp+1Ch]` and `[esp+40h]`, and copies the result to `[esp+64h]` and `[esp+68h]`;
2. turns the place of the post into the same two locals `[esp+1Ch]` and `[esp+40h]`;
3. makes the key from `[esp+1Ch]` and `[esp+40h]`: from the place, not from the grid point.

Inside a deck the place is the grid point, so those keys are right. At the edge of a deck the post stands a little inside: the key is
wrong,
and nothing finds the post again. This happens at every placing, also when the lot is not turned.

`0x00C1DBB0` reads the posts of a saved lot. It makes the key from the grid point for files of version 2 and before. For newer files it
takes
the key from the file, so a wrong key stays for good.

## Fix

- `0x00C1E2D0`: the key is made from the stored grid point (`1Ch` to `64h`, `40h` to `68h`, two bytes).
- `0x00C1DD4D`: the key is made from the grid point for every file (`ja` to two `nop`). For a right key this gives the same key again.

Both are refused unless the bytes at `0x00C1E192`, `0x00C1E2D0` and `0x00C1DD49` are EA's.

EA has a clean-up for old files, `0x00C1D400`, that takes posts without a deck away. It is not used here: tried in the game, it also took
posts
of standing decks, because it looks for a deck tile only on one side of the grid point.

## Existing saves

The keys are repaired when the lot is loaded; the next save keeps the right ones. A deck that still stands is then taken away together
with its
posts. Posts that already stand alone stay where they are, but can be removed now: build a stilted foundation over them and take it away.
Switched off again, the saved keys are still valid for EA's code.

## Test

In the game (Bridgeport, 2026-12-28, "Concrete Stilted Foundation" turned by 45 degrees, built and taken away with the player's own tool;
a local
probe logged every call of `0x00C1F810`; rows 3 to 5: the same rectangle):

| | posts of the part taken away | taken away | stay |
|---|---|---|---|
| off, new deck, lot not placed again | 4 | 4 | 0 |
| off, after the lot was put back | 4 | 0 | 4 |
| on, after the lot was put back | 6 | 6 | 0 |
| off, save from a game with the switch off, loaded | 6 | 2 | 4 |
| on, the same save, loaded | 6 | 6 | 0 |

The posts that stay are plain to see in the screenshots. Posts left over from the runs with the switch off went away with the switch on
after a new
deck was built over them and taken away. For these rows the bytes were written into the running game; then the same two cases ran with the
built `.asi` (`hld-1228i`): 5 of 5 posts gone after the lot was put back, and 5 of 5 after loading a save made with EA's keys.

Selftest: `TestStiltKey` runs EA's own instructions on a made-up stack before and after the patch (fails without the patch).

EA 1.69 and retail 1.67: the addresses are entered as 0, so the fix stays off there.
