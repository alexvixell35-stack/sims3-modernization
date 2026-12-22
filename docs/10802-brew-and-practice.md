# 10802. Brewing and spell practice go on (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BrewPractice.cs`, checks in `BrewPracticeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]; values are from the
shipped tuning.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `brewretry` | on | 95060 / 95061 / 95062 | a brew that failed is tried again with the same recipe |
| `practiceon` | on | 95063 / 95064 / 95065 | spell practice that the player ordered goes on after 60 minutes |

95066-95089 are spare.

## brewretry

- Cause: four of ten brews fail at level 1, and one in five at levels 3 and 4: the ingredients come back, but the order is gone, and the player walks through the dialog again
- When: MixPotion.Run draws the success, plays the failure and returns; Cleanup puts every ingredient back into the inventory.
- Fix: the same order is added again with the recipe already chosen, so no dialog opens. It ends when a brew works, an ingredient is gone, a need is so low that EA ends work for it, another order waits or the player cancels. No limit of ours: each try keeps EA's odds (60% at level 1, 80% at 3-4, 99% at 10) and EA's time, and with odds of zero nothing is tried again.

## practiceon

- Cause: an ordered spell practice stops after an hour, and the player orders it again and again
- When: MagicWand.PracticeSpellCasting.LoopDel ends every practice after kDefaultPracticeTime (60), although the note says "unless the player drags the interaction".
- Fix: an ordered practice, also the one for tips, goes on until the player cancels, magic is used up (EA's own end), a need is low, another order waits or the skill is at its top. What a Sim chose himself still ends after 60 minutes.

## Works with

- `alchemyreserve` (#1486) swaps the recipe dialog, too, and asks what is below it. Any order: it checks the noted recipe like a chosen one.
- `alchcandlekeep` and `spelltips` (#1642) change other methods of the two actions.
- `skillreturn` (#1795) takes ordered practice up again after a need; `UrgentNeeds.cs` is the same file there.
- simler90's core mod replaces none of the methods swapped here (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Brewing several potions at once (one order per row of the menu): EA has no text for such a menu entry, so it is not built. "Until it works" needs none.
- Research that goes on after a find: one order gives at most one recipe by EA's design (30 to 240 minutes in the tuning note).
- A spell on everybody in the room: costs magic for each, the player's choice.
- A critical failure still gives a toad's head, a failure still makes sick; he goes on brewing, as he may in EA.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. The NPC does not really brew or practise: his action is put at the head of his queue for the one question. The chosen recipe in the second dialog is not part of the forced test; look at it once by hand.
