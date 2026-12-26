# 12534: how a talk ends (`leftbadtalk`, `dramaticslap`, `mergetopics`)

Built 2026-12-26 from decompiled code, NOT RUN in game. Three switches, all default ON (EA bugs), read per call. `TalkEnd.cs`. No tuning value changes, nothing new is saved.

## `leftbadtalk`: the one who is left standing reacts too

**Bug.** When a talk of two goes wrong, EA asks both Sims for a reaction (hot-headed: angry, unlucky: cries, neurotic: panics, Diva: huffs). The one who walks off is asked in `SocialComponent.LeaveConversation`, before anything changes. The one who stays is asked in `Conversation.RemoveSim`, but only after `DecayCurrentCommodityValue` has halved the mood of the talk, and anything then under 100 has become Friendly. So he reacts only to a talk of 200 and worse, the leaver from 1.

**Fix.** The mood is noted before `RemoveSim`. If EA did not ask for the one who stays, the mod asks afterwards, with EA's own method. The halving stays. Never twice; not when he is in a new talk already.

**Together with `badtalkreact`** (docs/10002, default ON): EA refuses the reaction while a Sim still stands as in a talk, `badtalkreact` queues it. With that switch off this fix is hardly visible.

## `dramaticslap`: no slap for a mockery that was taken well

**Bug.** In `Conversation.UpdateSimAfterInteraction` a Dramatic Sim slaps back after every social that was *meant* as an insult, even when the result is positive: he laughs, then slaps, and the good talk is gone. The Diva line right below asks for the result too.

**Fix.** The slap is held back when the result is positive (EA's `CommodityData.IsPositive`). An insult that is taken badly is answered as before, always, as EA has it. That the missing test is a slip and not meant as "over the top" is concluded from the Diva line.

## `mergetopics`: used topics stay used when two talks become one

**Bug.** `Conversation.Merge` makes a new talk and takes over members and active topics, but not `mTopicalSocialsAlreadyUsed`. Free will and the menu both read that list, so a topic that was used up can be brought up again at once.

**Fix.** The entries of both old talks are copied into the new one.

## Household

No separate household switch, as for `badtalkreact`: the fixes hold for NPCs and the household. A reaction never goes before an order of the player (`TkmReactNow`), `dramaticslap` only leaves an action out, and `mergetopics` only keeps EA's own list.

## Counters

| Slots | Switch |
|---|---|
| 120459 would, 120460 fixed, 120461 errors | `leftbadtalk` |
| 120462 | reactions to a bad talk that were asked for (both arms) |
| 120463 would, 120464 fixed, 120465 errors | `dramaticslap` |
| 120466 would, 120467 fixed, 120468 errors | `mergetopics` (one per Sim with used topics) |

"would" counts in both arms.

## Test

Repros `leftbadtalk-force`, `dramaticslap-force`, `mergetopics-force`; one agent command each (`ForceTalkEndHandlers.cs`) that sets up, plays the controls and the case, reads and puts everything back. Check: `TalkEndCheck` (`run`, or a switch name for its counters).

| Repro | Off | On | Control, same in both arms |
|---|---|---|---|
| `leftbadtalk-force` | asked once, no reaction | asked twice, he is angry | a friendly talk: nobody asked; a talk of 250: both asked, no third time |
| `dramaticslap-force` | slap in the queue | no slap | an insult taken badly: slap |
| `mergetopics-force` | both topics forgotten | both known | a topic nobody used, and one only the partner used: free |
