# 2171. Moodlet listeners after a save is loaded (buffloadlisten, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `buffloadlisten` (tuning `kBuffLoadListen`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/BuffLoadListen.cs`, shared helper `LoadRelisten.cs`, check
`Fixes.BuffLoadListenCheck run|result` (`BuffLoadListenChecks.cs`).

**With this switch on, three Supernatural moodlets keep working after a save and load.** In the unpatched game they
silently stop: a love charm or a failed charm does nothing on the next social, and an Inner Beauty Sim can be mean
with no penalty.

## What EA does

- [verified, decompiled `EventTracker`] `EventTracker.PreWorldStartup` builds an empty tracker at every world load.
  `EventListener` is `[Persistable]`; a listener kept in a field is saved with its owner. It is alive after a load only
  if load-time code hands it to `EventTracker.AddListener` again (docs/571 section 8, `permazombiemoon`).
- [verified, decompiled `BuffImminentRomance`, `BuffImminentNemesis`] Both register the instance's `kSocialInteraction`
  listener (`mListener`) only in `OnAddition`. Neither has an `OnLoadFixup`; the base `BuffInstance.OnLoadFixup` only
  re-links the buff data and adds the mood effect. `OnSocialization` is what starts the instant romance (First Kiss /
  Kiss) or the instant nemesis (Fight!).
- [verified, decompiled `InnerBeauty.BuffInstanceInnerBeauty`] `ApplyEffects` registers the `kDidMeanSocial` listener
  only `if (mMeanSocialListener == null)`. The field is saved, so after a load it is set and nothing registers it, even
  when `BuffTransformationInstance.OnLoadFixup` runs `ApplyEffects` again. `OnDidMeanSocial` is what resets the moodlet's
  timer to `kMeanResetTime` and shows the notice.
- [verified] `BuffManager.OnLoadFixup` (called from the Sim's load path) is the only load-time call into a buff
  instance. Travel is not affected: `AddBuff` with `travelReaddition` runs `OnAddition` again.

## Fix

A swap of the base `BuffInstance.OnLoadFixup(Sim)` (method-body swap with an original stub, as the other ts3fixes
hooks). The two Imminent classes do not override it, and Inner Beauty's `BuffTransformationInstance.OnLoadFixup` calls it
first. After EA's body, when the load keeps the instance and it is one of the three types, a saved listener that is not
completed and not in this session's tracker (`EventTracker.ContainsListener`) is registered again with EA's own
`EventTracker.AddListener(EventListener)`. EA uses the same call for its own saved listeners (`Punishment.OnStartup`,
`Opportunity.ReAddListeners`), and tests `ContainsListener` in `OccultImaginaryFriend.SetupSimHandlers`. Inner Beauty's
`ApplyEffects` then still sees a set field and adds nothing, so there is no second registration.

- Shared helper `LoadRelisten.cs` (`LrNeedsReadd`, `LrStale`, `LrReadd`): the rule is `permazombiemoon`'s `PzRearm`
  (kept owner, listener not registered) plus "a listener was saved and has not completed". The other load fixes of this
  batch use the same file.
- Scope: all Sims, household included. This is EA's own moodlet logic; no teleport, fake or save change.
- Cost: the hook goes in only when the switch is on at load; per loaded moodlet one call and up to three type tests.
- Save data: nothing new is saved. The listener object was already in the save.
- Unbounded worlds: per-Sim work at that Sim's load; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 29360 | listeners registered again after a load |
| 29361 | would: a dead listener seen with the switch off (left dead, as vanilla) |
| 29362 | errors |

## Siblings looked at

- `BuffPermaZombie`: same shape, fixed by `permazombiemoon` (docs/571 section 8).
- Store moodlets (`VoodooDoll` curse, `BabyDragon` moodlets, `MassageTable` High Fertility): their listener is a field of
  the shared `Buff` object, registered in `OnAddition`, never saved. After a load nothing registers it either, but there
  is no saved object to register again; each needs its own rebuild of the listener. Not fixed here (leads).
- `Motives`, `Medical`, `BurglarSituation`, `OccultImaginaryFriend`, `ActiveDreamNode`: EA registers again at load.

## Proof status

Forced repro `buffloadlisten-force`, queue `tools/harness/queues/force-buffloadlisten-1222.json`. The agent step
`buffloadlisten_force` gives one NPC both Imminent moodlets, takes their listeners out of the tracker while the fields
keep them (the state a loaded save holds) and runs EA's `BuffManager.OnLoadFixup`. Off must show both listeners still dead
and `would` 29361 counting up; on must show both registered and `fixed` 29360 counting up; errors 29362 at 0.
`BuffLoadListenCheck result` logs that line. A real save and reload is not part of the repro: it adds two full loads per
arm and produces the same listener state. Inner Beauty runs through the same loop but is not forced.
Built from code, not yet run in game.
