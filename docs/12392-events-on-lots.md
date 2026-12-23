# 12392. Events on lots work for everybody: the gig's audience, two contests, the prom (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LotEvents2.cs`. The swaps always go in; the switches are read at each call. No tuning value changes. Code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gigcrowd` | on | 119351 / 119352 / 119353 | a played performer's gig calls in nobody on duty (EA bug fix) |
| `contestloser` | on | 119354 / 119355 / 119356 | who still eats at the buzzer gets what the other losers get (EA bug fix) |
| `applealone` | on | 119357 / 119358 / 119359 | the apple contest needs two Sims at its start (EA bug fix) |
| `promtownies` | on | 119360 / 119361 / 119362 | EA's prom events now and then for two townie teens (beyond an EA fault) |

119363-119390 are spare.

## gigcrowd

- Cause: two hours before a gig `Gig.PrepareVenueForShow` draws neighbours for the audience. Its test (`BringRandomSimTest`) asks for an NPC, no child, out of sight, not at a career job. EA's stage (`ShowStage`) also refuses pets, Sims with an active role, service Sims and Sims away on a Showtime tour. The visit ranks above the order that keeps a clerk, barista or bouncer at the post, so that Sim leaves it.
- Fix: the stage's refusals hold for the gig too. A refused Sim is not left greeted at the venue.
- The audience: EA draws at most 50 Sims. For each Sim we refuse one more place is drawn, in up to four more draws. OUR number. The last two of them also accept a Sim whose role has no post, such as a tourist. A Sim already called is not called twice. If a town has nobody else out of sight, the audience is smaller than before: nobody is made up.
- Work: EA's test already refuses Sims at a career job. School: neither EA's gig nor its stage asks, so a teen at school can still be called. Not changed.

## contestloser

- Cause: a loser whom EA lets eat until the end needs 60 minutes on his own clock (shipped `kContestLengthTime` 60). That clock starts at his first loop step after the start and moves once per step, so it holds only the time between his first and last step inside the same 60 minutes. The buzzer comes first. EA's reward code asks for the full time and skips him: no 5 tickets, no "took part" mark (each mark raises the chance to win, up to five).
- Computed with one step per Sim minute (shipped): 58 to 59 of 60 minutes. Only a buzzer that comes late by more than both gaps together could fill it. [inferred]
- How often: 1 in 3 losers without the Competitive Eater reward. Tickets only for played Sims at a festival, as EA has it; the mark for everybody.
- Fix: at the buzzer his clock is filled up, EA's own code does the rest.

## applealone

- Cause: `EatingContestStand.StartContest` calls the contest off with one Sim or none, `AppleBobbingContestTank.StartContest` doesn't ask. Both ask 5 minutes earlier. If the others are pulled away in those 5 minutes, the last one wins alone.
- Fix: EA's own check from the eating contest, EA's own reset. Rare.

## promtownies

- EA: every 30 Sim minutes a teen inside gets a prom event, but only a played one. Townie teens stand there all evening. That is EA's choice, so this is an extra.
- Change: after EA's step a townie teen draws too, with EA's weights: new romance, first kiss, fight, or nothing (EA's Denied and Various). What happens then is EA's own event code.
- New romance: EA's rules for both (no partner, no romance with anybody, no prom date) and EA's choice of the partner, from the townie teens there.
- First kiss: EA asks for a prom date. Ours: the one he is already together with counts, if both have nobody else and neither has had a first kiss.
- Fight: EA's event is a moodlet and names no opponent. Ours: both of two townies who dislike each other (below 0) get it. No relationship changes.
- Never: a played teen, anybody with a prom date, anybody romantic with somebody who is not there (so no played Sim's partner), crowns.
- OUR numbers: at most 3 events per prom, 60 Sim minutes apart. After a reload during a prom the count starts anew.
- The player sees what EA shows: a couple, their relationship, a moodlet. No message.
- Teens of a family you played before count as townies.

## With simler90's core mod

Of these classes it replaces only `PromSituation.HasNoDateOrDateIsNotPartner` (docs/data/mod-method-diff.csv; also three `ShowStage` methods not used here). It is asked through EA's weight for the first kiss, so its rule on long-distance partners holds. Nothing stands down.

**Saves.** New couples and first kisses stay in the save as EA's own. Nothing of ours is saved.

## Repros

- `gigcrowd-force`: EA's test is asked for a Sim on duty, a free neighbour (control) and a pet, then a real draw of eight for another community lot; those orders are taken back. Not shown: a real gig, an empty shop.
- `contestloser-force`: the order's step after the buzzer, with the longest time EA's clock can reach. Control: who was done before the buzzer is not counted again. Not shown: a whole contest, the tickets in the inventory. It checks the condition EA's ticket code asks for.
- `applealone-force`: the start with one Sim, and with two (control). Not shown: how the others are pulled away.
- `promtownies-force`: 120 proms at one moment with four made teens, one of them the steady partner of a teen who isn't there (control: stays untouched), no crown, never more than one event at a time. Not shown: a real prom evening, three events in one evening.

## Not built

- Service Sims in the SimFest audience: `ShowStage.BasicNPCTest` is worked on by #1751.
- An audience picked by taste or friendship.
