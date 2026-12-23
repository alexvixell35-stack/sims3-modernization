# 12245. Moodlets that EA gives or takes away in one place and not in another (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Moodlets2.cs`, checks in `Moodlets2Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Whose code runs.** simler90's core changes none of the hooked methods and neither of the two bed classes (docs/data/mod-method-diff.csv), so players of that core have both faults too.

**Where EA's own answer comes from:**

- The day spa (`DaySpa`, `OnMassageComplete`) removes Sore, Overworked and Backache with no question. The massage table asks for Sore first.
- `AmusedWithTimeout` is in the shipped buff table with the name, the text and the +25 of Amused, and lasts 240 minutes. EA gives it after horse ball, after splashing in the water trough and after two kinds of play between horses. `Amused` has no time limit there: it is the moodlet of the Fun bar.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `massagebackache` | on | 115050 / 115051 / 115052 | a Deep Tissue or Swedish massage on the massage table also cures Backache and Overworked when the Sim is not Sore |
| `vibrateamused` | on | 115053 / 115054 / 115055 | a Childish or Insane Sim keeps the Amused moodlet of the vibrating bed for EA's time |

115056-115079 are spare.

## massagebackache

- Cause: the massage table removes Sore, Overworked and Backache only when the Sim is Sore. A Sim with Backache or Overworked alone pays, gets the massage, and keeps the moodlet. The massage of the day spa removes all three without that question.
- When: A Deep Tissue or Swedish massage on the massage table (Store) for a Sim who has Backache (pregnancy, the college of science) or Overworked and is not Sore.
- Fix: when a Deep Tissue or Swedish massage has run its full time and nobody stopped it, Overworked and Backache are removed also when the Sim is not Sore. With Sore, EA's own code does it as before. A cancelled or failed massage and the other kinds (Hot Stone, Acupuncture, Romantic) cure nothing, as today.

## vibrateamused

- Cause: the vibrating bed gives the Amused moodlet that belongs to the Fun bar. It has no time limit, and the Fun bar takes it away at its next update when Fun is not between 10 and 49. Between 10 and 49 the Sim has it already. So the reward is never felt. EA has a second Amused with the same name, text and +25 that lasts 240 minutes, and uses it for other moments of fun.
- When: A Childish or Insane Sim turns the vibration of the heart-shaped bed off, alone or while cuddling, and gets the good outcome.
- Fix: the bed gives `AmusedWithTimeout` in place of `Amused`, with the same origin. When the Sim already has the Amused of the Fun bar, both show: EA's six places that give the timed one never look for the other, so we don't either. Nauseous and Excited from the same bed have a time limit already and stay as they are.

## Overlap

- #1916 (`storebuffload`) starts the alarms of Store moodlets again after a load, among them those that a massage gives. `massagebackache` only removes Backache and Overworked and touches none of those moodlets or alarms, so the two work side by side in any order. The only shared lines are the usual lists (switches, counters, registry).
- The writer memo hooks another overload of `BuffManager.AddBuff`, the one that ours calls. Both stay.

## Looked at and left alone

- **Power Study from a magic jelly bean** is gone within about two minutes, because the lot check takes it away outside a library. Left alone: EA has no duration for it. The shipped row has no time limit, and the library gives it without one, again and again while the Sim is there. A number would be ours.
- **"Point and laugh" at a Sim who wets himself**: left alone. EA ships the settings of a broadcaster (radius 10) and nothing else: no code creates it, and there is no reaction method for it to call. What onlookers do today comes from another call in the same action (`CriticalOneShotReaction`), for which EA wrote the code.
- **Traps**: a whoopee cushion on a chair and the fairy traps on the mailbox, the bin, the computer and the portal also give the untimed Amused to Sims who like pranks. That is the fault of `vibrateamused` in other places (found by reading, not built here).
- **The Massage social interaction** raises Fun while it is low and counts for wishes, and removes none of the three moodlets. EA never does it there, so it stays.
- A massage given by an autonomous Sim far off the screen can end by EA's shortcut for such Sims before its time is over. That one still does not cure without Sore.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

What the repros do not cover:

- `massagebackache`: the last step of the loop is called directly. No massage table is used, no Sim lies down, and the case with Sore is left to EA's code and not run.
- `vibrateamused`: EA's line that gives the moodlet is called directly. The bed, its chances and the wait of 240 minutes are not run.
