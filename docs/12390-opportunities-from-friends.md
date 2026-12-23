# Opportunities come more often from friends (built 2026-12-23, not run in game)

Switch `friendopps`, ON. A choice of ours, wished for by a player; EA's even draw is not a bug. Read in the decompiled code and the shipped opportunity tables (1,849 rows).

**EA:** `OpportunityManager.GetSimOfRelationshipType` finds the Sim an opportunity names. For "acquaintance or higher" that is `SocialComponent.FindSimOfRelationshipType`: everyone outside the household the Sim has ever met, one drawn evenly. Someone met once comes as often as the best friend.

**Now:** EA draws first; when it finds nobody, nobody it is. Then one Sim of the same list is drawn by weight.

| Relationship (EA's levels) | Weight |
|---|---|
| best friends, old friends, romantic interest, partner, fiance(e), spouse | 32 |
| friend, good friend; blood relatives in another household | 20 |
| distant friend | 8 |
| acquaintance and the rest | 4 |
| disliked, enemy, or liking below 0 (relatives too) | 1 |

**The weights are our own numbers.** With 4 friends among 28 Sims met an even draw gives a friend in 14% of cases, ours in about 4 of 10. The Sim who came last is left out of the next draw while somebody else is on the list (kept per Sim, not saved, cleared at every world load).

## Which kinds

Weighted: `AcquaintanceOrHigher` (62 shipped uses without a target relationship, 60 of them weighted), `ChildOrTeenAcquaintanceOrHigher` (3), `YAAcquaintanceOrHigher` and `GhostAcquaintanceOrHigher` (none shipped that would be weighted; for added opportunities).

As EA has them:

- A target relationship ("become best friends with", "become enemies with"): EA's exclusion and an even draw (`CharismaSkill_BestFriends`, `PoliticalCareer_BadTies`).
- Texts for somebody barely known: `CharismaSkill_GetToKnow` ("someone new"), `WritingSkill_Vaudeville` ("your acquaintance").
- `Stranger`, `JoblessStranger`, `StrangerInCareer`, `NonFriendCoworker`, `CelebrityThatIsNotAFriend`: about people who are no friends.
- `SpecificSim`, `SimOnSpecificLot`, `InRole`, `ProprietorAtGig`, `TimeTraveler`, `VacationLocal`, `FamilyMemberOfSource`, `BoyfriendOfSource`: a certain Sim or role.
- `Single`, `Pregnant`, `Child`, `ChildOrTeen`, `HasBoyfriend`, `HasGirlfriend`, `JoblessSim`, `InCareer`, `InvitableInCareer`, `SkillTutorableInCareer`: a condition of the Sim. Mostly detective cases and jobs.
- `NonHouseholdAdult` (47 uses), `RandomAdult`: anybody in town. Mostly detective clients; 7 sculpting and inventing orders are among them and stay an even draw too.
- `InvitableCoworker`: EA already asks for a liking.

## Who the player sees

The phone call itself has no caller. The window that opens shows the opportunity's text, and that names the drawn Sim. The portrait of the giver is passed to the window only when the table has a source: 8 of the weighted uses. In the other rows the friend is the target: he orders the meal, the book, the repair. The window and the accepted opportunity use the same Sim. The job board and missed calls go the same way.

## Other callers of `FindSimOfRelationshipType`

They keep EA's draw, the hook is on the opportunity's own step: `Opportunity.CheckRequirement` and the other tests there (only "is there anybody"), `TraitFunctions` (a random child or teen as victim), `RewardsManager` (a Sim by name).

## Together with others

simler90's core replaces `FindSimsOfRelationshipType` (its jobless check), neither the draw nor our step; our list comes from the installed method. `findsimfilter` (docs/3508) replaces the draw below ours and stays an even draw. If EA's Sim is not in our list (somebody else filters differently), EA's Sim stays: counter 119295.

Which opportunity comes and how often is not touched. Nothing is written into the save, no relationship is created.

## Repro

`friendopps-force` (queue `friendopps-1223`): 4 neighbours are made good friends, one disliked, the others acquaintances; EA's own step runs 600 times off and on; the relationships are put back. Controls: strangers, a target relationship, "get to know", nobody outside EA's list, no new relationship. Not shown: a phone call, the window, a real opportunity from start to end.
