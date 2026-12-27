# 12567. Two moodlets get the code EA wrote for them (2026-12-27)

Status: proven in game 2026-12-27 (forced tests and a save test, Sunset Valley, one run each, simler90's core in the game). Source `mods/ts3fixes/src/BuffOwnCode.cs`, checks in `BuffOwnCodeChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`BuffManager.ParseBuffData`, `BuffDisgusted`, `BuffMyLove`, `SimUpdate`); the table was read from the installed `GameplayData.package`, which holds the only copy. simler90's core has both classes too. Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `slobnotdisgusted` | on | 120576 / 120577 / 120578 | slobs and toddlers do not get the Disgusted moodlet |
| `newlywedpining` | on | 120579 / 120580 / 120581 | a couple married less than three days reacts when they see each other |

## Cause

- `ParseBuffData` takes a moodlet's class from the column `CustomClassName`. The rows Disgusted and MyLove leave it empty, so both become a plain `Buff` and EA's classes for them are never used.
- `BuffDisgusted.ShouldAdd` refuses the moodlet for slobs and toddlers, and `OnAddition` gives neat Sims the topic "Disgusted By Mess" near spoiled food. Some places check for slobs themselves (spoiled food, smelly Sims and pets), others do not: vomit piles, dirty box stalls, stink juice, catching flies, coffee breath, the plague.
- `SimUpdate.CheckForLover` asks for a `BuffInstanceMyLove`. A plain instance never is one, so the pining reaction can not play.

## Fix

- The two entries of the moodlet table in memory are exchanged, at start and again after a world load. No EA method is replaced and nothing runs per Sim. An entry that already has a class of its own is left alone.
- A save holds only EA's own types. `BuffInstance.OnLoadFixup` takes the moodlet object from the table.
- The counters count exchanges, not Sims.

## Not covered

- 14 other moodlet classes are not named in the table either. They hold only tuning values or nothing at all, so nothing is lost.
- The reaction to a smell (`SmellsBad`) still plays for slobs at the places that do not check for them.
- A moodlet that is in the save already keeps its old kind until it ends.

## Test

- `slobnotdisgusted-force`: EA's `AddElement` gives a slob the moodlet of a vomit pile. Off: `verdict: BROKEN`. On: `verdict: FIXED`. Control: a Sim without the trait gets it in both arms.
- `newlywedpining-force`: a married couple of the town counts as just married for the length of one call of EA's `CheckForLover`. Off: `verdict: BROKEN`. On: `verdict: FIXED`. Control: married 10 days ago, no reaction in both arms.
- `newlywedpining-saveload`: both moodlets are given, saved, and loaded with the switches on and then off; each time they must be there and whole.
