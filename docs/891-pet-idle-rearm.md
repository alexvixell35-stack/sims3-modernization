# 891. A standing pet takes a Sim-like shape: the idle machine on the human defaults (`petidlerearm`), and pet idles with no clip (`petidleversion`, `petreactionclips`)

Contributor doc (range 600-899). Switches `petidlerearm` (the stretch fix, §3), `petidleversion` (pet idles tagged
BaseGame, §8), `petreactionclips` (pet reaction rows naming a missing clip, §9) and `petidletrace`
(diagnostic, §7), all off by default. Counter slots: none yet (the contributor slot blocks are full; maintainers to assign). Repros
`pet-idle-version`, `pet-idle-reactions`, `pet-idle-rearm`. Status: stretch filmed from the defaults state, the tag and reaction fixes A/B in one load in
game (§8, §9), 2026-12-08/09,
Linux/Proton; the reporter's play with the switches on 2026-12-10 (§8.1).

**Short answer.** Filmed (§8): a cat whose standing idle machine holds the graph defaults (`a_idle_neutral_loop_1`, a name with
only human clips) is drawn upright and thin, the reported stretch; `petidlerearm` puts EA's pet values back, and on the same save
the stretch is gone with it on (filmed A/B, §8). How a pet's machine gets there in play is still open. Two EA tuning bugs found on the way: the seven
pet versions of the happy-mood idle (`*_idle_stand_perkUpHappy_x`) are tagged BaseGame while their clips exist only in Pets
(`petidleversion`, §8), and four pet reaction rows name clips no pack has (`petreactionclips`, §9). The filmed test of the BaseGame
tag showed no Sim shape, but in the reporter's play a stretch was seen with `petidlerearm` alone, on a session whose only bad state
was that tag, and none with all three on (§8.1). `petidlerearm` acts after the pick, so turn `petidleversion` on with it.

Reported and traced by Iceflower (GitHub IceFlovver).

## 1. Symptom

