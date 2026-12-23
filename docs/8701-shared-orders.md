# 8701. Orders that write into the shared definition (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SharedOrders.cs`, checks in `SharedOrdersChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `potionorder` | on | 74030 / 74031 / 74032 | a potion a Sim makes on his own is paid for, and a half-done potion stays what it is |
| `potioncontinuepay` | on | 74033 / 74034 / 74035 | going on with a potion that is paid for does not ask for the money again |
| `orderowncopy` | on | 74036 / 74037 / 74038 | resort guests, microwave snacks, the drink synthesizer and trend followers no longer share one order |
| `followercooldown` | on | 74039 / 74040 / 74041 | Ask Followers waits per Sim |

74042-74059 are spare.

## potionorder

- Cause: ChemistryLab.MakePotion.Init writes "continue" and the drawn type into the one definition all Sims share, and never takes "continue" back.
- When: One Sim goes on with a half-done potion on his own. From then on, until the game is restarted, no Sim who makes a potion on his own pays for it. The half-done potion becomes whatever was drawn last, so a cheap one that is almost ready can end as a dear one; and a Sim may go on with a potion he does not know.
- Fix: an order a Sim gives himself gets its own definition. A continued potion takes its type from the table. A new one is still drawn at random from the potions he knows, but among those he can pay when the first draw is too dear. A Sim no longer continues a potion he does not know, which is the test EA has for the player's orders.

## potioncontinuepay

- Cause: MakePotion.Run compares the funds with the full price before it looks whether the potion is a continued one, which costs nothing.
- When: The family has less money than the potion costs. "Continue" is offered, the Sim drops the order without a word, and the table stays blocked by the half-done potion.
- Fix: the price that Run asks for at its start is zero for a continued potion, once, for this Sim. Nothing is paid or refunded.

## orderowncopy

- Cause: AskToCheckIn.Run, Microwave_Have and FutureBar.OrderDrinks.ConfigureInteraction and BuffTrendsetter write their choice into the one definition all Sims share.
- When: One guest is lucky and asks for the VIP room. Every later guest who comes on his own asks for it too, finds it taken and walks away without a room. At the microwave and the drink synthesizer two Sims at the same time get the choice of the second one, and two who follow a trend get the same outfit or the wrong one.
- Fix: the order gets its own copy of the definition before the choice is written. The draws and their odds are EA's.

## followercooldown

- Cause: the two "Ask Followers" orders of the smartphone keep the end of the wait on the one definition all Sims share, for the whole session.
- When: One Sim asks his followers for help or donations: for one to two hours nobody else in town can. If another save with an earlier date is loaded in the same session, the wait lasts until that date.
- Fix: the end of the wait is remembered per Sim and put into the definition before EA's own test reads it. A time further away than EA's longest wait belongs to another save and is ignored. Like EA's mark, it is not saved.
- Same defect elsewhere: `askcooldown` (#1738, docs/8503) hooks the same four methods for the same mark. With both on nothing breaks, but the one whose hook runs first does the work. A run of 2026-12-23 in a build with both read `verdict: NOBUG` in the off arm for that reason; `followercooldown-force` now turns `askcooldown` off in both arms. Not run again yet. One of the two switches is enough.

## Overlap

- simler90's core mod replaces `ChemistryLab.MakePotion.Run` and `MakePotionBase.Cleanup` (outfits). `potioncontinuepay` swaps `Run` on top and still calls it; its version asks for the price at the same place. `Init` and the test are not replaced.
- `chemistryvfx` works on `StartEvent`, `computergametype` is the same defect at the computer, `businessplannerrun` at the business planner. None of these methods is swapped here.

## Looked at and left alone

- About 100 writes to a definition from an instance were listed. `ClothingPedestal` and `CrystalPlant` write before every use or in the same step, `RockingChair` and `BabySwing` set and clear their flag in one call: clean.
- If a finished potion does not fit into the inventory, EA destroys it and then uses it (`FinishEvent`). The inventory takes every potion, so this was not seen to happen.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
