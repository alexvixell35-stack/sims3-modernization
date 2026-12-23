# 2096. A Sim back from a Passport gig gets its occult added again: the old instance's handlers leak and its state is lost (`passportoccult`)

2026-12-18. Built from code, not yet run in game. Switch `passportoccult` (tuning `kPassportOccult`), default on; every
Sim (EA bug fix; no teleport, fake or save-path hook). Counters 10020-10024 (registry `fixes-10020`, taken with `--at` past
9999 because every contributor block is full). Code: `mods/ts3fixes/src/PassportOccult.cs`, rule `PassportOccultCore.cs`,
self-check `tools/selftest/passportoccult`, repro `passportoccult-check`.

## 1. The bug

Verified in the decompiled code (Passport, OccultManager, the occult classes):

- `Passport.RemoveCommon` runs when a sent Sim comes home or the last Sim died. It takes the Sim's `CreatedSim`, or
  `InstantiateOffScreen`. Either way the Sim is instantiated, so its occults already ran `SetupInstantiatedSim`.
- It then calls `AddOccultType(GetSimOccultInfo().OccultType, addOutfit: true, isReward: false, fromRestore: true)`. The send
  side never removes the occult, so the type is still held.
- `AddOccultType` → `VerifyOccultList` drops the old instance from the list without `OnRemoval`. The new instance's
  `OnAddition` sets up alarms, listeners and effects again. The old instance's handlers leak and act twice: vampire day and
  night alarms, the werewolf and fairy `kMoonRise` listener and alarms, the robot's conversation listener, and the imaginary
  friend's broadcaster.
- Only the vampire, genie, mermaid and unicorn override `MergeOccultData`, and the vampire's skips `mSimsDrunkFrom` and
  `mSimsTurned`. Lost on every return:
  - werewolf `mConvertedSims`;
  - the fairy's trick, trap, gift and bloom counts;
  - the PlantSim's saved skin tone and hair (used to undo the plant look);
  - the robot's state;
  - the vampire's two lists.

## 2. The fix (switch on)

Inside `RemoveCommon`, the one re-add of a type whose instance is still in the list is skipped. The Sim keeps its instance,
its handlers and its state. What the re-add would have redone is already in place:
- the occult's outfits and traits live on the SimDescription;
- the send does not touch them;
- `SetupForInstantiatedSim` ran when the Sim was instantiated.

These run unchanged:
- the Passport AddOccult reward (`fromRestore` false);
- `RestoreOccults` of an empty list during `InstantiateOffScreen`, where the type is not in the list.

The hooks are `Passport.RemoveCommon`, which marks the return, and the 4-argument `OccultManager.AddOccultType`.
`doorgen` (DoorGen.cs) swaps the 5-argument overload, which the 4-argument one calls, so the two hooks stack without
overlap.

## 3. Left out

`GetSimOccultInfo` reads only the first occult, so a hybrid had only that one re-added. EA's intent for the re-add is not
stated. If it was meant to refresh outfits after a Passport outfit swap (the host side caches Career and Everyday outfits),
the in-game check below shows it: compare the outfits after a return, off and on.

## 4. Counters and proof needed

[10020] re-adds skipped (on), [10021] would (off), [10022] errors, [10023] returns seen (`RemoveCommon` entered), [10024] re-adds
in a return whose occult is not in the list. The last two count in both arms.

The forced repro `passportoccult-forced` failed once with no count in the off arm; the cause is open. It now asks for both hooks
before each return and prints the status line after it. That line tells the cases apart:
- hooks below 2/2: a hook is not installed.
- returns=0: `Passport.Remove` did not reach `RemoveCommon`.
- returns up, notheld up: EA asked for an occult that is not in the Sim's list (EA's restore while it creates an absent Sim counts here too).
- returns up, would, skipped and notheld all 0: EA never asked for the re-add (it threw before, or had no Sim; its own catch hides both).

Proof: the live case in repro
`passportoccult-check`. Send an occult Sim on a gig, then read its listener count and instance identity. Off: two listeners
and a new instance. On: one listener, the same instance, and skipped=+1. Also compare the outfits.

No mod overlap found in nraas-src or simler90 for `RemoveCommon`.
