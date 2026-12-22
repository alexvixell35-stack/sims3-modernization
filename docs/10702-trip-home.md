# 10702. Leaving a trip early and coming home (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripHome.cs`, checks in `TripHomeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Not run in game yet. `dropoutclean` and `tripclockstamp` have repros with real trips (university and France). The other three call the step of the trip they are about, with EA's own methods.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `earlybuffkeep` | on | 94060 / 94061 / 94062 | a Sim sent home early keeps the moodlets that travel (the Mummy's Curse, a vampire bite, mourning, a broken heart ...), with the time that was left |
| `dropoutclean` | on | 94063 / 94064 / 94065 | a student who leaves university early keeps the promised wishes and does not stay on the lot unseen |
| `earlyonlyhome` | on | 94066 / 94067 / 94068 | if only Sims who left early come home from a trip, they are placed at home and the family's needs are set |
| `tripclockstamp` | on | 94069 / 94070 / 94071 | dates cross from one world's clock to the other: how long a couple is together, the last flirt, the photo of the day, the neglected doll |
| `earlycutoff` | on | 94072 / 94073 / 94074 | a Sim whose way home is cut off before it left the family stays in the world and in the family |

94075-94089 are spare.

## earlybuffkeep

- Cause: the moodlets are stored and taken off when the Sim leaves. When the trip ends for the others the store runs once more for the whole family; it starts with an empty list, so the first one is lost.
- When: "Return Home" for one Sim during a trip, or leaving university early, while the others stay. It cures the Mummy's Curse and every other moodlet EA marks as travelling.
- Fix: the list that was stored when the Sim left is kept at the end of the trip, and anything the second store finds is added to it. Which moodlets travel stays EA's choice, so an early leaver now comes home with exactly what the Sim would have brought home with the family. The time left is the time at the departure; it does not run while the Sim is away. What EA does not mark as travelling (most moodlets of the place itself) ends as today.

## dropoutclean

- Cause: the World Adventures way home saves the wishes and takes the Sim out of the world. The one for university does neither: the Sim is only faded out and stands there until the term ends.
- When: One of two students leaves university before the end of the term.
- Fix: the same two steps as on the World Adventures way home: the wishes are stored before the Sim leaves the family, and the Sim is taken out of the world after it has faded out. The one who leads the way to the van goes when its order is finished.

## earlyonlyhome

- Cause: the alarm that brings the family home, places the early leavers and sets everyone's needs is only started when at least one Sim comes by car.
- When: One parent goes home early and the other dies on the trip.
- Fix: EA's own alarm with EA's own method is started for the early leavers too. The part for the car, which needs a first Sim, is skipped when nobody comes by car.

## tripclockstamp

- Cause: every world has its own clock. These dates are taken over as they are, or left behind, so on the other side they lie in the future or far in the past.
- When: Every trip. A couple married on the trip does not count as newly wed at home; one married just before it counts as newly wed for the whole trip.
- Fix: at every departure the clock of the old world is read once. While the family is taken over into the new world, each of these dates is moved so that it lies as long ago as it did: the state of a relationship (EA forgets to copy its date at all), the day of the last flirt, "last taken" of the photo records and the doll's neglect. A date of 0 stays "never". Nothing is stored in a new way, so a save without the mod reads the same.

## earlycutoff

- Cause: the clean-up of the order takes the Sim out of the world, also when the order was stopped before the Sim had left the family. If it had only waved, it is on EA's list of early leavers as well and would be added to the family twice.
- When: A reset during the goodbye wave.
- Fix: if the Sim is still in the active family when the order is cleaned up and nobody else is on the way home, it is put back into the world and taken off EA's list of early leavers.

## Overlap

- `fix/tripimportguard` (#1419) guards the merge at the way home; `earlybuffkeep` works before it, at the store.
- `fix/travelnewstuff` (#1243) and `docs/2041` hook `BuffManager.StoreBuffsForTravel`. `earlybuffkeep` hooks the caller `GameStates.StoreHouseholdBuffsForTravel` instead, so nothing meets.
- `fix/photo1222` (#1694) hooks `Photography.MergeTravelData`, `tripclockstamp` hooks `ImportContent`, which runs before it.
- simler90's core mod replaces `SetupReturnHomeInteractions` and `ScatterEarlyDepartureSim`. `earlyonlyhome` only decides whether the first one runs.

## Looked at and left alone

- A Sim who grew up abroad gets no "recovering from vacation" moodlet. It is in the player's favour, and simler90 replaces that method.
- The return events that are sent twice: no code counts them.
- Refused opportunities are forgotten on each journey. The next offer is only a little more likely.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
