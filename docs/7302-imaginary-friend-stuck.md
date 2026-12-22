# 7302. Imaginary friends that get stuck or lost (2026-12-22)

Status: built from code. 2026-12-22 in game: `imfrrealwait`, `imfrdollkeep` and `cleanupbase` shown (off BROKEN, on FIXED);
`imfrlivefail` and `imfrdollout` only in the off arm, corrected after that run (see there). "fixed" is counted only once the state has changed. Source `mods/ts3fixes/src/ImaginaryStuck.cs`, checks in `ImaginaryStuckChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes, and no player order is blocked. All code
claims are [verified, decompiled] unless marked otherwise. More imaginary friend fixes: docs/7303.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `imfrrealwait` | `kImfrRealWait` | on | 62040 / 62041 / 62042 |
| `imfrdollkeep` | `kImfrDollKeep` | on | 62043 / 62044 / 62045 |
| `imfrlivefail` | `kImfrLiveFail` | on | 62046 / 62047 / 62048 |
| `imfrdollout` | `kImfrDollOut` | on | 62049 / 62050 / 62051 |
| `cleanupbase` | `kCleanupBase` | on | 62052 / 62053 / 62054 |

62055-62059 are spare.

## imfrrealwait

After the potion is handed over, `OfferToTurnReal` (owner) loops until the friend's part says `Done` or `Cancelled`. `AcceptOfferToTurnReal`
(friend) loops until it reads `CanTransform`, which only animation event 102 of the owner's state machine sets. Neither loop tests exit
reasons. Without the event both Sims stand still for good, neither can be cancelled, and saving stays off (`Gameflow.DisableSave`, and
`InWorldSubState` refuses with "ImaginaryFriend"). That the event can fail to come is [inferred]; the missing exits are certain.

Fix: a one-minute timer looks at the pair while the owner's part runs.

| State | Action |
|---|---|
| potion handed over, friend waits 60 sim-minutes or more | `CanTransform`: the friend turns real, as the player ordered |
| friend's part not started and not in his queue | `Cancelled`: the owner's part ends and gives the potion back |
| anything else | nothing |

60 sim-minutes is the limit EA uses for partner waits (`WaitForSynchronizationLevelWithSim(..., 60f)`). The scene itself is far shorter.

## imfrdollkeep

The living friend carries the doll. `RetrieveDoll` reads the target of `Simulator.GetProxy(mDollId)` without a null test. When the doll is
gone, `TurnIntoDoll` throws before the friend is removed, every time the owner falls asleep. Fix: a new doll with the friend's name, looks,
owner and state is put into his inventory, and EA's code goes on. Without an owner EA's own "no doll" answer is given and the friend leaves.

`MoveDollToValidPosition` destroys the doll when it is away from home, the owner is not in the world and there is no room at the mailbox.
It then goes on using the doll. Fix: in exactly that case the doll is posted into the owner's mailbox, else given to somebody of his household.

## imfrlivefail

`TurnLive.Run` returns false when the owner is not there or the friend's outfit cannot be made. The friend stays on the lot with opacity 0,
and `MakeLive` never tries again while he exists. Fix: he is destroyed, as in EA's cancel branch. The next wake-up or homecoming tries again.

In the first game run the on arm still found him. The step looked in the same moment: the game removes a destroyed object at its next script
tick (docs/51 V-631-10). The fix itself was not wrong. The step now looks one second later, and "fixed" is counted by a small task once he is
really gone (still there after 10 ticks = an error).

## imfrdollout

`OnOwnerBecameUnselectable` (another household is played) and `ForceHouseholdImaginaryFriendsBackToInventory` (moving) take the doll from the
living friend and put it into the owner's inventory. Back home, `TurnLive` waits as long as the doll is in an inventory. EA's
reminder runs only before the first time alive. So the friend is gone until the player finds the doll.

Fix: a doll that the game itself took from a living friend is marked, in a day counter that EA does not read after the first time. The mark is
saved with the doll. When the friend is next due and the owner is at home and awake, the doll is put down in the owner's room and the
friend comes out. If the room has no free spot, any spot on the home lot that the owner may enter is used. A doll that the player pocketed is not marked and stays there. If the player moves a marked doll, the mark goes.

The wait itself (one test per tick) is left as it is: EA uses it to react when the player puts the doll down.

In the first game run the doll stayed in the inventory although "fixed" rose: the search for a free spot was limited to the owner's room, found
none, and the doll was put back, with its mark already removed, so no later try was made. Now the search goes on over the home lot, the mark
stays until the doll is really down, and only then "fixed" is counted. [inferred] that the room was too full; the search gives no reason.

## cleanupbase

`TurnLive`, `AcceptOfferToTurnReal` and `MailImaginaryFriendRgm` override `Cleanup` without calling the base. A cut run can leave the doll or
the mailbox in use, commodity updates on, or the friend with the Run walk style. `TurnLive` itself waits until the doll is not in use. Fix: the
base clean-up runs once after EA's part; it is guarded by state flags.

Same gap elsewhere, low (a Sim reset also resets the target), follow-up: `BeCalledOver`, `BuffNotSoHealthyGlow.Faint`, `PlayCatchPlayer2`,
`FishTank.Watch`, `SonicShower.UpgradePowerCleanse`, `MobileRadioStation` (3), `CollectionDisplayMultiItem.Transfigurificate`,
`Hamper.DropClothes`, `FloorSwitch.StandOn`, `SleepingBag.Sleep`, `TeppanyakiGrill` (3), `WoodFireOven.WOBake`.

## Not built

- **`InteractionUpdateLoop` dead read** (`SimDescription.Find(owner).CreatedSim`, result unused). It runs only after the exit reason was added, so at
  most once per interaction, and throws only when the owner's description was deleted in that moment. The method runs in every
  interaction loop of every Sim; a hook would cost more than it gives.
- **"Keep out for privacy" when the friend jumps to his owner.** `GetNearOwner`'s test already refuses while the owner has privacy. The gap is left
  only when the privacy starts during the walk.

## Repros

`<switch>-force` (steps `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. `imfrrealwait-force` cannot stop the animation event for real: it builds the waiting pair and lets the timer
look at it.

Load of 2026-12-22: `imfrdollout` had no verdict, nobody of the household was awake inside at home. The repro now wakes one or brings one home
first (step `home`, polled for at most 90 s).
