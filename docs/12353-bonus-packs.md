# 12353: Traits and titles that later packs and Store items forget

2026-12-23, built, NOT RUN. `mods/ts3fixes/src/BonusPacks.cs`, all five switches ON, read per call. Slots 118081-118110: would / fixed / errors. All numbers are EA's, read from its fields at run time.

| Switch | Slots | Player effect | Downside |
|---|---|---|---|
| `wellfishing` | 118081-118083 | a Commercial Fisherman waits 40 % less for a bite at the Store wishing well | none found |
| `climbfitnessnut` | 118084-118086 | a Fitness Nut is not fatigued by the Store climbing wall and may climb again | he gets no sore moodlet from it either, as at the gym |
| `hagglerpedestal` | 118087-118089 | a Haggler pays 15 % less at shopping pedestals | extends the trait (below); 8 % instead of 15 % on bots, none for a Bot Builder's household |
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
- **A bot has a floor price, our own limit, made of EA's numbers.** Without it a bot would cost 1.275 of its value (EA: 1.5) and sell for up to 1.38. The floor is value x Suave Seller (1.15) x Born Salesman (1.2) = 1.38, whoever sells and with or without `botsellertraits` (fix/traitplaces1223). So a Haggler saves 8 % on a bot, not 15 %.
- EA pays a Bot Builder (+35 %) and a Sim with the moodlet "honored roboticist" (x 1.1) more. With such a Sim in the buyer's household the floor counts that too and reaches EA's full price: no discount on bots.
- Not cured here: with `botsellertraits`, a Bot Builder who also has one of the two seller traits gets more (1.55 or more) than EA's own full price of 1.5.
- Other goods need no floor. EA keeps the price paid in the thing (`InitialStoreDepreciation`), and buy mode gives 85 % of that, so the discount lowers the resale value by the same share. Exceptions in EA's code are finished sculptures and seashells, which have their own value; the shipped goods list was not found, so whether a pedestal offers one is not known. Clothes become an outfit and cannot be sold. Pedestals buy only bots.

## laptopwhiz, laptopwebstate

- Sibling: `Computer` games, factor `ComputerWhizTraitGamesFunMultiplier` (1.5), plus `NightOwlFunModifier` (0.15) while the moodlet "past bedtime" is there. The laptop's order goes on when games end, so the factor follows the choice and is 1 again on the web and in study.
- `laptopwebstate`: EA's branch "back to the web" marks the laptop as "games". It then starts the web again at every step, and choosing games does nothing. The mark is set to "web".

## Saves

No new data. Nothing of ours is kept over a load.

## Repros

`wellfishing-force`, `climbfitnessnut-force`, `hagglerpedestal-force`, `laptopwhiz-force`, `laptopwebstate-force`, queue `bonuspacks-1223`. Each has off arm, on arm and a control.

Not covered: whole fishing and climbing orders with the Store's animations; clothes at pedestals and a whole bot purchase (same price code); the Night Owl; a merged build with docs/12346, #2034 or fix/traitplaces1223.
