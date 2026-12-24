# 12336: small finds, part 4: asleep after a reset, the towel of a massage that did not happen, stylists of skill 7

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds4.cs`, checks `SmallFinds4Checks.cs`
(`SmallFinds4Check run`, `result`, `heal`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallFinds4Handlers.cs`. No tuning file changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `sleepflagreset` (default ON: EA bug fix; 117471-117473)

- **Player sees:** the game resets a Sim in his sleep (an error in his order, `resetSim`, a mod). He gets up, but goes on counting as asleep until he sleeps and wakes the next time.
- **Cause:** a flag on the Sim says that he sleeps. Some orders clear it only on their last lines and not in their clean-up (the sleeping bag and the nap on a beach towel, read in code). `Sim.DoReset` ends the order and never touches the flag.
- **What the flag does meanwhile, as read in code:**
  - When the rest of the family sleeps or is at work or school, the game goes to triple speed although he is awake (`LotManager.SetAutoGameSpeed`).
  - He does not react to what happens around him, and others can't start a social with him.
  - His bladder falls at 0.1667 and his fun at 0.25 of the normal rate. The factor for hunger is 1 in the shipped tuning, so hunger is not affected (EA's code default says 0.25).
- **Fix:** after EA's reset the flag is cleared by EA's own call. EA's reset has ended every order of the Sim by then, so nobody can go on sleeping behind it.
- **Old saves:** once after each load, a Sim with the flag, an empty queue and his own standing posture is woken in the same way. One pass over the list of Sims in the world, no alarm. The game speed is not touched there.
- **Never woken by that pass:** whoever really sleeps. Sleep in beds, tents, sleeping bags, coffins, cribs, pet beds, on loungers, in rabbit holes and passing out are all orders in the sleeper's own queue, and a saved order is still in the queue after a load. The child in the Store swing sleeps without an order, but sits in the swing's posture.
- **EA's event "woke up"** carries the hours of sleep. For an old flag it says 0 hours, or the wish to sleep five hours could be granted for nothing. A Sim reset in his sleep gets the hours he slept.

## `massagetowel` (default ON: EA bug fix; 117474-117476)

- **Player sees:** at the Store massage table the guest changes into a towel, then the masseur gives up or the guest is reset. The guest walks off in the towel.
- **Cause:** `MassageTable.GetMassage` dresses the guest on its last lines only and has no clean-up.
- **Fix:** when the guest's order ends without a massage and his clothes are the towel it put on, EA's own change into everyday clothes follows. EA's order puts on sleepwear where the towel outfit is missing; that counts too. After a reset he is dressed without the spin, as EA's reset does for a naked Sim.
- **Left alone:** a guest who came in the very same towel, one who wears something else by then, a towel worn for another reason (skinny dipping), and a massage that ran to its end. A second massage waiting in his queue is not disturbed: he dresses, then EA undresses him again.
- **Known gap:** after a reset only the towel counts, not the sleepwear.

## `stylist7` (default ON: EA bug fix; 117477-117479)

- **Player sees:** rarely anything: a makeover between two townspeople by a stylist with styling skill 7 always goes wrong. Makeovers that involve a played Sim use another table and are not affected.
- **Cause:** a typing error in the shipped table: `0.15, 0.15, 015, 0.15, 0.15, 0.1`. The game reads 015 as 15, a chance of 1500 %. EA's note says "Valid ranges: 0 to 1".
- **Fix:** for skill 7 between two townspeople a chance above 1 becomes 0.15. A table a mod has put right is left as it is.
- **0.15 is our reading** of the typing error and of its neighbours in the table; EA says it nowhere.
- How often two townspeople meet like that with exactly skill 7 is not known.

## Downsides

- `sleepflagreset`: a Sim who is busy at the moment of the load keeps an old flag until his next sleep or reset.
- `massagetowel`: a guest who arrived in other clothes leaves in everyday ones, as after a whole massage.
- `stylist7`: none found.

## Overlap

- #1476 (`lightningrearm`) hooks `Sim.DoReset` too. Both hooks run EA's body first and then their own part, and neither reads what the other changes. The installer hands the second hook the first one's body, so they chain in either order (read in code, not tested in a merged build).
- #1789 hooks `SetIsSleeping(bool, bool)`, docs/12333 `SetIsSleeping(bool)`; #1999 clears the flag of its own naps in their clean-up. Our call goes through them in any order.

## Repros

`sleepflagreset-force`, `massagetowel-force`, `stylist7-force`; the queue `smallfinds4-1223` runs all three in one session. Off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

- `sleepflagreset` needs World Adventures (sleeping bag). Controls: a reset while awake; a sleeper who stays asleep through the pass after a load and is woken in EA's way.
- `massagetowel`: the table is Store content, no installed pack holds it, and the test machine has no Store content. Without a table in the world EA's class stands on the body of the base game's toy xylophone, which has the two routing slots both orders use. The clothes and the end are SIMULATED: EA's own order runs on the guest, the test puts the towel of EA's skinny dippers on him (Late Night), then ends the order as when the masseur does not come, or resets him at the sync level he has at the table. A whole massage needs the Store's animations and is tried only with a real table. Controls: a reset in a towel without a massage; a massage cancelled on the way.
- `stylist7` asks EA's own roll 400 times and changes nobody. Controls: skill 6; the played Sim as customer at skill 7.

Not covered: a real save and load, a real massage table, a big town, the wish to sleep five hours.
