# 12596. What a Sim just did is something to talk about (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2251b). Source `mods/ts3fixes/src/ActionTopic.cs`, check in `ActionTopicChecks.cs`. No tuning file changes, no hook, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `actiontopic` | on | 120787 actions given a topic |
| | | 120788 names not found (pack or store item not installed) |
| | | 120789 errors |

## How EA does it

An interaction's tuning can name a topic (`ActionTopic`). `Sim.LoopSim` notes the last interaction that has one (`SocialComponent.SetLastInteractionToTalkAbout`). While it runs, and until 20 minutes (`kMaxTimeToTalkAboutActionAfterFinishing`) after the Sim's last interaction ended, `SimActiveTopics.BuildUpSortedTopics` gives that topic to whoever talks with this Sim. Each topic holds one talk, made for Sims on their own only (`auto="True" udo="False"`), with its own trait rules.

## Cause

All 4,128 interaction tunings of the game were read **[measured]**: 134 name a topic. Nearly all belong to the base game. No fishing interaction has one, so "Catch Anything?" only comes up for Insane Sims. Of the instruments only `Guitar.Play` and `Piano.Play` have one: no drums, bass or laser harp, no performance, no playing for tips. Stealing (`BurglarSituation.Stealing.Steal`, `StealCandy`) names `Action Read Newspaper`, a copying slip: after a burglary Sims ask "Any Interesting News?".

## Fix

At each world load these get the topic of their own relatives. EA's value is kept and comes back when the switch goes off; an action a mod gave a topic keeps it.

| Topic | Talk | Rows | Interactions |
|---|---|---|---|
| `Action Fish` | "Catch Anything?" | 4 | `FishAutonomously`, `FishHere`, `FishWithSelectedBait`, `WishingWell+FishHere` |
| `Action Music` | "Compliment Music" | 32 | `BassGuitar+Jam`, `BassGuitar+Perform`, `BassGuitar+PerformGig`, `BassGuitar+PerformGig+PushDefinition`, `BassGuitar+Play`, `BassGuitar+PlayForTips`, `Drums+Jam`, `Drums+Perform`, `Drums+PerformGig`, `Drums+PerformGig+PushDefinition`, `Drums+Play`, `Drums+PlayForTips`, `Guitar+Jam`, `Guitar+Perform`, `Guitar+PerformGig`, `Guitar+PerformGig+PushDefinition`, `Guitar+PlayForTips`, `LaserHarp+Jam`, `LaserHarp+Perform`, `LaserHarp+PerformGig`, `LaserHarp+Play`, `LaserHarp+PlayForTips`, `Piano+Jam`, `Piano+Perform`, `Piano+PerformGig`, `Piano+PerformGig+PushDefinition`, `Piano+PlayForTips`, `Subway+PlayForTips`, `Subway+PlayForTips+ItemDefinition`, `Violin+PerformComposition`, `Violin+Play`, `Violin+PlayForTips` |
| `Action Repair` | "Admire Handiness Skill" | 21 | `BrainEnhancingMachine+RepairBrainEnhanceingMachine`, `ElectroDanceSphere+RepairEDS`, `FootMassageChair+Repair`, `GumballMachine+Repair`, `HotTubBase+RepairHotTub`, `Jukebox+RepairJukebox`, `KaraokeMachine+RepairKaraokeMachine`, `NectarMaker+Repair`, `PetFeedingStation+Repair`, `PinballMachine+Repair`, `PinballMachineDecades+Repair`, `RepairableComponent+ServoBotRepair`, `RoutineMachine+Repair`, `ScienceResearchStation+RepairStation`, `SleepPodFuture+Repair`, `TattooChairAdvanced+Repair`, `TattooChairReal+Repair`, `TimeMachine+Repair`, `VendingMachine+RepairVendingMachine`, `WallMountedSpeaker+RepairSpeaker`, `WashingMachine+Repair` |
| `Action Sleep` | "Ask if Sim Slept Well" | 8 | `ActorTrailer+Sleep`, `Altar+Sleep`, `BedDreamPod+DreamPodSleep`, `FairyHouse+Sleep`, `SleepingBag+Sleep`, `SlumberParty+SlumberPartySleep`, `StasisChamber+EnterStasisSleep`, `Treehouse+Sleep` |
| `Action Homework` | "Good Job!" | 2 | `Homework+DoHomeworkWith`, `Homework+GetHelpWithHomework` |
| `Action Game` | "Ask About Game" | 35 | `ArcadeMachineBase+PlayGame`, `BBallHoop+PlayTogether`, `BlackjackTable+PlayBlackjack`, `CocktailTableArcadeMachine+PlayGame`, `CocktailTableArcadeMachine+PlayGameWith`, `Dartboard+PlayWith`, `Dartboard+PlayWithGroup`, `DominoTable+PlayDominoes`, `DominoTable+PlayDominoesWith`, `GnubbField+Play`, `HackySack+PlayHacky`, `HackySack+PlayHackyWith`, `PinballMachine+Play`, `PinballMachine+PlayWith`, `PinballMachineDecades+Play`, `PinballMachineDecades+PlayWith`, `PingPongTable+PlayJuicePong`, `PingPongTable+PlayPingPong`, `PokerTable+PlayPoker`, `PoolTable+PlayPool`, `PoolTable+PlayPoolAlone`, `PoolTable+PlayPoolWith`, `RouletteTable+PlayRoulette`, `Shuffleboard+Play`, `Shuffleboard+PlayWith`, `SkeeBall+PlaySkeeBall`, `SlotMachine+PlaySlots`, `SoccerBallObject+PlaySoccer`, `SoccerBallObject+PlaySoccerWith`, `Stadium+PlayCollegiateSport`, `Tablet+PlayGameOnTablet`, `VideoGameSystemBase+PlayVideoGameSystemOnline`, `WhackASupernatural+Play` |
| `Action Read` | "Ask About Book" | 2 | `AcademicTextBook+StudyFromBook`, `Sim+ReadSomethingInInventory` |
| `Action Athletic` | "Compliment Athleticism" | 4 | `AthleticGameObject+WorkOut+StrengthDefinition`, `MartialArts+Spar`, `TrainingDummy+Train` |
| `Action Watch TV` | "Ask About Show" | 1 | `MovieScreen+WatchMovieAutonomously` |
| `Action Antisocial` | "What on Earth Are You Doing?!" | 2 | `BurglarSituation+Stealing+Steal`, `StealCandy` |

Left out: naps (EA left its own out), trainers, magic repairs, children's play.

EA's own limit stays: the 20 minutes count from the end of the last interaction of any kind, so a busy Sim can be asked a little later than that.

## Result (solo-2251b, Bridgeport, simler90's core)

A housemate "just did" each action (the note `Sim.LoopSim` makes was set by hand); then the game's own `BuildUpSortedTopics` and `ActionAvailabilityData.Get` were asked.

| Just done | off | on |
|---|---|---|
| guitar (EA's own) | Compliment Music | Compliment Music |
| fishing | nothing | Catch Anything? |
| drums | nothing | Compliment Music |
| pool | nothing | Ask About Game |
| hot tub repair | nothing | Admire Handiness Skill |
| burglary | Any Interesting News? | What on Earth Are You Doing?! |
| settings changed / names not found / errors | 0 / 0 / 0 | 111 / 0 / 0 |

"Catch Anything?" passes the game's test for a Sim acting alone. Ordered, it ran and was taken as Friendly. A Sim choosing it by itself after a real fishing trip was not watched.
