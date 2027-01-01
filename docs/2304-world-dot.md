# 2304. A save of a town with a dot in its file name is refused

Status: `[WorldDot]` (`worlddot.cpp`), on by default. Steam 1.67 only. Proven in game (section 3).

## 1. The fault

A save keeps the file name of its town without `.world`. Before the game offers a save in the main menu it looks for that town
(`IsValidSavegame` `0xEC0F70`, `0xAAEC10`, `0x594650`, `0xAABA40`). `0xAABA40` puts the ending back with `0x4EDD20`. That function sets the
extension of a path: it replaces everything after the last dot. [disassembly]

| Town file | Name in the save | The game looks for |
|---|---|---|
| `Sunset Valley.world` | `Sunset Valley` | `Sunset Valley.world` |
| `Foo v1.2.world` | `Foo v1.2` | `Foo v1.world` |

The second file does not exist, so the town counts as not installed and each save of that town is refused, for good. The save and the town
are fine.

## 2. The fix

The one call in `0xAABA40` (`0xAABA6F`) goes to a small function that adds `.world` at the end, unless the name has it already. The other
callers of `0x4EDD20` are not touched. When another mod has changed the call, nothing is written.

Saves that were refused before work again: nothing in the save changes.

## 3. Test

`selftest` (`worlddot-test.h`): names with and without dots, a name with the ending, a full buffer, other code at the call.

In game (Steam 1.67, no other fixes), with a copy of Sunset Valley named `Repro v1.2.world`: a new game, a save, back to the main menu.

| `IsValidSavegame` | switch off | switch on |
|---|---|---|
| the save of the dotted town | false | true |
| a save of Bridgeport | true | true |
| a save that does not exist | false | false |

With the switch on that save loads and plays (36 households). It was made with the switch off.

## 4. Not covered

- The EA app and disc builds (addresses 0: off there).
- A trip from such a town was not tried. The trip code asks the same question, so it should be repaired too. [inferred]
