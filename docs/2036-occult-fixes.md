# 2036: EA occult defects (vampire, werewolf, zombie, mermaid)

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped tuning XML. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one pair per fix unless noted: `vampcuretrait`, `curebite`, `zombieflagswap`, `werewolfvoice`, `mermaidtimer`, each
with an `...hh` switch, plus `zombiegohomehh` and `brainfreezechance` (single switches, sections 5 and 6). The base switch
never acts when a household, selected or unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA
bug and the fix keeps EA's own path). Defaults: all on except `curebite` / `curebitehh` and `brainfreezechance`. Code:
`mods/ts3fixes/src/OccultFix.cs`, rules in `OccultFixCore.cs`, self-check `tools/selftest/occultfix` (40 rows), repro
`occultfix-check`, status op `OccultFixCheck`. Counters in block 22800-22839 (section 10), nothing saved, no save format change.

Hooks: every target was grepped in `mods/` first. `OccultManager.RemoveOccultType` is already swapped by `DoorGen.cs`
(`DoorGenOccultHook.RemHook`), so section 1 is a call added to that hook, not a second swap. `OccultWerewolf` and
`OccultFairy.SetupSimHandlers` are swapped by `Batch582Logic.cs`; `OccultMermaid.SetupSimHandlers` (section 9) is not.

## 1. `vampcuretrait`: a cured vampire keeps its hidden trait and turns back [verified]

- `OccultVampire.OnAddition` adds `VampireHiddenTrait` at every age. `OccultVampire.OnRemoval` returns at once when the
  Sim is not instantiated, and removes the trait only for a young adult or older.
- `OccultManager.RestoreOccultIfNecessary` (every live-mode start, `LiveModeState.Startup`, for every Sim on a lot) sees an
  empty occult list plus an occult trait and runs `RestoreOccultsOneShot`, which calls `AddOccultType(Vampire, fromRestore)`
  for a Sim with the trait. `RestoreOccults` (from `Sim.Startup`, for every Sim on a lot) does the same even with other
  occults.
- Paths that leave the trait: story progression's `RemoveVampires.Execute` (the Sim is not instantiated), and any removal
  for a child or teen vampire (the vampire cure potion, The Cure, the remove-occult reward). `VampireCurePotion.Drink`'s
  test has no age check; whether its ITUN lets a child or teen drink was not read **[inferred]**.
- Seen in play **[inferred]**: the cured Sim is a vampire again at the next live-mode start.
- Fix: after EA's `RemoveOccultType` with the Vampire bit, a Sim that is no vampire any more and still has the trait loses
  it through EA's own `TraitManager.RemoveElement` (the call `OnRemoval` makes for a live adult). The call sits in
  `DoorGenOccultHook.RemHook` behind the switch.
- Scope: the Sim of the occult manager (`IsPlayerDesc`, so a Sim that is not instantiated is checked by its household).
- Not changed: for a Sim that is not instantiated EA also keeps the vampire fangs (`Dental` / `BirthMark` body types) and
  the `VampireFood` favourite. Removing the fangs rebuilds every outfit of an unloaded Sim; left for a look in game.

## 2. `curebite`: The Cure leaves a bite that turns the Sim later [verified code; intent unclear, default OFF]

- `BuffVampireBite.OnRemoval` and `BuffOnceBittenTwiceShy.OnRemoval` turn the Sim (vampire, werewolf) when its occult mask
  is `None`, whatever ended the buff.
- `BuffFeelingCured.CureTheSim` (The Cure, on addition and re-addition) removes every occult and the Zombie, PermaZombie,
  Toad, Pestilence and Sick And Tired buffs, not the bites. The Cure can be drunk while bitten.
- So a bitten Sim that drinks The Cure is human, then turns when the bite ends.
- Fix: after EA's `CureTheSim` the two bite buffs are removed; while that removal runs, their `OnRemoval` is EA's body
  without the turn (the bite alarm is removed; the base `Buff.OnRemoval` is empty).
- **Default OFF** (`curebite` and `curebitehh`): whether The Cure is meant to stop a bite is a design call.

## 3. `zombieflagswap`: a Zombie / PermaZombie swap clears IsZombie [verified]

- `BuffZombie.OnAddition` and `BuffPermaZombie.OnAddition` set `SimDescription.IsZombie`, then call
  `BuffTransformation.OnAddition`, which removes the Sim's current transformation buff. The removed zombie buff's
  `OnRemoval` clears `IsZombie`.
