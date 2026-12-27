# 10001. Couples: friends or not, after a betrayal, jealousy (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CoupleRules.cs`, checks in `CoupleRulesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How it works: `Relationship.AreFriends` is asked in about 60 places, and in many of them couples are handled apart or left out on purpose (phone lists, dreams, wishes, challenges, the wave to friends). So its answer changes only while one of the eight places here is asking: the hook on that place says so right before EA's code runs, and the first answer ends it where EA asks once.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lonerspouse` | on | 87060 / 87061 / 87062 | a Loner starts a talk with the own partner or spouse by himself |
| `spousetopic` | on | 87063 / 87064 / 87065 | praise of the own spouse is nice to hear, and bad words about the spouse are not |
| `couplesarefriends` | on | 87066 / 87067 / 87068 | where EA asks for friends and means people who are close, couples count too |
| `betrayedchase` | on | 87069 / 87070 / 87071 | a betrayed Sim stops following the ex once the couple is over |
| `jealouswalls` | on | 87072 / 87073 / 87074 | nobody is jealous of a kiss behind a wall or on another floor |

87075-87119 are spare.

## lonerspouse

- Cause: a Loner may start a talk only with friends, and in the table of relationships Romantic Interest, Partner, Fiancee and Spouse are not marked as friendly.
- When: A married Loner answers when the spouse talks to him and never says a word on his own. In the same method the rule for celebrities asks for "friends or romantic".
- Fix: partner, romantic interest, fiance(e) and spouse pass the test, as they do in the celebrity rule of the same method. EA's other rule for Loner and Shy Sims (they must know the person well) stays and is met by every couple. Everybody else is still refused.

## spousetopic

- Cause: a topic is "hated" when it is about somebody who is not a friend. A spouse is not marked as one, and a death makes the spouse an "ex".
- When: At a funeral a guest praises the deceased to the widow and she is insulted; speaking ill of him pleases her. The same with any living partner as the topic.
- Fix: a couple is not "not friends" here. Mere acquaintances still count as disliked, as in EA's game. A death turns a spouse into an "ex spouse", so for the dead EA's own sign counts: whoever has the mourning or heartbroken moodlet for this very person does not hate to hear about him. That covers the widow at the funeral and relatives who were no friends on paper.

## couplesarefriends

- Cause: the same question in six more places: a Shy Sim gets closer to the spouse more slowly and never looks at the spouse, the home of a partner is not a place to drive to by free will, a teen does not bring the boyfriend or girlfriend home from school as a friend, a Sim in his underwear is laughed at by the own spouse, and a partner who sings karaoke gets the listener reaction for strangers.
- When: Each place asks `Relationship.AreFriends`, which is false for every couple.
- Fix: the six places ask "friends or a couple?". One switch, because it is one question. The gain and loss values of the Shy trait are EA's; they only no longer apply to the own partner. School friends, drives and karaoke keep EA's chances.

## betrayedchase

- Cause: each betrayal gives the victim a very strong wish to talk to the betrayer (3000; a party gives 50 to 1000). Only the end of the moodlet takes it away; a break-up after a second betrayal, a break-up when the betrayer leaves home and an instant romance do not.
- When: The victim walks up to the ex again and again, before almost anything else on the lot, until one of the two is reset or the game makes the Sim anew.
- Fix: the wish goes when the betrayer leaves the list, with the call EA makes when the moodlet runs out. The moodlet, the relationship and the break-up talk stay as EA set them. Wishes that are left over in a running game go with the next reset, as before.

## jealouswalls

- Cause: the jealousy of a partner reaches ten metres in all directions, through walls and floors.
- When: One Sim flirts in the bedroom, and the partner in the garden or a floor below knows it at once.
- Fix: the partner reacts only when he is in the same room or can see it. EA asks the same question before it makes a lost best friend jealous. Covers talks, kisses, cuddling, showers, hot tubs, elevators and WooHoo, because all of them end in the same two methods.
- Default: on since 2026-12-27. EA's broadcaster names no room and no line of sight, so the reach through walls may be meant; but the partner reacts to something
  nobody can see or hear there, and simler90's core mod has a rule against it as well. The hooks are in also while the switch is off, so it can be turned on in a running game.
- In game (2026-12-27, without simler90's core mod): with the switch off the partner goes to accuse the other through the wall, and also in the same room. With it on he does
  nothing through the wall and still accuses the other in the same room. The same-room half is the control of both arms: without it the test gives no verdict.

## Overlap

- simler90's core mod replaces `SocialInteractionA.Definition.CanSocializeWith` (Bonehilda and resort desk). The hook runs its body unchanged; that body asks the same question.
- simler90's core mod also replaces both methods of `jealouswalls`, with rules of its own. The switch stays off when that mod is loaded, also when it is turned on.
- `talkorders1222` (docs/10000) hooks `CanSocializeWith`, too. The hooks stack in any order.

## More to measure

`jealouswalls-force` must run without simler90's core mod.

## Looked at and left alone

- The tab "friends" of the Sim picker and the relationship panel: couples have their own group there, so leaving them out of "friends" may be meant.
- Super Friendly keeps friendships from fading, but not couples: a tuned reward for friendships.
- A Loner never looks at anybody, not even friends: EA's rule for the trait.
- Dreams, wishes and challenges that count friends: counting partners would change their goals.
- Free flirting next to the own partner: see docs/10000 or the talks branch; a choice of personality, not built.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
