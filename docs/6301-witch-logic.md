# 6301. Witch logic: spell waits, tips, failed Fire Blast (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WitchLogic.cs`, checks in `WitchLogicChecks.cs`.
Each change has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value
changes. All code claims below are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `spellwaitcap` | `kSpellWaitCap` | on | 52040 / 52041 / 52042 |
| `spelltips` | `kSpellTips` | on | 52043 / 52044 / 52045 |
| `fireblastbake` | `kFireBlastBake` | on | 52046 / 52047 / 52048 |

52049-52059 are spare.

## spellwaitcap

`CastSpell.Run` queues the target's half and then waits until the target has walked to the jig. Only an exit reason ends the wait.
When the target is asleep, at work or in a long action, the witch stands there until something else moves her.

EA's normal start of a linked interaction (`InteractionInstance.StartSync`) gives up when the other Sim has not begun its half after
`kNumMinToWaitOnPreSync` (tuned 30 sim minutes). The spell now uses the same value, read at run time:

- only for autonomous casts, so a player's cast waits exactly as before;
- only when the target has not begun its half. A target that is already walking to the jig is waited for;
- the end is EA's own: `CanceledByScript`, as when the target's route fails. The cast's `Cleanup` gives the wand back.

The limit is one alarm per autonomous cast (never saved), set when `CastSpell` registers both Sims with the jig. EA's per-tick poll
in the loop is unchanged; removing it would mean replacing the whole `Run`.

## spelltips

`PracticeSpellCasting` has a complete tips version that no code offers. `AddInteractions` lists only `forTips: false`. Checked before
building:

| Part | State |
|---|---|
| Test (outdoors or community lot, wand, witch) | there |
| Name "Cast Spells for Tips" | in EA's string table |
| Interaction tuning | shared with practice (same Definition type), player use allowed |
| Broadcaster, tip amount, final wait | tuned |
| `WatchTippablePerformance`, `GiveTipToPlayer` | there, tuned |
| Tip jar object and its slot on `practiceSpell_jig` | `ContainmentSlot_0` is in the jig's slot resource |
| Animations | the practice state machine, unchanged |
| Wish and event data | "Practice Spellcasting for tips" and "Earn $n in tips from casting spells" listen to its events |

Fix: the entry is added to a witch's own pie menu, and EA's Test decides where it shows. Autonomy scores the solo entry directly and
never calls `AddInteractions`, so nobody casts for tips unasked. The final wait of up to 60 minutes is EA's tuned value, ends as soon
as the last watcher leaves, and is the same as for other performers, so it is left alone.

## fireblastbake

`CastFireBlast.AdditionalInteractionPreparation` prepares the Singed outfit when the target does not catch fire. That is also true
for a cast that simply failed, where nobody is singed. The witch waits for an outfit nobody wears. The target also keeps an
outfit change that was started and never ended (`IsOutfitPending`), and transformation moodlets are refused while one is pending.

Fix: a plain failure prepares nothing, which is the base method's answer. `CastFireBlast` has no `Cleanup` of its own, so an outfit
change still open at the end of any Fire Blast is ended there through EA's own setter, as `JellyBeanBush` does.

## Works with

- `spelltargetend` (docs/590) swaps `CastSpell.Cleanup` too. The swaps chain: it ends the target's half, this one the outfit change.
- `outfitwaitcap` (#1180) caps the outfit wait; `fireblastbake` removes one that is not needed.
- docs/6300 holds the other witch fixes (branch `fix/witchspells`); no shared method.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceWitchLogicHandlers.cs`):

| Repro | What it does |
|---|---|
| `spellwaitcap-force` | An autonomous Good Luck Charm on an NPC that is passed out. EA's limit is 3 minutes during the test only. |
| `spelltips-force` | Asks EA's practice entry for a witch NPC's pie menu choices. |
| `fireblastbake-force` | Runs the preparation of a Fire Blast that simply failed. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes every test change back.
The repro does not show a full tips performance; that needs a watcher in play.

Repro built, not yet run in game.

Run r22-q3 (2026-12-22): `spellwaitcap-force` got no cast. EA wants Spellcasting level 1 for the Good Luck Charm (`kSpellLevels`, shipped tuning), and a new
witch has no skill, which counts as -1 [verified, decompiled]. The step gives her that level, waits until both Sims are free, and tells EA's reason when an
order is refused. The cast stays autonomous: a player's cast is not touched by the switch. Not run since.
