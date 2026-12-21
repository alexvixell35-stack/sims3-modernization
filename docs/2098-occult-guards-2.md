# 2098. Occult guards 2: mummy summon with six or more jars, duplicate plumbot listeners (`mummyjarcount`, `plumbotlistenerdup`)

**Status:** built from code 2026-12-18, default off, NOT RUN in game. Branch `fix/occultguards2`. Counters 10031-10040 (reservation `fixes-10031`, taken with `registry.ts reserve fixes --at` past the full blocks; 10038-10040 are spare). Selftest: `tools/selftest/occultguards2`.

## 1. What players see

- **Mummy summon.** A Sim who carries six or more canopic jars is offered "summon mummy" at a sarcophagus, but the summon always fails. Five of the jars then stay marked in use.
- **Plumbot listeners.** Every plumbot (with an idle face effect) that is instantiated registers two conversation-end listeners and two mood handlers, and each later instantiation adds one more listener. Every listener runs the robot's `OnConversationLeft` (an alarm reset and a face update) at every conversation end anywhere in the world. The listeners outlive the robot occult, because `OnRemoval` removes only one of them.

## 2. Cause [verified, decompiled]

- `Sarcophagus.GetMummyIngredients(sim, setInUse)` adds every canopic jar in the inventory to its list and never stops at five. It marks the first five in use when the count reaches five. `DoesSimHaveAllMummyIngredients` tests `>= 5`. `SummonPlayableMummy.Run` returns false unless the list holds exactly five, and its `Cleanup` releases the jars only when it holds exactly five.
- `OccultRobot.SetupInstantiatedSim` calls `base.SetupInstantiatedSim`, which runs `SetupSimHandlers`. That method adds the `kLeftConversation` listener and the `RobotMoodChanged` handler when `mLeaveConversationListener` is null. `SetupInstantiatedSim` then adds both again with no guard, so the first listener is overwritten in the field and never removed. The field is persisted on the description's occult, so on each later instantiation `SetupSimHandlers` skips and the unguarded add registers one more listener while the old one stays. EA guards the sibling case in `OccultImaginaryFriend.SetupSimHandlers` with `EventTracker.ContainsListener`.

## 3. Fix (default off)

- **`mummyjarcount` (`kMummyJarCount`).** A step of the shared `GetMummyIngredients` hook (`SarcJarsShared.cs`, also used by `canopicjars` of #1139, which fixes the same bug): EA's body runs once, unchanged (it marks the first five in use when asked), and the step cuts a list over five to those five. Each step decides from EA's count behind its own switch, so this PR works alone and both count right together (in the int build the two separate hooks chained, and the inner trim hid the case from the outer one). With four or fewer jars the result is EA's. With the switch off, EA's call runs unchanged and a list over five is counted.
- **`plumbotlistenerdup` (`kPlumbotListenerDup`).** After `OccultRobot.SetupInstantiatedSim`, when the robot's field listener is registered, every other `kLeftConversation` listener whose delegate is this robot's `OnConversationLeft` is removed. Every `RobotMoodChanged` handler of this robot past the first `UpdateFacialVFXFromMood` is removed too. Only instantiation is hooked. After a load, the persisted field is set but the `EventTracker` is not saved, so `SetupSimHandlers` skips the add and the robot has no listener. That is a load-path case and is left alone.
- Each hook installs only when its switch is True at load, and the runtime switch decides per call. Both are EA bug fixes and apply to all Sims. Rules are in `OccultGuards2Core.cs`.

## 4. Not fixed

- **PlantSim clone traits.** `CloneFromSample.CreateConedPlantSimBaby` maps Good to `kEvilTraits` and Bad to `kNormalTraits`, the reverse of EA's other uses of `CloneOutcome`, where Good always beats Bad. Its only caller, though, passes `(CloneOutcome)RandomUtil.GetInt(2)`, a uniform 0..2 that is not tied to skill. Swapping the two pools therefore changes nothing a player can see, so no switch was added.

## 5. Mod overlap

NRaas ErrorTrap's `DerefOccultRobot` clears `mLeaveConversationListener` while cleaning up. It does not remove duplicate listeners, and no code was copied. `plumbotfacelistener` (FutureLogic.cs) guards `OnConversationLeft` itself; the two fixes stack.

## 6. Repro (not run)

- **mummyjarcount:** Give a Sim six `CollectableRelic` canopic jars and order the summon at a sarcophagus. With the switch off, the summon ends at once, five jars stay in use and counter 10032 goes up. With it on, the summon runs (10031).
- **plumbotlistenerdup:** Create a plumbot that has an idle face effect and call `Destroy()` on it. Instantiate it again, then count the `kLeftConversation` listeners whose target is the robot. With the switch off there are 2 after the first instantiation and 3 after the second (10036). With it on there is 1 (10034 / 10035).

## 7. Proof status

Built, not run in game. The self-test checks the rules, the wiring and 9 hand mutants. The ts3fixes and ts3agent packages build.
