# 11704. No room for it (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NoSpotWord.cs`, checks in `NoSpotWordChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

### The 20 orders, read by hand

A script had counted 195 places that look for room and 158 of them without any sign in the same method. That number is too high: "Make Snow Angel", "Build Snowman" and "Build Igloo" have texts of EA's own in the method that calls the search. The list was made from about 45 methods read by hand: the ones players click most, that end without a word, and that fail in play because they need outdoors, grass, the same room, or space for two.

| Order | Helper object after a failure |
|---|---|
| Watch the Stars, Tell Ghost Story, Take Photo With, Use Laptop | destroyed by its clean-up |
| Use Sparkler | destroyed at once |
| Horse: Graze, Scratch Back | destroyed by its clean-up |
| Horse: Dig | **was forgotten**, now destroyed |
| Dog: Dig | destroyed by its clean-up |
| Cat and dog: Lie Down, Nap, Sleep Here | destroyed at once |
| PlantSim: Photosynthesize; werewolf: Practice Fight | destroyed by its clean-up |
| Into the Future: Moon Bounce, Salute Flag, Robot Dance | destroyed by its clean-up |
| Practice Sketching, Kicky Bag and Soccer alone and with a friend, Rant | destroyed by its clean-up |
| Business Planner | none: the planner stays in the inventory |

"Watch the Stars" can also find a spot and then no way to it. That is a failed walk that EA does not show there; it is not covered.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `nospotword` | on | 104240 / 104241 / 104242 | when a player's order ends because there is no room for it, the Sim shows EA's balloon for "cannot get there", once |

104243-104299 are spare.

## nospotword

- Cause: the action makes a helper object that holds the place, looks for room for it and simply returns when there is none. When the walk to a place fails, the same Sim waves and shows a balloon.
- When: The player clicks "Use Sparkler", "Dig", "Graze", "Salute", "Play Hacky" .. in a small or full place: the order disappears from the queue and nothing tells why.
- Fix: The two searches of the game (`GlobalFunctions.FindGoodLocationNearby` and `World.FindGoodLocation`) note when they find nothing: for which Sim, when, for which object. When one of the 20 orders below ends without success, after its own clean-up, and the last search of this Sim failed within the same minute, the Sim shows EA's balloon (`Sim.PlayRouteFailThoughtBalloon`, with EA's own limit on how often). Only for orders of the player to a Sim of the household, never for what Sims do by themselves, and not when the order was cancelled. It is only the balloon, without the waving, because the end of an action must not wait; the next order in the queue starts as before. A search that succeeds wipes the note, so a failed walk, which EA shows already, is not shown twice.
- Repair (1 Jan 2027, proven in game on 2 Jan, run multi-25e): "never for what Sims do by themselves" was not true for "Use Laptop". The entry in the inventory (`ComputerLaptop.UseLaptopHereFromInventory`) makes the real action without the mark of free will, so a Sim who picked it by himself and found no room showed the balloon. It does have the low rank of free will, and the rank is asked now as well.

## Overlap

- simler90's core mod changes neither search nor `InteractionQueue.CleanupInteraction`.
- `fglinbound`, `fglfamily`, `actdelay` of this mod wrap the same search. The hooks are stacked; this one runs whatever is below and only looks at the answer.
- #1759 (`lookatsback`) hooks the same end of an action; both only add something after EA's clean-up. `oceanplayquiet` and `snorkelshellcount` (own branches) deal with orders in the sea, which are not in the list.

## Looked at and left alone

- About 110 of the places that the script counted are autonomous, debug, story or part of another action (births, the Grim Reaper, firemen, putting something down). They have no order of the player to answer.
- Other player orders without a sign (Tutoring, Give Away Simoleons, "Ta-da", carving a pumpkin, raking leaves, pillow fight, the pet stone, the voodoo doll, dancing alone): rarer or with a wider search. The list is one line per order, so they can be added after the first run.
- An order that begins and is broken off later has EA's own signs.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`nospotword`: the note of the last failed search also ends when an earlier save is loaded (its time is then ahead of the clock). Without
this the Sim's next failed order could show the balloon for the old search. Read in the code, not run in game.