- `ShouldBlockByPriority` blocks only a lower priority; both buffs ship priority 2, so either replaces the other (Brain
  Freeze's Zombie to PermaZombie step, a zombie potion on a PermaZombie).
- Effect: the Sim is a zombie with `IsZombie` false: every `IsZombie` gate (zombie socials, the full-moon zombie pick,
  fairy and other tests) treats it as a human. EA itself avoids the swap's order in `BuffZombieFreeze` (remove, then add).
- Fix: after EA's `OnAddition`, `IsZombie` is set again (EA's own first line).
- Not built: refusing a Zombie on a PermaZombie (a downgrade by equal priority) is a design change.

## 4. `werewolfvoice`: the wolf pitch stays [verified]

- `OccultWerewolf.TransformationBase` saves `VoicePitchModifier` into `OccultWerewolf.mOriginalVoicePitchModifier` and sets
  0 at the wolf form (event 100); the transformation to human (event 101) removes the Werewolf buff and writes the saved
  pitch back.
- A Werewolf buff that ends any other way never writes it back: The Cure in wolf form (`OccultWerewolf.OnRemoval` removes
  the transformation buff), another transformation buff replacing it, travel (the buff does not travel:
  `StoreBuffsForTravel` removes it) or a reset. The Sim keeps pitch 0 as a human.
- `OccultWerewolf.PracticeFight` adds the Werewolf buff without saving or setting the pitch. Its later transformation to
  human writes back the value of an older transformation, or 0 when there never was one.
- Fix: after EA's `BuffWerewolf.BuffInstanceWerewolf.RemoveEffects` (it runs on every removal of an applied Werewolf
  buff), the pitch EA saved goes back while the Sim still has EA's 0 and EA did save one. At the transformation to
  human, when the pitch is not 0 (the wolf form never saved one), EA's `RemoveWerewolfFormEffects` runs as it is and the
  hook then writes back the pitch the Sim had before it, when EA's write changed it (`OccultFixCore.PutPitchBack`).
  Nothing of EA's method is carried. Off, or pitch 0: EA's method alone.
- Fact request R7-WWV (no decompiling; answer from the game): does the `SimDescription.VoicePitchModifier` setter only
  store the value, or does it also refresh the voice or the outfit (a second write within the same call would then do
  that twice)? Why: the old shape skipped EA's write; the new one undoes it, which is the same only if the write has no
  side effect beyond the stored value.
- EA's values only: nothing writes a pitch EA did not save.
- Limit **[inferred]**: a human pitch of exactly 0 cannot be told from the wolf pitch; such a Sim gets EA's behaviour.

## 5. `zombiegohomehh`: household Sims are sent home when the zombie buff ends [verified]

