# 12172. Orders to several Sims of a family (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FamilyGroup.cs`, checks in `FamilyGroupChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Groups and children.** `GroupingSituation.CanStartGroupingSituation` refuses children, toddlers and pets. "Go Here With" (`Terrain.GoHereWith.AllowGroupingSituation`) therefore makes no group at all when one of the Sims who came along cannot join. The visits to a home or community lot, apartment shells, shows, the subway and the hover train call `StartGroupingSitatuationWithFollowers` without that test.

**What the group decides.** For a Sim in a group, `VisitCommunityLotWith`, `VisitLotWith` and `GoHereWith` fill no list, and `GetFollowersFromSelectedObjects` returns the members of the group.

**The Loner's limit** is 4 (`kNumSimBeforeLonerQuits`, shipped tuning file), so the test applies from five in the group on.

**Pupils.** EA's list for "Do Homework With..." has only Sims on the same lot, of the same age, with unfinished homework. That stays: children with children, teens with teens.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `groupkidsalong` | on | 113100 / 113101 / 113102 | after an outing with children or pets no group of the adults alone is made, so the next order can take all of them |
| `lonerfamily` | on | 113103 / 113104 / 113105 | a Loner of the household stays with his own family in a group of five or more |
| `rockwithone` | on | 113106 / 113107 / 113108 | "Rock with..." on a rocking chair takes the one little one who is free |
| `homeworkall` | on | 113109 / 113110 / 113111 | "Do Homework With..." lets you tick everybody in its list, and all of them come |

113112-113129 are spare.

## groupkidsalong

- Cause: after an outing the Sims who came along become a group. Children and pets cannot be in a group, so it is made of the teens and adults only. While it lasts, "with group" shows no list to choose from and takes only the members.
- When: A mother takes father, son and dog to the park with one order. The next order takes only the father along; son and dog stay in the park, and each needs an order of his own.
- Fix: in `StartGroupingSitatuationWithFollowers`, which all of them call, no group is made when a child, toddler or pet was chosen for the outing, as in "Go Here With". Outings of teens and adults only are not changed, nor is a group that exists already. EA's test in "Go Here With" also makes no group when a grown-up companion refuses; that part is not copied. The price: a family outing with children or pets has no group, so no group actions such as "eat with group" in one click; the list to choose from appears in their place.

## lonerfamily

- Cause: every 15 minutes a group is checked. The tests for work, energy and mood ask first whether the Sim is one the player does not control; the Loner test stands before them and does not ask.
- When: A household of five with one Loner goes out together: at the first check he drops out, and later orders to the group leave him behind. When he leads the group, somebody else becomes the leader.
- Fix: a Loner whom the player controls stays when somebody of his own household is in the group. A Loner in a group of strangers or friends only leaves as before, and so do Loners the player does not control. The other reasons to leave are tested as before.

## rockwithone

- Cause: the list to choose from leaves out little ones who may not be picked up, and is not shown when one is left. But the order remembers a child only when he is the only one on the lot, so here it knows nobody and ends at once without a word.
- When: Your toddler and the toddler of a guest whom your Sim does not know well are on the lot.
- Fix: when EA shows no list and the order knows no child, it is given the one who is free. The list, where it is shown, allows one tick: the order used only the first one ticked.

## homeworkall

- Cause: the menu text of the order is the one for several Sims and the class has a list for them, but the menu allows one tick and the order goes to that one only.
- When: Three brothers and sisters of one age do their homework: two or three orders each evening.
- Fix: the menu allows as many ticks as there are Sims in EA's list. After the first one has his order, each of the others gets the same one: fetch your homework and work beside this Sim. One tick works as before. Sims who do homework on their own accord are not changed.

## Overlap

- `groupfollowback` (#1762) brings back a rider who loses the trip on the way there. `groupkidsalong` is about the next order after the arrival. #1762 works on the trip (`GoHereWithSituation`), not on the group (`GroupingSituation`); no method in common, and both can be on.
- simler90's core mod has its own `GroupingSituation.StartGroupingSituation`, `DoesGroupingSituationExistForFamily` and `VisitCommunityLot.Run`. The first refuses children and pets in the same way, so the fault is there with that mod too. The hooked methods are EA's in both.
- `visitarrive` and `visitcar` (released) call `StartGroupingSitatuationWithFollowers` themselves and get the same test.

## Looked at and left alone

- "Eat outside with": a companion who has his food and is then called off counted twice. Already released as `eatoutsidecount` (docs/569).
- A companion who refuses the "Eat outside" order at the start is still waited for: the refusal was not traced to a case in the game.
- "Study with group" is not offered when one member is no student: not part of this change.

## Repros

`homeworkall-force` gave no verdict in its first run in game: three seconds after the setup the first pupil no longer had his homework in his pocket. Homework is exempt from the rule that destroys what an unplayed Sim is given, so that was not the cause; most likely he took it out to work on his own accord (not proven). The setup now switches that off for the three test pupils and checks each pocket, orders a Sim gives himself don't count as told any more, and the order to the second pupil is waited for (up to 180 s, a number of our own).

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
