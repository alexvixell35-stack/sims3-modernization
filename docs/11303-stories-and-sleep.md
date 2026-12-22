# 11303. Stories, sleeping bags and the seesaw (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StoryAndSleep.cs`, checks in `StoryAndSleepChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cribstorytest` | on | 100050 / 100051 / 100052 | a tired toddler who is in his crib already can be read to |
| `ghoststorylights` | on | 100053 / 100054 / 100055 | after a ghost story the lamps are as before it: on, and automatic again |
| `bagowner` | on | 100056 / 100057 / 100058 | a sleeping bag still has its owner after a load |
| `seesawcallover` | on | 100059 / 100060 / 100061 | "Call over" given a moment too late no longer leaves a child standing at the seesaw for ever |

100062-100069 are spare.

## cribstorytest

- Cause: for a toddler who lies in this crib the test asks "may he sleep now?" and answers the opposite. Tired toddlers are refused; those who are too hungry to fall asleep pass.
- When: Put the tired toddler to bed first, then look for "Read to sleep": it is missing. For a very hungry one it is there: the parent reads for an hour (`kMaximumMinutesToReadBeforeGivingUp`), the toddler cannot sleep, and the parent gives up annoyed. A second, empty crib in the house hides the fault.
- Fix: for a toddler who lies in this very crib the answer is turned round: he can be read to when EA's own "may sleep now" test passes. All other cases (another crib, a bed, moodlets, books) are EA's. A very hungry toddler is no longer offered; he could not fall asleep.

## ghoststorylights

- Cause: for the story the lamps of the room are turned off by hand. At the end the old "by hand" mark is given to a method that can set the mark but never clears it. When the teller is reset or deleted in the middle, nothing turns the lamps on at all.
- When: After every ghost story the lamps of that room no longer follow the daylight or the people in the room; after a broken-off one the room also stays dark. The player has to set each lamp to automatic again.
- Fix: the state of each lamp (on or off, automatic or by hand) is noted when the story turns it off. After the normal end the "by hand" mark is put back to what it was. If the story breaks off, the lamps are turned on again as well. A lamp the player had set by hand stays by hand.

## bagowner

- Cause: at every load an owner is dropped when one of two records about him is missing. The second record exists only for Sims who have travelled or moved away, so nearly everybody loses his bag. "Both missing" was meant.
- When: After a load a Sim no longer prefers his own bag (shipped `kSleepMultiplerForOwnedSleepingBag` 1.5). At a slumber party the game does not find the bag a guest has, makes a new one and puts it into his pocket: one more bag per guest, party and load.
- Fix: an owner EA drops at a load is put back when at least one of the two records about him exists and the bag still exists. Owners who are really gone stay dropped.

## seesawcallover

- Cause: the child who sits down second waits until no "call over" order is open. Only the child who sat alone reads such an order, and he has stopped waiting by then.
- When: A child is about to join another one on the seesaw, and in that minute the player has a third one called over. The second child stands at the seesaw and cannot be cancelled, only reset.
- Fix: when the child who is called upon has already started to teeter with another one, the order is cleared at once, because nobody will read it any more. The third child does not come in EA's game either: the seesaw is taken. An order given in time works as before.

## Overlap

- simler90's core mod: docs/data/mod-method-diff.csv lists none of the methods swapped here.
- The seesaw was not touched by any switch before. `letthemsleep` and `cribchoice` (#1809 and later) deal with who goes to which crib, not with the story.

## Looked at and left alone

- **Fun of a childish adult with a toddler book** was said to jump. It does not: the loop calls the method at most once per game minute (shipped `kWaitForExitReasonDefaultTime` 1), so "gain per minute, once a minute" is right.
- `ShowStage` has the same fault as the ghost story: before a show all lamps of the venue are turned off by hand, afterwards they are turned on but stay "by hand" (`ShowStage.cs`, both kinds of show). Not fixed here, a follow-up.
- `SleepingBag.Sleep` turns the lights off without a clean-up after a reset, but in automatic mode, so the next change of light heals it.
- Sleeping bags: the backache of adults and elders but not of young adults looks intended and stays.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
