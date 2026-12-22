# 2051: `straycap`, the stray and wild animal caps made authoritative

2026-12-14. Static: decompiled game code (simler90's core, the code the game runs, and vanilla), NRaas Register and
Traveler decompiles, the shipped pet pool tuning. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switch `straycap`, default on. Code: `mods/ts3fixes/src/StrayCap.cs`, rules in `StrayCapCore.cs`, self-check
`tools/selftest/straycap` (26 rows; EA's behaviour as mutants: the herd tick respawning all horses, a cap of 0 still
spawning, a deer keeping its role at cap 0), repro `straycap-check`, status op `StrayCapCheck`. Counters 23520-23541, nothing
saved, no save format change. Acts on pet-household animals only, so there is no `hh` switch (section 5).

Player report: strays keep appearing even with them turned off in tuning or in NRaas.

## 1. What it does, and what it does not

- It enforces only the caps EA's pool config already holds. `cap(type) = PetPoolManager.GetPetPoolConfig(type).Range[1]`
  (normal spec: `EP5Max` in Appaloosa Plains, `OtherWorldMax` elsewhere). `StrayPets.kMaxStraysInWorld <= 0` also
  means 0 for both stray types, `UnicornPool.kChanceOfSpawningUnicorn <= 0` also means 0 for the unicorn.
- NRaas Register writes its "Maximum ..." settings into those same config rows (`Register.AlterPetPool`:
  `mEP5Range[1..2]`, `mOtherWorldRange[1..2]`) **[verified]**. So straycap respects Register with no reference to it.
- **With stock caps it changes almost nothing.** EA instantiates only pool members, and a pool holds no more than its
  cap: core `PetPool.MaximumThresholdReached` compares `GetPoolSize()` with `Range[1]` **[verified]**. Every gate and
  trim then returns at its first test. Only the load pass can act on stock caps: it sends home orphans (section 4).
- Stock caps from `2583641494649A2E` (other worlds / Appaloosa Plains, normal spec) **[verified]**:

  | type | stray cat | stray dog | wild horse | unicorn | deer | raccoon |
  |---|---|---|---|---|---|---|
  | max | 4 / 6 | 4 / 6 | 3 / 4 | 1 / 1 | 2 / 3 | 1 / 2 |

## 2. Where the real controls are (for the player)

- **NRaas Register > Settings > "Maximum Stray Cats / Stray Dogs / Wild Horses / Unicorns / Deer / Raccoons", in game.**
  Register keeps these in `sSettings`, a `[PersistableStatic]` field (`Register.cs:3703`), so they are **saved in the
  save game** **[verified]**. The tuning file `NRaas_Register_Tuning` (`E519A126C7C22659`) only seeds a new settings
  object: a new save, or a save that never had Register. Editing that file does not change a save that already has
  Register settings. The report's tuning had every `kMaximum*` at 0; the save's live values are unknown. The
  `StrayCapCheck` status prints them (`register=`).
- Register applies its maximums at every world load (`OnWorldLoadFinished` -> `AlterPetPool`) **[verified]**. It
  shrinks each pool to the maximum. A pet it cannot delete (`ServiceCleanup.AttemptServiceDisposal` refuses: children
  or a significant relationship) goes back to the pet household outside every pool (report P6).
- EA's own control is the pet pool tuning (`PetPool` XML, `2583641494649A2E`). It is read at startup, so a change
  shows on the next game start. Pools already saved larger than a lowered cap are not shrunk by EA **[verified]**.
- `StrayPets.kMaxStraysInWorld 0` already stops EA's stray visits: `if (num >= kMaxStraysInWorld) return;`
  (vanilla `StrayPets.cs:145`, core `:146`) **[verified]**. Strays already out stay; straycap now sends them home.
- Register at 0 deletes the pool pets it can at every load: that is Register's own behaviour, not straycap's.

## 3. Spawn gates: one more animal only under the cap

Each gate runs inside EA's call. Test 1: the pool holds no more than the cap, so EA runs as it is. Test 2: the
members already out (instantiated, leaving ones too; deer and raccoons: or holding a role) are under the cap.

| path | EA's call | hook | new or extended |
|---|---|---|---|
| hourly stray visit (P2) | `StrayPets.GetStrayForLot` (called by `StrayPetHelper` only) | `ScGateHook.StrayHook`: a refused pick returns null, so no visit this hour | new swap |
| wild horse herd tick (P3) | `WildHorses.SpawnWildHorse` (called by `HerdBehaviorCallback` only) | `ScGateHook.HorseHook`: no spawn past the cap; one slot held for the lead horse | new swap |
| unicorn (P4) | `UnicornPool.SpawnNPCUnicorn` | `ScGateHook.UnicornHook` | new swap |
| deer, raccoon role (P5) | `NPCAnimal.GetNPCAnimalDescription` | `ScGateHook.AnimalHook`: null, as when EA finds no free animal | new swap |

- The stray gate sits in `GetStrayForLot`, not in `StrayPetHelper` (strayleave's swap). The pick decides the type,
  so the gate is exact per type. `StrayPetHelper` itself still runs, with simler's stuck-stray go-home and EA's
  `kMaxStraysInWorld` count. A gate in `StrayPetHelper` could only stop both types at once **[verified]**.
- NRaas Traveler **[verified]**: its herd alarm (`WildHorsePoolEx.HerdBehaviorCallback`, `Traveler.cs:12833-12842`)
  calls EA's `WildHorsePool.HerdBehaviorCallback`, so the herd copy runs EA's loop and `SpawnWildHorse`. Its unicorn
  alarm (`UnicornPoolEx.SpawnAlarmCallBack`, `:12792`) calls EA's `SpawnNPCUnicorn(false)`. Both are covered by the
  gates at EA's spawn methods.
- `SpawnNPCUnicorn(true)` comes only from the `DEBUGSpawnUnicorn` cheat interaction (`OccultUnicorn.cs:883`)
  **[verified]**. That is the player's explicit request, so it keeps EA's call.
- Herd: EA's tick re-spawns every pool horse not in the world, every `kHerdBehaviorFrequency` (15 sim-minutes), with no
  cap or chance (`WildHorsePool.HerdBehaviorCallback`) **[verified]**. With the gate the herd fills to min(pool, cap). The
  lead horse (`GetLeadHorse`, the only one that moves the herd to another lot) gets the last slot when it is out.
- npcanimalbigpark (docs/2043) hooks `NPCAnimal.ScoreLot`, a different method: nothing there to extend.
  `GetNPCAnimalDescription` had no swap, so straycap adds one. The four targets had no swap on this branch (grep
  `Patch(`); none is a short inlined body (docs/293). A refusal would show in `missed=`.

## 4. Trims and the orphan sweep

- **Over-cap trim**, only when a pool holds more than its cap, newest members first. Exits are EA's own:
  `Sim.MakeSimGoHome(sim, false)` for strays and wild horses (what `BuffStrayPet.OnTimeout` does). The unicorn gets
  `OccultUnicorn.UnicornDespawn`, as `UnicornPool.DespawnNPCUnicorn` does. Members already leaving (GoHome,
  GoToVirtualHome, UnicornDespawn queued) count as gone. While the cap allows any horse, the lead horse is not trimmed.
  When the lead is out, the trim keeps a slot for it.
- Deer and raccoons: at role time a role holder past the cap (pool order) gets `Role.RemoveSimFromRole()`, as EA's
  `RoleManager` does. `NPCAnimal.EndRole` sends it home and fades the Sim object out on arrival **[verified]**.
  A deer still in a role but in no pool (Register removed it) stays only while the pool's own role holders leave room;
  at cap 0 it goes. `RoleManagerTask` simulates roles from copied lists, so ending a role there is safe **[verified]**.
- The descriptions stay in their pool: nothing is disposed or deleted. Raising the cap brings back EA's behaviour.
- **Orphan sweep** (report P6, P7), once per load only. Orphans come from load-time causes: Register's re-add of a
  stray it could not delete, and animals saved in the world after they left a pool **[inferred for P7]**. It takes an
  animal Sim that:
  - is in the pet household and in no pool;
  - is not player scope (`IsPlayerSim`);
  - is not a deer or raccoon with a role (the role rule above covers those);
  - is not busy with a player Sim and is not already leaving.

  Such an animal gets `Sim.MakeSimGoHome`. It is never deleted. Pets of NPC households (a real household other than
  the pet household) are left alone.
- Animals in no household: `IsPlayerSim` counts a description with no household as player scope (repo rule: unknown
  scope counts as household), so the sweep leaves them. Register's re-add puts its orphans in the pet household, so
  they are covered **[verified, Register.cs:4151]**.

## 5. Household rule

- The user's rule: every EA-bug fix also covers the player's household, as EA intended. Here there is nothing of the
  household to cover. Strays, wild horses, the NPC unicorn, deer and raccoons are pet-household NPCs (pool members are
  added with `PetHousehold.AddSilent`) **[verified]**. The gates only decide whether an NPC animal is instantiated.
- Never acted on: an animal for which `IsPlayerSim` is true (the active household's own pets, a selected Sim, unknown
  scope). Also never acted on: an animal in an interaction with a player Sim. That covers its own interaction
  targeting one, a linked interaction of one, a household member's queued interaction targeting it, or being held. It
  waits until the interaction ends, so a household Sim's interaction with a stray is never cut.
- A refused stray visit or role fill means fewer NPC animals come to every lot, the household's included. That is
  the cap the player set.
- No `hh` switch: no part of straycap acts on a household Sim.

## 6. Cost

- **No alarm of our own and no periodic scan.** The work runs inside EA's own ticks, for the type that tick handles:
  - the hourly stray alarm (`StrayPetHelper`, strayleave's swap) trims strays;
  - the herd tick (`HerdBehaviorCallback`, wildlotskip's swap) trims wild horses;
  - the unicorn's daily spawn alarm (`SpawnNPCUnicorn`) trims the unicorn;
  - role time (`NPCAnimal.SimulateRole`, wildlotskip's swap, every 30 sim-minutes per deer or raccoon) checks that
    animal.

  Each one first compares the pool's count with the cap (one config read, one dictionary lookup) and returns there
  unless the pool is over its cap. No list walk beyond EA's own on that path.
- One pass a sim-minute after each world load (a one-shot `NeverPersisted` alarm on the `UfTpCleanupWorldLoad` ride,
  like `UfTpCleanup`). It does the same trims and one walk over the Sims in the world for the orphan sweep, then nothing
  until the next load. The pass waits one sim-minute so that NRaas Register's `AlterPetPool` (in its
  `OnWorldLoadFinished`) has run first **[inferred: NRaas runs that handler at the load event]**.
- Every cap at 0 at load and nothing instantiated: the load pass runs once; afterwards each gate returns at its first
  test (an empty pool holds no more than 0).

## 7. Status

`Ts3Fixes.Fixes.StrayCapCheck("status")`:

`straycap: status hooks=4/4 missed=none rides=3/3 load-pass done=1 straycat=cap:4,pool:4,inst:1,blocked:0,trimmed:0,orphans:0 ... register=straycat:4,... skipped=0 errors=0 switch=1`

- `hooks=` swaps of `ScGateHook` / the 4 `Patch` calls of `ApplyStrayCap`.
- `missed=` the refused ones, each with Patch's reason (FoodFixCheck pattern).
- `rides=` the three EA ticks the trims ride, found among the hooks swapped onto them: strayleave's `StrayPetHelper`,
  wildlotskip's `HerdBehaviorCallback` and `SimulateRole`.
- `load-pass done=1` once this load's pass ran.
- Per type (`straycat`, `straydog`, `wildhorse`, `unicorn`, `deer`, `raccoon`): the cap (-1 = no config), pool
  members, instantiated, spawns blocked, sent home over the cap (deer and raccoons: roles ended), orphans sent home at
  load.
- `register=` NRaas Register's live maximums, read from its saved `sSettings` field by reflection. They are never
  written, and the property is not used (it would create a settings object). `none` = Register not installed,
  `unset` = no settings yet.
- `skipped=` animals left because a player Sim was busy with them.

Counters (block 23520-23559, `PatchCounters`): 23520 would, 23521 fixed (blocked + sent home + orphans), 23522 errors,
23523 skipped; 23524-23529 blocked, 23530-23535 sent home, 23536-23541 orphans, per type. With the switch off the four
spawn gates make the same read-only test and count an over-cap spawn EA makes as would; the trims stay on-only.
`StrayCapCheck("result")` logs `straycap result (switch on|off): would 23520=n, fixed 23521=n, errors 23522=n, skipped 23523=n`.

Forced repro `straycap-force`, queue `tools/harness/queues/force-pr1128-1221.json`: EA's `GetStrayForLot` on a
community lot with `kMaxStraysInWorld` 0 for the one call. Off: EA picks a stray (would). On: no stray (fixed).
Run in game 2026-12-21 (Bridgeport): off would 1, on fixed 1, errors 0.

## 8. Not checked

- Only the stray gate was forced in game; the wild horse, unicorn and deer / raccoon gates were not.
- The order of Register's `AlterPetPool` against the load pass **[inferred]**.
- That `MakeSimGoHome` sends a pet-household wild horse off the map like a stray (GoToVirtualHome) **[inferred]**.
- P7, animals saved in the world after leaving a pool, is from the report and was not seen in a save **[inferred]**.
