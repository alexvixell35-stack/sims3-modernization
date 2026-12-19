# 2214: EA effect and sound names no pack holds, `eanamerefs`

2026-12-19. Static: decompiled EA 1.67 code (confirmed in IL with ilspycmd) plus the resource index of every installed
pack (base, EP1-EP11, SP1-SP9). Built, default off, not yet run in game.

## 1. How the names were checked

Every literal (or string constant) passed to `VisualEffect.Create`, `Audio.StartSound`, `Audio.StartObjectSound`,
`new ObjectSound(...)`, `AddAmbientSound` and the sting helpers was collected with ast-grep. Effect names were looked
up in the effect name table of the effect resources (type 0xEA5118B0); sound names were hashed the way the audio
tuning is keyed (FNV-64 of the lower-cased name) and looked up among the instance ids of every audio tuning resource
(type 0x8070223D). Names built at run time (a prefix plus a recipe, spirit or size) and store objects (their resources
ship with the store item) were left out. About 490 effect names and 450 sound names resolve.

`VisualEffect.Create` with an unknown name returns an effect that shows nothing; a sound with an unknown name plays
nothing. Neither throws, so these never showed up as errors.

## 2. `eanamerefs`

| EA's name (in no pack) | real name | where | what the player sees today |
|---|---|---|---|
| `ep1EiffelTowerWooHoo` (effect) | `ep1EiffelTowerWooHooPetals` | `EiffelTower.TurnOnWooHooEffect` (EP1; IL_0009 `ldstr`) | no effect while a couple woohoos in the Eiffel Tower; the petals effect, the only Eiffel Tower woohoo effect in any pack, is named by no code |
| `rhole_school_cook_class_oneshot ` (sound, trailing space) | `rhole_school_cook_class_oneshot` | `Cooking.SetupAmbientRabbitholeSkillClassSounds`, future world (EP11) | silent cooking class in Oasis Landing; the present-day branch of the same method plays the name without the space |

Fix: two hooks run EA's own steps with the real name while the switch is on (Eiffel: create, parent to `FXJoint_0`,
start, store in `mWooHooEffect` so EA's `TurnOffWooHooEffect` stops it; cooking: one looping class sound in a future
world). Off, or the present-day cooking branch, runs EA's body unchanged. Visual and ambient sound only: no Sim,
household or save data, so no `hh` variant. Installed only when the package turns `kEaNameRefs` on (ApplyTuned).

Counters: 12000 Eiffel Tower woohoo effects started with the real name, 12001 future cooking class sounds started with
the real name, 12002 errors (EA's body ran instead). Offline rule check: `tools/selftest/eanamerefs`.

## 3. Proof status

Built from code and the packs, not run in game. A run would check counter 12000 after a rabbit-hole woohoo in the
Eiffel Tower (Champs Les Sims) and 12001 after a cooking class in Oasis Landing, and look for the petals.

## 4. Leads, not fixed here

- `Writing.RoyaltyAlarm.AlarmCallBack`: `"sting_completion_collecection"` (real: `sting_completion_collection`). Not
  remapped: the sting is a 2D sound EA starts for every writer's weekly royalties, NPCs included, so the real name would
  play it for townies too; a fix needs a selectable-Sim gate as the notice beside it has.
- `CarvedPumpkin` stomp: `"ep8PumpkinSmash"` is in no pack; `ep8PumpkinStomp` and `ep8PumpkinKick` exist. Which one EA
  meant is not certain (the animation may start its own effect).
- Sounds with no audio tuning and no near name: `rhole_eiffel_tower_loop` (EiffelTower), `rhole_bot_arena_class_loop`
  (Athletic, BotBuildingSkill), `rhole_slab_inv_loop` / `_oneshot` (InventingSkill), `fairyhouse_throw_party`,
  `vo_snoreA` (SleepAtDesk), `vo_shower_sing_procA/C` (AllInOneBathroom), `brainmod_enhance_view_lp`
  (BrainEnhancingMachinePro), `ui_hardware_close`, `ui_save_success`. They may be audio assets keyed another way; low.
