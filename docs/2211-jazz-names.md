# 2211: jazz names EA code uses that its state machines lack (jazzparamremap)

Date: 2026-12-19. Status: static check + JAZZ resources; `jazzparamremap` built, default off, NOT RUN in game.

## 1. Method

- Code side: string literals and `const`/`static readonly` names passed to `StateMachineClient.Acquire`,
  `EnterState`, `RequestState`, `SetActor`/`SetPropActor`/`SetEffectActor`, `SetParameter`/`GetParameter`,
  `Add*StateEnteredEventHandler` and the `InteractionInstance` helpers (`AcquireStateMachine`, `EnterStateMachine`,
  `SetActorAndEnter`, `Animate*`, `AnimateSim`, `AnimateJoinSims`), from the decompiled gameplay assemblies
  (12,626 call sites), each tied to the state machines acquired in the same method, else the same class.
- Social data: `Graph` and RHS `state` of every `SocialData_<pack>` XML (base, EP1-EP11).
- Data side: every JAZZ resource (type 0x02D5DF13, an RCOL; 1,234 state machines, all in the base `JazzData.package`).
  Instance = FNV-64 of the machine name (`ResourceUtils.HashString64`); the `S_SM`, `S_St`, `S_AD` and `S_PD` chunks
  hold the FNV-32 (`HashString32`, lower-cased) of the machine, state, actor and parameter names; `S_PD` also holds the
  hash of the default value.
- A `SetParameter` whose name the machine does not define is read by nothing, so the machine keeps the default
  (inferred from the data; the native side was not traced).

## 2. Fixed: `jazzparamremap` (off; counters 11950-11952)

| machine | code site | name set | defined name (default) | what the player sees |
|---|---|---|---|---|
| PoolTableTricks | `PoolTable.PerformForTips.Loop` | `TrickSuccess` | `trick shot success` (yes) | a failed trick for tips plays the success animation; the crowd still reacts to the failure. The two other trick interactions of `PoolTable` use the defined name. |
| PetStone | `PetStone.Play.Run` (3 sites) | `SurfaceHeight` | `PetStoneHeight` (Counter, a `SurfaceHeight` value) | a pet rock in the inventory, on the floor or on a table always gets the counter-height animation |

Hooks: `StateMachineClient.SetParameter(string, YesOrNo)` (every bool overload ends there) and
`SetParameter(string, object)` (enum values). Only the listed name on the listed machine (`StateMachineClient.Name`)
is swapped; the switch is read only after a pair matched. Animation only, so no `hh` variant. Installed from
`ApplyTuned`. Check: `tools/selftest/jazzparamremap` (table, hashes, rule).

## 3. Leads not fixed (no certain target, or the effect is not certain)

- `FutureBar.OrderDrinks` (EP11): `SetParameter("Glass", glass)`; `Glass` is an actor of `FutureBar`, never bound.
  `SetActor` was surely meant, but the glass is faded in and slotted after the animation, so what binding it shows
  needs an in-game look.
- `FutureTrashPile.CleanWithNanites` (EP11): `SetParameter("nanite", jig)`; `nanite` is an actor of
  `futuretrashpile`, never bound (same open question: the jig is out of the world during the animation).
- `InsectTerrariumDisplayCabinet.PutAwayInsects`: target bound as `y`, the machine's actor is `cabinet`; state
  `AnimLoop` is not in the machine (it has one unnamed state besides enter/exit; name not recovered).
- `PokerTable` (store): `Dealer_Action` vs the machine's `Action_Dealer` (values not checked).
- `BBallHoop` (store): `PullBallOutChallenge` vs `PullBallOut`.
- `AlchemyCandle` (EP7): machine `AlchemyCandle` and all four states are in no pack (cut content; its text keys are
  missing too, docs/2202).
- `SkeeBall`: `scoreIndicatorState` is not in `PlaySkeeBall` (one unnamed parameter there).
- Social data: 29 RHS states and 3 graphs (`FightPet`, `SocialArgggh`, `SocialBraaaiiins`) absent; see the leads
  list of this work for the rows.
- No effect: `PetAdoption` sets `GreetType` (machine: `x:GreetType`/`y:GreetType`, both default HandShake, the value
  set); dead parameters `ForceOneLoop`, `EpicFail`, `doorIsOpen`, `prizes`.