A standing pet (cat, dog, horse) briefly takes a tall, thin, Sim-like shape, then snaps back, around the moment its idle thought
balloon appears **[community]**: [Pets sometimes stretch when idle](https://forums.ea.com/discussions/the-sims-3-technical-issues-en/pets-sometimes-stretch-when-idle-/11152167),
[Cats stretch when idle](https://forums.ea.com/discussions/the-sims-3-technical-issues-en/cats-stretch-when-idle-/11164158). Unmodded games too.

## 2. What is known

- **[verified, game files]** `Game/Bin/Jazz/JazzData.package`, `idle.jazz` machine `Idle`: parameter defaults `AnimationName` =
  `a_idle_neutral_loop_1`, `ProductVersion` = 0, `x:age` = todler, `x:Species` = human. Pets use this machine for standing idles.
- **[verified, game files]** `a_idle_neutral_loop_1` has adult, child, toddler and elder human clips in base `FullBuild0.package`
  only; no pet key in any pack. `a_idle_stand_breathe_x` exists only as the seven pet variants in EP5 `FullBuild0_p10.package`
  (group 0x48000000).
- **[verified, decompiled script, not committed]** `Sim.StandingPosture.Idle` catches `SacsErrorException`, resets the machine and
  re-enters `standing_idle`, without `SetDefaultIdleAnim`.
- **[verified, decompiled script]** `Sim.OnLoad` calls `SetDefaultIdleAnim` only for a new game.
- **[verified, decompiled script]** The only EA writers of `AnimationName` on that machine are `SetDefaultIdleAnim` (pets:
  `a_idle_stand_breathe_x` with version EP5) and `ChooseStandingIdle` (the idle tuning's name and version).
- **[inferred]** A pet whose machine holds the defaults (or a pet idle with a version other than EP5) asks for a clip no pack has
  for its species, and shows the wrong shape until `ChooseStandingIdle` writes a pet idle. Which event puts a machine into that
  state in play is open (maintainer static analysis: the reset in the catch path keeps the parameter table, so it is not that
  path by itself; a load that drops the parameters is one candidate). The fix does not depend on the answer.

## 3. The fix

A detector plus a state-based re-arm, in ts3fixes (`mods/ts3fixes/src/PetIdle.cs`):

- A step in the existing `Sim.LoopIdle` hook (`LoopIdleHook.cs`), before the idle runs: for a pet (`Sim.IsPet`) whose `Standing`
  is a `Sim.StandingPosture` with a machine, read `AnimationName` and `ProductVersion`. Bad state = the name is the hash of
  `a_idle_neutral_loop_1`, or the version is not EP5.
- Switch off: one log line per case (`petidle default: <pet> name=<hash> pv=<n> from=Idle`, capped at 20 a minute and 300 a
  session) and a count. Switch on: also EA's own `SetDefaultIdleAnim()` on that posture, and a re-arm count.
- One pass over every pet at each world load (`from=load`): `Sim.OnLoad` re-arms only new games.
- Why a `LoopIdle` step and not a swap of `StandingPosture.Idle` **[verified, metadata]**: `StandingPosture.Idle` is virtual and
  `PetStandingPosture.Idle` overrides it and calls the base; the repo's swaps drop the virtual flag (docs/67 §33, the reason
  `rabbitholedoor` stopped working in v0.2.6). `Sim.LoopIdle` is not virtual and already has one hook for every switch, so the
  step adds no swap and no stack frame. Checking before the idle means the bad clip is not asked for in that loop.
- Cost: two parameter reads per pet idle loop, and nothing for Sims. Errors are caught and counted; a `ResetException` passes.
- Unbounded worlds: no world-sized state; the load pass is proportional to the number of pets.

**Household rule:** household pets are included on purpose. The fix restores the values EA itself writes for every pet; it adds
no skip, cap, teleport or fake and writes nothing to saves (EA bug fix, allowed for household Sims).

**Risk [inferred]:** a pet idle from a pack other than EP5 that `ChooseStandingIdle` writes with its own version would also count
as bad and be replaced with the breathe idle when the switch is on. The off-arm log shows whether any such idle exists before the
switch is turned on.

## 4. Counters

Until slots are assigned, `PetIdleCheck("state")` reports them: seen (bad states found), re-armed (switch on), errors. Moving them
to `PatchCounters()` is a three-line change once three slots are reserved.

## 5. Repro

`tools/harness/repros.json` `pet-idle-rearm`, check `Ts3Fixes.Fixes.PetIdleCheck` (`state`, `broken`, `fixed`, `set`, `read`):

1. Switch off; on a standing adult cat (made with `make_sim` when the save has none) set the standing machine's `AnimationName` to
   `a_idle_neutral_loop_1` and `ProductVersion` to 0, then `LoopIdle()`. Expect the detector line and seen >= 1.
2. Set the defaults again, save, reload, read both parameters: tells whether the machine keeps its parameters across a load.
3. Switch on, same steps. Expect re-armed >= 1 and the machine off the defaults with version EP5.

Optional natural triggers (not scripted): a pair animation on a cat whose state machine is left undisposed, then `LoopIdle()` twice
on that cat; a routing push (`BePushed`).

## 6. Results

Run 2026-12-08 (results file `docs/data/results/2026-12-08-iceflovver-pet-idle-rearm.md`): Linux + Steam Proton, v0.3.3
release ts3native (0.36.310-m1203d) with ts3fixes and ts3agent built from the v0.3.3 tag plus this fix, on the reporter's own save
(9 pets), steps sent one by one through the probe:

- **[verified]** Healthy pets read `ProductVersion` = 512 (EP5 as a number). A script `SetParameter` with the enum stores the hash of
  its name instead (`(ProductVersion)0` read back as `HashString32("Undefined")`); the check accepts both forms of EP5.
- **[verified]** No false alarm: about 1,400 checks on 9 pets over 2 minutes at normal speed found no bad state.
- **[verified]** Natural case, switch off: `petidle default: <dog> name=A72E7658 pv=1 from=Idle`: a pet's own idle pick with version 1
  (BaseGame), the "wrong product version" source; the name hash is not resolved yet.
- **[verified]** Off arm (`broken`): defaults detected, `seen +1`, `re-armed +0`. The running cat replaced them with a pet idle within
  10 s on its own (EA's `ChooseStandingIdle`).
- **[verified]** Save and reload while the cat held the defaults (Q3): the machine **keeps** its parameters across a load; the world-load
  pass logged `from=load`. Within 8 s of unpausing EA had put that cat back on breathe/EP5 itself.
- **[verified]** On arm (`fixed`): `re-armed +1`, the cat back on `a_idle_stand_breathe_x` (3719A5B9) with 512; all 9 pets on 512 after.
- **[verified]** `Sim.LoopIdle` throws when called from another task, so the check runs the hook's own test; the hook step ran on the
  pets' own loops (the `checked` count rose by about 12 a second).
- Crashes: none from the fix. Three crashes on the first install were a version mismatch (ts3fixes / ts3agent from master on an older
  ts3native; gone with the matching v0.3.3 set). One crash in `msvcr80.dll` (+0xB89B) during the agent's `make_sim` on the matching set:
  the same signature as the ts3native `[PcCheck]` crash under Proton (an access violation in msvcr80.dll at +0xB89B at its first hourly write; gone with `[PcCheck] Enabled=0` in ts3native.ini, not part of this PR), found later that day [inferred: not this fix].
- Not seen: the stretch itself on screen while the defaults were set (not watched; filmed 2026-12-09, §8).
- 2026-12-09: `repro.ts run pet-idle-rearm --no-load` **PASS** (all steps, `make_sim` included, no crash with `[PcCheck] Enabled=0`).

## 7. Trace of every pet idle pick (`petidletrace`)

To tie the on-screen stretch to an idle and to count how often a pick lands on a clip the game cannot find:

- `mods/ts3fixes/src/PetIdleTrace.cs` wraps `Sim.ChooseStandingIdle` (the standing machine's event handler: `IdleManager.ChooseStandingIdle`
  picks a name and its `ProductVersion` from the idle tuning and the handler writes both to the machine). After EA's body it writes one
  line per pet pick to `ts3native.log`:
  `petidle pick: t=<UTC hh:mm:ss.fff>Z sim=<day> <hours> <pet> <Species>/<Age> <IdleManager.LastIdle> pv=<n> hash=<AnimationName> lod=<high|low> jazz=<graph|-> posture=<type> int=<interaction> [BAD]`.
  `BAD` = the state `petidlerearm` looks for. At most 120 lines a minute and 20,000 a session; per (species/age, idle, version) counts
  for `PetIdleCheck("picks")` (BAD first, at most 2000 keys). The `petidle default` lines now carry the same time stamps and context.
- The swap sits inside the `LoopIdle` -> posture `Idle` -> SACS event chain, so it is installed only when `kPetIdleTrace` is True at load
  (`node tools/setup/build-fixes.ts --on kPetIdleTrace` builds that package); the `petidletrace` switch then turns the lines off and on.
  `docs/data/swap-stack-audit.csv`: can yield, stub `ChooseOrig`, keep.
- `tools/pet-idle-clips.ts` (`--self-check`) reads the pick lines and checks, in the installed packages' indexes only, the CLIP keys the
  resolver tries (docs/388 Q4: the pet's (age, species) mask, then the adult mask, in the version's group, then group 0). MISSING = no
  tried key exists. [verified] The machine holds the species name (`ac_idle_stand_lookLeft_x`) and the clip is keyed by the `a_` name
  plus the mask (three EP5 keys found that way, none under the `ac_` names' own hashes); [inferred] the engine strips the species prefix.
  [inferred] Group = the version's bit number times 8 in the top byte (verified for BaseGame 0 and EP5 0x48).

First run (2026-12-08, Linux/Proton, v0.3.3 set): the trace installed and logged picks with `lod=high`, all three picks before the session
ended had EP5 clips (`FullBuild0_p10`). The cat saved on the defaults met them in its own idle loop (`from=Idle`) 5 s before its next
pick. The session then ended in the `[PcCheck]` crash under Proton (§6; not this code: no pet line near it).

## 8. Pet idles tagged BaseGame (`petidleversion`), and the stretch on screen

**The tag [verified 2026-12-08].** Three play sessions with `petidletrace` (437 pet idle picks, 44 idles, 9 pets): the only pick with no
clip was `ac_idle_stand_perkUpHappy_x` with ProductVersion 1 (BaseGame), 3 times (`BAD`), each at high LOD. Its name hash is the
`A72E7658` of the earlier natural catch. The time to the cat's next pick (0.13 s) is no evidence either way: with the fix on, the
next pick after a `perkUpHappy` with pv=512 came 0.27 s later too.
`tools/pet-idle-clips.ts` on the installed packages: all seven `*_idle_stand_perkUpHappy_x` are missing as BaseGame and found as EP5
(group 0x48000000, `FullBuild0_p10.package`). In EA's parsed tuning (1121 idle rows, 536 pet idles) exactly these seven are tagged
BaseGame. No pet fell into the graph defaults by itself (§2's other source); the one in the log was the forced repro cat from a save.
That this tag draws the Sim pose was the working theory; the second take below does not show it.

**Fix.** `mods/ts3fixes/src/PetIdleVersion.cs`: at each world load, every row of `IdleManager`'s public idle tables (standing,
seated, pet sitting, mood, trait, buff, reaction) whose animation is a pet clip (`ac_ cc_ ad_ cd_ al_ ah_ ch_`) and whose version is
BaseGame gets EP5, the pack that brought pets: no pet clip can be a base game clip. The resolver still tries group 0 after the
version's group (docs/388 Q4), so a pet clip a mod stores in group 0 is found as before. Switch off puts EA's tags back (in-load A/B).
No hook, no per-idle cost (one pass over the tables per world load), nothing written to saves. Household pets included: EA tuning bug
fix. With `petidleversion` on, `petidlerearm` (which counts any version other than EP5 as bad) no longer meets the perkUpHappy
case, so it only acts on machines on the graph defaults.

**In game [verified 2026-12-08]**: `repro.ts run pet-idle-version` PASS (off: BaseGame 7, the seven perkUpHappy idles; on: 7 tagged
EP5, BaseGame 0, EP5 536; off again: 7 back). Play with the switch on (same session, 401 picks): two `perkUpHappy` picks carried
pv=512, no `BAD`.

**On screen (2026-12-09, in-game recording, 30 fps, real time).** Reporter's save, speed 1, the selected adult cat watched.
- **[verified]** The stretch, from the graph defaults (§2-§3, `petidlerearm`'s case): the cat saved on the defaults in the §6 run
  (`a_idle_neutral_loop_1`, version "Undefined", saved that way by the §6 set-save-reload step) stands upright, tall and thin, when the game is
  unpaused, from 10.0 to about 13.8 s past the minute (UTC 18:22); the log has `petidle default: ... name=85DBCB44
  pv=2532820111 from=Idle` for that cat at 10.106 and its first pick (`ac_idle_stand_meow_x`, EP5) at 10.308. The shape stayed
  about 3.5 s after that pick **[inferred: the machine finishes the state it entered before taking the new clip]**.
- `PetIdleCheck("happy-base")` / `("happy-ep5")` put the selected cat, while its own idle loop runs (the check refuses
  otherwise), on `ac_idle_stand_perkUpHappy_x` with version 1 (as EA's tuning writes it) / 512 (as `petidleversion` makes it),
  through the `(uint, uint)` `SetParameter` overload (the string-keyed ones store the hash of the value's text). Second take, a
  Siamese adult cat in the open, three steps each: **[verified] no Sim shape with either version.** With version 1 the cat held the
  value about 6.3 s once (its loop met it 62 times) and played a normal, cat-shaped stretch the whole time; the other steps and
  all three with 512 show a normal cat too. (The loop meets the value about every 0.1 s whatever the clip: `LoopIdle` runs at that
  rate for every pet, so that rate is no sign of a missing clip.)
- **So [verified]:** the filmed stretch comes from the graph defaults (`a_idle_neutral_loop_1` has adult human clips in the base
  game: [inferred] the cat is drawn with a human clip), not from the BaseGame-tagged happy idle. Whether the game still finds the
  happy clip with version 1 or keeps the previous clip is not shown; `petidleversion` corrects the tag either way, but on this
  evidence it does not fix the visible stretch. `petidlerearm` is the stretch fix; which event puts a pet's machine on the
  defaults in play is still open (only the forced cat of §6 has been seen there). The reporter's play of 2026-12-10 (§8.1) points
  the other way for the happy idle; neither result is filmed in natural play.

**Where the defaults could come from (2026-12-09).**
- **[verified, decompiled script, not committed]** `StandingPosture.StartHighLODIdle` creates the machine only when there is none
  (`Sim.SacsInitStateMachineClient(actor, "idle", "standing")`) and calls `SetDefaultIdleAnim` right after; that method writes the
  breathe idle for every pet species and the version with `StateMachineClient.SetProductVersion(512)`. `StartLowLODIdle` disposes the
  machine (unless the Sim has a bridge origin); `OnReset` and `Sim.ResetIdleLOD` go through these two. So a new machine gets the pet
  values in the same script call. The other `SetDefaultIdleAnim` callers: `Sim.OnLoad` (new game), `Urnstone.ResurrectSim`,
  `OccultManager.AddOccultType`, `OccultFairy.OnRemoval`.
- **[verified, in game]** The `Idle` catch path does not drop them: `PetIdleCheck("reset")` runs its `Reset()` then
  `EnterState("x", "standing_idle")` on the selected idle cat; 3 of 3 runs read the same name and 512 before, after `Reset` and after
  `EnterState`, and the filmed cat kept its shape (agrees with the maintainers' static reading).
- **[verified, in game, filmed]** Low to high detail: repeated zoom-outs to the neighbourhood view and back with the camera on the cat;
  its picks paused while far and resumed with two picks within 0.2 s (a new machine); no frame of the cat out of shape at any
  zoom-in (every frame checked at the three zoom-ins in one file).
- **[verified, logs]** In four saved play sessions and today's, no pet other than the forced cat ever met the defaults.
- **[verified, in game, filmed]** EA socials with an adult Sim: Pet, Play and Pick up / put down on an adult cat, with every pet's
  standing machine read twice a second (`PetIdleCheck("pets")`): the cat moved through `PetSurfacePosture` and
  `BeingCarriedPetPosture` and back; no pet's machine ever held the defaults or a version other than 512, no detector line, and the
  cat kept its shape at each hand-back to standing that was recorded (the carry's own hand-back fell between two files).
- **[verified, in game, polled]** Toddler-cat interaction mods outside this repo (hug, pet twice, nap by a cat): every
  pet's machine held pet values with 512 throughout, no detector line, and no stretch seen by the reporter.
- Not tested: travel, and pets placed or spawned in play (strays, wild horses).

**The fix on screen [verified 2026-12-09, filmed A/B].** `PetIdle-BP.sims3` (the §6 save: the cat kept on the defaults) loaded twice,
camera low on the cat, recording started before unpausing:
- `petidlerearm` off: the load pass logs `from=load`; at unpause the cat's idle loop meets the defaults (`from=Idle`) and the cat is
  drawn upright and thin for about 2.5 s, then back to a cat.
- `petidlerearm` on: the load pass logs `from=load, re-armed` (breathe, 512) before unpause; no `from=Idle` line, and no frame of
  the cat out of shape in the same window.
A cat put on the defaults in play, or saved on them, does not always show it: EA's next pick often replaces the values before the
machine plays them (two such takes, no stretch with the switch off either). What the saved state of `PetIdle-BP` adds is not known.

### 8.1 The reporter's play with the switches on (2026-12-10)

Linux/Proton, the v0.3.3 set with `[PcCheck] Enabled=0`, ts3fixes from this branch's v0.3.3 test build with the switches on at
load, `petidletrace` off, no agent, the reporter's usual save and mods. Not filmed; what was seen is the reporter's account.

| switches on at load | play after the world load | seen | log |
|---|---|---|---|
| `petidlerearm` | about 8 min | a pet stretch | one pet line: `petidle default: <cat> name=A72E7658 pv=1 from=Idle ..., re-armed` (the happy idle, BaseGame) |
| `petidlerearm`, `petidleversion`, `petreactionclips` | about 6 min | no stretch | `petidle version: on: 7 pet idles tagged BaseGame now EP5`, `petidle reactions: on: 5 changes`, no `petidle default` line |

**[inferred]** `petidlerearm` checks the machine in the pet's idle loop, after the pick, so with it alone a pick of the BaseGame happy
idle can play for a moment before EA's values are put back; `petidleversion` stops that pick from being wrong at all. The time of
the stretch was not noted, so it is not tied to that log line, and §8's filmed `happy-base` take showed no Sim shape. Two short
sessions: a hint, not proof. Recommended: `petidleversion` on together with `petidlerearm`.

## 9. The same bug in the reaction table (`petreactionclips`)

**Cause [verified 2026-12-08, game files].** EA's parsed reaction rows (`IdleManager.sReactionAnimations`) checked against the
installed packages' CLIP keys the same way (§7: (age, species) mask, then adult, in the version's group, then group 0): four pet clip
names have no clip for some or all of the pets the row serves. The reporter's own notes list the same four **[community]**:

| Reaction | Name in EA's tuning | Pets it serves | Why no clip | Stand-in |
|---|---|---|---|---|
| CheckOut | `ac_checkOutNewObject_x` | all pets | no such clip | `ac_idle_stand_sniffAround_x` |
| PantTonguePet | `ad_react_stand_ear_perkuplookintensley_x` | dogs | typo | `ad_react_stand_earPerkupLookIntensely_x` |
| NervousPet | `ad_react_stand_scaredShiver_x` | horses | dog clip only | `ah_react_earsBackFlickTail_x` |
| BlankStarePet | `ad_react_stand_twistHead_x` | horses, cats | no horse clip | `ah_idle_stand_lookAround_x` (horses) |

**[verified, live]** `IdleInfo.AgeSpeciesRestrictions` holds the species a row **excludes** (BlankStarePet's tuning reads "Horses,Cats"
and the parsed field holds the dog and little dog bits plus humans and wild animals), so a row serves the pet types not in it.
**[verified, package indexes]** Each stand-in has a clip for every pet type its row serves (adult and child masks, EP5 group).
**[inferred]** A pet playing one of these rows meets the same missing clip as the perkUpHappy idle; not watched on screen.

**Fix.** `mods/ts3fixes/src/PetReactionClips.cs`: at each world load, a reaction row naming one of the four is renamed when every pet
it serves lacks the clip; a row shared with pets that have it is split (those keep the row, a copy serving only the others gets the
stand-in). Switch off restores names and species and removes the copies. No hook, nothing written to saves, household pets included
(EA tuning bug fix). The stand-ins are clip names of EA clips already in the player's install; no clip data is added.

**In game [verified 2026-12-09]** (Linux/Proton, v0.3.3 set, the reporter's save, steps of `pet-idle-reactions` sent through the probe):
off: EA's rows as in the table; on: 5 changes (CheckOut, PantTonguePet and NervousPet renamed; BlankStarePet split: cats keep
`ad_react_stand_twistHead_x`, a horses-only copy plays `ah_idle_stand_lookAround_x`); the other `scaredShiver` / `twistHead` rows,
which serve pets that have those clips, untouched; off again: EA's rows back. The first build read the field as the species served
and split the wrong rows; its off switch put them back in the same load.
