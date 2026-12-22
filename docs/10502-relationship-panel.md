# 10502. The relationship panel (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RelationPanel.cs`, checks in `RelationPanelChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What was measured: nothing yet, the game has not been run. The repro of `relclearhidden` looks whether the rows of the closed panel are new ones and takes the time of that one call with its number of rows. The repro of `familytitleskip` takes the time for up to 80 Sims, counts who was skipped, and stops with an error if one title differs between the two arms. The cost of a whole panel refresh, and the frame time in play, are not measured by these repros.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `relclearhidden` | on | 92060 / 92061 / 92062 | the closed relationship panel is not built again 10 seconds after every talk |
| `relfilterreset` | on | 92063 / 92064 / 92065 | the coworker filter does not stay on when a child or pet is selected |
| `relportraitcam` | on | 92066 / 92067 / 92068 | a right click on a portrait in the relationship panel moves the camera to that Sim, wherever he is in town |
| `familytitleskip` | on | 92069 / 92070 / 92071 | Sims who are no kin at all are not asked the family questions |

92072-92089 are spare.

## relclearhidden

- Cause: ten seconds after a talk the panel puts the last partner back in his place in the list. This is the only handler of the panel that does not ask whether the panel is open.
- When: Every talk of the played Sim with the panel closed. For each Sim he knows, a layout is loaded, a portrait fetched and about 20 windows looked up, for a list nobody sees.
- Fix: a closed panel is only marked, as the other handlers of the panel do, and is built when it is opened. The open panel works as before.

## relfilterreset

- Cause: the panel hides the coworker button for children and pets but keeps the filter.
- When: The player looks at the coworkers of the mother and then clicks on her child or cat: the list is empty and no button is lit.
- Fix: when a child or pet is selected, or the Sim in view turns into one, and the coworker filter is on, the filter goes back to "all" before the list is filled, and that button is lit. Other filters stay.

## relportraitcam

- Cause: portraits of housemates and visitors move the camera on a right click, all others only know the left button, though the panel has the Sim.
- When: The player right-clicks on a friend who is out in town.
- Fix: the same camera move as for housemates and visitors. If the Sim is not in town, nothing happens, as today. The left button is not touched.

## familytitleskip

- Cause: for each Sim in the list the panel asks up to 18 questions about the family tree, one after the other. A stranger, and that is most of the list, gets all of them.
- When: Every refresh of the panel, also while a talk moves the bar, and every family title elsewhere.
- Fix: the mod first collects everybody within three steps of the Sim in view (parent, child, brother or sister, partner). Each of EA's questions is a path of at most three such steps, so somebody outside cannot have a family title; also links that only the other side knows are looked at. The rules at the end of EA's method (future descendants, litter mates, pets a Sim owns the parent of) are asked as before. The collection is good for one frame, so nothing can change in between. Whoever may be kin goes through EA's method, so all titles stay the same.

## Overlap

- `fix/relglowstale` (docs/2134) hooks the filling of the same panel; `feat/hudunsub` its end. No shared method.
- `fix/family-1214` (docs/2030) changes three of the family questions for steady partners. Partners count as a step here, married or not, so its titles stay.
- Tiny UI Fix changes `OnMouseMoveEvent` of this panel, simler90's core mod the list of relationships in the HUD model. Neither method is touched.

## Looked at and left alone

- For each entry the panel also walks through coworkers, housemates and visitors. These lists are short; left alone until a measurement shows otherwise.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
