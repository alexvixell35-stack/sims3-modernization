# 11603. Family ties and swimmers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TiesAndPools.cs`, checks in `TiesAndPoolsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `siblingsafterparents` | on | 103090 / 103091 / 103092 | brothers and sisters stay family when their parents are deleted from the town |
| `stepfamilyrules` | on | 103093 / 103094 / 103095 | a step-parent may invite the child over and send it to bed or to its homework, and nobody runs down a step family as "your family" |
| `dipperlistnull` | on | 103096 / 103097 / 103098 | a skinny dipper who is gone leaves the pool's list, and a missing one stops nobody |
| `breathown` | on | 103099 / 103100 / 103101 | in the breath contest each Sim's own state counts |

103102-103119 are spare.

## siblingsafterparents

- Cause: siblings are worked out from the parents and kept only as a copy. Deleting the first parent throws the copy away, and after the second one there is nothing left to work it out from.
- When: The parents' household is deleted in Edit Town while the grown children live elsewhere. They are no longer family and may flirt, and each stands alone in the family tree.
- Fix: the children are noted before a parent is removed. When two of them have no parent left and are no longer siblings, EA's own `AddSibling` writes them down as such; EA uses it for siblings without parents. It is EA's list and EA saves it. As long as one parent is left nothing is written and nothing is asked: EA's question fills the copy of the Sim it is asked about, and a copy filled between the two deletions would leave only one of the two knowing the other. Such a half tie is mended too.

## stepfamilyrules

- Cause: three rules ask for blood relatives only. Everywhere else (`Sim.IsRelated`, the family hug, all rules for romance) step family is family.
- When: A step-parent who lives apart: a grandparent may invite the child over, he may not.
- Fix: only while one of the three rules asks, `Genealogy.IsBloodRelated` also says yes to EA's own `IsStepRelated`: parents who are married now. All other limits of the rules stay.

## dipperlistnull

- Cause: a dipper who is deleted in the water stays on the pool's list, and the next question for his posture has no Sim to ask.
- When: From then on every child or teen who comes to the lot causes a script error, and everything else that waits for his arrival is skipped.
- Fix: `SwimmingInPool.OnSimDestroy` takes the Sim off the list, as getting out does. Entries without a Sim are removed before the list is used, for pools and hot tubs.

## breathown

- Cause: the count of rounds looks at the traits of the Sim it is made for, but at the moodlet of the one who asked.
- When: A buzzed Sim asks for a breath contest: both get the ten extra rounds.
- Fix: EA's count runs with the Sim it is made for. The higher athletic skill still wins, and at a tie the one who asked (question U2 of the leads file: EA's rule, kept).

## Overlap

- `genealogycycle` and `spouseunlink` (docs/191) hook other methods of the same class. A deletion with both of them on runs through all three.
- simler90's core mod changes `Genealogy.Expand` and the two uncle questions; none of the methods here, and no result of them is corrected.

## Looked at and left alone

- Half-siblings: when the parent they share is deleted and one of them has another parent left, EA has no place to write it down. `AddSibling` would make them children of that other parent.
- A swimming dog who drops off the pool's list is `dogswimaroundlist` (in the mod already). Plumbots with one love chip: `botlovechipboth` (`fix/plumbotfixes`).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
