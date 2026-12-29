# 2996: a damaged sound frame ends the game

`[SoundFrameGuard]`, default 1. Native, `native/ts3native/soundframe.cpp`.

## What the player sees

The game closes without a message while a sound plays. The crash report names no Sim, no lot and no mod: thread of its own, EA's code, an
address at `0x00ED6BA7` (EA app 1.69.47: `0x00ED6B97`).

## Cause

[verified, capstone] EA's sound decoder (Layer III, in EA's own packed form and as .mp3) takes the header of every frame as it is.

- 2 bits of the header give the sample rate. The value 3 is reserved. EA makes the number of a frequency band table of it (`0x00EE4150`,
  for .mp3 `0x00EE9090`): 6. Only the tables 0 to 5 exist (`0x010F9E90`, 60 bytes each). What lies behind them is other data. Read as band
  limits it says that band 11 goes from sample 16494 to sample 17335; a frame has 576. `0x00EE45B0` scales these samples: 60 KB beyond its
  buffer on the stack of the audio thread.
- 2 more bits say mono or stereo. For a stereo frame in a mono sound `0x00EEC640` writes the second channel through a pointer that nobody
  has set: a crash at `0x00EE8EF2`.
- EA's own answer to a frame that cannot be decoded does not work. `0x00EEEE40` returns -1, and its caller `0x00ED1420` stores that as
  65535 samples and plays what lies behind its buffer. The .mp3 decoder `0x00EED710` returns 0 instead, and the same caller asks it again
  without end.

How a player gets there: any damaged or oddly made sound in a package, such as a custom radio station. In a player's report (1.69.47,
2026-12-29) the buffer of the samples starts at `0x1936E230`. Sample 16494 of it is at `0x1937E3E8`, which is the address of the crash,
and the end of the band in the registers is 17335. So it is table 6, band 11. Which package held the frame is not known.

## Fix

- `0x00EEEB60` decodes one frame. The hook looks at the header first, found the way `0x00EEE5B0` does it, and returns EA's own -1 for the
  reserved sample rate and for stereo in a mono sound. All other frames go to EA's code.
- The .mp3 header reader (`0x00EE9090`, found through EA's call at `0x00EEC60B`) returns its own -1 for the reserved sample rate too.
- `0x00EEEE40` and `0x00EED710`: an answer of -1 (.mp3: 0) becomes 576 samples of silence, counted off the block. So the block keeps its
  length, and the next block is decoded as always. This also helps with every other frame that EA refuses.

The hook of the frame is put in only when the hook that answers for it is in place. The log names the first 8 frames ("sound frame guard:
damaged game frame").

## Proof

In game (Bridgeport, 2026-12-29), sound on, with a local probe that damages the header of frames while the game's own sounds are decoded:

| damage | EA's code | with the guard |
|---|---|---|
| reserved sample rate | crash at `0x00ED6BA7`, as in the report | 20 frames refused, the game goes on |
| stereo in a mono sound | crash at `0x00EE8EF2` | 20 frames refused, the game goes on |

After that 6000 more frames were decoded and none was refused, so the guard does not hit good frames of the game.

Selftest: `TestSoundFrameGuard` gives every header in every form to a copy of EA's rule, with and without the guard, and tests the length
of the silence. simler90's core has no part in this (native code).

Not tested in game: the .mp3 path, and EA app 1.69.47 (its addresses come from the return addresses in the report; other bytes there leave
the fix off).

## Limits

- A sound is stored in blocks. The damaged one is silent from the damaged frame to its end, because EA's form without frame lengths does
  not say where the next good frame starts.
- Retail 1.67: the addresses are entered as 0, so the fix stays off there.
- Saves are not touched.

## Looked at and not done

[verified, capstone] Other damaged fields of a frame stay inside EA's buffers. `big_values` above 288 makes `0x00EEBE00` write up to sample
1021 of 576, but the three buffers lie one behind the other in the frame of `0x00EEC640` (`+2440h`, `+2D40h`, `+3640h`), and the overflow
ends in the next one: a wrong sound, no crash. The region counts read at most the second half of the same row of the band table.
