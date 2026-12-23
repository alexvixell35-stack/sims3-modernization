# 12394. Couples of the town flirt when they are out together (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TownCouple.cs`. One swap always goes in; the switch is read at each call. No tuning value changes. All code claims are [verified, decompiled], numbers are from the shipped tuning, unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `towncouple` | on (EA stops halfway) | 119421 / 119422 / 119423 | two partners nobody plays, out as a group of two, get EA's date factor on romantic actions |

119424-119450 are spare.

## Cause

`Autonomy.CalculateScoreForSocial` multiplies romantic actions by `GroupingSituation.kDateRomanticSocialMultiplier` (2) when the two are on a date. Two NPCs are on one only if they are already in a romantic mood when they set out: `VisitCommunityLot.Run` always starts a plain group (`askedForADate: false`), and `ContinueRomanticSTC`, which turns a group into a date after a romantic action, returns at once for two NPCs.

## Fix

The installed `CalculateScoreForSocial` runs first. Its answer is multiplied by EA's factor when the action is romantic and the two are partners, are a group of exactly two that is no date yet, have the age and feelings EA's `CanGoOnDate` asks for, and neither belongs to the played household. In EA's method everything after the date factor is a multiplication, so the result is the number EA gives on a date.

`CanGoOnDate` itself isn't called: it rolls dice for Irresistible Sims, and this is asked for every romantic action looked at.

## Why no real date

- `ScoreDateParticipant`, which ends a date with a result and a liking change, returns at once for a leader nobody plays. A date would not hurt townies by itself.
- `StartGroupingSituation` asks `ConfirmRemovingRomanticGrouping` when a Sim on a date takes a third one along. That opens a yes / no window for the player, for two NPCs too. A group has no time limit, so the couple's next trip with a child would do it.
- `SocialTest` refuses the player's wish to join a couple on a date.
- When the player takes over the household, the date is his: leaving within 3 hours lowers a neutral result to an unhappy one.

A date also keeps a Sim in the group down to mood -40 instead of -20. That part isn't given.

## Not built: groups that stay together (`groupnear`)

The idea was to give EA's +7 for fun and social actions in a group (`kScoringMulitplierForGroup`) only near another member, because nothing seemed to ask for nearness. That is wrong. For a Sim in a group, `CalculateScoreForObjectInteraction` passes the group's leader to `Tradeoff.GetScore`, and the walking time in the score is counted from him: 1 / (1 + distance / 150 m) for an action with time 1. 1,292 of the 1,293 fun or social actions in the interaction tuning count the walk, 1,281 of them with time 1. So a thing 10 m from the leader keeps 94 % of its score, one 60 m away 71 %, one 150 m away 50 %.

A stronger pull would need a distance of our own. The +7 is also one summand in the middle of a product inside the method, so it can't be taken off the answer. Leaving the group out for far things would drop EA's distance to the leader too, and would write a field of the scoring for every object of a Sim in a group.

## The visit shortcut

That unseen townies set out without their family was a fault of ours (`visit`, `visitonlot`). It is repaired in #1931 (docs/12238), not here. Until that is merged, couples go out together only on trips EA makes itself, so this switch acts less often. Both work in any merge order: no shared method.

## Repro

`towncouple-force` (queue `lotgroups-1223`): two partners of the town are made a group as EA's visit does it. The score of one romantic action is read as plain group and with the group marked as a date for that one call. Off: the date score is twice the plain one. On: they are equal. Controls: a friendly action (equal in both arms), and the same Sim in a group with somebody who isn't the partner (twice in both arms). The groups end in the same call. EA's join sets the fun and social needs of the Sims it takes; that stays.

Not shown: how many more romantic actions a couple does on a lot, and how often couples are out as two.

## Cost

Per social action looked at: one comparison of the partner. For a couple: a look-up of the action, the group and the relationship. Not measured. The background scoring doesn't calculate social scores (not in its method list).

## With simler90's core

He replaces the method; his body holds the same date factor and only multiplications after it. He lowers romantic actions of committed Sims towards others. The factor here comes on top of his answer. No difference in behaviour is expected.
