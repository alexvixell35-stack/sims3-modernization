# 12362: What things forget when they are moved, taken on a trip or stored

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MoveKeepsMore.cs`, repro steps
`mods/ts3agent/src/plugin/Handlers/ForceMoveKeepsMoreHandlers.cs`. No tuning value changes and no number of our own.
Counters are would (switch off, state lost at the export) / fixed (switch on, state put into the copy) / errors. All switches are ON by default.

A move with furniture, a trip and the library do not carry the things themselves. EA makes new ones and copies the state with `ExportContent` and `ImportContent`. A trip takes only what Sims carry. What a class does not write there is gone. One pair of hooks on `GameObject` adds the missing parts under keys of our own.

- EA's reader only finds keys it asks for, so a game without the mod ignores ours. An older export has none and loads as before.
- Copying one thing in buy mode still gives a new one.
- What an earlier move has already lost cannot be brought back.

## `neverbreakkeep` (118371-118373)

- **Player sees:** a Sim who has finished the Electrician or Plumber challenge repairs a thing, and it never breaks again. After a move with furniture, or in a library copy, it can.
- **Cause:** `RepairableComponent` writes whether the thing is broken and how often it broke, but not `mNeverBreakAgain`.
- **Fix:** the mark is written and set again in the copy.

## `phoneskinkeep` (118374-118376)

**Correction (1 Jan 2027):** for a phone in a pocket this works only together with `phonekeeps` (docs/12703, #2424). The game makes a new phone for the new place and never reads back what the phone in the pocket wrote, so our skin data is not read either. The forced check read the data itself and could not show that.

- **Player sees:** the phone has its default look again after a trip to another world. Skins earned with Social Networking are missing until the next skill level or load.
- **Cause:** `PhoneSmart` writes neither the skin nor the list of unlocked ones.
- **Fix:** both are written; the skin is set with EA's own `SetPhoneSkin`.

## `fortunekeep` (118377-118379)

- **Player sees:** the fortunes he typed into the fortune cookie maker are gone after a move.
- **Cause:** the machine writes only the number of cookies in it.
- **Fix:** the texts are written with their kind (good, bad, neutral). They are then also in a library copy, so somebody who shares the lot shares his texts.

## `anniversarykeep` (118380-118382)

- **Player sees:** a work anniversary gift no longer says who got it, for how many years and where. A SimFest trophy no longer names its winner.
- **Cause:** `AnniversarySculpture` and `SimFestTrophy` write nothing of their own.
- **Fix:** names, years and workplace, and winner and date, are written. The prize money is not, so it cannot be paid twice; the repro checks that. A winner who is not found is not named, as in EA's code.

## `rangerecordkeep` (118383-118385)

- **Player sees:** the record and statistics of a driving range and the high scores of an archery range (Store) are empty after a move.
- **Cause:** neither object writes them.
- **Fix:** both are written. The archery range keeps names as text. The driving range keeps the id of the Sim; when he is not found, EA leaves that line out and the rest stays.

## Repros

Each repro makes the things out of world, sets their state and lets EA copy them: `GameObject.CloneObjects`, the call of a packed move, and `ExportContent` / `ImportContent` into a new thing, as an inventory does it for a trip. Things the game does not have are left out and named in the line. Controls: buy mode's copy, an export without our keys and the packed copy of a new thing stay blank, and no counter moves. With the fix on, a trophy and a driving range of an unknown Sim must load without an error.

They do not show a real move, a real trip or a library file, nor how the phone looks on screen. `keepsmore_save` puts packed copies into the family inventory (`op plant`) and reads them after a save and a load (`op check`).
