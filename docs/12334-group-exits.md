# Ways out of group activities

Built 2026-12-23 from the decompiled code (EA 1.67), **not run in game**. Code: `mods/ts3fixes/src/GroupExit.cs`, repros and checks `GroupExitChecks.cs`. All on by default, read per call. Counters: would / fixed / errors.

| Switch | Slots | What the player sees without it |
|---|---|---|
| `tagfriendsleft` | 117381-117383 | after a game of tag the friendship of the two rises for good, without contact |
| `designerfriends` | 117384-117386 | after an interior designer accepts a renovation, his friendship with the client rises for good |
| `tagwaitall` | 117387-117389 | tag with three or more: the others stand and wait when the last one still running drops out |
| `firepitexit` | 117390-117392 | a Sim who got up at a fire pit is not planned around until his next walk; "Chilly" from an ice seat stays paused |
| `fightlockleft` | 117393-117395 | snowball / water balloon fight: a target whose thrower has left throws nothing and is thrown at by nobody |
| `gigleaderreset` | 117396-117398 | band gig: the first player is reset in the warm-up, the others wait until cancelled by hand |

**`tagfriendsleft` and `designerfriends` end a friendship gain that players got by a bug.**

## Causes and fixes

- **tagfriendsleft.** The player who joins gets the friendship entry; `PlayTagSituation.RemovePlayer` clears only the one who leaves. When the earlier one leaves first, the entry of the other stays: 70 short-term and 5 long-term an hour (shipped tuning). The fix clears the entries of those who stay towards the one who left, only entries with tag's amounts.
- **designerfriends.** `ShowOpportunityDialog.Run` calls `AddRelationshipUpdate` with 50 and 1. That method pays the amounts every hour, and nothing ever takes the entry back. EA's own text in the tuning file reads "STC delta for accepting renovation" and "LTR delta for accepting renovation"; the texts of other hourly amounts say "per hour". So: one gain. The fix takes the entry out right after EA adds it and pays its amounts once by EA's own lines.
- **tagwaitall.** The next round starts only from a "done" report that makes the count full. When the last one drops out, no report comes. If he was not the hunter and all others have finished the round, we call EA's report once with the right count. When the hunter leaves, EA ends the round itself; unchanged. When the prey leaves, EA only picks another prey, so that case counts too.
- **firepitexit.** `FirePitPosture.OnExitPosture` never calls `SittingPosture`'s. The three lines of the base run after EA's. More classes of this kind: `GxSeatLeft` and one small hook class each.
- **fightlockleft.** EA marks thrower and target; the target's mark goes only when his own catch or wait begins. At EA's one-minute alarm we look for a mark nobody will take off: no throw or catch of his own, no throw at him in any queue, and he is not still walking to his place (EA marks him for that walk). Seen at two rounds in a row, it goes. The two rounds are our choice.
- **gigleaderreset.** Only the first player gives the sign. When he is taken off before the first note and the next one already waits, we call EA's `EndGigSession`, as EA does when the first player is cancelled. If the next one is still on his way, he leads, as today.

## Old saves

`SocialComponent` is saved with its entries, so leftovers survive a save. One Sim minute after a world load, one pass removes entries of exactly these two kinds whose two Sims are in no running game of tag together, or whose designer has no accepted job for that client. Friendship already gained stays.

An entry carries no mark of its origin. We tell it by "friendly" and both amounts. Read by script from all 5727 tuning files of the game's gameplay package: 17 classes add such entries, and no other one uses either pair (70/5, 50/1), the trampoline's halved amounts (10/2.5) included. When a mod has changed tag's or the designer's amounts, the pass leaves that kind alone: changed amounts can be those of another activity. The entry of a job that still runs stays until the first load after the job.

## Limits

- `tagwaitall` keeps its list of who is done in memory: a round in progress during a load is left to EA.
- A mod that gives another activity exactly 70/5 or 50/1 would lose that entry at a load.
- Fire pits only: the other classes that leave out the base call in `OnExitPosture` (bed, hitching post, cat bag, bar, treehouse, fairy house, cane, backpack, jetpack, hoverboard) come straight from `Posture`, or from a bed base without a version of its own, and `Posture`'s is empty.
- `designerfriends` pays at each accepted job. EA offers the window only until the job is accepted and has no way back, so a job pays once.

## Tests

Queue `groupexit-1223`: `<switch>-force`, off `BROKEN`, on `FIXED`. Queue `groupexit-saveload-1223`: one save and one load, leftovers gone, another activity's entry kept. The repros build the case by hand: no accept window or job (`designerfriends`), no real seat, throw or gig.
