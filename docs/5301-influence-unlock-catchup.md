# 5301. influenceunlock: social group unlocks reached as an NPC are delivered once the Sim is played

Date: 2026-12-22. Status: decompiled (1.67), built, NOT RUN in game. Switch `influenceunlock` (tuning
`kInfluenceUnlock`), default ON (restores EA's intended behavior). Source `mods/ts3fixes/src/InfluenceUnlock.cs`,
check `InfluenceUnlockChecks.cs`, counters 45410-45419 (block `fixes-45410`). Doc and slot numbers were picked by hand
and checked unused on every origin and upstream branch.

## 1. Cause [verified, decompiled]

- `InfluenceSkill.ExecuteUnlockDelegates` sets `mCurrentUnlockLevel = SkillLevel / 2` when it rises and runs that
  level's delegate once. NPC levels rise: story progression `ChangeSocialGroupInfluence` calls
  `ForceGainPointsForLevelUp` -> `UpdateProgress` -> `SkillLeveledUp` -> `CheckForUnlocks`.
- The delegates' object parts need a playable or instantiated owner:
  - Nerd level 1: a video game system into the family inventory, only when selectable;
  - Rebel level 1: tag bag and megaphone, only with a Sim object; Rebel level 3: the Rebel phone skin, only when
    selectable;
  - level 4 of Nerd, Rebel and Socialite: `SocialGroupTraitEnabled = true` always, the social-group trait picker only
    when selectable (`UnlockSocialGroupTrait`).
- EA's catch-up hook for this, `IHasUnlockObjects.GrantUnlockObjects` (called by `Sim.GrantSpecialObjects` at every
  Sim start-up, move-in and age-up), only calls `CheckForUnlocks`, which does nothing once `mCurrentUnlockLevel` is
  already at the level. `Sim.OnBecameSelectable` (household switch, move-in, merge, travel arrival) has no unlock step.

In game: a townie that story progression made a Rebel or Nerd, later moved in or played, has no tag bag, megaphone or
console, no Rebel phone skin, and an extra trait slot with no social-group trait prompt. The interactions gated on
`CurrentUnlockLevel` work (NPC gates need the level, so it keeps rising).

## 2. Fix

After EA's `Sim.OnBecameSelectable` and after EA's `Sim.GrantUnlockObjects`, for a selectable human:

- **Trait picker:** `SocialGroupTraitEnabled` with no `SocialGroupTrait` -> EA's own `UnlockSocialGroupTrait` with the
  highest influence skill at unlock level 4 or more and that skill's `kSuggestedTraits`. EA's picker; a pick (or EA's
  Cancel, which returns the pre-filled list) fills the trait, so it does not come back.
- **Rebel phone skin:** Rebel unlock level 3 or more and the smart phone lacks the skin -> EA's `UnlockPhoneSkin`
  (also covers a new phone, which EA's Rebel `GrantUnlockObjects` hands out without the skin).
- **Objects:** EA's object names and EA's `Find` guards (no duplicate when one is owned). Only from
  `OnBecameSelectable` in live play (not during the world load), only for a Sim that was not playable when the world
  loaded, and once per Sim per game session. A sold item therefore does not come back at every load or household
  switch; at most once when a Sim is handed over again in a later session.
- `mCurrentUnlockLevel` is never written; unlock notifications are not repeated; no tuning value changes.

Gameplay change, stated plainly: a Sim that reached social group levels as a townie gets the unlock objects, skin and
trait prompt EA gives a played Sim at those levels, once it becomes playable.

## 3. Siblings

Same shape (one-time level-up perk gated on selectable, no catch-up): `BotBuildingSkill.SkillLeveledUp` blank chips,
`Gardening.SkillLeveledUp` starter seeds, `Jumping`, `Racing`. They leave no unlock level, trait slot or catch-up
hook behind and read as deliberate NPC skips: not fixed, listed only. `SocialNetworkingSkill.GrantUnlockObjects` was
read: it grants its object itself (not this bug).

## 4. Counters

[45410] objects given, [45411] phone skins unlocked, [45412] trait pickers opened, [45413] would (runtime switch off:
something owed), [45414] errors; 45415-45419 spare.

## 5. Proof status

Not run in game yet. Forced repro `influenceunlock-force` (queue
`tools/harness/queues/force-influenceunlock-1222.json`, agent step `influenceunlock_force`): an NPC gets Rebel level 6
and Nerd level 2 through EA's `ForceSkillLevelUp`; EA's Rebel level-1 objects (given because the NPC is instantiated)
are destroyed, the state of a townie that levelled off-world; then EA's `ActiveHousehold.AddSim` moves it in. Off: no
tag bag or megaphone (`verdict: BROKEN`, would 45413 up). On: both, plus the console (`verdict: FIXED`, items 45410
up). Errors 0. The trait picker is not forced (a modal dialog in an automated run); it runs EA's own method and is
judged by counter 45412 in play.

On a 4x or streamed world: the work is per hand-over / start-up of one Sim, plus one pass over live Sims at world load.
