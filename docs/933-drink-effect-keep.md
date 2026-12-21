# 933: Mixed drink effects vanish at the pick-up (`drinkfxkeep`)

Player report (2026-12-05): "Drinks have cool effects that vanish too quickly. As soon as my Sim touches the drink, that
lightning effect goes away."

Status: built from code (ilspycmd decompile + Ghidra headless), default off, offline self-check PASS 49/49, not yet run in
game. Counters 7660-7679 (docs/registry.md).

## Which effect

Late Night mixed drinks carry a per-drink effect in the `Bars` data (`GameplayData.package`, table `Drinks`, column
`VisualEffect`) [verified, extracted]:

| Effect | Drinks |
|---|---|
| `ep3DrinkElectricBar` / `Party` / `Round` (the lightning) | OilCoolada, Shillelagh, LiquidCourage, VerasGlassofSass, GlowGoo, TropicTwister, BandSlam, UberCrazyDrink |
| `ep3DrinkSteamBar` / `Party` / `Round` | FormaldehydeOnTheRocks, FengShuiFountain, DeepDespair, EctoplasmicResidue, MeltedSnowman, CarribbeanCooler, Cleanser, UberRomanticDrink |
| fire variants (`IsFlaming=True`) | FlamingWaylon, MorcubusMolotov, BlackMood, FallenAngel, SimoleonSunrise, StarrySea, KTHXBYE, AlienBrain, FlamingFlotsam, PurpleGnome, UberPartyDrink |

## How EA starts and stops it [verified, decompiled]

- `Glass.OnPoured` (from the bar's pour clip event 600+, `Bartending.CreateFillVisualEffectForGlassHelper`, and
  `BarAdvanced` tray pours): for a non-flaming data drink `Glass.CreateVisualEffect()` makes the data effect,
  `ParentTo(glass, FXJoint_0)`, then **`SubmitOneShotEffect`** (= `Start` + `SetAutoDestroy(true)`), handle kept in
  `mDrinkVisualEffect`. In the same method the quality bubbles (`ep3BarDrink` etc.) and the putrid flies use **`Start()`**
  (owned, live until `Glass.Dispose`).
- `Glass.SetOnFire` (a bartender with a "insane" flaming roll): a flaming data drink gets its data effect (the fire) by the
  same `CreateVisualEffect`, other drinks a generic fire, both `SubmitOneShotEffect`.
- Pick-up: `BarTray.GetDrink.DoRun` > `CarrySystem.PickUp` > `Glass.PushDrinkAsContinuation` (CarryingGlassPosture,
  `DrinkAndReact`); drinking: `Glass.Drink` / `DrinkAndReact` > `TakeSip`; finished: `PutAwayAndPop` (inventory) or
  `DestroyObject`. None of these touches the drink's effects; no code restarts one.
- `Glass.Dispose` stops and disposes all four handles (bubbles, putrid, fire, drink effect).

Native [verified, Ghidra headless on the 1.67 exe]: `IC_Swarm_SetAutoDestroy 0x7766E0` sends the flag to the effect and
marks its component (`+0x34 |= 8`); `IC_World_ObjectDetachAutoDestroyEffects 0x797B20` detaches (or destroys) exactly the
object's auto-destroy effects, and natively it is reached only from the animation Visibility event handler `0x583120`
(object hidden by a clip) besides two script callers (`Sim.SetOpacity`, `SeasonsManager`). Which step of the pick-up ends
the one-shot effect (its authored life, or a clip event during the carry jazz) is **inferred, not traced**; the probe
counters below answer it in game.

## Bug or EA design

Bug (EA's), with the evidence: the drink effect is a property of the drink (one variant per glass shape, chosen per recipe,
like the quality bubbles), its handle is kept on the glass for the glass's whole life and disposed in `Glass.Dispose`,
and every other drink-in-hand effect EA made persistent (`Glass` bubbles and putrid flies, `HotBeverageMachine` cup steam
and barista drink effect: `Start()`). The one-shot call comes from `CreateVisualEffect` being shared with the flaming path
(`SetOnFire`), where a burn-out flourish is right. The fire stays EA's design and is not touched.

Our mods: ruled out. `cleanupvfx` (B12 §39, default ON) disposes only `InteractionInstance.mVfxs`, which only
`InteractionInstance.SetEffectActor(string, string)` fills; the bar and glass effects are `Glass` fields or
`StateMachineClient.SetEffectActor` actors, never in that list. No other ts3fixes / ts3native code touches `Glass`,
`Bartending` or the auto-destroy natives (`stallnames.h` only names them).

## Fix: `drinkfxkeep` (default off)

`DrinkFx.cs` swaps three `Glass` methods (rules in `DrinkFxCore.cs`):

- `OnPoured` (after EA's body): a non-flaming data drink's one-shot handle is replaced by the same effect, same slot and
  parent, started with `Start()` (owned by the glass, no auto-destroy).
- `PushDrinkAsContinuation` (right after the pick-up): if that effect no longer runs (`HasEffectStarted` false) and the
  drink is not empty, a fresh owned one starts.
- `TakeSip` (after EA's body): once the drink is empty, the effect stops (EA then puts the glass away or destroys it).

`Glass.Dispose` still disposes the handle (same field). Flaming drinks and drinks without a data effect are never touched.
Cosmetic, every Sim alike: no timing, routing or household change.

Counters: [7660] pick-ups with the drink effect running, [7661] pick-ups where it had gone (both also with the switch off:
read-only probe that settles the inferred step above), [7662] pours owned, [7663] restarted at pick-up, [7664] stopped at
the end, [7665] errors.
[26510] would: first sips of such a drink whose effect no longer runs, switch off (read-only, at the sip the Sim holds
the glass); [26511] missed: the same with the switch on. `DrinkFxCheck("result")` logs
`drinkfxkeep result (switch on|off): would 26510=n, fixed 7662=n, errors 7665=n, ...`.

Self-check: `TS3_CSC=<csc> node tools/selftest/drinkfx/run.ts` (switch off acts never; flaming / no-effect drinks never;
restart only when gone and not finished; stop once finished).

Game check (pending): a bartender pours an electric drink (e.g. Shillelagh) and a Sim picks it up; off: [7661] > 0 and
the lightning gone in the hand; on: [7662]/[7663] > 0 and the lightning on the glass until the last sip.

## Siblings

Rule: a `VisualEffect` held in an `m*` field and submitted with `SubmitOneShotEffect` (ast-grep pattern
`$F.SubmitOneShotEffect($$$)` with `$F` matching `^m[A-Z]`) over the decompiled gameplay code and `mods/`: 16 hits in 11
files. Carryable objects among them: only `Glass` (the drink effect, fixed here; the fire, EA design). The others are
fixed objects or one-time flourishes (meteorite impact, fireplace, underwater cave, statue, visa, CAS, annex, detonate,
`Sim`) and leads only: `Candle.mCandleFX` (a lit candle's flame held as a one-shot; not carried, out of scope).
`mods/`: no hits.

Forced repro (2026-12-21): `drinkfxkeep-force`, queue `tools/harness/queues/force-pr951-1221.json`. The agent step
`drinkfxkeep_force` puts a poured electric/steam drink on an EA bar tray next to an NPC and pushes EA's Pick Up and Drink.
Off: the effect is gone at the first sip (would). On: the pour is owned (fixed) and the effect still runs.
Built from code, not yet run in game.
