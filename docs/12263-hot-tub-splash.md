# 12263: the others in the hot tub react to a splash

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TubSplash.cs`, checks `TubSplashChecks.cs`,
repros `ForceTubSplashHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `splashreact` | on | 115538 / 115539 / 115540 | the others in the tub react to a splash the player ordered |
| `splashreactauto` | **off** | 115541 / 115542 / 115543 | the same for a splash a Sim does on his own |
| `tubteenlot` | on | 115544 / 115545 / 115546 | skinny dippers in a hot tub leave when a teen comes to the lot, as in the pool |
| `tubaskfull` | on | 115547 / 115548 / 115549 | "Ask to Join" is greyed out while every seat of the tub is taken |

115550-115552 are spare.

## splashreact and splashreactauto

- Cause: `HotTubBase.Splash.PushReactions` gives every other Sim in the tub a `SplashReact`. It is private and has no caller, and it is the
  only place that makes a `SplashReact`. So a splash is an empty gesture: no laugh, no anger, no balloon, no liking, no splash back.
  No subclass of the hot tub (four seats, grotto, basin) has a reaction of its own.
- EA finished the rest, looked up in the shipped data:
  - the interaction's tuning file is there (teen to elder, posture InHotTub), and so are its values: a Sim without a deciding trait likes it with
    a chance of 0.75, splashes back with 0.3, liking +1 or -3, Funny +20 or Steamed -20;
  - the hot tub's animation machine has the states ReactPositive and ReactNegative with two clips each and leads from both back to
    where the splash leads; all four clips are in the game's packages.
- Fix: after EA's splash has ended well, each of the others gets EA's own `SplashReact`, made the way `PushReactions` makes it. Traits,
  chances, liking, balloon and animation are EA's.
- Why the second switch is off: Sims splash on their own (shipped: Fun 45, and for the inappropriate and the childish trait 100).
  A bad reaction costs 3 liking. Nobody ordered that, and whether EA wanted it is not clear from the code.

### Rules of our own (EA's code has none of them)

- **A splash back ends it.** EA's reaction may end with a splash back, and that would be a splash for everybody again. With 8 seats that is 7 x 0.75 x
  0.3, more than one new splash for each, so it could go on for long. Here only the first splasher reacts to a splash back, and he does not
  splash back a second time: he goes on relaxing. This limit is ours, not EA's.
  A splash the player orders from the menu while that last reaction runs is not a splash back: it stays in the queue and counts as a new
  splash. It is told apart by its menu entry (the menu hands over the tub's own `InteractionObjectPair`, EA's reaction makes a new one).
- **Player orders come first.** Only a Sim who is relaxing in this tub, with nothing else in his queue, reacts. A Sim with an order waiting, one who is
  leaving, whose relaxing has been cancelled, who is asleep, changes seats, cuddles or reacts already does not. EA's method would have put
  the reaction in front of an order of lower rank.
- The reaction starts at once: the Sim's Relax gets the exit reason with which EA's Relax makes room for a waiting action. Otherwise a reaction to
  an autonomous splash would wait in the queue until he has had enough of the tub.
- A game saved between a splash and the splash back forgets that it was one. Then it counts as a new splash.

## tubteenlot

- Cause: `HotTubBase.OnChildLotChanged` asks for `ChildOrBelow`. The pool's twin (`Pool.OnChildLotChanged`) asks for `TeenOrBelow`, and so do the hot
  tub's two other checks (when the skinny dipping begins, and near the tub).
- When: a teen comes to the lot while adults skinny dip in the hot tub. They stay until he is near the tub.
- Fix: for a teen the same EA method is called as for a child: the skinny dippers get out. This also ends skinny dipping the player
  ordered, as EA does it at the pool and for a child.
- Why it is on: The user of this fork decided on 2026-12-23 that the game should work this way, so it is ON by default. Not tested in game: it is ON by that decision, not by a result. What the player loses: a
  skinny dip he ordered ends when a teen comes, also one of the family who only comes home.
- Read once more against EA's code: only Sims who are undressed in this tub leave, the others stay. Each is sent out once, because one who is
  already leaving is skipped. A teen counts when he comes onto the lot, by the same event and the same test as at the pool. One who walks past in
  the street is not on the lot and changes nothing; one who crosses the lot does, as at the pool.

## tubaskfull

- Cause: `AskToJoinHotTub` does not ask whether a seat is free. `GetIn` does (`SeatingGroup.Count == UseCount`) and refuses, so the guest does
  nothing and nobody says why.
- Fix: EA's own test from `GetIn` is asked first; the entry is greyed out with EA's own text for "all seats taken".

## Looked at and left alone

- `GetOut.ShouldGiveBackBoombox` looks for a family member on his way in with `GetIn.Singleton` only, not with the skinny dip order, so the
  boom box is packed up although one is still getting in. Certain in code, but only while one climbs in and the last one climbs out in the same
  seconds (a Sim is in the tub's list only after his walk). Not built: no way to show it by force without faking the Sim's order.
- `StartSkinnyDipBroadcastersAndSendWishEvents` sends `kGoSkinnyDipping` up to three times for one Sim. Whether anything counts it was not checked. Not
  built.

## Overlap

- `hottubseats` (docs/2157) decides who gets in and where he sits, with other methods; `tubaskfull` is about the menu entry only.
- `hottubseatposture`, `hottubwoohoofx`, `posturecastguard`: other methods.
- `dipperlistnull` (#1864) guards the list the pool's method walks through; `tubteenlot` hands over only Sims who sit in the tub.
- docs/data/mod-method-diff.csv lists no hot tub class, so simler90's core mod does not replace these methods as far as that list shows.

## Repros

`<switch>-force`, queues `force-<switch>-1223`. Two NPCs get into a real hot tub placed near one of them.

- `splashreact-force` (which also orders a second splash during the last reaction: 4 reactions on, 2 if that order were lost), `splashreactauto-force`: for the test every reaction is good, worth 7 liking and followed by a splash back (values put back
  afterwards). The reactions are counted while they run: 0 off, 2 on (the reaction, then the first splasher's answer, then the end). More
  would mean that the chain does not end. Liking is no count: Sims who relax in the tub also chat (EA's group talk), and attraction
  multiplies every gain. A run on 2026-12-23 had 4 reactions handed out, as wanted, and 38 liking instead of 28. `splashreactauto` works at run time without a package of its own, because
  `splashreact` has put the hook in.
  The second NPC is put beside the first and greeted on that lot; from another lot he may not reach the tub in time.
- `tubteenlot-force`: one of them is undressed and EA's listener is told that a teen of this town has come.
- `tubaskfull-force`: other Sims are booked into the free seats for the length of one question to EA's test.
- Not forced: that a Sim with a waiting order does not react (only the rule itself is checked, in `SplashreactCheck run`).
