# 5501. Shared-object teardown skipped when an interaction ends without StandardExit (computerteardown, bubblebarstop, digsitecleanup, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ComputerTeardown.cs`, checks in
`ComputerTeardownChecks.cs`. All three switches are default ON because they are EA bug fixes:

| Switch | Tuning | Counters |
|---|---|---|
| `computerteardown` | `kComputerTeardown` | 46610-46613 |
| `bubblebarstop` | `kBubbleBarStop` | 46614-46616 |
| `digsitecleanup` | `kDigSiteCleanup` | 46617-46619 |

## The bug shape

[verified, decompiled] Each of three `Cleanup` overrides runs a shared-object teardown only when nobody uses the object.
The test is `UseCount == 0`, `ActorsUsingMe.Count == 0` or `!InUse`, and it runs **before** `base.Cleanup()`.
`InteractionInstance.Cleanup` is where an instance still in the `StandardEntry` state gets its `StandardExit`, which takes
the actor off the use list. So when the interaction ends without its own `StandardExit`, the actor is still counted at the
test, and the teardown is skipped for good. That happens on an early `return false` after `StandardEntry`, on a reset, or
on an exception.

| Site | Teardown skipped | How it is reached |
|---|---|---|
| `Computer.ComputerInteraction.Cleanup` | the instance's looping `ObjectSound` keeps humming; `StopVideo`; `TurnOffLightEffect` (screen light on); a laptop stays out instead of going back to the inventory | `CreateDatingProfile`, `BrowseDatingProfiles` and `CheckDatingMessages` return false right after `StartComputing(turnOn: true)` when `UIUtils.IsOkayToStartModalDialog()` is false (saving, build/buy, CAS, video capture, travel, a pending state change); any reset mid-use |
| `BubbleBar+BlowBubbles.Cleanup` | `StopBroadcaster`: the bubble reaction broadcaster keeps running with nobody at the bar | a reset mid-use |
| `DigSite+ExcavateBase.Cleanup` | an emptied dig site (`NumTreasuresRemaining <= 0`) is not destroyed | a reset of the digger on the last treasure |

## Fix

Each `Cleanup` is swapped, with an original stub, only when its switch is on at load. The swap checks whether this
instance is the object's last user: still in `StandardEntry`, on the use list, and the only user. That is EA's own
`base.Cleanup` test for its `StandardExit`, with the actor's own use left out. For the last user it runs EA's skipped
teardown with EA's own calls, in EA's order:

- **Computer:** the swap runs before EA's body. EA then skips its own copy, because `UseCount` is still 1.
  - The instance's own `LoopSound` is always disposed. `StartComputing` creates one per instance, so it is never shared.
- **BubbleBar:** EA's `StopBroadcaster` runs before EA's body.
- **DigSite:** after EA's body, which does the `StandardExit`, the swap runs EA's test again. If the site is empty and
  not in use, it calls `Destroy`.

An instance that never ran, or one whose Sim shares the object with other Sims, keeps EA's behavior. The swaps change no
tuning, do not touch player orders, and run after the interaction is already over. They apply to all Sims, because this is
a cleanup, not a teleport, a fake or a save change (docs/1024).

Not fixed (follow-ups, cosmetic):
- `WriteScreenplay` and `Move` show the same shape for their exit animation only.
- `UpgradeGraphics` is covered by the loop-sound dispose.

## Counters

| Slot | Meaning |
|------|---------|
| 46610 | computer would (switch off) |
| 46611 | computer teardown run |
| 46612 | own loop sound disposed only (other users remain) |
| 46613 | computer errors |
| 46614 | bubble bar would |
| 46615 | broadcaster stopped |
| 46616 | bubble bar errors |
| 46617 | dig site would |
| 46618 | empty dig site destroyed |
| 46619 | dig site errors |
| 46620-46629 | spare |

## Proof status

Forced repros, one queue each:

| Repro | Queue |
|---|---|
| `computerteardown-force` | `force-computerteardown-1222` |
| `bubblebarstop-force` | `force-bubblebarstop-1222` (buys a BubbleBar; needs Late Night) |
| `digsitecleanup-force` | `force-digsitecleanup-1222` (EA's `DigSite.CreateDigSite("GenericDigSite", 0)`) |

Each repro's agent step (`*_force`) does the following:
- It builds EA's interaction instance for an NPC on the object and calls `StandardEntry`.
- For the computer, it adds the loop sound as `StartComputing` makes it. For the bubble bar, it calls EA's
  `StartBroadcaster`.
- It calls `Cleanup` without `StandardExit`.

Expected results:
- Off: `verdict: BROKEN`, with the teardown left undone and `would` counting up.
- On: `verdict: FIXED`, with `fixed` counting up.
- Errors stay at 0.

Repro built, not yet run in game.
