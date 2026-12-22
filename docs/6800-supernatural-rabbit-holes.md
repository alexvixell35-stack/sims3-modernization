# 6800. Vault trivia, cancelled rabbit hole actions, Gypsy Caravan lines (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SnRabbitHoles.cs`, checks in `SnRabbitHolesChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes.
All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `vaulttriviarank` | `kVaultTriviaRank` | on | 57000 / 57001 / 57002 |
| `rhcancelpay` | `kRhCancelPay` | on | 57003 / 57004 / 57005 |
| `caravantns` | `kCaravanTns` | on | 57006 / 57007 / 57008 |

57009-57019 are spare.

## vaulttriviarank

The Vault of Antiquity keeps its trivia contestants in a list sorted by `Contestant.CompareTo`, lowest score first. The place is the
position in that list, so the worst score wins the prize and the trophy, and a well-read Sim with high Logic, Charisma and Writing
finishes last and hears nothing. `Arboretum` has the same class for its gardening competition and sorts highest first. The Vault's
class even has a `DescendingScoreComparer` that nothing calls.

Fix: the place is 1 + the number of higher scores. The list itself is left as EA keeps it, so a competition that runs in a save is
ranked correctly too.

Siblings: no other `ListSorted` user ranks anything.

## rhcancelpay

`TakeHistoryLesson` pays "unless `Actor.ExitReason == CancelExternal`". `CancelExternal` is a mask of ten reasons (0x209B30). A real
exit reason never equals the whole mask, so the payout always runs: enter, cancel at once, and get a history book, the Historian
moodlet and, for vampires, eight hours without thirst.

Fix: the wait runs first, through EA's own methods. If a reason in the mask ended it, the updates are closed as EA does and the
body that pays is not called. Otherwise EA's body runs. Its `BeginCommodityUpdates` and `StartStages` do nothing the second time and
its `DoLoop` ends at once on the exit reason that is still set, so a finished lesson pays exactly what it paid before. An action that
finished and was interrupted in the same moment still pays. Only an end reached during the action counts: a
`Finished` or `StageComplete` that was already set at its start does not hide a cancel.

Siblings, from a sweep of all `ExitReason ==` / `!=` uses: `StellarObservatory.RecalibrateDefenseGrid` (hands out the opportunity)
and `RaiseDefenseGrid` (Shielded moodlet, meteor shower off) have the same test and get the same fix. The other uses compare with
one reason or `None`.

A save made during such an action and loaded without this mod resets that Sim once, as with other hooks that wait.

## caravantns

- `HaveFortuneToldTNSAlarmCallback` rolls `TimeUntilTNS` (15-30 minutes) and then arms the alarm with `TimeUntilItem` (60-180). The
  donation and item callbacks beside it use their own times. Fix: EA's callback finds a time rolled from EA's own line interval in
  `TimeUntilItem`; the field gets its value back afterwards.
- The list of donation topics belongs to the caravan, not to the visit. Two player Sims inside share six topics, and an empty list
  makes `RemoveAt` throw in the alarm, so the prompts stop until the visit ends. Fix: an empty list is filled the way
  `InRabbitHole` fills it.

## Works with

- `alarmteardown2` hooks `HaveFortuneTold.Cleanup`; no shared method.
- The current simler90 core mod (242) leaves every hooked method as EA has it (bodies compared).
- Larger or streamed worlds: no world-size assumption.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`
(`ForceSnRabbitHolesHandlers.cs`). The buildings stand in no Baseline world, so EA's code runs on a building object made for the
test and never placed.

| Repro | What it does |
|---|---|
| `vaulttriviarank-force` | Two contestants with the scores 50 and 5; asks EA for the place of the first. |
| `rhcancelpay-force` | EA's history lesson for an NPC with a player cancel already set. |
| `caravantns-force` | EA's flavour line callback with the item time set to 1000 minutes. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes the changes back. The two
Defense Grid actions (same helper) and the topic list are not forced.

Repro built, not yet run in game.
