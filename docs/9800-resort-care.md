# 9800. Resort weddings, maintenance crew and rating (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ResortCare.cs`, checks in `ResortCareChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

The numbers EA ships differ from the defaults in the code, and one thing surprises: the odds that something breaks or gets dirty are the same for no crew, a low, a medium and a high one (5% per object and check, 15% trash, 8% roaches). The level only changes how surely a worker comes, his skill and how long he stays. These values are not changed.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `resortweddingpair` | on | 85000 / 85001 / 85002 | the daily resort wedding is between two single townies or a townie couple; nobody loses a partner, no played Sim is pulled in |
| `resortcrewgaps` | on | 85003 / 85004 / 85005 | the maintenance crew cleans and repairs everything it is called for: fish tanks, terrariums, holo computers, tattoo chairs, dessert machines, left books, snacks, papers |
| `resortcrewnotice` | on | 85006 / 85007 / 85008 | once a day the owner is told what the crew cannot do: trash without a trash can, and broken or dirty things that are no job of the crew |
| `resortratingview` | on | 85009 / 85010 / 85011 | "Rating" in the resort management menu opens the window EA made for it: every object and rule with its points |
| `resortbubblefresh` | on | 85012 / 85013 / 85014 | the clean or dirty bubble over a guest shows the resort as it is now |

85015-85029 are spare.

## resortweddingpair

- Cause: ResortManager.TryHaveWedding draws a townie, and if he is single a second one from the same list; that list also holds Sims who have a partner. ForceChangeState(Partner) then takes the partner away on both sides. A drawn townie who has a partner marries that one, whoever it is, also a Sim of the played household.
- When: EA's chance is 1.0: once a day for every resort with a wedding arch, seen or not. Townies change partners all the time, the townie girlfriend of the player's Sim is suddenly with somebody else, or the player's Sim drops everything, puts on formal wear and gets married.
- Fix: EA's first draw is made over the townies who may marry here. If he has a partner, the list for this wedding holds only couples of two townies; if he is single, only single ones. Then EA's own code runs. Somebody whose partner is a resident or a Sim of the player is never drawn, nor is a played Sim. Odds and hours stay. Nobody free: no wedding, as EA's own "return false".

## resortcrewgaps

- Cause: 79 cleaning and repair jobs carry the motive of the resort crew; 13 jobs that a maid or repairman does, on objects that the same code counts as work for the crew, do not.
- When: One dirty fish tank costs 20 points of the rating every day. The crew is sent for it every hour, sweeps the floor and leaves.
- Fix: at load these 13 jobs get a copy of their own maid or repairman line for the crew. All 79 other jobs of the crew have the same value, so no number is new. Which jobs a Sim may do on a lot (EA's availability) is not changed.

## resortcrewnotice

- Cause: nobody may dispose of a trash pile on a community lot without a trash can (TrashPile.DisposeTrash), but the game keeps dropping piles there and nothing names the reason.
- When: A resort without a trash can: up to 20 piles, -10 each, however many workers are hired. "The problems never go away even with 3 workers."
- Fix: after the morning update of a resort the played household owns and has open, one notice with the name of the resort and EA's texts: the review line about garbage with "Trash Can: 0", and the review line about dirt with the names of up to five things no job of the crew covers. No can is placed for the owner.

## resortratingview

- Cause: EA finished the window ResortRatingDialog, its layout and the data behind it, but no menu opens it; four of its names are fixed English, and dirt is listed as a plus.
- When: The owner only gets up to three random lines of guests; nothing says why the resort has its stars, or that the rating moves at most 50 to 200 points a day.
- Fix: a menu entry with EA's word "Rating" next to "View Resort Reviews", at the desk and on walls and roofs. EA planned no place that can be found in the code, so it stands with its two sister windows. The window gets EA's own data; the fixed English names are replaced by EA's short texts, dirt is a minus, empty rows are left out. The title shows the rating now, the next morning (EA's daily limit) and the score it moves towards.

## resortbubblefresh

- Cause: ThoughtBubbleFeedbackAlarmCallback reads a score that is only counted at 7:00, after a purchase or when price or stars changed.
- When: The crew has cleaned everything at 9:00 and guests still show the dirty resort until the next morning, or the other way round. It is the only live sign the owner gets.
- Fix: broken and dirty objects are counted again before the bubble is drawn, only for the resort in view (every 10 to 30 minutes).

## Overlap

- **simler90's core mod replaces both `TryHaveWedding` and `CanBeWedAtResort`** (docs/data/mod-method-diff.csv). This fix stacks: it narrows the list and lets whichever version is loaded do the rest. With that mod a player keeps the mod's own choice of a partner and its own rules for who may marry; new is only that nobody who has a partner is drawn for a single one, and that no Sim of the player is pulled in. If the mod finds no match, there is no wedding and EA's retry half an hour later follows. No code or idea of the mod is used.
- `resortweddingalarm` is about the timer of the same wedding: different method.
- `resortbubbleprice` (#1430) hooks the same bubble method: the hooks chain.
- `ResortManager.DoUpdate` is also hooked by #1150, docs/9802 and the door cache: the hooks chain. The notice comes after them and only for a resort that is open.
- `resortnopool` (#1726) changes review lines, not the rating window. `resortmenurefresh` (#1429) counts the menu's data refreshes, not its entries.

## Looked at and left alone

- Hot tub, pool and fire walk settings: read, no fault. Heat, chlorine and coals are saved with the lot, the blueprint and the world file, the menu names and prices match the setting, the tests ask for the owner, and all review lines they name exist (10, 10, 12). The wedding arch has no review line: EA's count is 0.
- EA has a test for gender preference and does not use it for these weddings; left as it is.
- Moths and an open Murphy bed are no work for the crew in EA's count either.
- "Set quality" on the tower: docs/9802.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. Simulated: `resortbubblefresh` gets a morning count that is the opposite of how the resort looks now.

`resortweddingpair` has no repro: **read in the code only**. The chain in EA's code: `CanBeWedAtResort` lets a Sim with a partner into the
list, a single first pick gets a second one from that same list without a look at his partner, and `ForceChangeState(Partner)` ends in
`SimDescription.SetPartner`, which clears the old partner on both sides. In game (2026-12-25, switch off) the couple of a stand-in townie
household was still together after 60 calls of `TryHaveWedding`. The test did not note whether any of these calls held a wedding (the method
also answers false, without one), so the run neither shows the fault nor rules it out.
