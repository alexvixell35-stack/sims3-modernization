# 12211. Serenades that are cut off, and counters beside a bar (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SerenadeBar.cs`, checks in `SerenadeBarChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Is the noise written into a save? Yes, by the code.** `GameObject` is a class EA saves, a field of such a class is saved unless it is marked otherwise, and the two noise fields of the instrument have no such mark. The noise object itself (`ReactionBroadcaster`) and its two callbacks are marked as saved, and the lot saves its list of running noises too. No code of EA was found that ends one after a load. So `serenadenoise` also repairs saves. That is read from the code; the repro `serenadenoise-saveload` tests it with a real save and two loads.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `serenadenoise` | on | 109230 / 109231 / 109232 | a serenade that is cut off stops its noise, also in saves that have such a noise |
| `barcounters` | on | 109233 / 109234 / 109235 | counters that belong to a bar are used for ordering |

109236-109259 are spare.

## serenadenoise

- Cause: a serenade starts two invisible effects around the player: Sims nearby enjoy the music, pets are annoyed by it. Only the sound event at the regular end of the song stops them. The clean-up for a serenade that is cut off stops the sound and forgets them.
- When: The player is reset, sent away or loses the order in the middle of a serenade. The music is gone, but Sims near that player go on enjoying it and pets go on being annoyed, wherever he goes. The next serenade with the same instrument does not start new effects, because the old ones are still noted, and ends them when it finishes normally.
- Fix: before EA's clean-up of a serenade, a noise that is still on is stopped with EA's own method. A serenade that ran to its end has stopped it already, then nothing happens. After a load, an instrument that makes noise while nobody uses it and no Sim has it in an order is made quiet in the same way.

## barcounters

- Cause: EA wrote the whole way for ordering at counters beside a bar: the list of counters, how good each place is, where the drink goes and how the bartender serves there. The one call that chooses the place says "without the counters".
- When: Every order at a bar with counters beside it. The Sims crowd at the bar's few places, and the counters stay empty.
- Fix: an order at the bar asks for the place with the counters. Which place wins stays EA's choice: the nearest one, with EA's weights for stools and for counters without a stool. For a counter without a stool EA says "arrived" even when the walk failed; when the Sim is then more than 3 metres away, the bar itself is asked as before. The 3 metres are our number, not EA's. When the bar wins although the counters were asked, no counter goes up. The practice drinks of a mixologist name the bar itself on purpose and stay as they are.

## Overlap

- simler90's core mod makes the same change for `barcounters` (it passes "with the counters" itself). Our swap then changes nothing. Its repro must run without that mod.
- simler90's core mod changes the sound event of the serenade, not its clean-up. `serenadenoise` does not touch that event; the two have not been run together.

## Looked at and left alone

- Ordinary playing (not a serenade) stops its noise in its own clean-up: right.
- When the walk to the counter failed, the Sim walks a second time, to the bar. That costs a moment, but he gets his drink.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
