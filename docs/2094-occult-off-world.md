# 2094. A vampire cured off-world turns back at the next load; an off-world werewolf cure leaks its moonrise listener (`occultoffworld`)

2026-12-18. Built from code, not yet run in game. Switch `occultoffworld` (tuning `kOccultOffWorld`), default off; every
Sim (EA bug fix; no teleport, fake or save-path hook: the hooks sit in `OnRemoval`). Counters 10000-10005 (registry
`fixes-10000`, taken with `--at` past 9999 because every contributor block is full). Code:
`mods/ts3fixes/src/OccultOffWorld.cs`, rule `OccultOffWorldCore.cs`, self-check `tools/selftest/occultoffworld`, repro
`occultoffworld-check`.

## 1. The bug

Verified in the decompiled code (ActorSystems, StoryProgression):

- `OccultVampire.OnRemoval` starts with `if (createdSim == null) return;`. Everything that lives on the SimDescription is
  then skipped: `VampireHiddenTrait`, `FavoriteFood = VampireFood` (EA restores `OccultManager.PreviousFavoriteFood`),
  the Dental and BirthMark parts in every outfit, and, for a Sim that left the world at night, the five night skill-gain
  modifiers (`mAppliedNightBenefits`, removed by `RemoveVampireSkillModifiers`).
- Story progression "Decrease Vampire Population" (`RemoveVampires.Execute`) picks any member of a non-active household,
  so its normal case is an uninstantiated Sim.
- At the next world load `Sim.Startup` calls `OccultManager.RestoreOccults` for every Sim on a lot. It runs when
  `TraitManager.HasAnyElement(kOccultTraits)`, and `RestoreOccultsOneShot` then adds the vampire back because
  `HasOccultTrait(Vampire)` reads the trait. The cure is undone.
- EA removes the hidden trait outside its CreatedSim check for werewolves (`LycanthropyHuman`), witches and fairies.
- `OccultWerewolf.OnRemoval` removes its `kMoonRise` listener only inside `if (createdSim != null)`. `OccultFairy.OnRemoval`
  removes the same listener outside its check. Off-world, the werewolf listener stays for good: each full moon it arms the
  full-moon alarm on the stale `mOwningSim`, and it keeps the removed occult alive.

## 2. The fix (switch on)

Both hooks run EA's body first and act only when the Sim was not instantiated when `OnRemoval` started.

- Vampire: remove `VampireHiddenTrait`; set FavoriteFood back to `PreviousFavoriteFood` when it is still VampireFood (EA's
  instantiated branch); remove the Dental and BirthMark parts (`SimDescription.RemoveBodyTypeFromAllOutfits`, which EA's
  `OnAddition` mirrors off-world with `ApplyBodyTypeToAllOutfits`); when `mAppliedNightBenefits` is set, call EA's
  `RemoveVampireSkillModifiers` on the SimDescription's SkillManager and clear the flag.
- Werewolf: EA's `EventTracker.RemoveListener` on the held listener, field cleared.

Switch off: counted as "would" only.

## 3. Related

- NRaas ErrorTrap `DerefOccultWerewolf` / `DerefOccultFairy` clean dangling listener references at load. This fix removes
  the listener when the occult goes, so ErrorTrap has nothing left for it. Complementary; no code or idea taken from it.
- `moonriselistener` (docs/582 §8) dedupes the listener when a werewolf or fairy is instantiated again; a removed occult is
  never instantiated again, so it does not cover this.
- Left out: instantiated teen or child vampires keep the trait too (EA removes it only for young adults and up). Not
  changed here.

## 4. Counters and proof needed

[10000] vampire cleanups (on), [10001] werewolf listeners removed (on), [10002] would (off), [10003] errors, 10004-10005
spare. Proof: the live case in repro `occultoffworld-check` (an uninstantiated NPC vampire and werewolf; off: trait kept
and vampire again after a load, listener kept; on: vampire=+1, werewolf=+1, trait gone).
