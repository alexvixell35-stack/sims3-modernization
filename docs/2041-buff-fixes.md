# 2041: six EA buff and moodlet defects

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped buff table. In-game
results: section 8.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one pair per fix (base / `hh`): `fulfilledaxis` on/on, `zeromoodbuffs` on/on, `meditatementalcat` on/on,
`cozyfirerestore` on/on, `singedreact` on/off, `travelbuffsideeffects` on/on. The base switch never acts for a household,
selected or unknown-scope Sim; the `hh` switch widens it to them. Code: `mods/ts3fixes/src/BuffFix.cs`, rules in
`BuffFixCore.cs`, self-check `tools/selftest/bufffix` (41 rows), repro `bufffix-check`, status op `BuffFixCheck`. The
add-time parts of §1 and §2 ride on the two `BuffManager.AddBuff` swaps that `WriterMemos.cs` already has (decaymemo);
no method is swapped twice. Counters in §10, nothing saved (see §1 for the one field value a save keeps).

Tunable values below are the C# defaults; a shipped tuning XML may differ **[inferred wherever a number matters]**.

## 1. `fulfilledaxis`: Fulfilled-axis moodlets never move the mood bar [verified]

- `MoodAxis`: None 0, Happy 1, Stressed 2, Uncomfortable 3, Angry 4, Fulfilled 5. `MoodManager` keeps 6 slots and
  `AddEffect` writes slot 5, but `UpdateMoodLerp` lerps and sums slots 0 to 4 only, and `UpdateMood` picks the flavour
  from slots 1 to 4. Slot 5 never reaches `mMoodValue`.
- Five rows have `AxisEffected` Fulfilled: SharedGreatIdea +5, WastedGreatIdea -5 (`SocialCallback`), FeelingImportant
  +10 (Avant Garde, `TraitFunctions`), SatisfyingAndSlimy +20 and RareDelicacy +30 (Terrarium, eat a bug). All are added
  with the data axis. The moodlet shows its value; the bar does not move.
- Fix: such a buff counts as a Happy buff of the same value (sign kept). Where:
  - the add: `AddBuff(instance, guid, mood, timeout, paused, axis, ...)` gets `axisEffected = Happy` when the axis would
    be Fulfilled (the caller's, else the data's). That is EA's own argument (`AddElement(buff, axis, origin)`), so the
    delay timer, `OnReAddition` and the HotHeaded / Neurotic remap of negative buffs (which runs after) see Happy;
  - the travel re-add `AddBuff(BuffInstance)` and `BuffManager.OnLoadFixup`: a Fulfilled instance is set to Happy before
    EA adds its effect (the target slots are not saved; load rebuilds them from the instances).
- Why this and not the other two ways:
  - counting slot 5 in EA's loops means wrapping `UpdateMoodLerp`, which the active Sim calls in a busy loop
    (`SimUpdate`, `Simulator.Sleep(0)`), each time with a reflection read of the private target array;
  - mapping slot 5 inside `AddEffect` / `RemoveEffect` breaks the pairing: `mooddrift` (docs/191, `MoodDrift.cs`) sets
    the target to the sum of the live instances per instance axis after every `UpdateBuffs` and would undo it, and a
    switch flip between add and removal would leave a permanent offset;
  - on the instance, add and removal (`OnRemoved`, `ChangeMoodValue`, `mooddrift`) all read the same axis.
- Flavour: unchanged code. A remapped buff acts like a Happy one: positive values lift the bar toward Happy, Very Happy,
  Elated; WastedGreatIdea can make Happy the lowest slot, so a negative mood reads Sad / Depressed. `MoodFlavor.Fulfilled`
  needs `mMoodValue > kMoodSuperBarEnd`, which the clamp in `UpdateMoodLerp` prevents: it was unreachable before and is now.
- Saved: a remapped instance is saved with axis Happy (an existing field, no format change). With the switch turned off
  later it stays Happy until it ends (360 minutes at most).
- Without the mod **[verified, code]**: `BuffInstance.OnLoadFixup` adds the saved value to the saved axis and `OnRemoved`
  takes the same value off the same axis, so such a moodlet ends normally and leaves nothing behind.
- Scope: the Sim who gets the buff. At load, before the active household is known, every Sim counts as unknown scope:
  only the `hh` switch remaps there **[inferred]**.

## 2. `zeromoodbuffs`: four moodlets worth 0 [verified]

- `ParseBuffData` reads a missing `EffectValue` as 0. `AddBuff` keeps the data value when the caller passes
  `int.MaxValue` (the `AddElement(buff, origin)` overloads).
- Four callers do that for a buff with no value:
  - `Jukebox.AddEnjoyingMusicCallback`: `AddElement(EnjoyingMusic, FromJukeBox)`;
  - `PortableMp3Player.AddEnjoyingMusicBuff`: `AddElement(EnjoyingMusic, FromPortableMP3Player)`;
  - `CollegeOfScience` Science Test Subject: `AddElement(Rejuvinated, FromBeingScienceTestSubject)` (the Day Spa passes
    `kTreatmentMoodBoosts` 10 / 20 / 30 for the same buff);
  - `PetBed` Sleep: `AddElement(Comfy, FromSleepingInPetBed)` (the pet house passes `kComfyScore`).
