# 10902. An evening in a bar or a club (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ClubNights.cs`, checks in `ClubNightsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `clubchoice` | on | 96060 / 96061 / 96062 | a townie does not set out for a club whose ropes would turn him away |
| `stayout` | on | 96063 / 96064 / 96065 | a Sim of the player does not go home by himself out of a group, a talk, or with a drink in his hand |
| `barline` | on | 96066 / 96067 / 96068 | an order at the bar keeps its place in the line as long as the line moves |
| `groupglasses` | on | 96069 / 96070 / 96071 | a drink for the group calls as many members as there are glasses |
| `brawlstaff` | on | 96072 / 96073 / 96074 | the barkeeper and the bouncer do not run over to watch a bar fight |
| `jampicker` | on | 96075 / 96076 / 96077 | "Invite to jam" takes several Sims at once |

96078-96089 are spare.

## clubchoice

- Cause: nothing in the choice of a place looks at the velvet ropes, although the way into a club always leads through them.
- When: Every townie below the level of the club crosses the town, asks the bouncer, is refused and goes home. While he is on his way he counts as a guest, so nobody better comes. The club stays empty and the bouncer is always busy.
- Fix: once an hour a table is made for every club whose outer ropes let only some people in: who would be refused, by EA's own rule `DoesSimHaveLimitedAccess` (level, kind, guest list, "always on the list", disgraced, thrown out), plus the owner. A townie in that table does not get the club as a choice; EA's weights decide among all other places. When nobody in town fits, the club is left out of the table and EA's choice stays, so no club becomes empty by this. Not touched: staff, VIP rooms inside, clubs with an open door for everybody, Sims in a group, orders, and the player's Sims.

## stayout

- Cause: EA counts two hours for each Sim alone since his own last order, and the members of a group get none.
- When: On a night out the player directs the leader. After two hours the others leave one by one.
- Fix: after EA's "yes, he may go", the Sim stays while he is in a group in which a household member on the same lot has had an order within EA's own two hours, while he is in a talk, or while he holds a glass. Otherwise EA's two hours count as before. A Sim who is hungry, tired, has to use the bathroom, or is too hot or cold (EA's own limits) may always go. For a vampire thirst counts and for a robot the battery; the hunger they do not have is left out. He does not move or get an order by this; he only does not choose to leave.

## barline

- Cause: EA counts 90 sim-minutes from the moment a guest joins the line, also when he is the next.
- When: A barkeeper needs 4 to 25 minutes for one drink, plus the talk and the way. With five to seven guests in front the order drops out without a word, and the player has to give it again, at the end of the line.
- Fix: EA's waiting loop with one change for orders of the player: the 90 minutes (shipped `kGiveupTimeInitial`) count from the last step forward. When the line stands still for that long (nobody tends the bar), the order ends as before. Nobody is served out of turn.

## groupglasses

- Cause: the tray has four places (EA: Math.Min(group, 4)), but every member of the group is called to it.
- When: In a group of five to eight up to four Sims leave what they are doing, run over, and stand there without a drink.
- Fix: when the buyer calls the members to his tray, no more are called than there are glasses besides his own. No second tray is bought.

## brawlstaff

- Cause: EA marks the barkeeper and the bouncer as "does not react" while they work, but the bar fight does not ask for the mark.
- When: A fight breaks out while the barkeeper mixes a drink: he runs over to watch, and the orders of the guests fail.
- Fix: the mark `CanIndividualSimReact` is asked before EA's step. When their shift is over, both react like everybody else. A Sim of the player who tends the bar has the same mark and stays too.

## jampicker

- Cause: the list lets the player tick one Sim, although up to eight can play.
- When: A band of four: menu, row, OK, three times over.
- Fix: as many Sims can be ticked as there are places left (EA: 8 players). EA's own step runs for each of them.

## Overlap

- simler90's core mod (version 242) lets a townie who was refused try a bribe or the back way. With it installed such trips are not in vain, so `clubchoice` then stands aside (its table stays empty). It changes none of the other methods. `VisitCommunityLot.Run`, which it does change, is not hooked.
- The hour of going home for townies in clubs belongs to the work on the town (`nightlifestay`, `npcgrouphome`); `clubchoice` only decides who sets out, `stayout` only touches Sims of the player. They do not hook the same methods.
- `clubchoice` sits in `VisitCommunityLot.SharedVisitTests`, not in `Lot.HowMuchItWantsSimToCome`: a hook there would switch off the scoring on the worker thread (docs/124) for every lot. The hook reads one ready table and also runs on that thread.
- `unseenservice` (main) hooks `EnqueueInteractionAndWait` for guests nobody sees; orders of the player go through `barline`, all others are handed on.
- #1656 hooks `SelectableSimsCanGoHomeAutonomously` for the thirst of vampires, and #1751 `WaitForOrderedDrink.Run`; both stack.
- #1323 `barbrawlexit` hooks another method of the fight; #1707 `barrefund` pays back what `brawlstaff` now prevents. #1708 `jamownkeep` works for each invited Sim.

## Looked at and left alone

- EA has no text for "nobody tends this bar"; the menu only hides the entries. So an order that ends at an empty bar still ends without a message.
- The two hours count from the start of the last order. After a dance of three hours the Sim may go at once, as EA has it, unless one of the reasons above holds.
- The band skill "gig master" is reached with the 11th gig instead of the 10th (`>` where the others use `>=`): one gig, not worth a switch.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
