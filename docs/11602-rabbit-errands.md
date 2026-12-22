# 11602. Errands in rabbit holes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RabbitErrands.cs`, checks in `RabbitErrandsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Correction to the lead for `ghostrestorepay`: the only case in which the step fails after the payment is a pet's ghost in a family that has room for a pet but not for a human.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `combouselist` | on | 103060 / 103061 / 103062 | a part of a combined building (hospital, stadium, grocery ...) knows which Sims are inside for it |
| `sellscienceguard` | on | 103063 / 103064 / 103065 | selling insects, samples, spirits or film scripts skips what is no longer in the Sim's pocket |
| `divingworknone` | on | 103066 / 103067 / 103068 | "Check for diving work" says so when there is no work |
| `ghostrestorepay` | on | 103069 / 103070 / 103071 | a pet's ghost can be restored when only the places for pets are free |

103072-103089 are spare.

## combouselist

- Cause: a Sim who enters is put on the list of the building, and many methods ask the list of the part. In a combined building the part's list is always empty.
- When: Worlds with combined buildings (Appaloosa Plains and others). The player's athlete counts as missing in every game (shipped chance to win 0.05 instead of 0.4 and more), a vampire who raids the hospital or an alien who steals space rocks is never arrested, nobody runs out during a raid, the audience stays when a player's concert is over, and nobody gets to know each other over drinks.
- Fix: for the moment of the question, the Sims of the building whose action is for this part are put on the part's own list and taken off again. EA's methods then run unchanged. Covered: the chance to win of the player's athlete, the end of a player's concert in stadium and theatre, the panic during a vampire's raid and a theft of space rocks, both questions of the arrest, and the talk over drinks. A rabbit hole of its own is never touched.

## sellscienceguard

- Cause: the loop asks for the owner of a pocket without asking whether there is a pocket, and destroys each thing as it goes. The money comes after the loop.
- When: The player chooses ten insects and puts one on a table while the Sim walks: a script error, the ones before it are gone and nothing is paid. The donation record of insects also counts those that were not there.
- Fix: before the sale, the things that are not in the Sim's pocket any more are left out of the order, for insects, samples, spirits and film scripts. EA's loop, its price and its count then see only what is sold.

## divingworknone

- Cause: without a fitting job the action ends as a success and says nothing.
- When: Island Paradise: the Sim goes in, comes out, and the player does not know why.
- Fix: EA's own text "No jobs currently available" appears. The event "looked for diving work" stays, so wishes still count.

## ghostrestorepay

- Cause: the science lab asks whether the family has room for the ghost's own species, takes the money (shipped price 5000), and the last step asks whether there is room for a human.
- When: A family of eight people with a free place for a pet restores a pet's ghost: the money is gone, the urn comes back, nothing happens.
- Fix: in this one action the last question is asked for the ghost's own species, as EA does before it takes the money. Nothing else that asks for room in a family is changed.

## Overlap

- simler90's core mod replaces `Stadium.PlayerWinPercentage` and reads the building's list there itself. When that mod is installed, this one hook is not installed and the log says so; the others are. It also changes the way the policeman is made (`CreateCopAndRoute`), not the two questions hooked here.
- `comboprotest`, `combovenue`, `combosituation`, `combojob`, `comboprotestlot`, `comboopp` (docs/551) are about the place and the lot of the parts; none is about the list of Sims.
- `fix/bindghost`, `fix/ghostalive` and `fix/useditems` hook `Urnstone.GhostToPlayableGhost`; `ghostrestorepay` hooks the question it asks (`Household.CanAddSpeciesToHousehold`) instead.

## Looked at and left alone

- Make out, WooHoo and try for baby inside a combined building are not offered, for the same reason. EA's test for it sits in a generic class that a method swap cannot reach safely. Still open.
- The sounds of the school and the movie set for a Sim inside (same cause, low): left.
- Shipped values (package XML): restoring a ghost 5000, a missing athlete's chance to win 0.05. Not changed.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
