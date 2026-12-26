# 5200. Overlapping motive buff triggers add and remove a moodlet every update (motivetrigflip, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `motivetrigflip` (tuning `kMotiveTrigFlip`), **default ON**: it fixes an EA
bug and keeps EA's end state. Source `mods/ts3fixes/src/MotiveTrigFlip.cs`, check `Fixes.MotiveTrigFlipCheck run|force|result`.
Counters 44800-44809 (block `fixes-44800`).

## Bug

- [verified, decompiled `Motive.UpdateMotiveBuffs`] EA walks every `BuffTrigger` of the motive's tuning and runs each one
  whose inclusive `[start, end]` holds the int motive value: it removes the trigger's `RemoveBuff` list, then adds its
  `AddBuff` when the Sim does not have it. There is no "first match wins" (unlike `CalculateDecayByMoodlet`, which stops at
  the first match).
- [verified, shipped motive tuning; all 314 triggers scanned] two pairs of triggers overlap on a value where the earlier one
  adds a moodlet that the later one removes:

  | Motive | Earlier trigger | Later trigger | Values |
  |---|---|---|---|
  | VampireThirst | `[-100,-81]` adds MadlyThirsty | `[-81,-61]` adds VeryThirsty, removes MadlyThirsty | -81 |
  | AuraPower (fairy) | `[-51,0]` adds FairyAuraDrain | `[-99,-50]` adds FairyAuraCritical, removes FairyAuraDrain | -51, -50 |

  Other overlaps (Energy, BatteryPower, Hygiene plant rows) do not conflict.
- Effect [verified code, timing inferred]: on those values each motive update makes a real add (OnAddition, `kGotBuff`,
  BuffsChanged, the mood effect) and removes the moodlet again. Madly Thirsty is a `BuffStarving`: each add removes Hungry,
  Very Hungry and Stuffed, queues a distress idle and looks for an evil Sim nearby to laugh. The int value stays -81 for the
  whole of (-82, -81], about 76 sim minutes at Madly Thirsty's decay, so a vampire repeats distress idles while the panel shows
  only "Very Thirsty". The fairy window is about 3 sim minutes. The end state is always the later trigger's.
- This closes docs/620 O4 ("overlapping triggers could flip a buff each pulse", not verified there).

## Fix

A swap of `Motive.UpdateMotiveBuffs` wraps EA's body. Per tuning it finds, once, the value spans where an earlier trigger adds
what a later trigger removes. On such a value, when the Sim does not have the moodlet yet and the last matching trigger that
touches it removes it (so no add in this call can stick), EA's `BuffManager.AddElement(moodlet, Origin.None)` is skipped for
the length of that one call (a second swap, on that overload, checks a static scope set and cleared around EA's body; no yield
in between). Everything else in EA's method runs as before: the other triggers, custom classes, the pet and child tail.

- No EA tuning value changes; the ranges stay as shipped. The fix is in code only.
- The panel and end state are EA's: Very Thirsty at -81, Fairy Aura Critical at -51/-50.
- Scope: all Sims (an EA bug fix, not a teleport, fake or save change; docs/1024).
- Player orders: untouched (this is the motive update, not an interaction).
- Cost: one dictionary lookup per motive update for the tuning's span list (null for almost every tuning), one static
  compare per `AddElement(BuffNames, Origin)` call. Both swaps go in only when the switch is on at load.
- Unbounded worlds: per-Sim, per-motive work; nothing tied to world size.

Alternative not taken: "first match wins", which would match the decay rule, would show Madly Thirsty at exactly -81, a visible
change from EA.

## Counters

| Slot | Meaning |
|------|---------|
| 44800 | would: switch off at runtime, EA's add went through and was undone in the same call |
| 44801 | fixed: the add was skipped |
| 44802 | errors (EA's method ran unchanged) |
| 44803 | calls on a conflicting value, either arm |
| 44804-44809 | spare |

## Proof status

Forced repro `motivetrigflip-force`, queue `tools/harness/queues/force-motivetrigflip-1222.json`. `MotiveTrigFlipCheck force`
calls EA's `UpdateMotiveBuffs` once on a non-vampire NPC human with commodity VampireThirst and value -81 (EA gives every human
the vampire thirst tuning), after clearing its thirst moodlets (restored after). Off: `verdict: BROKEN`, would 44800 +1. On:
`verdict: FIXED`, fixed 44801 +1. End state Very Thirsty only in both arms; errors 0. Built from code, not yet run in game.
