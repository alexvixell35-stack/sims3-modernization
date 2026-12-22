# 4105: toddler carer choice and bot caregivers (selfpickupcarrier, botcaregiver)

Status: built from code 2026-12-22, **not yet run in game**.

- Switches `selfpickupcarrier` and `botcaregiver` (tunings `kSelfPickupCarrier`, `kBotCaregiver`), both **default ON**.
- Counters 38250-38254 (block 38250-38259, `kCounterSlots` 38260).
- Forced repro `toddlercarer-force`, queue `tools/harness/queues/force-toddlercarer-1222.json`.

## 1. EA code [verified, decompiled]

**GetSelfPickedUp.Run** runs when a baby or toddler's interaction needs a carrier. It scores every teen-or-older Sim on the lot:

| Condition | Score |
|---|---|
| same household | -10 |
| child-care service | -10 |
| Bonehilda | -10 |
| liking | minus the liking value |
| distance | plus the distance |

The scores go into a `SortedList<int, Sim>` with `sortedList[score] = sim`. Candidates with the same integer score overwrite each other, so a tied Sim, often the idle one, is lost.

EA's bot rule says an EP11 bot without the `RoboNannyChip` trait may not pick up a child (`PickUpChild.CanPickUpBabyOrToddler`). This rule runs only when the push carried carrier parameters. Without them, an unchipped bot can become the carrier.

**CaregiverRoutingMonitor.CountBabiesToddlersAndCaregivers** has two branches:

- The distance branch (an NPC household, or the household away from home) puts every teen-or-older household Sim into the caregiver list.
- The lot branch skips an EP11 bot without the nanny chip (`TraitChipManager.HasElement(10)`).

So in the distance branch, an unchipped bot near a toddler counts as its caregiver.

## 2. Fix

- `selfpickupcarrier`:
  - The scores are EA's, kept in a stable list in EA's `GetSims` order, so ties stay.
  - EA's bot rule always applies.
  - EA's preference comes first (the first idle Sim), then one added tier (a Sim not already carrying a child), then EA's first candidate.
  - When the pick equals EA's pick, EA's `Run` runs unchanged. Otherwise EA's tail runs with our carrier: proxy push, carrier interaction, exit reason, commodity updates.
  - If only unchipped bots are on the lot, the Run returns false, as EA does when it finds no carrier.
- `botcaregiver`: when the distance branch applies and the household has an unchipped teen-or-older bot, EA's distance branch runs without those bots and is otherwise the same code. Every other case runs EA's method.

These fixes make no save change, do no teleport, and override no player order (the push is EA's own). They apply to every Sim (docs/1024). The hooks go in only when the switch is on at load. With a runtime switch off, the fix counts would (38251, 38253) and keeps EA's result.

## 3. Forced repro

`toddlercarer-force` calls EA's static count on a household that has a baby or toddler and an unchipped teen-or-older EP11 bot.

- Off: the bot is counted (would 38253), so the verdict is BROKEN.
- On: the bot is left out (fixed 38252), so the verdict is FIXED.

The save needs Into the Future content with such a bot. Without one, the line reads "no bot household", the verdict is NOBUG, and the job fails visibly rather than passing.

The self-pickup carrier is reported as a read-only census (EA's pick vs the fixed pick on the kid's lot). Its decision rows (tie, bot, carrying tier) are in `ToddlerCarerCheck run`. A live arm with a forced tie or a bot on the lot is the next step.

## 4. Not fixed (report only)

- Installing the nanny chip later (`TraitChip`) has no path that re-adds the bot's motives. Report only.
- B5 `ToddlerWander` is report-only, as briefed.

## 5. Beside a gameplay core mod

A widely used gameplay core mod (simler90's Gameplay Core Mod) replaces `CountBabiesToddlersAndCaregivers`: in the distance branch a carer anywhere on the toddler's lot counts as near. The first version of `botcaregiver` measured EA's distance only, so in a household with an unchipped Plumbot a toddler at the other end of a park counted as alone again. Since 2026-12-22 the fix asks the mod's own test when the mod's body is installed (`BodyOwner.cs`, docs/11900). It calls that test, nothing is copied. When the test is not there, or the body is neither EA's nor the mod's, this half is not installed and the log says so. `GetSelfPickedUp.Run` is not changed by the mod.
