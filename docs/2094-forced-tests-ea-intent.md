# 2094: forced tests for 26 small EA fixes, and a repair of gypsyfishpick

PR #1312 turns on fixes that restore what EA meant. Many of them had only a check of our own arithmetic, or none. `eaon-force` and `eaon2-force` run EA's own method in
the state that shows the bug, with the switch off and on, and read what EA's objects say afterwards (`ForceEaOnHandlers.cs`, `ForceEaOn2Handlers.cs`). The defaults are
not changed here.

## 1. gypsyfishpick did not work

`GypsyCaravan.GetRandomItem` picks `kFishTypes[RandomUtil.GetInt(0, kFishTypes.Length)]`; the upper bound is inclusive, so one pick in (number of kinds + 1) is past the
end. The fix of v0.3.4 to v0.3.7 (off by default) made the list longer by one entry, but EA reads the list's length again for each pick, so the bound moved with it and the
error stayed. Now the error is caught where it happens and the Sim gets one of the fish.

## 2. Results

In game (Bridgeport, 2026-12-27, no core package loaded, both arms from one game start). `BROKEN` with the switch off and `FIXED` with it on for each row.

| switch | off (EA) | on |
|---|---|---|
| `trashpileimport` | second age setup of a pile: the first alarm still runs True; age setup of an Ancient pile: NullReferenceException | second age setup of a pile: the first alarm still runs False; age setup of an Ancient pile: fine, age Ancient |
| `gypsyfishpick` | 200 fish from the fortune teller: 190 given, 10 errors (IndexOutOfRangeException) | 200 fish from the fortune teller: 200 given, 0 errors |
| `crowdendalarm` | two show ends within the hour: the alarm of the first still runs True | two show ends within the hour: the alarm of the first still runs False |
| `bowlcosmicalarm` | the lane stopped its timers, the alarm still runs True | the lane stopped its timers, the alarm still runs False |
| `beehivealarm` | the hive is full with 8, its honey alarm still runs True | the hive is full with 8, its honey alarm still runs False |
| `alarmteardown2` | the visit is over, its alarm still runs True; the play with the sprinkler is over, its alarm still runs True | the visit is over, its alarm still runs False; the play with the sprinkler is over, its alarm still runs False |
| `disposebase2` | deleted; those who follow the object were told: PetBowlBottomless False, ClothingPedestal False | deleted; those who follow the object were told: PetBowlBottomless True, ClothingPedestal True |
| `disposebase3` | deleted; those who follow the object were told: PinballMachine False, BBallArcade False | deleted; those who follow the object were told: PinballMachine True, BBallArcade True |
| `traitlistenerremove` | lost the trait Evil (has it now False), 3 of its 3 listeners still listen | lost the trait CouchPotato (has it now False), 0 of its 3 listeners still listen |
| `traitremovenull` | an unknown trait is removed: NullReferenceException, the Sim still has it True | an unknown trait is removed: no error, the Sim still has it False |
| `portasknohome` | a Sim without a home asks about the port: NullReferenceException | a Sim without a home asks about the port: answer False |
| `lecturebroadcaster` | broadcasters after one lecture 1, after two 2 | broadcasters after one lecture 1, after two 1 |
| `betrayednullsim` | betrayed by a Sim who is not in the world: NullReferenceException | betrayed by a Sim who is not in the world: told, the moodlet has 0 minutes left |
| `topictestnull` | 4 topic tests for a Sim who is not in the world, errors: HasLawEnforcementCareer NullReferenceException, IsCurrentlyScuba NullReferenceException, HasGettingMarriedTopic NullReferenceException, HasJournalismCareer NullReferenceException | 4 topic tests for a Sim who is not in the world, errors: none |
| `laundrymoodeach` | Fresh Clothing is worth 15, from this washer twice that; first Sim 36, second Sim 15 | Fresh Clothing is worth 15, from this washer twice that; first Sim 30, second Sim 30 |
| `homeworkcopyold` | a minute of copying: 2.418 percent from today's homework, 2.418 from old homework | a minute of copying: 2.418 percent from today's homework, 0.806 from old homework |
| `overwatchresetgone` | an object that still lists a Sim who is gone is reset: NullReferenceException | an object that still lists a Sim who is gone is reset: no error |
| `midlifeuiending` | the tooltip asked for the time left (0), and that ended the crisis True, with an error in EA's code for the end of a crisis | the tooltip asked for the time left (-3.092376E+12), and that ended the crisis False |
| `wwagonexit` | the one interaction of the welcome wagon failed, 30 minutes later the situation waits in the same step True (Prepare), may live their own life again False | the one interaction of the welcome wagon failed, 30 minutes later the situation waits in the same step False (over), may live their own life again True |
| `copbreakleave` | the one interaction of the police officer at the teen party failed, 30 minutes later the situation waits in the same step True (TalkToTeen), may live their own life again True | the one interaction of the police officer at the teen party failed, 30 minutes later the situation waits in the same step False (over), may live their own life again True |
| `timetravelleave` | the one interaction of the time traveler who is to leave failed, 30 minutes later the situation waits in the same step True (TriggerLeave), may live their own life again False | the one interaction of the time traveler who is to leave failed, 30 minutes later the situation waits in the same step False (over), may live their own life again False |
| `vaclistenernull` | a listener for 5 events is restored without a stored state: NullReferenceException | a listener for 5 events is restored without a stored state: still to come 5 |
| `partycleanupnull` | a party without a host ends: NullReferenceException | a party without a host ends: no error |
| `motivesnohousehold` | a Sim without a household gets needs: NullReferenceException | a Sim without a household gets needs: no error, hunger True |
| `safelocunhide` | a hidden Sim is reset and no free place is found: invisible afterwards True | a hidden Sim is reset and no free place is found: invisible afterwards False |
| `burglarreact` | the one interaction of the burglar who heard the alarm failed, 30 minutes later the situation waits in the same step True (ReactToAlarm), may live their own life again False | the one interaction of the burglar who heard the alarm failed, 30 minutes later the situation waits in the same step False (over), may live their own life again False |

The time in the four "situation" rows is the reason those switches exist: EA waits for the end of one interaction. When that fails (a reset, no route, the object sold) nobody
moves on, and the Sims in the situation stay without a life of their own.

## 3. Found on the way

- `disposebase2`: the game refuses two of its four hooks, `MosquitoRepellent.Dispose` and `FVShoppingRegister.Dispose` (`REFUSED: the game inlines this method at its call
  sites`). Both bodies are empty, and a swap there would move saved task frames (docs/293). The switch does nothing for these two classes. It works for the bottomless pet bowl and
  the clothing pedestal.
- `motivesnohousehold` cannot be seen with a core package that repairs the same method; the test needs EA's own code.
- Two switches of the list have no test, because the bug does not occur in the unmodified game:
  - `relicregalarm`: a relic register that is deleted is on the world lot when EA takes its daily alarm out. The alarms of the world lot are the global ones, so EA takes out the
    right alarm (seen in game with the switch off).
  - `badsecretkey`: EA's tuning gives the kind of secret with the wrong text key a weight of 0 (`kBadRelationshipWeighting`), so it is never told.
