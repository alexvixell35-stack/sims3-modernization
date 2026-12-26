# 12322: meteors and Sims indoors, a Sim sent away from a meteor, the Moodlet Manager zap, Cloud Ray clouds, plastic surgery with exactly the price

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MeteorZap.cs`, checks `MeteorZapChecks.cs`
(`<switch> check`, `<switch> result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceMeteorHandlers.cs`, `ForceMeteorZapHandlers.cs`,
`ForceMoodletZapHandlers.cs`, `ForceCloudRayHandlers.cs`. No tuning value changes. Counters are would / fixed / errors. All hooks are always
installed (`Fixes.Apply`) and read the switch per call. "would" counts only with the switch off, "fixed" only with it on.

| Switch | Default | Slots (would / fixed / errors) | What it does |
|---|---|---|---|
| `meteorindoors` | on | 116936 / 116937 / 116938 | a Sim indoors is no longer thrown out of its order when a meteor or a meteor shower comes down |
| `meteorwalkaway` | **OFF** | 116939 / 116940 / 116941 | a Sim outside keeps a walk the player ordered when a meteor comes down |
| `zapwalkfirst` | on | 116942 / 116943 / 116944 | the Moodlet Manager zap stops its target only when the zapper has arrived |
| `cloudraystay` | on | 116945 / 116946 / 116947 | a Cloud Ray cloud goes when the shot is broken off |
| `surgeryexact` | on | 116948 / 116949 / 116950 | plastic surgery works with exactly the price; with too little money you are told |
| `zapself` | on | 116951 / 116952 / 116953 | zapping oneself into the nude is carried out instead of failing |

Slots 116936-116965 are reserved for this doc (`kCounterSlots` 116966). Used: 116936-116953, the rest is spare.
Two other things were looked at and **not changed**, see the end of the section on `meteorindoors` and `surgeryexact`.

## meteorindoors

- What the player sees: a meteor (or a shower) comes down beside the house. A Sim in another room, doing something, drops it and runs out towards the crater, into the ring where Sims get singed.
- Cause: EA's reaction to the warning goes through all Sims near the crater and cancels their orders for the cringe or run reaction. It does not ask whether the Sim is indoors. The impact itself does ask, with the engine's own "is this Sim outside" test, and hurts, singes or kills only Sims for which it is true. So the reaction treats a Sim as in danger whom the impact would spare.
- Fix: the reaction skips Sims for whom that same test says "not outside". Nobody else is changed. When no Sim is spared, EA's own method (or a core mod's) runs unchanged; only otherwise our short loop runs. "fixed" counts the spared Sims. The test is the same call for the warning and for the impact, so a roofed porch, a room without a roof or a tower lobby get the answer the engine gives for the impact too. We did not decide that.
- Default: on (EA bug fix).
- Counters: 116936 would (switch off: a Sim was thrown out who the impact would spare), 116937 fixed (switch on: such a Sim was left alone), 116938 errors.
- Downsides: a spared Sim that walks out by itself in the last minutes can stand in the crater at the impact; EA would have sent it to the ring. Neither EA nor we do anything for Sims that arrive in between. Pets, NPCs and toddlers use the same test.
- Not changed: the broadcaster that makes Sims curious calls Sims on its own and is not part of this fix. A fire outside can still spread as any fire does.

## meteorwalkaway

- What the player sees: the player sends a Sim away from the crater; at the warning the Sim stops and cringes, the walk is gone, and the meteor hits it.
- Cause: the reaction cancels every order of a Sim in the zone, the player's too. EA's tuning comment says Sims in the blast zone should cringe, so this is intended, not a fault.
- Fix: a Sim outside whose head order is not autonomous (the player's, or higher) and who belongs to the played family is skipped by the reaction; it goes on walking. Others still react.
- Default: **OFF**. EA wants Sims outside to cringe; this is a gameplay change the player turns on. (EA also warns early: a growing shadow and a notice, 5 plus 3 Sim minutes before the hit in the shipped tuning, and the player can cancel the reaction by hand, so a Sim can be sent away without this switch.)
- Counters: 116939 would, 116940 fixed, 116941 errors (errors of the loop shared with `meteorindoors` count in 116938).
- Downsides: the meteor kills less often than in EA's game. A Sim busy with the player's order inside the crater stays there and is hit. A player order that only waits behind an autonomous one is not spared.

## zapwalkfirst

- What the player sees: the Moodlet Manager is used on a Sim who stands far away. The target stops at once, nothing happens to the clothes, the zap fails.
- Cause: the zap puts the target's half of the interaction in first. The zapper's half then walks to the target and the target's half waits for it for a fixed 15 Sim minutes (it ends early on an exit reason). A long walk takes more than that and the wait runs out. In EA's game the failure chance was also rolled again when the target no longer stood after the walk.
- Fix: `RunFromInventory` is hooked. For a zap (not a cure) at another, standing Sim the zapper walks first; then EA's whole method runs once. All odds are EA's. Whether the target stands is judged at arrival (EA: at the start). A failed or cancelled walk ends with false and the target is untouched. Ordinary zaps at standing Sims also walk first; EA's own walk after ours is only a correction.
- Default: on (EA bug fix).
- Counters: 116942 would (switch off: the zap failed after 15 or more Sim minutes; a cancel after a long walk counts too), 116943 fixed (switch on: the walk was done first and the zap went through), 116944 errors.
- Downsides: the target goes on with its own business, so it may sit down meanwhile; it then gets an ordinary zap. If the target is stuck, it gets its half only in EA's body after our walk; if EA's second walk then fails, EA's own cleanup of the linked half and its 15 minute limit apply.

## zapself

- What the player sees: a Sim zaps itself with the Moodlet Manager. Nothing happens for 15 Sim minutes, then the order fails.
- Cause: the zapper's half waits for a second Sim as partner. One Sim cannot be initiator and receiver, so the wait never succeeds; it ends after 15 Sim minutes or at once if the social test refuses the Sim itself (that test was not read).
- Fix: when the target is the zapper itself, EA's steps of both halves run one after the other: zap animation, naked outfit, surprise, Embarrassed, clothes back on. No "yell at" step (EA would let the Sim yell at itself).
- Default: on (EA bug fix). This was found during our own review and is a sixth switch that the first plan did not have.
- Counters: 116951 would, 116952 fixed, 116953 errors.
- Downsides: about half of the successful zaps at oneself (EA's naked chance) are now this embarrassment, which before was just a failure.

## cloudraystay

- What the player sees: the Cloud Ray shot is broken off (reset, death, cancel) and the cloud stays over the target.
- Cause: the cleanup of the shot does not end the cloud on its own. In EA's normal case the cloud goes on over the running target after the shooter's animation is over; the animation system does not stop it when the order is dropped.
- Fix: at every end of the order, reset and death included, the cleanup ends the cloud, unless EA does it or a panic order in the target's queue still holds it (that order ends it in its own cleanup). The Cloud Ray itself is freed by EA's cleanup. We store nothing on objects or in saves.
- Default: on (EA bug fix).
- Counters: 116945 would (switch off: the cloud was still there after the cleanup), 116946 fixed, 116947 errors.
- Downsides: none known. Leaving the world without any cleanup is not checked; as far as we can tell the engine drops the world's effects itself.

## surgeryexact

- What the player sees: plastic surgery with exactly the price in the household funds: the hour passes, nothing is done, no money is taken, no message.
- Cause: EA's body asks for funds greater than the price, not at least the price. (EA's menu test already refuses with too little money, with the funds text.)
- Fix: EA's body is told "price minus 1" and the last Simoleon is taken after a surgery that was done (the reaction is not None); a cancelled editor gives it all back. With less money than the price (spent after the menu test) a notice with the menu's own funds text comes and nothing is charged. Corrective surgery took the exact price already; only its notice is new. simler90's changed `OnDisplayCAS` is called, not replaced.
- Default: on (EA bug fix).
- Counters: 116948 would (switch off: exactly the price, nothing done), 116949 fixed, 116950 errors.
- Downsides: none known. The money display may show two steps (price minus 1, then 1). Not changed: the notice is only for money spent after the menu test.

## Not built as fix

- Not built as fix: a roofed porch or basement for `meteorindoors` (the engine's answer is not visible in the scripts); Hospital therapy, allergy shot and flu shot with exactly the price (PR #1198 covers them).

## Test

Repros `surgeryexact-force`, `zapself-force`, `zapwalkfirst-force`, `cloudraystay-force`, `meteorindoors-force`, `meteorwalkaway-force`, save test
`zapwalkfirst-saveload`; queues `force-<switch>-1223` and `zapwalkfirst-save-1223`; agent steps `<switch>_force`. Each runs off and on; result line
`<switch> force <case> (switch off|on): ..., finished yes; would n, fixed n, errors 0; verdict: BROKEN|FIXED|CONTROL|NOBUG|VOID`. A line with "setup:" is no verdict.

- surgeryexact (SIMULATED: EA's own `ApplySurgery` is called on EA's order for a test Sim in the played family, nobody goes to the hospital): `exact` (off: money untouched, surgery done no, BROKEN; on: money 0, done yes, FIXED), `little` (one Simoleon less: no surgery and no charge in both arms, only the counters differ; the notice itself is counted, not seen), `plus` (control: price plus 1).
- zapself: `self` (off: undressed no; on: undressed, embarrassed, dressed again), `ordinary` (control: she zaps herself with a mood). EA's Cleanup puts the Moodlet Manager back with `TryToAdd`, which destroys it in the bag of a Sim nobody plays; the tests only ask that it is not left in use there.
- zapwalkfirst: `far` (off: target not undressed, stopped with the zapper far away; on: undressed, embarrassed, dressed again, stopped with the zapper under 4 m away), `near` (control, target close: switch off works too; on: fixed 1), `fail` (control: zap fails by chance 1: the zapper passes out as in EA's game), `cancel` (on only: the walk is cancelled, target's queue unchanged, Moodlet Manager back, not in use).
- zapwalkfirst save test: saved after 5 m of the walk, loaded; at the end the zap orders are gone, both Sims dressed, the Moodlet Manager is free or gone. Whether the game carries a zap on or drops it after a load is not known; the result line says which.
- cloudraystay (SIMULATED: the cloud is made as EA's `PickOutcome` makes it, then EA's own `ShootCloud.Cleanup` is called): `cut` (nobody else has the cloud: gone after Cleanup off no, on yes), `whole` (control: the target's panic order has the cloud, Cleanup leaves it alone in both arms).
- meteorindoors (SIMULATED: EA's own warning, `MeteorUpdateReactionsCallback` or `MeteorShowerUpdateReactionsCallback`, is called on a meteor object of EA's): `meteor`, `shower`, `outside` (control). The shipped crater of a shower is 1.5 m wide (a meteor's 3.5 m), so in the game a shower only disturbs a Sim right behind the wall; for the call `shower` uses the meteor's 3.5 m. Sim indoors "stopped to look up": off yes, on no; Sim outside: yes in both arms; in `shower` she is only reported and does not decide, because the warning did not reach her in two runs with the switch off (EA's own code, reason not found).
- meteorwalkaway (SIMULATED in the same way): `walk` (the Sim has the player's Go Here; "stopped to look up" off yes, on no), `own` (control: a Sim with its own order reacts in both).
- The last step of each repro: `<switch> result (switch on): would N=.., fixed N+1=[1-9].., errors N+2=0`.
- Switches are runtime switches: no special build. `meteorwalkaway-force` turns it on and back to OFF.
- Save: Baseline-BP-Spring. The meteors need Ambitions, the shower Into the Future, and Cloud Ray needs Seasons. The test meteor is set at an outside door of a house without a family (else a community lot), no Sim of the played family within 30 m, and removed in the same step, so it never falls. That the impact spares a Sim indoors is read from EA's code, not tested.

## Limits

- In game so far (2026-12-24): `zapself-force` with the switch off showed the bug (`self` BROKEN). The other forced repros failed in their first form because of the tests (EA's trigger made no meteor, the shot and the surgery ended early) and have not run in the present form.
- Chances are fixed in the tests (zap chance of failure 0 or 1, naked chance 1, surgery failure); the tests do not show EA's real odds.
- The base game's object name `MoodletManager` is a guess. If it is wrong, the setup says "the game made no MoodletManager".
- Not known: whether the game keeps a zap on after a load; whether the cloud effect is visible at the moment of the cleanup (no picture of the leftover cloud is taken); what the engine answers for a roofed porch or a basement (no test built).
- Not built: meteor test on a roofed porch, in a basement.
- Hooks `PlasticSurgery` are not typed in source (private class), so hook-target-check says "2 computed at run time"; compared by hand with the game's signatures `ApplySurgery(SurgeryTypes,int,float,string,string)` and `OnDisplayCAS()`. swap-stack-audit says "not recomputed (no call graph here)" for all hooks. The zap, surgery and `OnDisplayCAS` hooks wait inside EA's code, hence the save test.
- Our own numbers (EA gives none): 30 m for a far target; the save after 5 m of the walk and 60 Sim minutes for the zap orders to end after the load; 30 m between a test meteor and the played family; waits of 300 and 420 s. In the fix itself none of these is new.
- Forced parts of the tests: chances as above; the meteor, its warning, the end of the shot and the surgery step are called by the test; the zapper, patient and walker are test Sims placed by the test; one test Sim put into the played family is the surgery patient and, in `meteorwalkaway`, the walker.
- Other mods: no open PR hooks these methods or repairs these cases. Near by: PR #1388 (`meteortimer`, the random shower timer), PR #1730 (`timetravel1222`, lightning methods of the shower), PR #1198 (`hospitalexactcost`: therapy and two shots, not surgery), PR #1805 (`latefinds1222`, the medical advice menu), PR #1862 (`lookkeeper1222`, `StartPlasticSurgeryCAS`, called inside our surgery body; either order works).
- Siblings seen, not built (grep only, no proof of none): the same exact-money rule in graffiti and pool table tips (no money involved), online gifting and mailbox (not read); a target ordered before the walk in pet house, bathroom, easel, sculpting station and stuffed animal (the partner has to walk or pose too, so another cause; waits not read); orders of nearby Sims thrown out in inventing and group science station (intended reactions).

Save (2026-12-26): the walk and the animation of the zap are called through their own stubs (`CureZap.DoRoute`, `CureZap.AnimateMoodModifier`, hooks that only pass on), not through delegates, so a save made while the Sim walks can write the action.
