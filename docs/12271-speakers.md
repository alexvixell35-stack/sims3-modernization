# 12271. Wall speakers, and a kegger in town whose keg runs dry (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpeakerFix.cs`, checks in `SpeakerFixChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `speakerghost` | on | 115763 / 115764 / 115765 | a wall speaker has one music broadcast at most, and none while it is off or broken |
| `speakersparks` | on | 115766 / 115767 / 115768 | a broken speaker has one spark effect at most |
| `speakersilent` | on | 115769 / 115770 / 115771 | a speaker added during music, or reset, plays what the stereo plays |
| `kegvenuehome` | on | 115772 / 115773 / 115774 | when the keg of a party in town runs dry, only the guests go home |
| `speakernostereo` | on | 115775 / 115776 / 115777 | speakers let go of a stereo that is gone |

115778-115792 are spare.

## speakerghost

- Cause: `Stereo.SetPeripheralBroadcaster` writes a new `ReactionBroadcaster` over the speaker's old one without ending it. `WallMountedSpeaker.TurnOn` calls it each time, also for a speaker that is on.
- When: the stereo plays and another speaker in the room is on.
  - A speaker is placed: it gets one broadcast with the lot (`InternalOnSetLotCurrent`, `StereoMaster`, `AddPeripheralStereoSpeaker`) and a second with the room (`InternalOnSetRoomAndLevel`, `TurnOn`).
  - A speaker is moved, also inside its room: `LotManager.UpdateObjectLot` calls `InternalOnSetRoomAndLevel` at every update from the engine, and the speaker does not compare the rooms. How often the engine sends it during a drag is not known.
  - A speaker that is off gets one from `AddPeripheralStereoSpeaker`, which asks only about the stereo. Turning it on makes the second.
- What the lost one does: only the lot's list (`mSavedData.mReactions`) holds it, and it runs on after the stereo is off. Its callback never asks whether music plays: Enjoying Music, "Dance Together" on offer, sleepers who react to noise. Selling the speaker ends it (`Lot.OnDisposeReaction`; the lead doubted that).
- Fix: a broadcast that runs is kept, as `Stereo.SetBroadcaster` does with the stereo's own. A speaker that is off or broken gets none (EA gives it one when it is turned on or repaired). Lost ones of this speaker are ended. Only music counts: the broadcasts that a broken speaker (`RepairableComponent`) or a haunted one (`GhostHunter`) has besides are left alone.
- **Save:** the lost broadcast is an entry in the lot's saved list, so a save made meanwhile keeps it. The fix writes nothing of its own into the save. **An old one is not ended at load.** It ends the next time its speaker starts to play (stereo turned on, or the speaker turned on while the stereo plays); then its entry leaves the list by EA's own `Dispose`, the call EA makes for the last one. Until then an old save behaves as before. With the switch off or without the mod a save made with the fix loads as any other: it holds fewer entries and no type of ours.

## speakersparks

A small clean-up, not a leak: read the second point first.

- Cause: `WallMountedSpeaker.StartMusic` makes a new spark effect for a broken speaker without ending the last one, and each station change calls it. The repair stops only the last.
- **How long the extra ones last:** not for good. The lead assumed that a dropped effect runs on. `ScriptCore.VisualEffect` has a finalizer that stops the effect and destroys its object. So they last until the script engine's next garbage collection (and what `FinalizerTask.DelayFinalization` adds). How long that is in play was not measured. They are not saved: nothing refers to them.
- Fix: the last effect is stopped and disposed before the new one is made, as `SetupEffects` does with the notes.

## speakersilent

- Cause, new speaker: `AddPeripheralStereoSpeaker` and `TurnOn` call `StartMusic(null)`, "what you played last". A new speaker has played nothing: notes rise, no sound. A speaker that comes from another stereo starts that one's station.
- Cause, reset: `DoReset` ends sound and broadcast and starts only the notes again.
- Fix: for `null` the speaker takes the name `ChangePlayingStation` would give it (`PlaylistNameForVirtual`, or `...VirtualWired`). After a reset it gets broadcast and sound back when stereo and speaker are on and whole.
- The first speaker of a stereo: the stereo still plays its list for a stereo without speakers, and changes to the shared list only at the next station change. The fix changes it at once, so the song starts anew at that moment. That both lists would otherwise play different songs is inferred from the names, not checked.

