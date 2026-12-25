# 2067. The buy catalog hangs on an object that names itself as its stand-in

Status: `[BoundRing]` (`boundring.cpp`), on by default. EA-100 of issue #2099. Tested in game on 2026-12-25 (§4).

## 1. What is wrong

The buy catalog frames the object in its preview window by the object's size: `BBCatalogPreviewPanelController.FrameObject` ->
`ThumbnailManager.LookupBBPreviewBound` -> `0x777B80` -> `0xD4EEE0`. [decompiled, disassembly]

When the object has no stored size, `0xD4EEE0` takes the object that its catalog entry names (`entry+0x138`) and tries again. It ends when one has a
size or when there is no entry. Nothing notices an object that was already tried, so a ring never ends and the game hangs for good, without a crash.

## 2. It can happen

All packs and the installed mods of one machine, 11,635 objects. [measured in the OBJD resources]

- 4 game objects name themselves: the toddler food plate, the large toddler food bowl, the 4x4 ceiling area light (`0x989C6F`) and
  `WorldBuilderDataObject` (`0x9896B2`).
- No longer ring exists there. The longest chain without a ring has 3 objects.

These four are not sold in the normal catalog. An object from custom content that was cloned from one of them, or whose maker left the stand-in on the
object itself, is reached by a click in the catalog. That a player met this is not known.

## 3. The fix

The search ends after 16 objects, as if the last one had no catalog entry. The preview then takes its default frame, as for every object without a size.
Nothing else reads the result, and nothing is saved.

Two calls are retargeted, both byte-checked: `0x777BAD`, the only call of the search (the count starts again), and `0xD4EFEC`, where the search asks for
the next entry (the count). Steam 1.67 only: the addresses of the other builds are not known.

`selftest` (`boundring-test.h`): chains of 3 and 16 are followed to their end, a ring is cut after 16, the count starts again with each question, and with
the switch off the ring runs on.

## 4. In game

Repro `bound-ring-force` (agent step `bound_ring`): the engine makes three of the objects of §2 out of the world and asks for their size as the catalog
does. Control: 200 objects of the played home, asked the same way. Run on 2026-12-25, town Icopolis: PASS. [measured]

- Each of the three rings was cut: `bound ring: object 0xBBC1F5E6BC6CC40D has no size and its stand-ins lead back to it; the search ends`, the same for
  `0xC6F8B6B92A6BC536` and `0x0000000000989C6F`. The game went on for the rest of the run.
- The 200 objects at home were answered and none was cut. None of them has a stored size either, so an object with a size was not seen in game. Its way
  through the code does not change.
- There is no run with the switch off: the game would hang. That it asked for the same object again after 16 steps shows the endless loop.

The script classes of these objects are not in the game, so the step makes them without one (`Simulator.CreateObject`).