- Fix: in the `AddBuff` hook, for exactly these buff and origin pairs, when the caller asked for the data default and
  the data value is 0, the mood is EA's own value for that kind of source:
  - Enjoying Music: `BuffEnjoyingMusic.IncreasedMoodScore` (10), the flat value EA's DJ booth and fairy house give;
  - Rejuvenated: `DaySpa.kTreatmentMoodBoosts[0]` (10), the shortest spa treatment;
  - pet bed Comfy: `PetHouse.kComfyScore` (30), a pet asleep in a pet house.
- Scope: the Sim who gets the buff.
- Not built: the report's second part, the Jukebox's `RemoveElement(EnjoyingMusic)` that clears a stereo's ref-count
  entry. Every later path ends in the same state with or without the entry (the stereo's next callback and
  `RemoveElement(guid, id)` treat a missing entry like an emptied one), so there is nothing to see.

## 3. `meditatementalcat`: Meditate never takes off a negative mental moodlet [verified; list is a choice]

- `MartialArts.Meditate` asks `GetRandomBuffOfGivenCategoryAndPolarity(Mental, Negative)` every
  `kFrequencyToRemoveNegativeMentalMoodlets` (15) minutes and removes the answer. `ParseBuffData` reads a `Category`
  column that none of the shipped rows has, so every buff is `BuffCategory.None` and the answer is always null.
- Fix: when EA's pick finds nothing, a random buff of the Sim from our list (EA's filter otherwise: not a perma
  moodlet, negative polarity). EA's answer wins if a row ever carries a category.