## speakernostereo

- Cause: `RankStereosInLot` gives the speakers the best stereo of the lot and does nothing when none is left. They keep the sold one. `TurnOn` asks its `Repairable.Broken` before `IsTurnedOn()`, and a destroyed object has no components: script error. The same comes from placing or moving a speaker beside one that is on.
- Fix: with no stereo left on the lot, the speakers' stereo is set to none with EA's own setter, which also ends their sound and broadcast. A stereo that was only moved to another lot is let go too. A speaker from an old save that still holds a sold stereo lets go of it when it is turned on. The next stereo on the lot takes the speakers as before.

## kegvenuehome

- Cause: `NoKegReaction` and `EmptyKegSimsLeave` call `JuiceKeggerParty.MakeEveryoneGoHome`, which takes everybody on the lot who passes `SocialCallback.IsSimValidForLeaving`: not at home and not a service Sim. At the host's home that leaves out the family. In town it leaves out nobody but service Sims: strangers, staff with a role, the host and his family run home with Crashed Party.
- How EA picks at home: by that filter only, there is no guest list in it. The party has one, `HostedSituation.Guests`, which EA uses when a party ends (`AllHostsHaveLeft`). The fix uses that one.
- Fix: on a community lot, for these two calls only, everybody who is not in `Guests`, and the host, his household and the player's household, is given to EA's method as "not to be sent home". EA's filter still applies to the guests.
- **That the others stay is our rule** (decided for this fix); EA's text and code do not say it. Parties on home lots are unchanged.
- Edge cases:
  - The guest list is empty (all have left, or the player changed household before the guests were called): nobody is sent home.
  - The host has left the lot: the guests who are still there go home as before. When the host is deleted, EA ends the party.
  - Only the phone makes this kind of party. EA's own NPC kegger is another class (`NpcJuiceKeggerParty`) without a keg alarm. A party whose host is no longer in the player's household keeps its guest list, and the player's household stays there too.
  - A Sim of the player's household is never sent home, also as a guest, so his orders stay on his list.
- Not changed: "Break Up Party" and the police (`PoliceBreakJuiceKeggerPartySituation`) call the same method and still send everybody home.

## Overlap

- simler90's core mod replaces none of the methods swapped here (docs/data/mod-method-diff.csv).
- `stereorankties` changes how two stereos are compared, not the ranking method. The fixes for late guests and jukeboxes swap other methods.
- `jamstereohours` (branch `fix/barhours1223`, docs/12274, read in its worktree before it was committed) swaps `StereoCommunity.RequestToggleEnable` and `StereoCommunity.AutoTurnOnCommunityStereo`: when the speakers of a community lot start. This fix swaps neither, so no body is swapped twice. Theirs decides first: when the music doesn't start, `SetPeripheralBroadcaster` and `StartMusic` are not called for it. When it starts, both work as if alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. `speakernostereo-force` removes every stereo on the home lot: run it last, don't save. `kegvenuehome-force` calls
`NoKegReaction` on a party object that was never started. Lines that start with `setup:` are failures of the test; `control:` and
"only ..." are real ones.

`speakerghost-save` (queue `speakerghost-save-1223`) is a save test, NOT RUN: with the switch off it makes a lost broadcast and saves, then loads with the
switch on, turns the music on and off, saves and loads again. The census (agent step `speakerghost_force`, op `census`) should say: lost 1 or more
before the save and after the first load, 0 after the music was on and off, 0 after the second load.

`kegvenuehome-force` checks that each Sim stands inside the community lot and tries the lot's entry when the middle has no room.

No repro for: the empty keg (`EmptyKegSimsLeave`), the shared song after the first speaker, a speaker from another stereo.
