# 12344: orders that forget what EA's sibling orders do

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/Siblings2.cs`, checks `Siblings2Checks.cs`
(`Siblings2Check run`, `result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSiblings2Handlers.cs` and `FreeSpot.cs`. No tuning file changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `wallworkout` (default ON: EA bug fix; 117791-117793)

- **Player sees:** climbing or training on the Store climbing wall does nothing for wishes and opportunities that ask for a workout. The treadmill does.
- **Cause:** the wall sends only EA's event "stopped working out". The treadmill also sends "worked out" and "cardio time" while the Sim goes.
- **Fix:** at the end of the climb both events go out once, with the real time on the wall.

## `fertilizehelped` (default ON: EA bug fix; 117794-117796)

- **Player sees:** a Sim who fertilises a plant by hand gets no credit for it. A Sim who waters, weeds or plants does.
- **Cause:** `Plant.DoFertilize` never adds the Sim to the plant's list of helpers.
- **Fix:** EA's own call adds him when the fertiliser went on the plant.

## `nightowlfun` (default ON: EA bug fix; 117797-117799)

- **Player sees:** late at night (moodlet Past Bedtime) a Night Owl gets more fun from the computer, a book or the telescope, but not from the console on the TV and not from the Store tablet. A comic read on the tablet gives no influence with the nerds, a comic in the hand does.
- **Cause:** these orders lack the lines their siblings have.
- **Fix:** EA's bonus (read live from EA's setting, code value 0.15) for the console, and for reading, games and homework on the tablet; EA's nerd influence for a comic on the tablet. Never where the order costs fun: EA's tablet homework gives fun (125 an hour), a mod's tuning may not.

## `nightowlcost` (default ON: EA bug fix; 117809-117811)

- **Player sees:** late at night a Night Owl loses fun faster than other Sims while he writes a novel or does homework.
- **Cause:** EA adds 0.15 to the factor on the change of fun. In the shipped tuning a novel costs 10 fun an hour and homework 11 (alone, together or with help). The factor makes the loss 15 % larger.
- **Fix:** where the order costs fun EA's bonus is left out. The Night Owl then loses as much as anybody else, not less. No number of our own.
- **EA's intent:** the trait text says Night Owls "come alive at night", the setting is a fun bonus. That EA did not want the loss is our reading; EA says it nowhere.
- **All orders with this bonus** were compared with the shipped tuning: video poker, computer games, chess, telescope (2), easel, fire pit and books give fun and keep it. The comic at the computer changes no fun.

## `cleanwish` (default ON: EA bug fix; 117800-117802)

- **Player sees:** mucking out a horse stall and cleaning a bee box do not fulfil the wish to clean something.
- **Cause:** both orders do not send EA's event "cleaned an object".
- **Fix:** they send it when the stall is clean, or when EA has made the bee box clean.

## `sonicbathwish` (default ON: EA bug fix; 117803-117805)

- **Player sees:** a sonic shower (Into the Future) does not count for the wish to bathe.
- **Cause:** both sonic orders do not send EA's events "took a bath" and "took a shower"; the ordinary shower sends both.
- **Fix:** a whole sonic shower of either kind sends both.

## `piggyeats` (default ON: EA bug fix; 117806-117808)

- **Player sees:** a pet with the trait Piggy eats scraps off the floor, a pile of litter, out of the litter box or a treat, and its wish to eat something stays open. The bowl and food left on the floor count.
- **Cause:** these four do not send EA's event for the wish.
- **Fix:** they send it when the animal has eaten.

## Downsides

- `wallworkout`: progress comes at the end of the climb, not while it goes on; after a reset nothing counts.
- `fertilizehelped`: the helper also mourns when the plant dies, as after watering.
- `nightowlfun`: Sims on their own don't choose these orders more often; EA's scores are unchanged.
- `nightowlcost`: EA's scores for free will still count the bonus at homework.
- `cleanwish`: a stall that is left half clean counts nothing. EA's siblings count that.
- `sonicbathwish`: a service Sim who takes a sonic shower can now be scolded for it, as at the shower.
- `piggyeats`: none found.

## Left out

- **Screenplays:** the lead said that a late Night Owl misses the bonus there. Writing one costs 10 fun an hour, so EA's line would only make him lose it faster. Without it he already loses as much as others.

## Overlap

Read in code, not tested in a merged build. A second hook on the same method gets the first one's body, so they chain.

- `FacilityPlan.cs` (in main) also hooks `InteractionInstance.BeginCommodityUpdates`. `PetFix.cs` (docs/2038, in main) also hooks the treat.
- #1793 and #1795 only recognise the fertilise order by its type or name. They do not hook it.
- #2017 hooks `RockClimbingWall.StartFitness`, #1941 `SonicShower.GrantCleansingBuffs`, #1794 `WriteScreenplay`: other methods.
- No open PR hooks `AlterMotiveMultiplier`.

## Repros

Each switch has a forced repro `<switch>-force`; the queue `siblings-1223` runs all seven in one session. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

- `wallworkout`: the wall is Store content and the test machine has none. EA's class stands on the body of the base game's toy xylophone, and the test makes the two calls EA's orders make at the begin and the end of a climb. The climb itself is not played. Control: a real workout on the treadmill.
- `fertilizehelped`: simulated in one command. EA's order is made but not queued; the test makes EA's call that puts the fertiliser on the plant and then the step our hook makes behind EA's `Run`. Controls: EA's share for the planter; an order that put nothing on the plant.
- `nightowlfun`: EA's orders for the console, the tablet game and the tablet homework begin and end their changes of motives; nobody plays them. The tablet is Store content (EA's class on the xylophone's body). Controls: the telescope's order with EA's bonus, also not played; the same three orders without the moodlet.
- `nightowlcost`: EA's orders for the novel and the homework begin their changes; the test adds the bonus with the call EA's own code makes, because a real novel opens a window for the title. Controls: a Sim without the trait; the telescope, whose bonus stays; another change of the factor.
- `cleanwish` (Pets, and the pack of the bee box): both real orders. Controls: scrubbing a shower; a stall left dirty.
- `sonicbathwish` (Into the Future): both real orders. Controls: an ordinary shower; a cancelled sonic shower.
- `piggyeats` (Pets): scraps off the floor, simulated in one command. EA's order is made but not queued; the test calls the step our hook makes behind EA's `Run` with EA's answer "eaten". Controls: a pet without the trait; EA's own method for a finished meal at the bowl; a meal broken off.

Not covered: reading on the tablet with its nerd influence, a real Store wall or tablet, litter pile, litter box and treat, a wish on the panel that is fulfilled, the fun of a whole late evening.
