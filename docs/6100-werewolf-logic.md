# 6100. Werewolf logic fixes (wolfpackend, topdogloser, dyingbite, hunterstormtest, gathererhunt, exwolfmotive, 2026-12-22)

Status: `gathererhunt` proven in game 2026-12-23 (off BROKEN, on FIXED, errors 0). The results of the other switches are in the PR. Source `mods/ts3fixes/src/WerewolfLogic.cs`, checks in `WerewolfLogicChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value
changes and no player order is touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `wolfpackend` | `kWolfPackEnd` | on | 50200 / 50201 / 50202 |
| `topdogloser` | `kTopDogLoser` | on | 50203 / 50204 / 50205 |
| `dyingbite` | `kDyingBite` | on | 50206 / 50207 / 50208 |
| `hunterstormtest` | `kHunterStormTest` | on | 50209 / 50210 / 50211 |
| `gathererhunt` | `kGathererHunt` | on | 50212 / 50213 / 50214 |
| `exwolfmotive` | `kExWolfMotive` | on | 50215 / 50216 / 50217 |

50218-50219 are spare. All code claims below are [verified, decompiled].

## wolfpackend

The leader's `Terrain.WerewolfHuntTerrain.Run` pushes a hunt on every pack member. The hunts have no
`LinkedInteractionInstance`, so EA's queue cleanup does not end them with the leader's.

- A follower ends only on `LeaderComplete` or while `Leader.HasExitReason()` is true. `LeaderComplete` is set only when the
  leader's own time runs out. The leader's exit reasons are cleared by its next interaction. So a leader that is cancelled,
  finds no huntable lot, is reset, or ends by the low-detail cap in `DoLoop` can leave its followers hunting with no end. The
  follower's own time limit is never tested.
- A follower without a lot waits in `RouteToSelectedLocation` with `Sleep(0)`. That wait tests only the leader, so a player's
  cancel on the follower does nothing. If the leader finishes during it, the next line reads `RouteLot.LotId` of a null lot.

Fix:
- The leader's `Cleanup` ends the followers it left hunting with EA's `InteractionQueue.CancelInteraction`, as EA does for
  linked interactions. A running hunt gets `CanceledByScript`; a queued one is removed.
- A follower without a lot returns to its own `DoLoop`. The loop tests every exit reason, a player's cancel included, and asks
  again for the lot.

The followers' hunts were pushed by the leader's hunt, so ending them overrides no player order.

## topdogloser

`SocialCallback.AfterFight` gives Top Dog to a werewolf actor that wins, `else` to any werewolf target. The else branch does not
test who won, so a werewolf beaten by a Sim that is no werewolf gets the winner's moodlet. Fix: `Buff.ShouldAdd` refuses Top Dog
for that loser during that call, so no moodlet notice or `kGotBuff` event is sent. A moodlet from an earlier win stays.

## dyingbite

`Urnstone.KillSim.Run` calls `SetDeathStyle` and then removes every buff. `BuffOnceBittenTwiceShy.OnRemoval` and
`BuffVampireBite.OnRemoval` turn a Sim without an occult whatever ended the buff. A bitten Sim that dies becomes a werewolf at
once, or gets `TurnIntoVampire`, whose `Cleanup` adds the vampire even when it is cancelled.

Fix: no turn for a dying Sim. The test is the one `BuffManager.AddBuff` uses to refuse buffs: a death style is set and the Sim is
not a ghost yet. The vampire bite's alarm is still removed. A Sim that is saved from death keeps its old form and the bite is gone.

## hunterstormtest

`WeatherStone.SummonWeather.Run` changes a werewolf with `TransformationToWerewolf...RunInteraction()`, which runs no Test.
Pregnancy blocks the change everywhere else: the pie menu, `ForceTransformation`, Practice Fight and the Voodoo Doll.

Fix: the summon's own Test (also used for Join) fails for a pregnant werewolf in human form and shows EA's "cannot transform
while pregnant" text. Swimming is not tested here, because the walk to the stone leaves the pool first.

## gathererhunt

`DetermineCollectiblesFound` adds `GathererTraitWerewolfHuntObjectQualityModifier` to a local that nothing reads afterwards. The
tuning comment says it is added to the quality of the object found. Fix: it is added to the rarity band from
`GetIndexFromWeights`, clamped to the last band.

On by default since 2026-12-23. The code default is 1, but EA's tuning XML sets 5, on a scale of 3 bands (metals, gems) or 4
(insects). The number is EA's and used unchanged. What gets bigger for the player: every find of a Gatherer comes from the best band, so
his hunts pay more. It was off because of the size of that change; EA's own tuning comment asks for it. Other Sims' hunts are unchanged.

## exwolfmotive

`Motives.SimIsAWereWolf` returns true for the wolf form's trait or for a maxed Lycanthropy skill. A cure does not remove the
skill, so a cured Sim keeps the slower Bladder, Fun and Energy (and the matching gain multipliers) for life. Fix: only a Sim that
is a werewolf. A werewolf in human form keeps the perk. The extra test runs only when EA's answer is yes.

## Checked and not built

| Lead | Result |
|---|---|
| Practice Fight partner waits forever, and 17 siblings | False. `InteractionQueue.CleanupInteraction` cancels the linked interaction whenever the other side leaves the queue, for any reason, and a reset resets it. Practice Fight sets the link. Of the siblings, the two-Sim ones set it too (barista bar, shopping register, treehouse, soccer goal, large dog bath, love tester, fairy house, cat wall toy, serenade, Bonehilda chat, hug); the rest have one Sim or belong to a situation (stereo, karaoke repairs, city hall, snake charming, follower pick-up wait). |
| Other waits on another Sim's state (karaoke, jam, tattoo chair, bar, hospital) | Not the same bug. The karaoke backup singer's state ends with the other singer's cleanup; a jam player is let go by the controller's next section; the tattoo chair waits for its own dialog, the bar for its own animation event, the hospital for the partner to leave the building. |
| Toddler werewolves forced to change | False. EA's interaction tuning allows `TransformationToWerewolf` for child to elder (`C,T,Y,A,E`), and `ForceTransformation` runs that Test. |
| Full-moon alarm retries for a werewolf that cannot change | Not worth a hook: one small Test every 5 sim minutes for one Sim. Removing the alarm would lose the change when the block ends that night (a birth, leaving a pool). |
| Hunt lot list rebuilt at every step | Not worth a hook: one pass over the lots per walk of up to 100 m, about ten times in a hunt. A cached list could also miss a greeting that changed. |
| Full-moon test in the Energy motive before the occult tests | Not worth a hook: one short engine call, and moving it means replacing all of `Motive.UpdateMotiveWithDecay`. |

`moodferalgate` and `moodlerpgate` (docs/5201) gate the mood path into `ForceTransformation`. Nothing here overlaps them.

## Works with

- `werewolfbiteelig` (docs/2068) swaps `BuffOnceBittenTwiceShy.OnRemoval` too. The swaps chain; it covers ghosts, this one the
  moment of death.
- `werewolffind` swaps the three `Found...` methods, not `GetIndexFromWeights`.
- `wolfbladder` corrects the multipliers; `exwolfmotive` only decides who gets them.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does |
|---|---|
| `wolfpackend-force` | Queues EA's follower hunt on an NPC and ends the leader's hunt before it chose a lot. |
| `topdogloser-force` | Calls EA's `AfterFight` with a winner that is no werewolf and a werewolf target. |
| `dyingbite-force` | Gives two NPCs the two bites, then sets the death style and removes the buff in `KillSim`'s order. |
| `hunterstormtest-force` | Runs the summon's Test for a werewolf NPC with a `Pregnancy` object. |
| `gathererhunt-force` | Calls `GetIndexFromWeights` for a Gatherer with every weight on band 0. |
| `exwolfmotive-force` | Calls `SimIsAWereWolf` for an NPC that is no werewolf with a maxed Lycanthropy skill. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes back every occult,
trait, skill, buff and field set for the test.

`gathererhunt-force` ran on 2026-12-23: a find with every weight on band 0 came from band 0 with the switch off and from band 2, the best, with it on.

Run r22-q5 (2026-12-22), after which two steps were corrected (not run since):
- `wolfpackend-force`: EA refused the follower's hunt (`queued: false`), so nothing ran. `Definition.Test` looks at the kind of ground at the click point,
  and a hunt made for a pack member has no click: the point is (0, 0, 0) [verified, decompiled]. That the ground there was the reason in that world is
  [inferred]. The step now gives the hunt a point on grass, tells EA's reason when it is refused, waits until the follower hunts, and prints as `eaPush`
  what EA's own push would get. LEAD: where `eaPush` is no pass, EA's pack members never follow their leader's hunt at all, and this switch has nothing to do.
- `dyingbite-force`: off BROKEN. The agent then did not answer within the runner's limit at `undo`. The game itself ran on. [inferred] curing the new
  vampire rebuilds all outfits. `undo` works in a task of its own now, and the repro waits for its end (`op idle`).
