# 12709. Plumbots: counts and moods that come apart, and residents without chips (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01a and multi-01b). Source `mods/ts3fixes/src/PlumbotKeeps.cs`, checks in `PlumbotKeepsChecks.cs`. No tuning file changes.
Three bugs of the game (Into the Future). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `chipskills` | on | 123270-123272: skills about to be replaced by a fresh one (off) / kept (on) / errors |
| `chipmood` | on | 123280-123282: modes that came apart (off) / put together (on) / errors |
| `townbotchips` | on | 123290-123293: town Plumbots without chips (off) / given chips (on) / errors / of these residents from before, after loading |

## What happens

The game puts every installed chip on again (`TraitChip.AddTraitChipToSim`) when a Plumbot moves into a household, when he gets a new body (arrival of a trip) and, read from code only, after loading a save.

- **Counts of a chip's skill.** `SkillManager.AddRobotOverrideSkill` keeps the skill that is there only when it has points. The skill of a chip is made with the full level and no points, so it is taken away and a fresh one comes. Fish caught, paintings made, plants harvested and the finished challenges with their perks are gone. The Future skill of every Plumbot goes the same way on each new body (`OccultRobot.SetupInstantiatedSim`), with the holo pets he found.
- **Mode of the Human Emotion chip.** A mode is a moodlet and a hidden trait. The chip sets Happy, both parts, only when no mode moodlet is there.
  - After a move (`Household.AddServobotToHouseholdFixup`) all traits are gone and the moodlet is not. The trait stays away: no talks and no face of that mode. The mode cannot be chosen again, because its moodlet is there.
  - Coming home from a trip, a Plumbot who still has his body at home gets the traits of the trip (`SimDescription.MergeTravelInformation`) and keeps his old moodlet, and his chips are not put on again. Happy at home, sad chosen on the trip: the moodlet says happy, the trait sad.
  - On a new body the traits are there and the moodlets are not (none of the three has the travel flag). A sad or angry Plumbot is then happy, and has the talks of both modes.
  - Broke Emotion (low maintenance) takes the mode's moodlet away and brings Happy's back after the repair (`BuffServobotBrokeEmotion`), both times without the trait. He is happy and keeps, say, the sad trait.
- **Plumbots of the townspeople.** The game's services and roles give a new Plumbot chips (`Service.AddRobotTraitChips`). The story action that adds a Plumbot to a household (`AddServoBot`) and the maker of new households (`SimUtils.HouseholdCreationSpec`, 20 percent for each further member in Oasis Landing) do not. That these should have some too is concluded from the other two, the game does not say it.

## The fix

- `chipskills`: a skill with the full level and no points is the chip's already and stays. Everything else is the game's: a skill the Plumbot learned himself goes aside and comes back, and a chip that is taken out takes its skill and counts along.
- `chipmood`: after the chip was put on, both parts are made equal. A mode moodlet from before decides, without one the trait. After the trip home (`BuffManager.LoadBuffsFromTravel`, which the game calls right after the merge) it is the other way round: the trait comes from the trip and is the newer one, so it decides. While Broke Emotion is there he has no mode, so no trait of one either.
  - So that the trait can be trusted after a trip, Broke Emotion takes the mode's trait along and brings Happy's trait back with its moodlet. `brokeemotionmode` (docs/2058, a pull request of its own) does this too. Neither needs the other, and with both on the second finds nothing left to do.
  - A Plumbot whose mode came apart in an older save is put right once the world has loaded, and whenever the chip is put on: the moodlet he shows decides. If he has no body at that moment, only his trait is known, and that one decides when he gets one.
- `townbotchips`: after the household is made, and after the story action, a Plumbot without chips gets them by the game's own method. A core mod that gives chips in the story action comes first, and then nothing is added.
  - Residents from before get theirs once, after loading: from Oasis Landing, in an ordinary household that is neither played now nor the last one that was played (`PlumbBob.sCurrentNonNullHousehold`, which a save made in Edit Town still has), no chip, no slot above the first two, no parents, built by nobody, no skill learned by himself. A Plumbot somebody buys or builds becomes a child of that Sim in the family tree (`PurchaseBot`, `BotMakingStation`), the ones made for the town have no parents. His quality says nothing: the game draws it from 0 to 10 for every new Plumbot (`CASRobotData`). When no played family is known at all, nobody gets any. The game's method adds slots, so nobody is asked twice.
  - When the last chip is taken out of a Plumbot who is there, and when one is bought or built (`Genetics.InstantiateRobotAndGrantPhone`), an empty text is written into a name field of his chip manager. The Sentience chip of the game leaves the same there, and the game does not tell it from no name. That Plumbot is left alone for good, also when his family tree is lost later.
  - How long the chips last: the game destroys all chips of a Plumbot when his body is removed (`Sim.Dispose`, `TraitChipManager.OnSimDisposed`). Only `chipsbodygone` (docs/12215, a pull request of its own) or simler90's core mod keeps them then. This loss writes no mark. The slots stay, so a resident who got his chips here and lost them that way gets no second set; one who had only two slots does.

Not covered: counts already lost. Chips a resident lost with his body (see above). In the load step, a resident out of whom a player took all chips before this fix was there gets a set, when he has no more than two slots and learned nothing. A Plumbot bought before this fix is known only by his family tree. The game clears that when the buyer is deleted with a family in the library, or is too distant a relative of everybody in town; such a Plumbot without chips can get a set when he lives in Oasis Landing in a family that is not the one played last. The mark is not in the copy of a household in the library. The descendants' own hidden household is left alone.

## Test

`chipskills-force`, `chipmood-force` and `townbotchips-force`. The first two make a test Plumbot one step before. No trip, no move and no load are made: the check calls the game's own methods that these run. For the trip home the trait is exchanged by hand, then the game's own step follows. Broke Emotion is added and removed directly, and for the older save the trait is exchanged by hand before the load step runs. For the townspeople, the last played family is set by hand for a moment, and the purchase is the game's step that gives a bought Plumbot his body, not the whole interaction; the family tree is set as the interaction does it. `townbotchips` makes a household with the game's maker, runs the game's story action on it, and adds residents by hand.

## Result (2027-01-01, run multi-01a and multi-01b)

Sunset Valley, simler90's core installed, in one game together with 11 to 13 other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `chipskills` | 50 fish caught and 20 meals made are both 0 after the step of a move and of a new body | 50 and 20. Taking the chip out still takes the skill along |
| `chipmood` | A happy Plumbot loses the happy trait in a move; a sad one has both on a new body; the mood chosen on a trip is lost at home | Mood and trait fit each time. Both go with the chip |
| `townbotchips` | Plumbots of a new household and residents from before have no chips | 3 to 5 chips each. None for one whose chip was taken out, who was built or bought, or who is in the family played now or last; no second set after another load |

Forced: the game's own steps of a move, a new body and the way home were called with test Plumbots. No real trip, move, load or purchase was made.
