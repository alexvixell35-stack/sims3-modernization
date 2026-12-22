# 9204. Corners of the careers with jobs (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerCorners.cs`, checks in `CareerCornersChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Read to the end for this branch: the build-mode side of a renovation (pick-up, edit, sell and inventory callbacks), the styling station with the makeover of oneself, `Medical`, `Education`, the medical emergency, the strikes for bad behaviour, and the way from a sale to the experience of the 13 self-employed careers (one method in `Skill`, plus writing and potions).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `renocarowner` | on | 79210 / 79211 / 79212 | a car without an owner on the client's lot does not break the start of a renovation |
| `emergencyflag` | on | 79213 / 79214 / 79215 | quitting during a medical emergency does not end emergencies in the next game |
| `selfmakeover` | on | 79216 / 79217 / 79218 | a makeover of oneself that was cancelled gives no Stylin' moodlet |
| `filmguests` | on | 79219 / 79220 / 79221 | a promotion or audition does not call more Sims than it asks for |
| `jobfired` | on | 79222 / 79223 / 79224 | being thrown out of a job that is over already ends without an error |

79225-79239 are spare.

## renocarowner

- Cause: when build mode opens, EA takes the cars of visitors off the lot and asks each car for the family of its owner's home, without a look whether it has one.
- When: A car that belongs to no home stands on the client's lot, for example that of a service: the step ends with a script error before the budget and the watching of objects are connected. The renovation is paid by the family, and no goal counts.
- Fix: for this one step such a car counts as one of the client's own and stays where it is. Its owner is not changed.

## emergencyflag

- Cause: only one emergency may run at a time, and the mark for it is static: only the end of the emergency clears it.
- When: A doctor is called to an emergency on a lot, the player quits to the menu and loads a game: no doctor meets an emergency any more until the program is restarted. Over a save and load in the middle of one the mark is lost instead, and a second one can start.
- Fix: at a world quit and after a load the mark is set to what is true: is there a running emergency?

## selfmakeover

- Cause: the makeover by somebody else asks whether anything has changed, the one at the mirror alone does not.
- When: Give Self Makeover, close the screen at once: with enough styling skill the Sim gets the Stylin' moodlet, and everybody talks about the makeover.
- Fix: the same question as for the makeover by somebody else. NPCs, who never see the screen, are not touched.

## filmguests

- Cause: every Sim who joins counts as one who was sent for, so Sims who were on the lot already push the count of those on the way below zero.
- When: A promotion in a full bar calls as many more Sims to the lot as there were at the start, and more after every talk.
- Fix: the count of Sims on the way stops at zero.

## jobfired

- Cause: the client first scolds the Sim and walks him to the door, then the job is ended, without a look whether it still runs.
- When: The time of the job runs out while the client is still scolding.
- Fix: no job, nothing to end.

## Overlap

- simler90's core mod replaces `Styling.DisplayCAS`; not touched here.
- `renoreserve` (docs/8803) swaps `Renovation.OnExitBuildBuy`; `stylistweights` (docs/8802) another method of `Styling`. All stack.
- docs/9201 (`clinicquit`) guards the end of an emergency; other methods.

## Looked at and left alone

- New rooms and pools are counted ten ticks apart, so one that is built in the last moment before leaving build mode counts only at the next visit. Harmless.
- On a community lot a stylist gets no strikes, because EA asks for a client who lives there. By design.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