- The list (negative, Stressed axis, timed, about the Sim's state of mind, no `OnRemoval` of its own): Scared,
  FeelingAnxious, Overworked, FrightenedByVR, Spooked, LifesNotFair, BloggedOut, BadDate, Defeat, HorrifiedSleep,
  Scolded, ShreddedDignity, NearDeathExperience, Gnightmare, MurphyClinophobia, MinorSetback, BadTestTaker,
  Sims4BadDream, FearOfHuman, BrainFry, NeedToBrood.
- Left out: physical ones (Dizzy, HeatingUp, TooMuchSun, ShortOut, WretchingRainbows), ones the world re-applies
  (surroundings, TooManyPeople, MissingWork, Panicked), punishments and life events (Detention, CaughtAfterCurfew,
  Fired, Denied, Ditched, DumpedByText), magic, curses and fortunes, and Horrified / Terrified (own `OnRemoval`).
- **Default ON since v0.3.5** (`meditatementalcat` and `...hh`, 2026-12-15): EA never shipped the categories, so the list is ours.
- Scope: the meditating Sim.

## 4. `cozyfirerestore`: Warm Self loses the fireplace's Cozy Fire [verified]

- `Fireplace` Warm Self adds Warmed (+25, 180 minutes). `BuffWarmed.OnAddition` calls `RemoveElement(CozyFire)`, which
  is `RemoveElement(guid, clearRefCounts: true)`: the fireplace's source entry is deleted with the buff. Cozy Fire's
  `ShouldAdd` refuses it while Warmed is on.
- `BuffWarmed.OnRemoval` re-adds only when `BuffActiveCount(CozyFire) > 0`, through `AddElementFromList`, which is
  `AddElement(guid, origin)`: the data default, and Cozy Fire has no value. So after Warm Self the Sim by the fire has
  no Cozy Fire, or (when a fire pulse re-created the entry meanwhile) Cozy Fire at 0.
- Fix: `OnAddition` runs EA's line with `clearRefCounts: false`, so the entry stays. `OnRemoval` with an entry does what
  `RemoveElement(guid, id)` does after a source goes: `TimeoutSources(0)`, then `AddElementIgnoreDelay(guid, Mood,
  MaxTimeout, SourceOrigin)`, or `AddElementPaused` with paused sources only. Leaving the fire still removes it
  (`RemoveElement(CozyFire, id)`), entry and all.
- Travel: when Warmed is removed by `StoreBuffsForTravel` the kept entry is dropped instead of re-added (the store
  would take the buff off again and fire a second Got Buff event).
- Scope: the warmed Sim. `buffsrcempty` (docs/622 §6) drops only entries with no source, so it leaves this one.

## 5. `singedreact`: only service Sims react to a singed Sim [verified; intent from the tuning comment]

- `BuffSinged.OnAddition`: every Sim within `kDistanceForOtherSimsToReact` (10) with `sim != actor`, the same room,
  child or older and `sim.Service != null` plays Shocked with `CriticalWithRoute`. The tunable's comment: "Distance at
  which other Sims will run over and react to this Sim being shocked". The candy-theft sibling (`StealCandy`) has no
  service test.
- Fix: after EA's method, the same loop for the Sims EA skipped (`Service == null`), humans only, with EA's call. Service
  Sims keep EA's reaction; nobody reacts twice.
- Scope: the witness. **`singedreacthh` default OFF**: household witnesses would drop what they do and route over;
  that needs an A/B first. The base switch covers visitors and townies.

## 6. `travelbuffsideeffects`: leaving for travel runs removal side effects [mechanism verified; impact inferred]

- `StoreBuffsForTravel` keeps the Travel buffs and calls `RemoveAllElements`, which runs every buff's `OnRemoval`:
  - `BuffPowerNap.OnRemoval` sets six motives to max (a free refill on the way out);
  - `BuffDepletedMagic.OnRemoval` sets MagicFatigue to `kRecoveryValue` (travel cures Depleted Magic);
  - `BuffBotinitusMinorous.OnRemoval` queues Become Plant Sim on the leaving Sim (EA's two cures cancel it; travel does
    not). Botinitus is a Travel buff, so it is also re-added on arrival and runs out there.
- Callers: `TravelUtil`, `GameStates` (two), `FreeVacationPickupSituation`, `Passport` upload, and the repo's own
  `EaVacation.cs` (vacexport). All go through the one method.
- Fix: a marker on the buff manager while `StoreBuffsForTravel` runs; the `OnRemoval` methods of Power Nap and
  Botinitus return without their side effect inside it. Every other removal (timeout, cure, reset) runs EA's method.
- Existing hooks: none of these four methods was swapped before. `BuffSharedState.cs` hooks `OnAddition` of other buffs
  for the travel re-add; `EaVacation.cs` only calls the method.
- Scope: the leaving Sim (mostly household Sims, so the `hh` switch does most of the work).
- **Depleted Magic stays EA's** (no hook). The moodlet has no Travel flag, so it is gone on arrival. Read in the IL: EA
  sets the witch's magic value in the moodlet's removal and the set-up of a witch when her Sim is
  created (there to the motive's minimum) **[verified]**; the spells change it. Whether a value left over from the trip
  comes back by itself was not settled, so the fix leaves the moodlet out and the trip cures it as in vanilla.

## 7. Looked at, not built

- **The parents' return buff** (`ParentsLeavingTownSituation.kParentReturnBuffList`, `FromFreeVacation`): Rejuvenated
  and Relaxed come with the data default and have no value. Same pattern as §2, but Relaxed needs a value choice.
- **`BuffTranquil.OnAddition`** (Tranquil, Rejuvenated) tests the new buff's own value (`bi.EffectValueForSim < 0`)
  instead of each Angry / Stressed buff's, so it never removes one. Out of scope here.
- **BrainDead's influence drop** (report): shipped `kInfluenceSkillDropMultiplier` is 0, so nothing happens.

## 8. Checks

- `node tools/selftest/bufffix/run.ts`: 41 rows (household gate, each rule, EA's paths as mutants), and a check that
  only the removals of Power Nap, Botinitus and Warmed are hooked. Mutants: `// mutant:` lines in `BuffFixCore.cs`.
- Repro `bufffix-check`: base switches off (`hh` on), `BuffFixCheck status`, all on, `status`. Expected: `hooks=10/10
  errors=0 not-found=none`, switches `010101010101` then `111111111111`.
- `BuffFixCheck status`: per fix, how often it acted this session.
- In game (contributor's forced repro on Baseline-BP-Spring, PR #1116, switch off against on; it shows the outcome, not a
  counter): `fulfilledaxis` (Rare Delicacy and Shared Great Idea land on Happy), `zeromoodbuffs` (0 against 10),
  `singedreact` (0 against 3 reactions, base switch), `meditatementalcat` (none against Scared),
  `travelbuffsideeffects` (a household Sim with Power Nap and Energy -50: 100 against -50). Only the travel result names
  a household Sim; `fulfilledaxishh`, `zeromoodbuffshh` and
  `meditatementalcathh` are on since 2026-12-15 without such a run. Botinitus was not run.

## 9. Still inferred

- The tunable values (C# defaults) and the shipped buff table read from one extracted copy.
- §1 at load: who counts as household before the active household is set.
- §5: household witnesses' routed reactions (why `hh` is off).
- §6: whether a witch's magic value recovers without the moodlet; the Botinitus part in game.

## 10. Forced repros and counters

One repro per switch: `fulfilledaxis-force`, `zeromoodbuffs-force`, `meditatementalcat-force`, `cozyfirerestore-force`,
`singedreact-force`, `travelbuffsideeffects-force`. Queue `tools/harness/queues/force-pr1116-1221.json`, one job each:
switch and hh twin off, then on, on an NPC. Agent steps `<switch>_force` (ForceBuffHandlers.cs) make EA's own call.
Counters 23040-23060 (would, fixed, errors per fix) are in the counter dump and in `BuffFixCheck result <switch>`.
Built 2026-12-21 from code, not yet run in game.
