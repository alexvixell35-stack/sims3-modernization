# 12679. A cancelled order does nothing, an accepted one works (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2391a, solo-2391b, solo-2391f). Source `mods/ts3fixes/src/CancelCounts.cs`, checks in `CancelCountsChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `epitaphkeep` | on | 122080-122082: texts lost to Cancel (off) / kept (on) / errors |
| `geniedead` | on | 122090-122092: wishes on an idle ghost that end in an error (off) / done (on) / errors |
| `cancelnoeffect` | on | 122100-122102: orders done without the walk (off) / given up (on) / errors |
| `jobback` | on | 122110-122112: beggings that end in an error (off) / carried out without one (on) / errors |
| `ditchgrown` | on | 122120-122122: times a small one could be drawn (off) / was left out (on) / errors |

## What happens

- **Epitaph** (`Urnstone.Engrave.Run`): the answer of the text window is stored as it is. Cancel answers with an empty text, so the epitaph that was there is gone, and Read Epitaph with it. The window can tell Cancel from an emptied text (`nullOnCancel`), but is not asked to. It also greys out OK while the box is empty, so Cancel was the only way to take a text away on purpose.
- **Raise the dead** (`OccultGenie.MakeWish.RessurectSim`): after the choice the game asks what the ghost is doing and reads the answer without a null test. A ghost in the world that stands idle has no current action, so the wish ends in an error. It is not spent.
- **Walks without a result**: `TeenParty.BreakUpParty`, `JuiceKeggerParty.BreakUpParty`, `FeastParty.CallPartyToEat` and `ImaginaryDoll.Apologize` walk first and go on whatever the walk says. Cancelled or blocked, the guests are still sent home, the meal begins, the doll forgives. Our own copy for `teenpartybreakup` (docs/587) did the same.
- **Old job back** (`SocialCallback.BeggedForJobBack`): all former jobs are read as `Career`. A former profession or registered self-employment is none, and when it comes before the right job the loop ends in an error. The test that offers the social reads the list correctly.
- **Doorbell ditch** (`Door.PrankDoorbellDitch.Run`): the one who answers the door is drawn from all household Sims at home, babies and toddlers included. The tuning of the answer allows children and older only, so the game refuses it, and the prank ends without its moodlets, sound and "recently pranked". The flaming bag and the eggs draw from `ChildOrAbove`. docs/582 had left this open because it "would change who reacts": it does not, the small ones never could.

## The fix

- `epitaphkeep`: during Engrave the window is asked to tell Cancel apart, and then the old text is put back. So that a text can still be taken away, OK stays on for an empty box (the window has a rule for that, `NoneAllowEmptyOK`, which the marker of a seasonal lot uses in the same way) and clears the epitaph.
- `geniedead`: when the chosen ghost is idle the game's part ends at the window, as if nobody was chosen, and the rest is done by our code with the same steps and calls.
- `cancelnoeffect`: the walk is made before the game's code. Without it, or after a cancel, the order ends. When the Sim has arrived, the game's own code runs and finds him there. The call to the feast has one exception: a dish in the middle of a table with chairs all around, or in a blocked corner, has no free place within the 1 m the game asks for. Then the host walks to a place within 4 m in the same room and calls from there.
- `jobback`: only when a former profession is in the way, the old job is asked for directly, with the same window for the player. When the boss has changed his job in the meantime and nothing in the list fits, nothing happens, as in the game without a profession.
- `ditchgrown`: during the prank and in the test of its menu entry, somebody below child does not count as at home. With only such a one there the menu says that nobody is home, and a prank on its way ends as at an empty house (docs/582, `prankditchempty`). For this `Sim.IsAtHome` has a hook; outside the prank it returns the game's answer at once.

The hooks go around the ones that are there already (`GhostLife.cs`, `EpBatch4bLogic.cs`, `CloudedRabbitHoleHousehold.cs`, `Batch582Logic.cs`); those are not changed.

## Not covered

- A doll with no free place 0.7 m around it cannot be apologised to until it is moved. In the game the apology went through from anywhere.
- A cancel after the Sim has arrived, during the animation, still has its effect.
- A guest who walks away between the two walks makes the second one longer; a cancel in that moment still counts as before.
- A bird that imitates the doorbell (`MinorPetBirdLarge`) may also pick a toddler. Nothing is lost there but the answer.
- Epitaphs already lost do not come back.

## Test

`epitaphkeep-force`, `geniedead-force`, `cancelnoeffect-force`, `jobback-force` and `ditchgrown-force`. Cancel in the epitaph window and the choice of the ghost are given by the check, without a window; that OK is on for an empty box is not checked. The genie's own show (animation, lamp, event) is left out, because it waits. The parties exist only for the length of the order, and the target stands where nobody can walk to: a blocked walk, not a player's cancel, which takes the same way. The feast is also called once to a dish with no free place beside it, if the home has such a spot; the line says `none found` if not. The doll has no game check. In `ditchgrown` the draw falls on the toddler whenever the game would let it.

## Result (2027-01-01, runs solo-2391a, solo-2391b, solo-2391f)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `epitaphkeep` | Engrave is opened on a stone with a text, then Cancel | The text is gone | It is still there |
| `geniedead` | The wish to bring back a ghost who stands idle | An error, she stays dead | She lives |
| `cancelnoeffect` | Three party orders with no way to their target | All three still take effect; a guest is sent home | None does |
| `jobback` | Asking for the old job back, with a profession held before it | An error, no job | The job is back |
| `ditchgrown` | The teen rings, and the draw for who opens falls on a toddler | Nobody comes, no moodlet; offered with only a toddler at home | A grown Sim comes, the moodlet is there; not offered |

Forced. In the test of `ditchgrown` the teen was greeted on the lot once the order had begun: as a stranger she found no way to the place at this house's door. Not seen in a natural run.
