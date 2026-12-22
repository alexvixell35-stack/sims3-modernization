# 10203. Limits for socials, off by default (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SocialLimits.cs`, checks in `SocialLimitsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `parentfight` | off | 89090 / 89091 / 89092 | fights, bar brawls and slaps between parent and child are refused in both directions |
| `cancelnopay` | off | 89093 / 89094 / 89095 | a sale, a tune-up or a break-up the player cancels does not go through |

89096-89119 are spare.

## parentfight

- Cause: the four tests ask in one direction only: a parent cannot start a fight or a bar brawl with a child, a child cannot slap a parent, and the other way round both are allowed.
- When: A grown child can start a fight with a parent, and a parent can slap a child.
- Fix: when EA's test allows the social and one of the two is a parent or step-parent of the other, it is refused. What EA lets through before it asks about parents stays allowed for fights: the moodlet Fists of Fury and a riot. The menu then does not offer the social; nothing that is running is stopped.

## cancelnopay

- Cause: the step after a social runs as soon as one loop has been played, also when the player has cancelled.
- When: A cancelled tune-up or sale is paid, and a cancelled break-up is final.
- Fix: only when the player cancelled, on either of the two Sims, and only for Break Up, Divorce, Cancel Wedding, Ask to Break Up With, Tune Up, Pro Tune Up, Sell Album, Sell Remix Album and Sell Test Answers. For this one social the step after it is left out, together with the marks a break-up sets in the relationship, so a couple is never half apart. Liking, stances, props and clean-up are as today. A skill gain that a tune-up has started is ended. What the social did when it began stays, for example the Heart Broken moodlet of somebody who took it badly.

## Overlap

- `fix/talkorders1222` (docs/10000) hooks the step after a social for `hugkeepsgroup`, this branch the end of its loop. Both work in either order; no merge order is needed.
- `socialgainstop` (docs/10200, `fix/socialgains1222`) ends the gain of a tune-up that is broken off before its first loop, `cancelnopay` the one that is cancelled later. They do not get in each other's way.
- "Failed socials still send the social-done events" is part of the everyday-socials work (docs/10000 and up) and is not touched here.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- Three more tests ask in one direction only and were left alone, because the direction may be meant: beating up a Sim for information (a parent cannot do it to a child, the child can), and an Evil Sim scaring a toddler or stealing its candy by himself (a parent does not do it to the own toddler; a toddler can do nothing back).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
