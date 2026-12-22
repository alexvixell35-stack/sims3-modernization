# 10504. Map tags that stay or fail (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MapTagsGone.cs`, checks in `MapTagsGoneChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `hunttagnull` | on | 92120 / 92121 / 92122 | the alarm for the hunting tags of cats and dogs no longer fails when the pet is not played any more |
| `maptagtypegone` | on | 92123 / 92124 / 92125 | tags of a finished event leave the map at once |
| `drilltravelback` | on | 92126 / 92127 / 92128 | a Sim who travels through a tunnel comes out visible, and the hole is free again, also when the household is switched on the way |
| `preytagnull` | on | 92129 / 92130 / 92131 | a vampire on the hunt gives up at sunrise, also when the household is not played any more |

92132-92149 are spare.

## hunttagnull

- Cause: the alarm is saved with the Sim and uses its map tags without asking whether it has any. A Sim whose household is no longer played has none.
- When: A cat or dog looks for prey (tags on the map for 60 sim-minutes for a cat, 360 for a dog, shipped `kMinsUntilMaptagsFade`), and the player switches to another household before the time is up. A dog that is still sniffing at the switch fails in the same way at the end of its search.
- Fix: the alarm, and the end of a dog's search, ask first whether there are map tags and do nothing if not. The dig spots a dog found are then not marked, because there is no map to mark them on.

## maptagtypegone

- Cause: the method that removes all tags of one type takes them out of the list but does not tell the map, unlike every other remove method.
- When: The tag of a SimFest, an acrobat, singer or magician show, the orientation or a hunt still shows and can be clicked until the next full refresh, up to 60 sim-minutes later (shipped `kSimMinutesBetweenUiUpdates`), or until another Sim is selected.
- Fix: each tag of the type is removed with the game's own `RemoveTag`, as the method for tag classes right below it does. The map hears of it and the tag stops listening for the end of its object. EA's method runs afterwards and finds nothing left. This helps the SimFest, NPC shows, passport shows, the orientation, the future descendants and both hunting skills.

## drilltravelback

- Cause: the first line of the clean-up puts the map tag of the traveller back without asking whether the Sim has map tags; when it fails, the rest of the clean-up is left out.
- When: The player switches the household while a Sim is on the way between two tunnels dug by the miner.
- Fix: for a Sim without map tags the rest of EA's clean-up runs: the target hole is free, the Sim is visible, the interaction ends. The Ancient Portal of the game has this test. A Sim that is played keeps EA's clean-up.

## preytagnull

- Cause: the hunt ends with the removal of the prey tag, without asking whether the vampire has map tags. It fails, so the prey is never forgotten, and it fails again at every sunrise.
- When: A vampire of the played household hunts somebody, and the player switches to another household before sunrise.
- Fix: the tag, which went with the map tags of the household, is dropped, and EA's code then goes on and forgets the prey. This also repairs a hunt that is stuck in a save, at the next sunrise.

## Overlap

None found: no other ts3fixes switch and no method of simler90's core mod.

## Looked at and left alone

- A cat that starts to look for prey and is no longer played at that moment (`CatHuntingComponent`): the script error is in the middle of its action, and only that action is lost. Not worth copying the whole method.
- The other users of map tags were read: they ask first, or only run for the played household.
- The remove method for celebrity tags sends "changed" instead of "removed", but nothing calls it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
