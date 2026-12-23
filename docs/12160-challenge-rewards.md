# 12160. Skill challenges whose promised benefit never arrives (2026-12-22)

Status: `muralmaster` proven in game 2026-12-23 (off 27 percent masterpieces with and without the challenge, on 41 percent with it, 4000 rolls each, errors 0). The results of the other switches are in the PR. Source `mods/ts3fixes/src/ChallengeRewards.cs`, checks in `ChallengeRewardsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Where the number of each benefit comes from: first a number in EA's own text, then a shipped number for this very benefit that no code reads, then EA's number for the same kind of benefit in the nearest sibling. A challenge with none of these is not built. All switches are on by default. For `muralmaster` EA gives no number: its text promises more masterpieces, and using Painting's bonus for murals is our own choice (on since 2026-12-23). EA's own counters decide whether a challenge is complete, so one that is complete in a save counts at once.

| Benefit | Number | Source |
|---|---|---|
| Precision Sprayer | 15 percent | EA's text: "all future Street Art projects will complete 15 percent faster" |
| Master Muralist | weight +25 for the masterpiece row | no number for it in text or tuning. OUR CHOICE: Painting's Proficient Painter bonus, shipped 35 against 10, read live. EA adds the Avant Garde bonus to the same row in the same way |
| Free Range Scientist | half the wait | EA's `kExperiencedExperimentalistCooldownScaler`, shipped 0.5, the only number for a shorter wait |
| Homing Whiskers | none needed | only the count changes; the limit stays EA's 20 |

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `sprayerfast` | on | 109900 / 109901 / 109902 | Precision Sprayer: street art takes 15 percent less time, and tags count as projects |
| `muralmaster` | on | 109903 / 109904 / 109905 | Master Muralist: a mural is a masterpiece more often |
| `freerangewait` | on | 109906 / 109907 / 109908 | Free Range Scientist: shorter wait before the next Correlate Scientific Data |
| `homingrarest` | on | 109909 / 109910 / 109911 | Homing Whiskers: the very rarest catches count as rare prey |

109912-109959 are spare.

## sprayerfast

- Cause: no code asks for the finished challenge, so street art takes as long as before. The count takes in murals only, while the text speaks of street art projects.
- When: A Sim completes Precision Sprayer and makes a mural or a tag. A Sim who mostly tags never completes it.
- Fix: after EA's `GetMuralData` the time is cut by 15 percent, for tags too. Murals and tags count together, for the benefit and in the test the journal and the notice ask. The number of murals shown in the journal stays EA's.

## muralmaster

- Cause: no code asks for the finished challenge, so the chance for a masterpiece stays that of the skill level.
- When: A Sim completes Master Muralist and makes murals.
- Fix: when EA's roll gave no masterpiece, a second roll turns it into one, with exactly the chance that comes out as if 25 had been added to the masterpiece's weight. For a wall mural at level 10 that is 25 of 95 (26 percent) before and 50 of 120 (42 percent) after. Quality, picture and time then come from EA's masterpiece row. Where EA's table gives no chance at all at a skill level (wall murals below level 9, ground murals below level 7), there is still none, and tags stay as they are. For the player only this chance gets bigger; nothing gets smaller.

## freerangewait

- Cause: the science facility asks for challenge number two of the list, Experienced Experimentalist, whose text promises a plaque and money. The text with the shorter wait belongs to number one.
- When: A Sim completes Free Range Scientist without having done the experiments for the other challenge and correlates data at the science facility.
- Fix: a Sim with Free Range Scientist complete gets EA's shorter wait too. Experienced Experimentalist keeps it, because the name and the comment of the number speak of that challenge. With both complete the wait is halved once, as before.

## homingrarest

- Cause: the count reads the catches filed as Rare only. The game files the rarest ones under a class of its own above that, so the best catch of all does not count.
- When: A cat catches one of the very rarest animals and the count in the journal stays where it was.
- Fix: catches filed as `ExtraordinarilyUnusual` count together with `Rare` ones. The same test also decides the shorter search, so the benefit follows.

## Overlap

- `streetartmasterboost` (in main) hooks the same `GetMuralData`; the two work on one another's result and the order does not matter.
- `lifeoppnotice` (#1176) hooks the methods that raise the science counter, not the test used here. `cooldownquit` resets the time of the last correlation; the wait is then over for both.
- simler90's core mod replaces none of the methods hooked here.

## Looked at and left alone

Challenges whose benefit no code gives either, and what is missing:

- Vine Vizard (own grapevines yield more): no number in text or tuning, and no challenge in Gardening gives a higher yield.
- Blog Baron (more donations from followers): no number for it. `kFollowerEffectDonations` has no reader, but it is about the number of followers, not about this challenge.
- Feline Fisher, Frequent Flyer, Professional Greeter, Matchmaker, Firefly Collector: not on this branch.
- `kChanceToProduceMasterPiece` of street art (0 to 22 by level) has no reader. It is the general chance by level, not the bonus of Master Muralist, so it is not used.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
