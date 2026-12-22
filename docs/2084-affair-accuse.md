# 2084. An ended affair still makes the spouse accuse, and then break up (`affairaccuse`)

2026-12-18. Built from code, not yet run in game. Switch `affairaccuse` (tuning `kAffairAccuse`), default off; every
couple (EA bug fix; no teleport, fake or save-data path). Counters 9950-9959 (registry `fixes-9950`). Code:
`mods/ts3fixes/src/AffairAccuse.cs`, rule `AffairAccuseCore.cs`, self-check `tools/selftest/affairaccuse`, repro
`affairaccuse-check`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **The listener** [verified]: `RomanceVisibilityState.RegisterToAccuseCheatingSim` adds `CheckIfCoupleNeedsToAccuseEachOther`
  on `kEventSimMovedToLotOfType` for both Sims of a romantic couple whose state has a Cheating direction. When both are on
  the same lot it pushes "Accuse of Cheating" (`PushAccuseSimOfBetrayal`, not cancellable by the player); if the accuser
  already feels Betrayed it calls `ShowTNSAndBreakUp` instead (breakup or divorce).
- **Marks EA never clears** [verified, grep of every assignment]: `mSimAToSimB` / `mSimBToSimA` are only ever set to
  Cheating (`SetRomanceToCheating`, a second romance), never back, so the mark outlives the affair. The
  `AutoPushAccuseOfCheatingAtoB/BtoA` flags (set by `SocialCallback.OnTellAboutBetrayersOtherRelationshipSuccess`) are
  never cleared, and the auto path skips the 24 h `mWhenLastAccusedOfBetrayal` cooldown that the chance path has.
- **What players see** [inferred from the code]: after a friend tells the spouse, the spouse accuses at every lot move
  the couple shares; the first accusation adds Betrayed (`OnAccuseOfCheating` -> `OnIWasCheatedOn`), the next one is
  the breakup. Without the telling, the chance path (base 10 %/day plus traits) also keeps going after the affair ended.
- **EA's own gate** [verified]: the menu test for the same social, `SocialTest.CommonCheatingTest`, needs the
  relationship to be romantic, the victim not yet Betrayed and the cheater to have more than one active romance.
- **Listener not added again** [verified]: the listener's `ListenerAction.Remove` returns leave
  `mSimAChangedLotListener` / `mSimBChangedLotListener` set, and `RegisterToAccuseCheatingSim` adds only when the field
  is null, so while both Sims stay instantiated (household Sims always do) a later affair is never noticed in that
  session.

## 2. The fix (switch on)

- A direction counts only while its affair exists: EA's `CommonCheatingTest(betrayer, victim)`, or the victim already
  feels Betrayed and the betrayer still has more than one active romance (`GetActiveRomanceCount`), so EA's
  betrayed-then-breakup path for a continuing affair stays.
- A romance with a dead Sim (no playable ghost) is no affair. EA's count does not ask, and a widow can still be "engaged" to the
  dead spouse (docs/2545), so her next partner would accuse her. Counted here on its own, so it holds with or without that fix.
- No affair in either direction: EA's body does not run and the listener is removed (parked, its field cleared). EA's
  own `RegisterToAccuseCheatingSim` adds it again at the next `SetRomanceToCheating` (a new affair) or Sim instantiation.
- One direction live, the other stale: the stale mark (and an auto flag naming the stale direction) is hidden from EA's
  body for that call only (Virtuous, flag bit off) and restored after; EA's body decides as before.
- After EA's body pushed through an auto flag (it stamps `mWhenLastAccusedOfBetrayal` past its lot checks), that flag is
  cleared: one auto accusation per telling. The chance path is unchanged.
- When EA's body returns Remove, the field of the listener that fired (its `TargetObject` is the event's actor) is
  cleared; no `RemoveListener` call is made inside the callback.
- Switch off: EA's body only; [9957] counts the firings the switch would change.

## 3. simler90

simler90's Gameplay Core Mod (UPDATE 210/230; docs/data/mod-method-diff.csv) replaces `CheckIfCoupleNeedsToAccuseEachOther`,
`PushAccuseSimOfBetrayal`, `GetChanceOfAccusing` and `RegisterToAccuseCheatingSim`. When its Sims3GameplaySystems is
loaded (it references `simler90Extras`) nothing is patched: [9955] +1, one applied-log line and one recent-log line.
Its code was not read; only its public change log and our method census.

## 4. Left out (lead, docs leads 2026-12-18)

`Relationship.DecayAll` and `RemoveRelationship` drop relationships without `RomanceVisibilityState.Cleanup()` or
disposing `AttractionNPCController`, so the listener of a removed romance keeps running. Not in this change.

## 5. Counters and proof needed

[9950] firings seen, [9951] parked, [9952] calls with a stale mark hidden, [9953] auto flags cleared, [9954] listener
fields cleared after Remove, [9955] yielded to simler90, [9956] errors, [9957] would (off). Status: `AffairAccuseCheck`.
Proof: the live case in the repro note, off arm (accusation then breakup) against on arm (parked +1, no accusation),
and a second affair after a breakup and reconcile on the same session (on: rearm +1, the accusation comes back).
