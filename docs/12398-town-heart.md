# 12398: townspeople who act in character

**Status:** built 2026-12-25 from code, NOT RUN in game. Source `mods/ts3fixes/src/TownHeart.cs`, checks `TownHeartChecks.cs`, repros
`ForceTownHeartHandlers.cs`. No tuning value changes and no number of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `loveletterbars` | on | 119531 / 119532 / 119533 | a Coward or Unflirty Sim sends no love letters of his own accord |
| `datecallvenue` | on | 119534 / 119535 / 119536 | an admirer asks the played Sim to a place he likes himself |
| `weddinggiftdead` | on | 119537 / 119538 / 119539 | no wedding gifts from dead friends |

119540-119570 are spare.

## loveletterbars

- EA's row "Write Love Letter" lists traits that keep a Sim from this social of his own accord (shipped: Coward, Unflirty). Neither of the
  two ways to a letter in the mailbox reads it: `AttractionNPCBehaviorController.AttractionLoveLetterAlarm` (an admirer) and
  `LoveLetter.TryPickLoveLetterSender` (once a day, by season, an attracted or romantic Sim).
- Fix: both read the list from the loaded row. A barred admirer's alarm is set for the next day, as after a day without luck. When the
  daily draw falls on a barred Sim, another of EA's candidates writes, or nobody.
- Reading of EA's intent, not proven: the row belongs to the player's social. Traits EA encourages change nothing: that needs a new number.
- A barred partner sends none either. Sims of other worlds have no trait list here and still write. Answers to the player's letters stay.
- would counts days or draws of a barred writer, not letters: EA's luck comes after it.

## datecallvenue

- `AttractionDateAlarm` draws from all community lots. EA keeps each Sim's places by trait, skill and job in `Autonomy.PreferredVenues`.
- Fix: on the answer, before EA's question is shown, a lot the caller does not like is replaced by a random one of his, and EA's text is
  made anew. EA's draw stands when he likes that lot, likes none in town, or is not in the world. Diving lots are only named by EA's draw.
- This goes beyond EA's code; the data is EA's.

## weddinggiftdead

- `BuffInstanceJustMarried.PickSimsToGiveGifts` asks age, species, liking and who gave already, not whether the friend lives.
- No later step filters: `Gift.SetGiftParametersAndPutInMailbox` stores the ids, `Gift.OnRemovalFromMailbox` finds them with
  `SimDescription.Find`, which also looks into the urnstones, and `Relationship.Get` returns all relationships. Death
  (`Urnstone.FinalizeSimDeathRelationships`) leaves friendship and liking as they are.
- Fix: for this one call the dead are on EA's list of those who have given, so a living friend moves up. A ghost who is a member of a
  household may give.

## Other mods

simler90's core replaces `IsValidRelationship` (called as it is installed) and `FinalizeSimDeathRelationships` (it adds a repair of romances
that does not touch the liking of friends). It replaces none of the four hooked methods.

## Tests

Queue `townheart-1225`: `loveletterbars-force`, `datecallvenue-force`, `weddinggiftdead-force`. Each prepares, asks and puts back in one
command (SIMULATED), with an off arm, an on arm and a control. The daily draw of `LoveLetter` and EA's question on the phone are not run.
