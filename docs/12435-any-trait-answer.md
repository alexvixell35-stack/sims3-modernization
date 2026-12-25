# 12435: social rules that name several traits at once

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/AnyTraitAnswer.cs`. Both switches are ON. EA's files are untouched, nothing of ours is saved.

The answer to a social is picked from a list of rules, the heaviest first. A rule can name traits of the asked Sim, and `Conversation.IsSuitable` wants **all** of them. 51 rules name three to five. A Sim has at most five traits, so practically nobody ever gets these answers.

| Switch | EA | Now |
|---|---|---|
| `anytraitanswer` | "Accuse of Cheating", "Tell About Betrayers Other Relationship" and "Name Drink After" have seven rules with three to five traits each. | Any one of the traits is enough. |
| `reputationflirt` | The bonus of the Player and Don Juan reputations (strength `RomanceWithTraitSpecificSims`) is in 41 rules that ask for Hopeless Romantic, Flirty and Easily Impressed together. | Any one of the three is enough. |

## "Any of" is our reading

No text of EA says it. The reasons:

- The sets are alternatives of one kind: Mean Spirited, Rebellious, Evil, Hot-Headed against Over-Emotional, Hopeless Romantic, Coward, Neurotic, Shy. They stand as pairs of opposite rules in the same social.
- EA's general rule for insults gives the angry answer to Hot-Headed alone.
- For the reputation: 40 of the 41 rules have a twin for the Casanova reputation (strength `Romance`), with the same liking, mood and answer and a weight 0.1 lower. The twin asks nothing more of the other Sim, or one trait. The strength's name says "with trait-specific Sims".

## The rules

| Social | Traits | Answer | Instead of (one trait only) |
|---|---|---|---|
| Accuse of Cheating (mood -75 or worse) | Mean Spirited, Rebellious, Evil, Hot-Headed | Steamed | Insulting, at liking 20 and more |
| Accuse of Cheating (mood -75 or worse) | Over-Emotional, Hopeless Romantic, Coward, Neurotic, Shy | Insulting | Steamed, below liking 20 |
| Tell About Betrayers, liking up to 25 | Hot-Headed, Evil, Rebellious, Mean Spirited | Steamed | Neutral, at liking 16 to 25 |
| Tell About Betrayers, liking 26 and more | the same | Boring | Neutral |
| Tell About Betrayers, liking 16 and more | Over-Emotional, Coward, Shy, Neurotic, Hopeless Romantic | Neutral | nothing, or the mean answer when he has traits of both kinds |
| Name Drink After | Excitable, Party Animal, Daredevil, Easily Impressed | Friendly | the plain answer |
| Name Drink After | Hydrophobic, Mean Spirited, Evil | Boring | the plain answer |

- Weights stay EA's where EA wrote them by hand. In "Name Drink After" EA's code counts 8 per named trait (33 and 25). A copy with one trait gets what EA's formula gives for one: 9. So it beats the plain rules (up to 6.9), not the ones for a celebrity's refusal, a betrayal, repetition, an enemy or a conversation that has gone wrong.
- The mood limit of the accusation is EA's. It makes that change rare.
- Reputation: what the Casanova twin asks of the other Sim stays asked. Where the twin wants Hopeless Romantic, only Hopeless Romantic counts; for the kiss rule of "Make Out" Great Kisser stays, plus one of the three.

## Left as they are

- "Kiss", "Cinnamon Kiss" and "Electrified Kiss" have one rule each with Great Kisser and the three traits, but for the strength `Social`, which is not a reputation's (Friendly Sims, juice, performers have it).
- All rules with two traits: both may be meant.

## How

For each rule, copies with one trait each are put beside it in EA's loaded list, in the order of the weights. That happens at world load and when a switch changes; switched off, the copies are taken out. No hook. EA's display of the trait that decided an answer, and "learned a trait" for the player, work with the copies. A save only keeps a running social's rule by name, number and answer; EA reads back any rule with the same answer.

Played Sims and neighbours are treated the same: the rules are.

Other mods: a rule is only taken when it still names exactly these traits. If another mod's social data has changed or split it, nothing happens to it.

Counters: 120061-120063 `anytraitanswer`, 120064-120066 `reputationflirt` (rules found while off / rules split / errors). Expected: 7 rules (29 copies) and 41 rules (105 copies).

## Test

Queue `anytraitanswer-1225`: `anytraitanswer-answer`, `anytraitanswer-flirt`. SIMULATED: EA's choice of the answer is called for two townies whose traits, mood and liking exist only for the call.