- The Zombie and PermaZombie buffs' removal callback (`BuffTransformationCallback.OnRemovalOfZombification`) calls
  `Sim.MakeSimGoHome` (Autonomous priority) with no household test: a household Sim gets a `GoHome` pushed, at home or
  away (Reanimate's epic failure, the zombie potion, Brain Freeze, The Cure).
- Fix: the call is skipped for a selectable, selected or active-household Sim. NPCs keep EA's push.
- Name: the repo's rule is that a base switch never acts for a household Sim and `...hh` is the household widening
  (`autqueuehh` is a lone `hh` switch for a household-only change). This fix acts on household and selected Sims only, so
  it is one `hh` switch with no base switch. A household-less Sim counts as an NPC here (EA's push kept), the safe side
  for a switch that spares the player's Sims.

## 6. `brainfreezechance`: Brain Freeze chances shipped as fractions [verified code; intent inferred, default OFF]

- `BuffZombieFreeze.OnTimeout` rolls `RandomChance(kPercentChanceZombified)` and `RandomChance(kPercentChancePermaZombified)`;
  `RandomChance` is percent (`GetFloat(0, 100) < chance`). The code defaults are 50 / 50 and the tuning comment says
  "Range: 0-100".
- The shipped tuning sets 0.5 / 0.1, so a teen or older Sim that eats Brain Freeze turns into a zombie on 0.5% of
  timeouts and a zombie into a PermaZombie on 0.1%. The sibling `kBrainFreezeCreepedOutChance` ships 50.
- Fix (when on): for the call a shipped value in (0, 1] is read as a 0-1 fraction (0.5 -> 50%, 0.1 -> 10%); the statics
  are put back after EA's method.
- Scope: every Sim (opt-in tuning reading, no household gate: the player turns it on for their own Sims).
- **Default OFF**: that the values were meant as fractions is inferred.

## 7. Werewolf Scratch toddler gate: not built [inferred]

- `OccultWerewolf.WerewolfScratchObject.Definition.Test` returns false only when the actor is not a toddler and has no
  `LycanthropyWerewolf`: every toddler passes that line. Its `Run` has walk distances for adults and children only.
- Whether a toddler gets the menu depends on the interaction's tuning (ITUN age list), which is not in the extracted data
  used here. Not built until the ITUN is read.

## 8. Fresh magic and battery at spawn: not built

- `OccultGenie` and `OccultUnicorn` create a new, full `OccultMagicPointSystem`; `OccultRobot.SetupInstantiatedSim` sets
  battery and maintenance to max on every spawn and travel return. It favours the player and changes nothing that breaks.

## 9. `mermaidtimer`: every load restarts the Diving Deficiency timer [verified]

- `OccultMermaid.SetupSimHandlers` runs on every load and instantiation and calls `BeginDivingDeficiencyAlarm`, which
  removes the pending global alarm and adds a new 24-hour one (`kTimeUntilDivingDeficiency`). The alarm is
  `AlwaysPersisted` and the handle field is saved, so the old alarm was still valid.
- Effect **[inferred]**: a mermaid that is saved and loaded (or re-instantiated) within 24 hours never gets Diving
  Deficiency, so never dries out to human.
- Fix: when the mermaid's own alarm is still pending (valid handle, time left in `AlarmManager.Global`, and the timer's
  callback belongs to this mermaid, so a handle from another world after travel does not count), the hook clears the
  handle field and runs EA's `SetupSimHandlers` as it is: its stop finds no alarm, so the pending one keeps its time.
  Afterwards, while the kept alarm is still pending, EA's fresh 24-hour alarm is removed and the kept handle goes back
  into the field (`OccultFixCore.PutAlarmBack`, `RemoveFresh`); if the kept alarm went away meanwhile, EA's result
  stays. Otherwise (switch off, no pending own alarm) EA's method runs with nothing changed.
- Fact request R7-MER (no decompiling; answer from the game): (1) does `BeginDivingDeficiencyAlarm` stop the old alarm
  only through `mDivingDeficiencyAlarm` (`AlarmManager.Global.RemoveAlarm(field)`) and store the new handle back in that
  field; (2) is `RemoveAlarm(AlarmHandle.kInvalidHandle)` a no-op; (3) does `SetupSimHandlers` read the field anywhere
  else. Why: if (1) reaches the alarm another way the kept alarm is gone after EA's method and the fix does nothing
  (`mermaidtimer=0`, EA's result); if (2) throws, the hook's finally still puts the handle back but EA's re-add after
  the throw does not run.
- Scope: the mermaid's Sim (`IsPlayerDesc`).

## 10. Checks

- `node tools/selftest/occultfix/run.ts`: 40 rows (household gate, each rule, EA's rules as mutants).
- Repro `occultfix-check`: switches off, `OccultFixCheck status`, switches on, `status`. Expected: `hooks=12/12 errors=0
  not-found=none` (the 12 include DoorGen.cs's two `OccultManager` swaps).
- `OccultFixCheck status`: per fix, how often it acted this session (`werewolfvoice=restored/EA-writes-undone`).
- Counters (block 22800-22839, `docs/registry.md`): per fix would (the case was seen with the switch off for that Sim, EA's
  code ran), fixed NPC, fixed household Sim, errors: vampcuretrait 22800-22803, curebite 22804-22807, zombieflagswap
  22808-22811, werewolfvoice 22812-22815 (22828 EA pitch writes undone), zombiegohomehh 22816 / 22817 / 22819 errors,
  brainfreezechance 22820 / 22821 / 22823 errors (counted when EA's body rolls), mermaidtimer 22824-22827. The hooks run
  their read-only detection with the switch off too. The transformation to human's own Werewolf buff removal is no case
  (EA writes the pitch right after) and is not counted. `OccultFixCheck("result <switch>")` writes one line
  `<switch> result (switch on|off): would ..., fixed ..., errors ...` to ts3native.log.
- Forced repros (one per fix, agent steps in `ForceOccultHandlers.cs`): `vampcuretrait-force`, `curebite-force`,
  `zombieflagswap-force`, `werewolfvoice-force`, `zombiegohomehh-force`, `brainfreezechance-force`, `mermaidtimer-force`;
  queue `tools/harness/queues/force-pr1110-1221.json`. Each runs EA's buggy path with the switch off (verdict BROKEN, would
  up) and on (verdict FIXED, fixed up, errors 0). brainfreezechance is a random roll: up to 20 EA timeouts, BROKEN at
  most 1 hit, FIXED at 4 hits. Built from code on 2026-12-21, not yet run in game.

## 11. Still inferred

- The in-game effect of every fix: nothing was run in game.
- That each hook goes in (`hooks=12/12`): the targets resolve at build time, the swap itself runs in game.
- §1: that the restore really fires on the next live-mode start for a story-progression cure (the path is read, not seen).
- §2 and §6: EA's intent (both default OFF).
- §7: the Scratch ITUN age list.
- §9: that the global alarm manager is loaded before `SetupSimHandlers` runs at a world load (if not, EA's method runs).
