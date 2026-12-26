# 12297: photo count, stay-late shift, Opportunistic reward on all pay, cheapest hand-in item

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/OppItems.cs`, checks `OppItemsChecks.cs`, repros
`ForceOppItemsHandlers.cs`. No tuning value changes, no numbers of our own. All four are EA bug fixes and ON by default. The hooks go in at
load, and only for switches that are on then.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `oppphotocount` | on | 116423-116425 | the check for photos in a camera or phone counts anew at every check |
| `oppstaylateagain` | on | 116426-116428 | a new shift with the stay-late opportunity still open gets the longer stage |
| `oppdoubleall` | on | 116429-116431 | the Opportunistic reward also doubles motive rewards and gig pay of an opportunity |
| `oppcheapest` | on | 116432-116434 | a hand-in without a sort order takes the cheapest item first |

Slots: each switch would / fixed / errors. 116435-116452 are spare. Hooks: `Opportunity.HasRequiredTurnInItemsInInventory` (private),
`WorkInRabbitHole.BeforeEnteringRabbitHole`, `RewardsManager.GiveRewards` (the seven-argument overload; #1695, #1238 and #1187 hook the nine-argument
one: no clash), `Inventory.RemoveUpToNumberOfType`. Prefix `Opi`.

## oppphotocount

- Cause: EA counts the photos only when its flag "inventory changed" is set, and returns early when the cameras hold enough photos. A camera bought
  after the opportunity was accepted has no callback, and a photo sold or developed later is not noticed.
- What the player sees: the photo is in the camera or phone but the hand-in is refused (or offered although the photo is gone). 21 photo
  opportunities (one wants 5, the others 1). Way out today: put the photo into the Sim's own bag.
- Fix: the flag is set back to "changed" before each check, so every check counts camera, phone and bag anew. The counter in the panel text
  (`mNumItemsCollected`) is NOT written: all Sims with that opportunity share it, and another Sim could finish for free. So the number in the
  panel stays EA's and can be too low.
- Not seen in game yet whether players hit the camera-bought-later case; the repro's off arm decides.

## oppstaylateagain

- Cause: the longer shift stage is set only when the stay-late opportunity is added. A new shift, made later, has the normal end.
- What the player sees: the opportunity "stay late" is open, but the next shift ends at the normal time and it can't be worked off. 24
  stay-late opportunities.
- Fix: while the opportunity is in the Sim's list, a new shift gets the longer stage as the opportunity's own `OnAdded` sets it. Not on special
  work days, and not for a Sim who comes after the end of the shift. Finished or cancelled means gone, so the next shift is normal.
- A player who cancels only the WORK action keeps the opportunity, so the next shift is long again; the way out is to cancel the opportunity.
- A load does not end the stage by itself (the interaction and its stages are saved); only a reset does. Not tested in game.

## oppdoubleall

- Cause: the Opportunistic reward doubles money and some rewards; EA's list handling leaves motive rewards and the pay of a gig out.
- What the player sees: 93 campus performance rewards and 18 gig pay rewards stay single for a Sim with the trait.
- Fix: EA's code gets a list with a doubled copy of each motive reward with an amount above 0 and of the gig pay; the factor is the trait
  tuning's own. EA's nine-argument method pays the copy once (it takes the amount, not the doubled number). Without the trait the list is untouched.
- The test uses Fun, not campus performance (same branch in EA's code).

## oppcheapest

- Cause: a hand-in with no sort order takes the first matching item in the bag, which is often the dearest.
- What the player sees: the expensive fish or gem is gone and the cheap one stays. 99 hand-ins are deleted and have no sort order: 28 are changed
  by the fix (19 of them want more than one item). The other 71 pay by the item (all five `EP3_Celebrity_*Entry` and
  `EP1_SkillPhotography_BestPictureContest` among them, contests included) and stay EA's.
- Fix: only when the data is the opportunity's pair and there is no sort order, items are taken in order of value, lowest first. Items in use
  and items that do not match are still left out by EA's own list; the number and the stacks are EA's. Photos: the Sim's bag first, then each camera,
  sorted inside each, not across. A counter "fixed" is one sorted hand-in, also when there was only one item.

## Dropped

- `oppbookauthor`: books store no author id, so there is nothing to look up (the Sim's list has title, genre, pages, value, quality only).
- `oppstakeoutgone`: the stakeout crash is already fixed in main by `privateeyecase` (e).

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Setup runs once, both arms use
the same Sim, opportunity and items; `trigger` does everything at once and puts back what it changed. A setup error is no verdict.

- `oppphotocount-force`: a camera and a phone with one photo each, two wanted; asked twice, the phone's photo taken away, asked again. Off: True,
  False. On: True, True. The third is always False. SIMULATED: items put in by hand.
- `oppstaylateagain-force`: a Sim with a job (joins one if nobody has it, undo quits), the clock 2 hours before the end; a new shift made as EA
  makes it (not queued), then the same without the opportunity. STAGED: the full real shift and EA's "stayed late" event are NOT tested.
- `oppdoubleall-force`: gig pay 100 and a motive +20 without and with the trait. Off: 100 and 20; on: 200 and 40.
- `oppcheapest-force`: one dear and one cheap fish, one wanted; then the cheap one in use. Needs University Life or Into the Future. The
  contest entry is not staged, only in the pure check.
