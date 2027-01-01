# 12686. Three orders that are taken and then die (2027-01-01)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ChildStage.cs` (checks: `ChildStageChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game of one kind: the order is open to a Sim, a later step of the same order is not, and nobody tells the player. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `childorderseat` | on | 122480-122482: orders of children without a wait (off) / children who wait for the meal (on) / errors |
| `pregnantstage` | on | 122490-122492: stage offered to a pregnant Sim (off) / refused with the text (on) / errors. Every look of the menu counts |
| `childtiehorse` | on | 122500-122502: horse without a bridle offered to a child (off) / left out (on) / errors. Every look of the menu counts |

## What happens

- **Ordering from the waiter of a food synthesizer** (`FutureFoodSynthesizer`, four orders, at the table and at the waiter). All four are open to children. Each hands the order to the waiter and then pushes `WaitForFood`, whose tuning says teen and older. `PushAsContinuation` refuses it. The waiter brings the meal and the family pays for it where it has a price, but only `WaitForFood` pushes `Eat`. The child does not eat.
- **Set Up Stage** (`ShowStage.SetupStage`) by a visibly pregnant Sim with a DJ booth and the skill for it. `PerformTheShowAsDJ` and `PerformTheShow` are closed to her (`DisallowedIfPregnant`), setting up is not. She builds the stage, `StartTheShow` is refused, and `CleanUpStage` clears it away. No message.
- **Tie Up at a hitching post** by a child (`HitchingPost.TieUp`, ages child and older). A horse without a bridle gets one first (`Saddle.SaddleHorse`, teen and older). That is refused and the order ends. With a bridled horse it works.

## The fix

- `childorderseat`: when a child orders, `WaitForFood` is opened for children. This changes the loaded rule of that one action in memory; only these four orders use it. The waiting picture for an ordinary chair (clip `a_seated_idle_breathe_x` of the graph `synthesizerwaittables`) has no child's form in the game's files, the ones for standing and for a bar stool have. So a child does not use that graph but waits in the game's own sitting pose. The end of the wait and the push of `Eat` are as in the game. The picture of placing the order has a child's form for a chair.
- `pregnantstage`: the menu question of Set Up Stage also asks the rule of the show that would follow (the gig of a performer who has one on this lot, else the DJ show), and answers with the game's text "This interaction cannot be performed by a pregnant Sim."
- `childtiehorse`: horses without a bridle are left out of a child's list. When no horse is left, the order is greyed out with the game's text "{Sim} is not old enough to use this yet."

All three read the loaded tuning. If a tuning mod already opens the later step, the last two do nothing. For the first the age rule is then left alone, but a child still waits in the sitting pose, because the waiting picture for a chair has no child's form.

## Not covered

- Signing up for a SimFest is open to a pregnant Sim too, although the host's question is not. She may have had the baby by then, so it is left alone.
- When the game itself gives the order (her turn at a SimFest, the stage door of a venue, the start of a gig), it is refused without a text and no stage is built.
- A child who orders on a bar stool is shown with a grown-up's ordering movement, as before.
- If the wait is over before the meal comes (an hour), the meal stays on the table, as for grown-ups.

## Test

`childorderseat-force`, `pregnantstage-force` and `childtiehorse-force`, in any town. There is no food synthesizer and no waiter in the first: the game's step that looks for one runs and finds none, then the order to wait is given to a seated child as the four orders do it, and the check puts the meal on the table. The whole way with a real waiter in Oasis Landing is not tested. `synthwaiter` (docs/12326), in a build that has it, ends a wait at once when no waiter has the order, so the check switches it off from "force" to "clean" and then puts it back; the two together are not tested. For the second a stage and a DJ booth are made from their numbers in the catalogue, because a stage cannot be bought; the mark "visibly pregnant" is set for one step. That the stage is built and cleared away is read from the code; the check shows that the game refuses the show. For the third the mark "wears a bridle" is set for one step.
