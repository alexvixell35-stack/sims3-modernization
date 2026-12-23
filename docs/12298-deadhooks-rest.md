# 12298 - `disposebase2`: two hooks that never went in, and the live check's missing hooks (2026-12-23)

## 1. `disposebase2` (default off)

The switch makes objects run the general clean-up of the base class when they are deleted. Two of its four hooks sat on
empty methods. `Patch` refuses those (`InlineShape` 1: the game drops calls to an empty method), so nothing ever happened
for the mosquito repellent and the fruit and vegetable stand.

What `GameObject.Dispose(bool)` does (`GameObject.cs:3496-3609`), and what is left without it [verified, decompiled]:

| Clean-up | Mosquito repellent | Fruit and vegetable stand |
|---|---|---|
| alarms of the object | has none | its daily alarm has no owner, the clean-up would not find it either |
| reactions (broadcasters) | has none | has none |
| the lot's autonomy map | never in it: its tuning advertises nothing positive | **stays**: "tend" advertises Fun 45 and Social 75, "buy" Hunger 68 (shipped tuning) |
| queued orders of Sims | the queue skips a target that is gone (`InteractionQueue.cs:623`) | same |
| inventory | `Destroy` takes it out first | not in one |

- **Repellent: no fix needed.** An empty can leaves nothing the player could notice and nothing that adds up. Its hook is
  removed; `SaveNames.cs` keeps its released name.
- **Stand: still needed.** Every deleted stand stays in the lot's autonomy map until the save is loaded again (the map is
  not saved). `FruitVeggieStand.Dispose` has just cleared its three Sim ids, so EA's test for "tend" passes for a stand that
  is gone. Sims on the lot go on rating it. EA drops an entry only when rating it throws. Whether a Sim really picks such
  a stand and stops short is [inferred], not seen.

The hook now sits on `FruitVeggieStand.Dispose`, the only class built on `FVShoppingRegister`. It runs EA's body, then
`GameObject.Dispose`, as the clothing pedestal and pet bowl hooks do. Counters 7447-7449 are unchanged, no new slots.

Lead, not fixed: the stand's daily sale alarm (`FruitVeggieStand.cs:599,625,636`) has no owner and nothing removes it when
the stand is deleted.

## 2. `CheckLiveMap.cs` left hooks out

`tools/static/check-live-map.ts` takes the switch of a hook from the hook class, else from the text between its Apply
method and the next one. Hooks that must go in early are split: one Apply method patches always, a later one reads the
switch and sets a static that arms the hook. Then neither place names the switch and the hook was left out without a word.
#1239 has one Apply method only, so its switch was found.

The generator now follows the static: the switch is the one of the `if` block around the assignment, else those of the
arming Apply method. This is used only when the two old rules find nothing. Tried on the branches:

| PR | Hook | Before | Now |
|---|---|---|---|
| #1694 | `WpDefHook` | none | `photocollections` |
| #1812 | `BbnCribHook` | none | `babyneedfirst` |
| #1812 | `ChcServeHook` | none | six switches of its Apply method, `servefoodhungry` among them (too wide, a refused hook shows under all six) |
| #1449 | `ErsHook` | none | `evremoveskip`, `evthrowkeep` |
| #1715 | `HscPayHook` | `sculptopppay` | the same, it was never missing |

On main the generated file does not change. Those branches get the entries when they are built with this generator.

## Proof status

Not run in game. No new repro: what stays behind is a list entry, nothing on screen, and the stand is store content.
