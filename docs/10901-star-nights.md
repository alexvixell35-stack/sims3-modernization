# 10901. Stars, points and photographers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/StarNights.cs`, checks in `StarNightsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values: a round 50 points, a gig 30, a drink 30, a pass 100; goal 150 (`kAbsoluteCelebrityImpressThreshold`). The tunable comments of the first three say that the points go to every star in the room or on the lot, which is why losing them with strangers is taken as a mistake.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `impressnew` | on | 96030 / 96031 / 96032 | a round, a gig, a drink or a pass impresses a star the Sim has not met yet |
| `papstreet` | on | 96033 / 96034 / 96035 | a paparazzo does not choose the street as the lot where he waits |
| `barsvisited` | on | 96036 / 96037 / 96038 | a lounge or a dance club counts as a visited bar in the fame journal |
| `impresson` | on | 96039 / 96040 / 96041 | after an order to impress a star the Sim goes on with the topics that work |

96042-96059 are spare.

## impressnew

- Cause: the points a Sim earns with a star are kept in the relationship of the two, and strangers have none: they are dropped without a word.
- When: These are the four ways to impress a star without talking to him first: a round for the room, a gig, a drink bought for him, a pass for the ropes. A Sim who buys a round for a bar full of stars has paid for nothing.
- Fix: when points are due from or to a Sim of the player and the two do not know each other yet, EA's own relationship object is made first. They know each other a little then, as after a greeting. NPCs among themselves stay as they are.

## papstreet

- Cause: the list of lots a paparazzo chooses from holds the world lot, which is all streets together, and every star on his way counts there with his full level.
- When: The trip there cannot work, but EA notes that he has chosen: for two hours (shipped kStayOnLotTime) he stands about where he is.
- Fix: the world lot gets the weight 0. This sits in our own hook on the same method (`paparazzizeroweight`, FamilyFix.cs), below its sum of all weights, so that "nobody famous anywhere" is still recognised.

## barsvisited

- Cause: only dive bars are counted when a Sim arrives; lounges and clubs count only when he used "Enter", a bribe or the back way.
- When: A Sim who goes out to a lounge every night has no visited bar in his journal.
- Fix: EA's own step for a dive bar is done for the other two kinds of bar, for Sims of the player: counted on arrival when there are no ropes or he may pass the outer ones. EA's time limit for the same bar stays.

## impresson

- Cause: EA wants 150 points for a star, one topic brings a part of that, and every topic is a new order through three menus.
- When: Three to six rounds of the same menu for every star.
- Fix: when the star has accepted a topic, the Sim goes on with the best one he has himself: one of his skills, his job, or his money. EA's own functions say what is accepted and how many points it brings, with EA's loss of 25 % for repeating a topic. Topics that a trait of the star rules out are left alone. It ends when the star is impressed, refuses, or has heard enough (EA: 6 times in 4 hours), when nothing of his would be accepted, and as soon as anything else is in his queue. The next topic can be cancelled like any other, and that ends it. Name dropping is not chosen (it asks for a person), but goes on into the other topics.

## Overlap

- `paparazzizeroweight` (main) hooks the same method and calls this one.
- #1706 `paparazziretry` clears the target of a paparazzo, `celebfriendreact` decides who reacts. Neither touches these methods.
- `impresson` is one more "carry on" rule beside #1779, #1782 and #1795. They look at the end of an interaction, this one at the accepted topic of a social; they do not meet.
- simler90's core mod (version 242) changes none of these methods.

## Looked at and left alone

- Winners and losers of a bar fight who do not know each other gain or lose no liking (`BarBrawlSituation`): left as EA has it (decision of 2026-12-22). The same for the woohoo scandal of a star with a vampire.
- `PerformCelebritySystemUpdates` walks through all Sims of a lot only to show the lesson "you see a celebrity", also with tips switched off: too small to measure.
- `NPCShowManager` creates a performer on a random lot and `RoleManagerTask` a robot without a stand; both lists hold the world lot too. Rare and without a visible effect.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
