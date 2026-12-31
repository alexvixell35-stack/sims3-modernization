# 12619. Quarrels and groups (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2318a). Source `mods/ts3fixes/src/QuarrelGroup.cs`, checks in `QuarrelGroupChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / stranger / leader / errors) |
|---|---|---|
| `quarrelgroup` | on | 121000-121003 |

## What happens

`Conversation.RemoveSim(sim)` runs when a Sim leaves a talk. For every Sim who stays, it looks at the mood between the two. If that is creepy, insulting, awkward or steamed (`GroupingSituation.kShortTermCommoditiesToExit`), the Sim who stays is taken out of the own group with the reason `MemberConflict`.

It does not ask whether the Sim who left is in that group, and not whether the one who stays leads it. When the leader is taken out, `RemoveAndReplaceLeader` picks another Sim of the same household, or ends the group when there is none.

`GroupingSituation.ValidateGroupCallback`, which looks for the same moods every 15 minutes, compares only members of one group and never takes the leader out for a quarrel.

## The fix

The same rule after a talk:

| The Sim who stays in the talk | Before | Now |
|---|---|---|
| is not in a group with the other one | leaves the own group | stays |
| leads the group both are in | is taken out, the group may end | stays, the other one leaves |
| is a plain member, so is the other one | leaves | leaves, unchanged |

All other ways to leave a group are untouched.

## Result (2026-12-31, run solo-2318a)

Sunset Valley, simler90's core in the game, switch off then on in one load, errors 0.

| A talk ends in a bad mood | Off | On |
|---|---|---|
| Leader of a group and a stranger | the leader is out of the group | the leader stays |
| Leader and a member | the leader is out | only the member leaves |
| Two plain members | one leaves | one leaves |

Real: EA's groups and the end of a talk. Simulated: the groups and the bad mood are set by the test.
