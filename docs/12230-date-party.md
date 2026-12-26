# 12230. Dates and parties that end in the middle (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/DateParty.cs`, checks in `DatePartyChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Read from the shipped packages (GameplayData.package), not from code defaults.** Awesome Party: +20 mood, 180 minutes. Life of the Party: +15, 180 minutes, after cheers to 3 different Sims. Great Date +15 and Bad Date -5, 180 minutes each. A date has to last 3 hours to be good. Liking +15 for a good and -15 for a bad date. A good date needs a mood of 40 or more. The switches read these values through EA's own methods; there is no number of our own.

**Do buildings end a date at all?** Where a couple can go in together, no. Restaurants, drinks, shows, the stadium, the holo theatre, tours and WooHoo in a building carry EA's marker for groups, and the date goes on inside. Only things that a Sim does there alone (work, a treatment, a class, a restaurant review) end it, and the game asks the player first. So nothing is changed there: the date still ends, and `dateownleave` gives the good result.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `partybuffstay` | on | 114550 / 114551 / 114552 | Awesome Party and Life of the Party run out after NPC parties and after parties that are cut off |
| `dateownleave` | on | 114553 / 114554 / 114555 | a good date gives its result when the own Sim falls asleep or goes where the group can not come |
| `datehalfresult` | on | 114556 / 114557 / 114558 | the Bad Date moodlet goes with the lost liking |
| `dateageup` | on | 114559 / 114560 / 114561 | a date ends without result as soon as the two no longer fit by age |
| `partyswitchlot` | on | 114562 / 114563 / 114564 | a party of a family that is not played goes on without its notices |

114565-114599 are spare.

## partybuffstay

- Cause: a cheer gives Awesome Party (+20 mood), and after three different Sims Life of the Party (+15), with a stopped timer. Only the normal end of a party of the played family starts it. NPC parties have no such line at all, and a party that is cut off skips it, so the moodlet stays for good and that Sim can not be cheered again.
- When: A Party Animal cheers the host of an NPC party or is cheered there; or the family is switched, moves out, or the host is gone during a party of its own.
- Fix: when a party is over for any reason, both timers start for its hosts, its guests and those who left, and their cheers are forgotten. These are EA's own lines for a normal end, at the place every party passes. At an NPC party they also run when a guest goes home, as at a party of the played family. From then on the moodlet lasts EA's 180 minutes. One game minute after a load, a moodlet of the two whose timer stands still is removed from a Sim who is at no party. While a party is on, it is left alone.

## dateownleave

- Cause: the own Sim leaves the group with the reason "wanted by the player", which EA does not score, and the partner who is left over is removed with the reason "clean-up", which is not scored either. The date just disappears.
- When: Your Sim falls asleep before the date does, or you agree to leave the date for a building, a restaurant review or a lot that he visits alone.
- Fix: before the own Sim is gone, EA's own methods work out what the date is worth for the partner. If that is a good date, the partner is scored exactly as "End Date" scores him: notice, Great Date moodlet, liking, and the wish for a good date. A neutral or bad date, one of less than three hours, and a date with a third Sim along end silently, as today. "Quit Group", punishment, going home from a trip and the other ways out are not changed. Falling asleep and the four places where the game asks "leave the group?" are covered; two of these are visits to a lot alone.

## datehalfresult

- Cause: the scoring returns for a played Sim right after the liking is changed, before the notice and the moodlet. That return is meant for the part that sends an NPC home.
- When: The date insults your Sim, or kisses somebody else before his eyes, so that your Sim is the one who is taken out.
- Fix: when EA has scored the own Sim as unhappy, EA's own next line is run for him too: the notice and the Bad Date moodlet. What the other Sim does, going home or staying, is not touched. A date between two played Sims belongs to `dateresult` and is left out here.

## dateageup

- Cause: the rule that both must be teens, or both young adults or older, is asked only when the date begins.
- When: Two teens are on a date and one of them has the birthday.
- Fix: at EA's report of an age-up the age half of EA's own rule is asked again. If the two no longer fit, the whole group ends the silent way: no notice, no moodlet, no liking. An elder with a young adult still fits. Dates that no longer fit in a save are found one minute after the load.

## partyswitchlot

- Cause: the notices for the preparation, the beginning and the end of a party are shown without asking whether its family is still played. At home the party is cancelled at a switch, on a rented or public lot it is not.
- When: You plan or give a party at a venue and switch to another family before it is over.
- Fix: while the preparation, the beginning or the end of a party is told and the host's family is not the played one, notices with EA's party picture are not shown. The party itself, its moodlets and its result go on. Other notices that come up at the same moment are shown.

## Overlap

- `familygroup` (#1893) hooks `StartGroupingSitatuationWithFollowers` and `ValidateGroupCallback`, `carseats` (#1762) hooks vehicles and `GoHereWithSituation`, `dating` (#1126) and the release hook `StartGroupingSituation`, `ScoreDateParticipant` and `AddParticpant`. None of them is hooked here. `dateageup` listens for the age-up instead of the 15-minute check for that reason.
- `dateownleave` calls `ScoreDateParticipant`, so `dateresult` works on it as on "End Date". `datehalfresult` and `dateresult` share no case.
- `hostleftscore` (#1298) scores guests who are left when all hosts leave. It starts their timers too; the second start then finds nothing to do.
- simler90's core changes `HouseParty.OnStartedPartyFinishes`. That body is called as it is; only notices are held back during it. It changes no other method hooked here.

## Looked at and left alone

- A Sim who cheers at one party while still a guest of another: the first party that ends starts the timer.
- The text on the own Sim's leaving in a plain group after a quarrel comes from himself; not a date, not part of this.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
