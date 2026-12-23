# 12353: Traits and titles that later packs and Store items forget

2026-12-23, built, NOT RUN. `mods/ts3fixes/src/BonusPacks.cs`, all five switches ON, read per call. Slots 118081-118110: would / fixed / errors. All numbers are EA's, read from its fields at run time.

| Switch | Slots | Player effect | Downside |
|---|---|---|---|
| `wellfishing` | 118081-118083 | a Commercial Fisherman waits 40 % less for a bite at the Store wishing well | none found |
| `climbfitnessnut` | 118084-118086 | a Fitness Nut is not fatigued by the Store climbing wall and may climb again | he gets no sore moodlet from it either, as at the gym |
| `hagglerpedestal` | 118087-118089 | a Haggler pays 15 % less at shopping pedestals | extends the trait (below); bots can be resold at a small profit in one case |
| `laptopwhiz` | 118090-118092 | games on "Use laptop here" give a Computer Whiz half as much fun again, a Night Owl past bedtime 15 % more | none found |
| `laptopwebstate` | 118093-118095 | going back to the web on that laptop starts it once, and games can be chosen again | none found |

## wellfishing

- Sibling: `FishingData.GetNextFishTimeLength` (pond), `kPercentTimeReductionFishermanCatchFish`, shipped 0.6. The well's own wait (45 +/- 15 minutes) stays the base.
- Only the title. The trait Angler at the well is `wellangler` (docs/12346, fix/storewishes1223). Doing it here too would shorten his wait twice. Both hook `WishingWell.FishHere.LoopFunc` and multiply only what was added, so the order of the two does not matter.

## climbfitnessnut

- `RockClimbingWall.TrainOnWall.Run` gives Fatigued after every finished training. At the gym a Fitness Nut's fatigue from cardio is 0 (`AthleticGameObject.GetFatigueMultiplier`), and the wall counts as cardio (`StartFitness`).
- Hook: `BuffFatigued.ShouldAdd`, which EA asks before every Fatigued. It says no only while the Sim's current order is that training. #2034 hooks `StopFitness` of the wall, another method, so either merge order works.

## hagglerpedestal

- This extends the trait. Its text speaks of clerks, and a pedestal has none. The goods and shops are the same as at registers, so EA's register factor applies: `HagglerSalePercentAdd`, shipped 15.
- Every price goes through EA's `ObjectCost`: menu, money check, the bot's question and inspection, payment. It is lowered there, once. A sale and the trait multiply.
- Rounded down like EA's sale price. The bought thing is worth what follows from the price paid, as EA does it for its own sale.
- Nobody owns a pedestal: EA's payment goes to nobody, before and after. Sims nobody plays pay nothing there and get no discount.
- Clothes at home stay free. The fee for planning an outfit is a service and unchanged.
- `botsellertraits` (fix/traitplaces1223) raises what a seller gets, by another method; the two never touch the same price. A bot costs 1.5 of its value (shipped), a Haggler pays 1.275. With that branch a seller who is both Suave Seller and Born Salesman gets 1.38, so such a household can gain about 0.1 of a bot's value per round.

## laptopwhiz, laptopwebstate

- Sibling: `Computer` games, factor `ComputerWhizTraitGamesFunMultiplier` (1.5), plus `NightOwlFunModifier` (0.15) while the moodlet "past bedtime" is there. The laptop's order goes on when games end, so the factor follows the choice and is 1 again on the web and in study.
- `laptopwebstate`: EA's branch "back to the web" marks the laptop as "games". It then starts the web again at every step, and choosing games does nothing. The mark is set to "web".

## Saves

No new data. Nothing of ours is kept over a load.

## Repros

`wellfishing-force`, `climbfitnessnut-force`, `hagglerpedestal-force`, `laptopwhiz-force`, `laptopwebstate-force`, queue `bonuspacks-1223`. Each has off arm, on arm and a control.

Not covered: whole fishing and climbing orders with the Store's animations; clothes and bots at pedestals (same code, not measured); the Night Owl; a merged build with docs/12346, #2034 or fix/traitplaces1223.
