# 10002. What Sims remember of a talk and show after it (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TalkMemory.cs`, checks in `TalkMemoryChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `traitlearned` | on | 87120 / 87121 / 87122 | a trait that shows in an insult or a boast is noted for the Sim who has it, not for the other one |
| `orderedmoodends` | on | 87123 / 87124 / 87125 | what the player ordered in a talk is forgotten when the talk ends, whoever leaves first |
| `wornjokes` | on | 87126 / 87127 / 87128 | a joke or compliment that has worn out is no longer picked like a new one |
| `friendicon` | on | 87129 / 87130 / 87131 | the icon for a new relationship shows after the social that made it |
| `daylecture` | on | 87132 / 87133 / 87134 | a lecture in the daytime gives no "Caught After Curfew" moodlet |
| `badtalkreact` | on | 87135 / 87136 / 87137 | a bad talk ends with the reaction EA gave to hot-headed, unlucky, neurotic and vain Sims |
| `childleavestalk` | on | 87138 / 87139 / 87140 | a Family-Oriented parent gets the good of a talk with a child, also when the child leaves first |

87141-87179 are spare.

## traitlearned

- Cause: after a social that gives away a trait of the actor (80 of 105 such results are insults), the other Sim should learn it about him. EA fetches the right page, throws it away and writes on the page about the other Sim (`Relationship.ConsiderLearningAboutTargetSim`).
- When: The active Sim is Mean-Spirited and insults a friend. From then on the relationship panel lists the friend as Mean-Spirited, and wishes that count known traits count it, too.
- Fix: when EA writes "A learns this trait of B" on the page about A, it goes on the page about B instead. Everything else is EA's method: the moment when two Sims find out that they share a trait, the count of learned traits, the message. Wrong entries that are in a save already stay: they cannot be told apart from traits that were true once and changed since.

## orderedmoodends

- Cause: an order in a talk also sets the mood for the rest of it. EA clears that for the Sim who leaves; the one who stays keeps it, and it is saved (`Conversation.RemoveSim`).
- When: The player orders one insult or one flirt, and the visitor walks off. Days later the two meet, and the Sim insults or flirts with him out of the blue.
- Fix: when a talk of two ends, the Sim who stays forgets the ordered mood the same way as the one who leaves. A mood kept from an earlier day goes at the end of the next talk. Orders in the queue are not touched, and each new order sets its mood again.

## wornjokes

- Cause: after two times in a talk a social turns boring or creepy, but the choice of the next social gives it the score of a new one (`SocialComponent.SocialScore`).
- When: Two Sims talk by themselves, one tells the same joke again and again, and a good talk turns boring.
- Fix: when the chances for a social are used up, EA's own rules say what it brings to this Sim now (boring, creepy, or as good as ever for Charismatic and Never Dull Sims, children, and listeners with a good sense of humor). The score is then EA's table value for that result: 0.1 instead of 0.6 for a joke in a friendly mood. No number is made up. Insane Sims do not mind, as before, and orders of the player are free.

## friendicon

- Cause: EA compares the relationship before and after the social to show a smiley, a heart or an enemy sign, but reads "after" before the social has had its effect (`SocialInteractionA.Run`).
- When: Two Sims become friends, a couple or enemies through a talk, and only the usual plus or minus shows.
- Fix: the relationship is read again after the effects of the social, and when it has changed EA's own effect for the new state plays for both, by EA's rule: a good social shows only good states, a bad one only bad ones. The usual plus or minus has played just before. All effects named in EA's table are in the game's effect files.

## daylecture

- Cause: the moodlet is given when it is NOT curfew time (`SocialCallback.OnTeenLectured`); at night the police gives it already, and by day the police leaves it out on purpose for pranks.
- When: The police brings a teen home at noon for a prank and lectures him, or he is lectured for a stink bomb: he feels bad for three hours for breaking a curfew that he did not break.
- Fix: by day the moodlet is left out; the teen still goes inside. At night nothing changes: the police gives the moodlet itself.

## badtalkreact

- Cause: EA asks for a reaction at the end of a bad talk and after an insult to a Loser, but every reaction is refused while a Sim is in a talk or still stands as in one, and at both moments he does (`Sim.PlayReaction`).
- When: Hot-headed Sims never fume, Losers never cry, Neurotic Sims never panic and Divas never huff when a standing talk goes wrong.
- Fix: when EA asks for the reaction and it is refused only because of the talk, it becomes the next action of the Sim: right away at the end of a bad talk, and after the talk when somebody was insulted in the middle of it. It is EA's reaction with the priority of a Sim's own choice, so any order replaces it, and it is left out when orders of the player or more important ones (an NPC's work, going home) are waiting: the game would throw it out of the queue at once. That case was counted as an error before (4 times in a free-play run of 175 Sim hours, next to 9 reactions). One reaction per talk. Animals and Sims who sit, swim, ride or sleep are left alone.

## childleavestalk

- Cause: the need is filled for the one who leaves when a child stays behind, but not the other way round (`Conversation.RemoveSim`).
- When: A child leaves for bed, school or homework: the parent has talked to it for nothing.
- Fix: the need is filled for every Family-Oriented Sim who stays behind when a child leaves, as it is in the other direction.

## Overlap

- `socialdesiretarget` (docs/2023) fixes the mood that is cached for the wrong Sim. `orderedmoodends` clears the stored order behind it. Both work together.
- `leaveconvnull` hooks `SocialComponent.LeaveConversation`, too, and `talkorders1222` (docs/10000) hooks `CallProceduralEffectAfterUpdate`. The hooks stack in any order.
- simler90's core mod changes the caller of `SocialScore` (`Autonomy.CalculateScoreForSocial`) and `Conversation.IsSuitable`, not the methods swapped here. `wornjokes` asks the loaded rules, so it follows that mod's version.

## Looked at and left alone

- A startled Skittish animal has the same slip as `friendicon`: the relationship is read before the loss. The effect differs only at the moment it drops to Disliked, and the minus shows anyway.
- Repair of wrong traits in old saves: see `traitlearned`.
- "Social done" events after a talk that was broken off, the hint about a bad mood, the dead topic about a third Sim: see docs/10000.
- Shy and Loner Sims do not start a talk with housemates they barely know: EA's rule for the traits.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
