# 12304: a pet put up for adoption, WooHoo in a shower that is in use

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PetShower.cs`, checks `PetShowerChecks.cs`,
repro steps `mods/ts3agent/src/plugin/Handlers/ForcePetShowerHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.
The hooks are always installed and read the switch per call. They wrap the body that is installed.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `petputupitems` | on | 116523 would / 116524 moved / 116525 errors / 116526 to the family inventory / 116527 onto the ground | what a pet given up for adoption carries goes to the family before EA destroys the pet |
| `petputupfree` | on | 116530 would / 116531 freed / 116532 errors / 116533 frozen pets found after a load / 116534 passes after a load | a pet still in the family when the visit ends gets its interactions, autonomy and selection back; once after a load the same for pets an older save kept frozen |
| `showerwoohoowait` | on | 116535 would / 116536 B let go / 116537 errors / 116538 A's order ended because B is not there / 116539 A told to stop | a showering Sim waits for the partner's WooHoo order only while it runs or is next in line, and leaves when it is cancelled |
| `showerwoohoofail` | on | 116545 would / 116546 fixed / 116547 errors | a shower WooHoo whose last step failed no longer counts as the first WooHoo |

116528-116529, 116540-116544 and 116548-116552 are spare.

## petputupitems

- Cause: the visit's last step destroys the pet, and with it everything it carries. A sold horse hands its things to the seller first, a sold Plumbot to the family inventory; a dog does neither.
- What the player sees: things the dog carried are gone.
- Fix: before EA's step every item goes to the oldest Sim of the family (teen or older, not a roommate) on the lot; if none is home or he can't take it, to the family inventory; as the last way out onto the ground beside the pet. The step runs twice per visit; the second time the pet is gone and nothing is left to move.
- Not touched: pets of other families.

## petputupfree

- Cause: the start of the visit switches the pet's interactions, autonomy and selection off; only the last step ends that. When the visit ends another way (worker deleted, trip) and the pet is still in the family, it stays that way.
- What the player sees: a dog that can not be selected, does nothing and takes no orders.
- Fix: when the visit ends and the pet is still in the family, the four are given back. Once, in the first Sim minute after each load, pets of the played family with the signs of that state (in `PshFrozen`: never selectable, and no free will or closed to the orders of others) are freed (116533, 116534). One of the last two is enough, because every reset of the pet, also one at a load, opens its interactions again but leaves the other two. The pet's `Sim` flags are saved, so an old save keeps the state. The player's own clicks on the pet are not one of the signs: `GrabPet.Init` resets the pet after it has switched all interactions off, and the reset gives them back.
- If no family is played at the moment of the load pass, it does nothing and 116534 stays 0 (the save repro shows it).

## showerwoohoowait

- Cause: A clicks WooHoo with B, who is showering. EA puts A's real order at the end of A's queue (behind any trips) and B showers on until it has run, deaf to a cancel.
- What the player sees: a Sim stays in the shower for a long time, also after the player cancelled that Sim's own shower. (Cancelling A's waiting WooHoo order frees B in the unchanged game too: its cleanup ends the wait. An earlier text of the repro named that click, wrongly.)
- Fix: B's extra shower time goes on only while A's order runs or is next in line. When B's shower loop ends (cancel or any other reason; seen by a small task) and A is not there yet, B leaves. A's order stays where the player put it; when its turn comes and B is not showering for it, it ends the way EA's own "B is not in the shower" exit does. If A already stands there, his order is told to stop. Once the WooHoo itself is going, EA's wait stays.
- Correction to an earlier reading: the shooing step does NOT return false by itself when A has an exit reason. By reading its code it returns true when nobody intruded, and with an exit reason nobody is on that list. Then the last step to the shower fails, the act is skipped and EA's Run still returns true. So a plain cancel while A sends the others out is enough to reach `showerwoohoofail`, not only a blocked slot. A B cancelled with A already at the shower (repro case `slot`) needs `showerwoohoofail` on to leave no first WooHoo behind.

## showerwoohoofail

- Cause: when A's last step to the shower fails, EA skips the act, returns success and marks both Sims as having had their first WooHoo.
- What the player sees: a couple that never had it counts as having had its first WooHoo (the first-time moodlets and goals are gone).
- Fix: the marks go back to what they were, the outfit helper is freed, the order counts as failed.

## Saves

The frozen state of a pet is saved, so an old save keeps it; `petputupfree` frees it at each load. A save test comes with this change: `petputupfree-saveload`. Whether the runtime switch survives a load is read in the repro before and after each load. The other three switches keep nothing in a save.

## Limits

- Not tested in game. Read only in code, not seen: that the act really does not begin in case `slot`; that an item goes into a dog's inventory (the repro setup says so if not); that EA lets the showering Sim into the test's shower (it did not in most of the earlier runs, see Test).
- A running visit and other pets' families are left out of the load pass.
- Our own numbers (EA gives none): the small task that watches B's shower polls every 10 ticks; "A already stands there" means closer than 0.5 m to the shower's routing slot; the repros wait up to 15 sim minutes for B to leave and use hour 10 for the clock.

## Test

Repros `petputupitems-force`, `petputupfree-force`, `showerwoohoofail-force`, `showerwoohoowait-force` (case cancel) and `-end`, `-two`, `-third`: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0 (in the wait repros `flagwait` and `flagwaithh` are off in the off arm, since their own wait would end the shower after a minute, and on again after). Queues `force-<switch>-1223` (`force-showerwoohoowait-1223` holds the four cases). Save test: repro `petputupfree-saveload`, queue `petputupfree-saveload-1223`: a dog is left frozen with the switch off, saved, loaded with it off (FROZEN), then on (FREE, 116531 / 116533 / 116534 up). The scratch save `Repro-h1223-petshower` is deleted. Run the save repro alone and last. The shower tests place their own shower in the open on the played family's lot, take a grown-up of that family (a sleeping one is woken) and a resident, and hold them still; undo takes all of it back.

What the shower tests do (rebuilt 2026-12-24, not run yet):

- Cases `end`, `two`, `third` are SIMULATED: nobody walks or showers. EA's own shower step (`TakeShower.DuringShower`) is called directly for a shower whose own time is up, with EA's real WooHoo orders behind two stand-in orders in each queue. Broken = EA keeps the Sim held. Control in both arms: with an order next in line, the same call must still hold the Sim.
- Case `cancel` and `showerwoohoofail-force` use a real shower. In `cancel` the player's click is on the showering Sim's OWN shower; three stand-in orders keep A's WooHoo order waiting.
- Likely reason why the showering Sim did not get in before (read in EA's code, not seen): EA's privacy step counts the whole open part of the lot as the shower's room and gives up when other Sims there don't leave. The setup now puts them outside the lot, puts the showering Sim right at the door, tries the order up to three times and names EA's exit reason when it still fails.
- Case `slot` is not in the queue: B waits there only until A's order at the door ends, and whether the act still begins is EA's own course and can't be forced. The repro stays for looking.
- Our own numbers in the tests: hygiene -50 for the showering Sim, 10 to 70 m from the lot's entry for the Sims put outside it.
