# 10503. Smaller things in the HUD (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HudBits.cs`, checks in `HudBitsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What was measured: nothing in this branch yet, the game has not been run. The numbers 0.9 to 3 ms per second for the need panel data are from earlier runs of this project (docs/129, docs/267), before this change. The repro of `occultinfoshare` times 1000 calls for one Sim and stops with an error if the result differs from what EA's code makes, for a Sim without an occult and for one with. Frame time in play is not measured by it.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `traitglowindex` | on | 92090 / 92091 / 92092 | the trait a Sim is using lights up in the Simology panel, and not the one beside it |
| `oppslotpick` | on | 92093 / 92094 / 92095 | after a change of Sims the opportunity panel shows an opportunity if there is one |
| `oppcancelask` | on | 92096 / 92097 / 92098 | a right click on a job or skill opportunity asks before it is cancelled |
| `rewardshopopen` | on | 92099 / 92100 / 92101 | the lifetime reward shop stays open after a purchase |
| `selfinfojob` | on | 92102 / 92103 / 92104 | a Sim's own info box shows retired Sims as retired, former service Sims by what they do now, and roles |
| `pickerkeepsel` | on | 92105 / 92106 / 92107 | changing the view of a list with several choices keeps all of them |
| `occultinfoshare` | on | 92108 / 92109 / 92110 | the texts and pictures of the need panel are made once per species and not at every update of every Sim |

92111-92119 are spare.

## traitglowindex

- Cause: the panel puts the degree trait and the social group trait first, but the place of the used trait is counted in the unsorted list.
- When: A Sim with a university degree or a social group trait uses a trait, for example Charismatic in a talk, with the Simology panel open.
- Fix: the row in the panel is found by the trait it was made for. If the trait is not in the panel, EA's own number is used as today.

## oppslotpick

- Cause: on a change of Sims the panel keeps the slot in view, even when it is empty for the new Sim. Opening the panel or changing the tab picks the first filled slot.
- When: The player looks at the job opportunity of one Sim and clicks on another, who only has a skill opportunity: the panel says "none".
- Fix: after the change the panel looks once more: if the slot in view is empty and another one is not, the first filled slot is shown, with EA's own code for opening the panel. An empty slot stays when the Sim has no opportunity on this tab.

## oppcancelask

- Cause: only adventures ask. For all others one right click ends the opportunity at once, though the game has the question for it in all languages ("Are you sure you want to cancel the active opportunity?") and never uses it.
- When: The player right-clicks on an opportunity by mistake, for example to move the camera as in other panels.
- Fix: the same dialog as for adventures, with EA's own unused question. If that text is missing, the question for adventures is used. "No" leaves everything as it is. Adventures and the left button are not changed.

## rewardshopopen

- Cause: the shop closes after every purchase.
- When: A Sim has points for three rewards: the player opens the shop three times and looks for the next one from the top each time.
- Fix: the purchase itself is EA's. Then the list, the points and what can be bought are read again, in the order the player has chosen, and the view stays where it was. The shop still closes for rewards that open a dialog of their own (mid-life crisis, new lifetime wish, change of taste, clean slate, honorary degree) and for the one that brings a new Sim. If another mod has changed the code of this shop (Tiny UI Fix does), the switch is not installed and the log says so.

## selfinfojob

- Cause: the box for the Sim himself has no case for retired Sims and roles, and shows the service title of everybody who was ever made by a service. The box for other Sims has all of it.
- When: The family tree is open and shows the Sim it was opened for: a retired doctor is "unemployed", a maid who married into the family still a maid.
- Fix: the line for the job follows the rules the game uses for all other Sims, with its own texts. Sims with a job and those who still work for a service keep EA's line. Children, pets and Sims from other worlds are not touched.

## pickerkeepsel

- Cause: the code goes through all chosen rows but reads the first one every time.
- When: Lists where more than one thing can be chosen and that have a view button, such as the gem cutter, the science station and some food stands.
- Fix: all chosen rows are remembered and chosen again when the list is filled in the new view.

## occultinfoshare

- Cause: every change of mood or needs of a household Sim or visitor makes a new object with 24 texts, 12 hashed keys and 3 lists. It only depends on the species and the occult; the one value that changes is written afterwards.
- When: All the time in live mode. Earlier measurements in this project put it at 1 to 3 ms per second (docs/129, docs/267).
- Fix: the data of a species is made once. Sims without an occult share it, because nothing ever writes into it. Every other Sim gets a copy, and EA's own code for the occult fills in its rows, so vampires, witches, mermaids and the rest look the same as before. Nothing has to be forgotten when a Sim changes.

## Overlap

- Tiny UI Fix changes `RewardTraitsShopDialog.CompletePurchase` and two other methods of `ObjectPicker` (`CreateRow`, `RepopulateHeaders`). With it installed, `rewardshopopen` stands down; `pickerkeepsel` works beside it.
- `feat/hudunsub` hooks the end of some of these panels; no shared method.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- "Pets keep their old name in the household bar": wrong. The skipped code does not draw a name; the tooltip reads the name when it is opened, for pets as for others.
- In the same update, the six need rows are also filled for Sims who are not selected. Left alone: it was not checked who reads them after a change of Sims.
- The box also reads the relationship with the partner without a test, as the box for other Sims does. Left alone: it was not looked into whether a couple without a relationship can exist, and making one would change the save.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
