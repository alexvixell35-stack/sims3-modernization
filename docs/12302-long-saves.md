# 12302. What wears out in a save of many generations (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LongSaves.cs`, checks in `LongSavesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Which switches change a save.** `elderoffworld`, `elderservice`, `nomausoleumdead` and `minisimhome` take Sims or records out of the save, so they are off. `unicornfoalkeep` adds up to two values to the exported data of a mare in foal (bin, moving, and the copy the game keeps with the record of a Sim who left); the mare in the running town is saved as before. `teddylimit` writes nothing.

**Numbers of our own.** The hour of the nightly pass of `nomausoleumdead` and `minisimhome` (3:00) is ours; EA has none for it. It comes after the midnight work and after `savecleanup`. The two keys under which `unicornfoalkeep` writes its values are ours too. Shipped and read from the game at run time: `kMummyTeddyBearThresholds` (seven values, 1500 to 150) and `kMummyTeddyBearCount` (7).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `teddylimit` | on | 110060 / 110061 / 110062 | the Transfigurator works again after the last mummy teddy bear |
| `unicornfoalkeep` | on | 110063 / 110064 / 110065 | a mare that is packed or moves to another town keeps the chance of a unicorn foal |
| `elderoffworld` | off | 110066 / 110067 / 110068 | aliens and mermaids of the hidden households die of old age |
| `elderservice` | off | 110069 / 110070 / 110071 | retired service Sims die of old age |
| `nomausoleumdead` | off | 110072 / 110073 / 110074 | dead Sims without a grave that nobody of the family is tied to leave the save |
| `minisimhome` | off | 110075 / 110076 / 110077 | records of gone Sims of the home world that nobody is tied to leave the save |

110078-110089 are spare.

## teddylimit

- Cause: the list of seven limits (`kMummyTeddyBearThresholds`) is read with the number of bears made so far before that number is compared with the maximum. After the seventh bear the index is past the end.
- When: The counter is saved and never goes down. From then on every try with Mummitomium among the metals ends in a script error, and no Compendium or Supernovium comes out of such a set. Only a collector gets there, over a long time.
- Fix: when the counter is past the end of the list, EA's code gets a longer list for this one call, with a limit that no metal can be under. It then makes no bear and goes on to Compendium or Supernovium. The real list is put back right after. The counter and the maximum stay as they are, so there is no eighth bear.

## unicornfoalkeep

- Cause: `Pregnancy.ExportContent` and `ImportContent` leave out the two values that say what kind of occult the mother and the father are. After the import both are None, and `PetPregnancy.CreateNewborns` asks only these two.
- When: A mare in foal by a unicorn (or a unicorn mare) goes into the bin or to another town with her Sim data. Only the small random chance of a unicorn foal is left. An ordinary save and load keeps the values. Human babies are not affected: nothing reads the values for them. Not checked: whether the game lets a mare who already shows be packed.
- Fix: the two values are written with the packed mare and read back. A game without the mod skips them. A mare that was packed before, without them, asks her parents' side once more at the birth: the mare herself and the father, if he is in town or the game still has his record. If both are gone, nothing can be known and EA's result stays. Pets only.

## elderoffworld

- Cause: `AgingManager.AgeTransitionWithoutCake` lets an elder die only when he has a body in the world. Without one it just cancels the alarms, and the next day the same happens again.
- When: The five aliens exist only during a visit at night, the death alarm fires between noon and midnight. So nobody ever leaves the household, no new alien is made, and after about six weeks every visitor is an elder, for the rest of the save. Mermaids: the same unless they happen to be at a dive lot at that hour.
- Fix: at that moment an elder of the alien or mermaid household without a body dies of old age by EA's own off-screen death (`KillSim.KillSimExecute`). A Sim the family knows gets a grave in a mausoleum, the others leave with a record, as in every other off-screen death. EA's daily refill then makes a new alien or mermaid. Left alone: the active household, travellers, pregnant Sims, ghosts, and a Sim the family knows when the town has no mausoleum. Nothing is done at the load: each overdue elder waits for EA's own daily roll.

## elderservice

- Cause: the same line as in `elderoffworld`.
- When: Retired maids and mail carriers the family likes are kept by the game and stay elders for ever. The player may want exactly that, so this is a choice of its own.
- Fix: the same, for Sims of the service household who have retired (no role, no service but EA's pool of retired ones). They are also taken out of that pool.

## nomausoleumdead

- Cause: `KillSim.KillSimExecute` puts a known Sim who dies off-screen into a mausoleum. In a town without one it returns before the grave is made and before `Dispose`.
- When: Only in towns without a mausoleum. The Sim is in no household, has no grave and no ghost, and stays in the save as a full Sim. A load does not remove him either.
- Fix: once a night, at home only, a Sim is disposed as EA does it for an unknown dead Sim when all of this is true: dead, no household, no body, no grave anywhere, no playable ghost, not travelling, no partner, no family link, no relationship with the active household or with a household that was played, not protected by the game. So a friend of the family stays until nobody who is played has a relationship with him. It stands down with simler90's core mod, which disposes such a Sim at once.

## minisimhome

- Cause: every resident or service Sim who leaves the town writes a small record (MiniSim). The daily purge of the game follows family links from the living, so a Sim without relatives is never reached. `savecleanup` (in the mod, off) takes only records of other worlds.
- When: Measured in our 14-day saves (docs/09): 51 to 65 new records a week, about 0.2 KB each. Small.
- Fix: the strict rules of `savecleanup`, for the home world: a record goes only when its Sim has no description and no grave, no family link, no partner, no protection, no relationship with anybody who is in town, and was not in or near a household that was played. The exported Sim file that may belong to the record is not deleted.

## Overlap

- `elderoffworld` and `strangernotes` (branch fix/careernews1222) hook the same method. The hooks stack in any order.
- `foreignelderdeath` (#1700) is for Sims of other worlds, `mermaidrefill` (#1676) for mermaids turned human. Neither touches these elders.
- `savecleanup` (in the mod, off) does not need to be on.
- simler90's core mod: no listed change to `AgeTransitionWithoutCake` or to the pregnancy methods. It changes `KillSimExecute`; the installed version is called (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Homeless townies and pets of the pool who are elders without a body: the same cause, left out to keep the change small. They stay as they are in EA's game.
- `KillRoommate.KillSimExecute` returns early in the same way; the nightly pass covers its Sims too.
- A dead Sim with no relationship at all is not found by the pass. Nothing we know of keeps him in the save.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
