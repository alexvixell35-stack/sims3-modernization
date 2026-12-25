# 12445: three slips in the social data

Status 2026-12-25: decompiled and read in the shipped data, built. First game run (2026-12-25): `reboundkiss` never changed anything, because its search for EA's rule expected no trait list where EA's reader leaves an empty one. Repaired, not run again. Code: `mods/ts3fixes/src/SocialSlips.cs`. All three switches are ON. EA's files are untouched, nothing of ours is saved. The decompiled code is simler90's core.

| Switch | EA | Now |
|---|---|---|
| `reboundkiss` | A heartbroken or betrayed Sim's "Rebound Kiss" is found creepy by everybody, except when the mood is already Creepy. | EA's three accepting rules count. Everyone else still refuses. |
| `nohumortalk` | Sims with No Sense of Humor wish for a mood that no social has, and often insult people instead. | That wish is ignored. |
| `friendschat` | In a fresh talk a friend or a romantic interest is not offered a plain Chat. | They are, like acquaintances and good friends. |

## reboundkiss

The first rule that fits gives the answer, the heaviest first:

| Weight | Answer | Asks |
|---|---|---|
| 87 | Creepy | the other is a robot without the Capacity to Love chip (not touched) |
| 86 | Creepy | mood is not Creepy |
| 85 / 83 | Friendly | the same, and the kisser is Irresistible / Flirty |
| 81 | Friendly | the same, other Sim's mood -30 or worse, liking 0 or more |

86 always comes before the three below it, so none of them can ever count.

- The refusal now weighs 80 and has no mood condition: it is the answer when no accepting rule fits.
- Only turning the condition round ("the mood is Creepy") would be too much: EA's last general rule for friendly socials accepts from anybody, so an enemy would accept the kiss too, and it makes the two romantic interests.
- One case gets stricter: in a Creepy mood the general rules could accept until now. EA's own accepting rules exclude that mood.
- That the order is a slip is our reading. Without it the three accepting rules have no use.
- It is changed only if the rules still look as above. Free will uses this kiss only between two neighbours, the player whenever his Sim is heartbroken or betrayed.

## nohumortalk

- The trait's data says `AutonomousDesiredCommodity = Boring`. No social has that mood. EA's score table then rates Insulting 0.6 and Friendly 0.08.
- `CalculateDesiredSocialCommodity` draws one wish from the trait's and the relationship's. If it drew Boring, one of the others is drawn; with none left, Friendly, which is EA's own answer for "no wish". EA's data names no better mood. The trait still avoids jokes and still prefers its own lines (Bore To Death, Share Trivia).
- Called from the existing hook in `SocialRules.cs` (docs/2023), no new hook.
- #1086 (`traitcommodityload`) fills the same wish lists again after a load. They are not saved, so without #1086 this shows only for Sims who got the trait since the load; with it, for all of them. The two work together: #1086 fills the list, this one skips the entry.
- #1473 only keeps the trait out of random rolls. No overlap.

## friendschat

- A fresh talk starts in the mood Ok (value 0). EA's table of socials for Ok has a group "Acquaintance, Romantic Interest, Friend" with special socials only. A group with its own rows does not get the Default list.
- 17 socials that both Acquaintance and Good Friend have are missing for Friend and Romantic Interest: Chat, Chat Locals, Share Interests, Let's Hang Out, Let's Go On Date, Ask To Form Band, Dispel Rumors, two about driving lessons, two about bedtime stories, Tell Ghost Story, Ask How Late, Pinch Cheeks, High Five, Talk About the Family, Hug Long Lost Descendant.
- In the 19 other moods the same comparison finds one missing social for friends in all. In the mood Friendly friends do have Chat. So the gap is a slip, not a choice.
- Once a talk has become friendly, friends could always chat. Only the first lines change, for free will and for the player's menu.
- The missing ones are worked out from EA's loaded lists and added there. Each keeps its own tests. If Chat is already there (another mod), nothing is added.
- `saaallgroups` (docs/2032) does not cover it: it only helps groups that have nothing but "All" rows.

## All three

`reboundkiss` and `friendschat` change the loaded lists at world load and when a switch changes, and take the change back when switched off. Played Sims and neighbours are treated the same. `anytraitanswer` (docs/12435) changes rules of other socials; the order of the two does not matter.

Counters (found while off / done / errors): 120081-120083 `reboundkiss`, 120084-120086 `nohumortalk`, 120087-120089 `friendschat`.

## Test

Queue `socialslips-1225`: `socialslips-kiss`, `socialslips-wish`, `socialslips-chat`. SIMULATED: EA's own methods are called for two townies whose traits, mood and liking exist only for the call. Not covered: the socials themselves with their animations.
