# 8206. Dancing and drill holes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HobbyRest.cs`, checks in `HobbyRestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `dancegainstop` | on | 69160 / 69161 / 69162 | a dance partner stops learning when the dance is cut off |
| `drillgnome` | on | 69163 / 69164 / 69165 | a drill hole can really give the Egyptian magic gnome |

69166-69179 are spare.

## dancegainstop

- Cause: Dance Together starts the skill gain of both Sims and stops it only at the end of Run; its Cleanup stops neither.
- When: A reset of the Sim who asked stops his own gain. The partner goes on learning Dancing or Club Dancing wherever he is, until he dances again or is reset.
- Fix: Cleanup stops the partner's running gain of the two dance skills, unless he dances with somebody else by then. After a dance that ended by itself there is none. A second order that is cancelled while it waits in the queue gets EA's Cleanup too; it does nothing unless the order's own motive changes were running, which EA begins when the two stand together, or EA has noted time danced in it (the violin's Dance Together has no motive changes in EA's tuning; cut off before the first note of time, its partner still learns on). The forced repro cleans up such an order first and fails when the partner stops learning.

## drillgnome

- Cause: the gnome list of the drill hole, in code and in the shipped tuning, says "MagicGnomeEypt"; the object is named MagicGnomeEgypt, as everywhere else in EA's code.
- When: One in seven gnome finds (one in eight with Late Night) gives nothing.
- Fix: the misspelled entry of EA's list is put right in memory when a find is worked out. Chances and weights stay as they are.

## Overlap

No other ts3fixes switch swaps these methods. docs/data/mod-method-diff.csv lists neither, so simler90's core mod does not replace them as far as that list shows.

## Looked at and left alone

- Same shape as `dancegainstop` in other classes: every class that starts a skill gain on another Sim was checked. Potty training is in #1671, reading to sleep in fix/hobbymusic1222, the rest is clean.
- Dance floors: the sort that forgets its own result is `dancefloornear` in #1708. Dance with one Sim, club dance, Smustle and the mocap suit read clean.
- Slow dance: the "Rotate" step asks the first dancer to wait and only then the second, the other way round than everywhere else. Whether that shows cannot be told from the code.
- Drill hole, escaped convicts: one to three Sims are made for each escape and their descriptions stay in the NPC household after they have run off. Rare (a hole on the police station lot, once in three days), and removing Sims from a save is not worth the risk.
- Drill hole, a found fish is not named in the notice. Cosmetic.
- Collecting: the counters, the challenges and the journal lists read clean. What a trip loses is in #1420, the gem and harvest records are on an earlier list.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
