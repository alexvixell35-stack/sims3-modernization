# 11401. Trips through the time portal (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FutureTrips.cs`, checks in `FutureTripsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Trips through the time portal, there and back. Nothing here travels, spends or answers a question for the player.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tripquestlater` | on | 101060 / 101061 / 101062 | the quests a trip to or from the future ends are cancelled when the trip takes place, for every traveller |
| `futurehomefallback` | on | 101063 / 101064 / 101065 | the family comes home from the future also when no portal brings it |
| `ridemodecarry` | on | 101066 / 101067 / 101068 | a hoverboard or jetpack that is in use stays in use over a trip |
| `portalcells` | on | 101069 / 101070 / 101071 | a Sim told to collect a power cell goes on until the portal can be repaired |
| `portalon` | on | 101072 / 101073 / 101074 | "Travel" and "Travel With" work on a portal that is switched off: the Sim switches it on first |

101075-101099 are spare.

## tripquestlater

- Cause: Travel and TravelWith cancel the quests first; the walk to the portal and the last check can still fail. "Recalibrate the Defense Grid" is cancelled for the leader only, and a Sim with two of the twelve quests (shipped kBannedOpportunities) ends "Travel With" with an error, because each Sim is a key of a dictionary.
- When: The way to the portal is blocked or one of the family may not travel: nobody leaves, and the four-step quest is gone.
- Fix: while a trip is being made, EA's cancel calls are held back. They are done right after EA's last check (or right before the way home), for every traveller, together with EA's own `RemoveBannedOpportunities`, so a second quest of the same Sim goes too. If nobody leaves, the quests stay. A Sim with two such quests no longer stops "Travel With".

## futurehomefallback

- Cause: For a return from the future SetupReturnHomeInteractions asks the departure portal and then returns in every case; only the arrival at the portal fades the travellers in.
- When: The departure portal was sold or is not found, or no adult is among the travellers: nobody arrives. Whether this is what players report as "Sims missing after time travel" is not known.
- Fix: when no traveller was told to arrive, they are faded in at home, as EA does it on the way out when there is no portal. Somebody who is not on the home lot is first put there by EA's own "safe location" step.

## ridemodecarry

- Cause: Neither class writes its use mode to the data that a trip carries, and EA switches the mode off whenever the object comes into an inventory.
- When: One click per Sim after every trip, there and back.
- Fix: the mode is written under a key of its own and set once when the object is in the inventory again. EA's readers skip unknown keys, so the data stays readable without this mod. Taking the object out and putting it back switches it off as before.

## portalcells

- Cause: Every one of the five cells (shipped kNumPowerCellsToFixTimePortal 5) is its own order.
- When: Ten cells lie around the portal, and the player clicks five of them, once per game.
- Fix: after a cell the Sim goes to the nearest free one on the same lot, until the repair has enough. He stops when the player cancels, when another action waits, or when a need shows a moodlet.

## portalon

- Cause: The tests of both ask for an active portal, while "Inspect" switches it on by itself.
- When: The portal is off: "Travel" is not in the menu, and the player has to find "Activate" first.
- Fix: for an order, EA's test is asked as if the portal were on; then the Sim switches it on with EA's own action, and EA's question "Really travel?" comes after that. "No" leaves the portal on.

## Overlap

- #1728 (`hoverboardlotmode`) reads the same mode when the board is taken out and after a ride; `ridemodecarry` acts only once, when a carried-over board comes into an inventory. They work in any order.
- #1733 (`futureupgradecarry`) and #1683 also write fields of their own at `GameObject.ExportContent`; the keys differ, and all of them run.
- #1213 is about finding the portal the first time, #1730 about the moodlets of the arrival.
- simler90's core mod changes `SetupReturnHomeInteractions`, with the same calls and stores. `futurehomefallback` only looks at what is left after that method, whoever's it is.

## Looked at and left alone

- The event "travels to the future" is still sent before the last check, so a wish can count a trip that was refused there. Holding it back would need a hook on every event of the game.
- A pregnancy keeps the family in the future, a household of teens cannot go home, and flying around with a jetpack can kill: EA's design, left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
