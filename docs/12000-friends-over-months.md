# 12000. Friends over the months: fading, old friends, relatives (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FriendFade.cs`, checks in `FriendFadeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The four hooks of the wishes and challenges (12-23, `bestfriendwish`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that the wish hooks were installed at app startup and refused in game ("already compiled"), because EA builds its delegates for the wishes at app startup [the refusal is verified, the reason inferred]. So this part did nothing. `Check run` now says UNEXPECTED when this hook is missing. Not run in game since.

Shipped values [verified, XML of the game packages]: Distant Friend 20, Friend 40, Good Friend 60, Best Friend 80, Old Friend 40 and 14 days, Romantic Interest 1; `kNumDaysAfterWhichZeroRelationshipIsDropped` 3 ("If a relationship is zero for this many days, it will be removed altogether"); `kNumberOfBestFriendForBBF` 10.

Two passes do the midnight fade: EA's `Relationship.DecayAll` and our copy of its step (`easpreaddecay`, ON since v0.2.0). All fixes hold in both. The copy asks `CanRelationshipDecayAway` through a delegate now, because that method carries a hook. The forced repros run EA's pass for one pair.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lostfriendreal` | on | 107000 / 107001 / 107002 | a neglected friend is mourned when the friendship is really over, not for no time at 40 |
| `oldfriendbest` | on | 107003 / 107004 / 107005 | a friend of two weeks and more can still become a best friend |
| `bestfriendwish` | on | 107006 / 107007 / 107008 | wishes and challenges for a good or best friend also take the higher states |
| `oldfriendtopic` | on | 107009 / 107010 / 107011 | "Reminisce about old friends" also knows best friends of two weeks and more |
| `coparentkeep` | on | 107012 / 107013 / 107014 | mother and father of the same child do not forget each other |
| `inlawkeep` | on | 107015 / 107016 / 107017 | in-laws and step-relatives stay in the panel |
| `oldflirtgone` | on | 107018 / 107019 / 107020 | a flirt that has faded to nothing is over, a joke years later is only a joke |
| `genieloveend` | on | 107021 / 107022 / 107023 | the wish for love keeps a relationship from fading only while it is a romance |

107024-107029 are spare.

## lostfriendreal

- Cause: the nightly fade works out the state before it sets the bit "distant friends". In between the pair is "Acquaintance": that change gives both "Lost a Friend" and marks the friendship as lost, the next one takes the moodlet away again.
- When: Every friend who is neglected until he falls below 40. The moodlet is there for no time at all, and because of the mark it does not come either when the pair falls below 20 and is really over. Nobody is ever sad about a neglected friend. A Brooding Sim also gets his social need set low and "Misunderstood" too early.
- Fix: while the midnight fade is at work, a friend who falls below EA's 40 is worked out with the bit "distant friends" already set, so the pair goes from "Friend" to "Distant Friend" in one step. The notice about a neglected friend still shows at 40. The moodlet comes, with EA's strength, when the pair falls below EA's 20. A friendship lost in a quarrel is as before.

## oldfriendbest

- Cause: the table of states is asked from its last row up, and "Old Friend" (liking 40, 14 days) comes before "Best Friend" (80).
- When: From 40 to 80 it takes about 48 friendly socials, so most pairs are "Old Friend" before they get there and stay it for ever, also at 100. A pair that was "Best Friend" turns into "Old Friend". The Charisma count of best friends (reward at 10) does not go up, and lists of best friends leave them out.
- Fix: "Old Friend" only while the liking is below EA's own value for "Best Friend". From there on EA's method is asked once more as for a pair that has just met, so EA's table gives the next state that fits. In the shipped table "Best Friend" is as good as or better than "Old Friend" in every column. Pairs in old saves change with their next talk or the next night; nothing is written into the save for it.

## bestfriendwish

- Cause: "Invite a best friend to the wedding party" asks for exactly "Best Friend", and "Be good friends with ..." for exactly "Good Friend", while "Be best friends with ..." takes every higher state too.
- When: The wish and the challenge of the same name. A best friend forever or an old friend does not count at the wedding; the wish for a good friend cannot be met any more when the pair jumps over that state or has been friends for 14 days.
- Fix: when EA's test says no, it is asked again the way EA asks for "Be best friends with ...": by the score of the state, higher ones included. At the wedding only friends count, no partners.

## oldfriendtopic

- Cause: the social of the elders looks for the state "Old Friend" only, in its test and in its thought balloon.
- When: The oldest friend of all, one who is a best friend forever, is never talked about. With `oldfriendbest` more pairs have a higher state, so without this the topic would get rarer.
- Fix: for the length of the test and of the thought balloon, best friends who have been friends for EA's 14 days count as old friends too. The state itself does not change.

## coparentkeep

- Cause: a pair at 0 is dropped after three days (shipped `kNumDaysAfterWhichZeroRelationshipIsDropped` 3) unless the two live together, work together or are related by blood. Mother and father are not related by blood.
- When: A child from one night. After about 18 days without contact the father is gone from the panel and the phone, and with him the first kiss, the dates and what the two know about each other. The family tree still shows him.
- Fix: such a pair is never dropped. The liking fades as before.

## inlawkeep

- Cause: the same rule: in-laws and step-relatives are no blood relatives, so they are dropped like strangers.
- When: Parents, brothers and sisters of the spouse, step-parents and step-children in another house who have not been called for some weeks.
- Fix: the pair is kept while the two are parent- and child-in-law, brother- and sister-in-law or step-relatives by EA's own family tree. After a divorce they are dropped like everybody else.

## oldflirtgone

- Cause: the bit "Romantic" stays when the liking has faded to 0, and "Romantic Interest" asks for this bit and a liking of 1.
- When: Somebody who was flirted with once and then forgotten. Years later one friendly social makes the two a romance again, with everything that hangs on it: jealousy, cheating, the count of romances.
- Fix: when the fade brings such a pair to 0 and they are no couple, the bit goes. The first kiss, the dates and everything else stay. **Only from now on:** a pair that an old save has at 0 already is not touched, because the liking has to reach 0 in that very step.

## genieloveend

- Cause: the wish for love of the genie marks the relationship, the midnight fade skips a marked one, and nothing ever takes the mark away.
- When: After a divorce of such a couple the anger stays at -100 for life; the fade back to 0 that every other pair has does not run.
- Fix: the mark counts only while the two are a romance. The mark itself stays, so if they find each other again the wish holds again.

## Overlap

- simler90's core mod replaces `CalculateLTRState` but keeps the order of the states; the other methods are EA's. The hooks wrap whatever body is loaded and copy none, so the results are the same with it and without it: every repro reads BROKEN off and FIXED on in both.
- `decayboarding` (#1452) borrows the mark of the wish for love for Sims at boarding school while EA's pass runs. `genieloveend` leaves those pairs alone, so any order works. Both change lines of `EaSpread.cs`, not the same ones.
- `lostfriendorigin` (#1455) corrects the origin of "Lost a Friend"; with `lostfriendreal` that moodlet is there long enough to be read. Different methods, any order.
- `ltrgainloss`, `ltrtraitmult` (#1234) and #1785 hook `UpdateLiking`, not touched here. `ltrhistorybits` (docs/589b) hooks `ForceChangeState`.

## Looked at and left alone

- Married couples and children at home fade as fast as friends: EA's numbers, no tuning.
- Two to three friendly socials a day to keep one friend above 40: EA's numbers.
- "Old Enemies" against "Enemy": the same data in both rows, nothing is lost.
- Who is an ex stays "Ex" at any liking, "Lets Just Be Friends" ends it. EA has no text that says so, so no notice was built.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
