# 12598. Insults a Good Sim would not say (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/KindInsult.cs`, check in `KindInsultChecks.cs`. No tuning file changes, no hook, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `kindinsult` | on | 120807 rules added (8 with every pack) |
| | | 120808 talks not found |
| | | 120809 errors |

## Cause

A talk's data can name traits that never do it (`ATR`) or never do it on their own (`ATRA`). All 1,001 talks were read **[measured]**. "Imply Mother is a Llama", "Imply Mother Was Poodle" (to werewolves), Insult, Mock, Slap and others close to Good Sims, and to Friendly ones on their own. Four relatives have no such rule:

| Talk | Offered |
|---|---|
| Imply Mother Was A Chupacabra | about vampires, to a vampire |
| Imply Mother Was A Glowbug | in an impolite or insulting talk, to a fairy |
| Threaten To Exploit Weakness | about vampires, to a vampire |
| Mean High Five | in an impolite or insulting talk, to anybody |

That EA forgot it is our reading; the two other "Mother" insults speak for it.

## Fix

At each world load Good and Friendly are added to the "not on their own" list of the four. EA closes such talks to Good Sims even when ordered; here the player's choices are left alone on purpose. Every other rule stays.

Read and left as they are: accusations (they are answers to what somebody did), Argue and Vent Anger, talks of animals, of roles (police, bouncer, lifeguard) and of robots, and kisses without a rule for Unflirty Sims (the base game's kisses have none either).
