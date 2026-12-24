# 12210. Faults players have reported for years: Hunted for good, uncut gems, online play on the console (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Reported.cs`, checks in `ReportedChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Whose code runs.** simler90's core queues the right order for online play itself: `consoleonline` compares the order with what was chosen and does nothing there. It changes neither the vampire's callbacks nor the import of the gem. So `consoleonline-force` does not run EA's `Run`: it repeats that method's own last lines (the TV's plain order, the TV set to online, the order queued) and then calls the hook's part after `Run` (`RptOrder`), SIMULATED. For the call the console stands at the TV with a wide reach, and EA's tuning of the order allows every lot and every mood: the test Sim is an NPC who has not been let into this home, and EA's general test (`CheckAvailabilityOnLot`) refuses such a Sim before the TV is asked (read in the code; the likely reason why the test stopped in job r41-big01). It runs with and without his core.

**What the repros do not cover.** `gemcutempty-force` proves the repair that a load runs. The hook on the import itself is built but no repro sends a gem through a real export and import. The repair of a TV that was left on online play has no repro either.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `huntedsource` | on | 109200 / 109201 / 109202 | the "Hunted" moodlet goes when the last vampire is gone, also in saves that have it for good |
| `gemcutempty` | on | 109203 / 109204 / 109205 | an uncut gem stays uncut after a trip or from the library |
| `consoleonline` | on | 109206 / 109207 / 109208 | "Play online" on the console plays online |

109209-109229 are spare.

## huntedsource

- Cause: when a vampire comes near, the game notes him as a source of the moodlet before it asks whether the Sim can have the moodlet. When he goes away, it takes the source back only if the Sim has the moodlet at that moment. A source that stays behind is never taken back later, and the moodlet has no end of its own.
- When: A child, or a Sim protected by "Someone to watch over me", is near a vampire and has no moodlet. The source stays. From the next vampire on the moodlet comes and does not go when that one leaves, because the old source still counts. A vampire who dies, moves away or is cured while he is near leaves a source in the same way.
- Fix: after EA's own callback a source of this vampire that is still counted is taken back, with EA's method. A load also takes back sources whose vampire is gone, or is out of range without having noticed the Sim, and a moodlet that has no source at all. Sources of a vampire who is near stay.

## gemcutempty

- Cause: an uncut gem has no cut name. The export writes that as an empty text, and the import gives the empty text back. The test for "is it cut" asks only whether there is a name at all, so the gem counts as cut there; other places treat the empty name as uncut.
- When: An uncut gem goes through a trip, a move or the library. The gem cutting machine then does not offer it, an alien cannot transmute it, it does not stack with other uncut gems, and it has the surface of a cut gem. A click on the gem itself still offers the cut.
- Fix: after the import, and once after a load for gems that are already in the save, the empty name becomes "no name" again and the look is refreshed. The small test itself is not swapped, because the game may build it into its callers.

## consoleonline

- Cause: the console sets its TV to online play and then queues the plain order, which is for offline play. The TV refuses offline play while it is set to online, so the order is dropped without a word. The TV stays set to online, and offline play on it is refused from then on.
- When: Every "Play online" that is chosen on the console and not on the TV (University Life, Social Networking skill as a nerd). The TV's own "Play online" is right.
- Fix: EA's queue refuses the plain order the moment it is added, so after EA's method the right order is queued, the same one that the TV's own "Play online" uses, with the partner that was chosen. If the queue refuses that one too, the TV is set free. Until 2026-12-24 the fix looked for EA's order in the queue to change it; it was never there, so the fix did nothing on EA's own code (found by job r40-big01). After a load a TV that is set to online play, with nobody playing and no order for it, is set free.

## Overlap

- `vampiredangeronenter` (in main, `Reactions.cs`) hooks the same exit callback of the vampire. It only moves the frightened reaction to the moment he comes near and removes the source under the same condition as EA. The two hooks stack, in any order.
- The Time Almanac report is left out here on purpose: `statueholdergone` (fix/timetravel1222) and `descalmanacsafe` (fix/descendants1222) already repair it.
- simler90's core has its own body for "Play online" on the console, see above.

## Looked at and left alone

- The Time Almanac that stops working: repaired in two other branches, see Overlap.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`hunted-saveload` (queue `hunted-saveload-1222`) is a real save and two loads of it: a Sim of the household is hunted by a vampire that does not
exist any more. Expected: `verdict: BROKEN` after the load with the switch off, `verdict: FIXED` after the load with it on.
`consoleonline-force` is SIMULATED, see "Whose code runs".
