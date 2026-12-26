# 2086. New pictures of Sims and objects no longer hold up a frame

Status: `[CacheFlush]` (`cacheflush.cpp`) and `[PngFast]` (`pngfast.cpp`), both on by default. Steam 1.67 only. Tested in game on 2026-12-26 (§4).

## 1. What happens

When the game makes a new picture or texture of a Sim or an object, it does two slow things on the main thread, in the frame:

- It writes the result to a cache package and asks Windows to put it on the disk at once: the package commit `0x4A9B70` calls `0x4A7630`, which
  calls `FlushFileBuffers`. The caches are `WorldCaches\<town>_sims.package`, `<town>_objects.package`, `simCompositorCache.package` and
  `compositorCache.package`. [disassembly]
- It packs portraits and object pictures as PNG with zlib's level 6 (`0x445690`; the level is one constant at `0x4403BD`). [disassembly]

[measured, Icopolis, ultra speed] In 11 minutes 118 flushes, 114 of them for `<town>_sims.package`: 285 ms, up to 13 ms each. About 12 portraits a
minute, 3 to 7 ms of packing each.

## 2. The fixes

- `[CacheFlush]`: no flush for the caches above. The data is in Windows' file cache by then, so a crash of the game loses nothing; a power cut in the
  next seconds can lose cache entries, and the game makes those again. Saves and all other packages are flushed as before. The call at `0x4A9BF7` is
  retargeted; the runtime switch is the export `ts3native_cacheflush`.
- `[PngFast]`: level 1. A PNG holds the same pixels at every level. [measured, 30 pictures of `ObjectThumbnails.package`] 1.41 -> 0.44 ms, files 9 %
  larger.

## 3. Checks

`selftest`: which packages count as a cache (a save, a world and a package in a folder below `WorldCaches` do not), and the patch of the level with
its byte check.

## 4. In game

Icopolis, ultra speed, 26 minutes, `[CacheFlush]` switched on and off in turns in one game load. [measured]

- on: 146 writes without a wait.
- off: 109 flushes, 400 ms, up to 30.6 ms.

Next run, on all the time (26 minutes): 291 writes without a wait; the 6 flushes left were for other packages. No script error and no change in the
pictures was seen.
