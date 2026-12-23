# 12245. Moodlets that EA gives or takes away in one place and not in another (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Moodlets2.cs`, checks in `Moodlets2Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Whose code runs.** simler90's core changes none of the hooked methods, neither of the two bed classes and none of the trap methods (docs/data/mod-method-diff.csv), so players of that core have all three faults too.

**Where EA's own answer comes from:**

- The day spa (`DaySpa`, `OnMassageComplete`) removes Sore, Overworked and Backache with no question. The massage table asks for Sore first.
- `AmusedWithTimeout` is in the shipped buff table with the name, the text and the +25 of Amused, and lasts 240 minutes. EA gives it after horse ball, after splashing in the water trough and after two kinds of play between horses. `Amused` has no time limit there: it is the moodlet of the Fun bar.

**Every place that gives the untimed `Amused`** (script over the decompiled code and all shipped tuning; only the Fun bar's own row is left out below):

| Place | For | Origin | Handled by |
|---|---|---|---|
| dining chair, bar stool: whoopee cushion | victim | `FromPrankWhoopeeCushion` | `prankamused` |
| sofa: whoopee cushion, or a fairy's trap | victim | `FromPrankWhoopeeCushion`, `FromFairy` | `prankamused` |
| computer | victim | `FromPrankComputer` | `prankamused` |
| mailbox, outside bin, ancient portal: fairy trap | victim | `FromFairy` | `prankamused` |
| bartender, mixology advice (tuning) | the Sim who asks | `FromBartenderMixologyAdvice` | `prankamused` |
| vibrating bed, two actions | the Sim who turns it off | `FromVibratingBed` | `vibrateamused` |

The timed one clearly fits all of them: each is over at once, and the other moodlet of the same place has a time limit (Scared and Embarrassed 180 minutes, Disappointed 1440).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `massagebackache` | on | 115050 / 115051 / 115052 | a Deep Tissue or Swedish massage on the massage table also cures Backache and Overworked when the Sim is not Sore |
| `vibrateamused` | on | 115053 / 115054 / 115055 | a Childish or Insane Sim keeps the Amused moodlet of the vibrating bed for EA's time |
| `prankamused` | on | 115056 / 115057 / 115058 | a trap or a bartender's mixology advice gives Amused for EA's time |

115059-115079 are spare.

## massagebackache

- Cause: the massage table removes Sore, Overworked and Backache only when the Sim is Sore. A Sim with Backache or Overworked alone pays, gets the massage, and keeps the moodlet. The massage of the day spa removes all three without that question.
- When: A Deep Tissue or Swedish massage on the massage table (Store) for a Sim who has Backache (pregnancy, the college of science) or Overworked and is not Sore.
- Fix: when a Deep Tissue or Swedish massage has run its full time and nobody stopped it, Overworked and Backache are removed also when the Sim is not Sore. With Sore, EA's own code does it as before. A cancelled or failed massage and the other kinds (Hot Stone, Acupuncture, Romantic) cure nothing, as today.

## vibrateamused

- Cause: the vibrating bed gives the Amused moodlet that belongs to the Fun bar. It has no time limit, and the Fun bar takes it away at its next update when Fun is not between 10 and 49. Between 10 and 49 the Sim has it already. So the reward is never felt. EA has a second Amused with the same name, text and +25 that lasts 240 minutes, and uses it for other moments of fun.
- When: A Childish or Insane Sim turns the vibration of the heart-shaped bed off, alone or while cuddling, and gets the good outcome.
- Fix: the bed gives `AmusedWithTimeout` in place of `Amused`, with the same origin. When the Sim already has the Amused of the Fun bar, both show: EA's six places that give the timed one never look for the other, so we don't either. Nauseous and Excited from the same bed have a time limit already and stay as they are.

## prankamused

- Cause: a booby trap and a fairy trap give a Sim who likes pranks the untimed Amused of the Fun bar, and so does a bartender's mixology advice. It is the fault of `vibrateamused` in other places: gone at the next Fun update when Fun is not between 10 and 49, and already there when it is.
- When: A Sim whose trait fits (Good Sense of Humor, Friendly, for some objects Insane) sets off a trap, or a Sim asks the bartender for mixology advice and gets the good one of its two moodlets.
- Fix: these places give `AmusedWithTimeout` (EA's 240 minutes) with the same origin. Who gets it stays as EA has it: the victim. The prankster's own moodlets, and Scared or Embarrassed for Sims who don't like pranks, are not touched. EA lets a Plumbot with the right chip have Amused, but no Plumbot has the timed one. When the timed one is refused, EA's own stays (now also for the vibrating bed).
- The talk with the bartender looks its moodlet up by name after giving it, to see whether liking goes up or down. It would find nothing after the exchange, so the hook tells it that nothing was added; EA's code then counts the talk as a good one (+3), as it does with Amused.
- One hook serves both switches; it is installed when one of them is on at load.

## Overlap

- #1916 (`storebuffload`) starts the alarms of Store moodlets again after a load, among them those that a massage gives. `massagebackache` only removes Backache and Overworked and touches none of those moodlets or alarms, so the two work side by side in any order. The only shared lines are the usual lists (switches, counters, registry).
- #1218 (`boobytrapsnitch`) changes who is punished for a trap, not the moodlets. No shared method.
- The writer memo hooks another overload of `BuffManager.AddBuff`, the one that ours calls. Both stay.

## Looked at and left alone

- **Power Study from a magic jelly bean** is gone within about two minutes, because the lot check takes it away outside a library. Left alone: EA has no duration for it. The shipped row has no time limit, and the library gives it without one, again and again while the Sim is there. A number would be ours.
- **"Point and laugh" at a Sim who wets himself**: left alone. EA ships the settings of a broadcaster (radius 10) and nothing else: no code creates it, and there is no reaction method for it to call. What onlookers do today comes from another call in the same action (`CriticalOneShotReaction`), for which EA wrote the code.
- **The Massage social interaction** raises Fun while it is low and counts for wishes, and removes none of the three moodlets. EA never does it there, so it stays.
- A massage given by an autonomous Sim far off the screen can end by EA's shortcut for such Sims before its time is over. That one still does not cure without Sore.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

What the repros do not cover:

- `massagebackache`: the last step of the loop is called directly. The order is made by hand; its two fields for the acting Sim are set as EA sets them (an earlier version of the test left one empty, so the fix saw nobody and did nothing). No massage table is used, no Sim lies down, and the case with Sore is left to EA's code and not run.
- `vibrateamused`: EA's line that gives the moodlet is called directly. The bed, its chances and the wait of 240 minutes are not run.
- `prankamused`: the trap code of a chair, a sofa and a computer runs as EA wrote it, on objects that are not armed. For the fairy trap and the bartender only EA's line that gives the moodlet is called. No Sim sits down, no bartender talks, the liking is not read, no Plumbot is used, and the 240 minutes are not run. A world without one of the three objects reports "none here" for it.
