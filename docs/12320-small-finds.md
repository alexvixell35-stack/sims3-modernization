# 12320: small finds: a pet's pass through a locked door, a tip of exactly the money, the rainbow trout, two Sims at one mound, two buyers at one pedestal

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallFinds.cs`, checks `SmallFindsChecks.cs`
(`SmallFindsCheck run`, `SmallFindsCheck result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallFindsHandlers.cs`. No tuning value changes.
Counters are would / fixed (/ errors). All hooks are always installed (`Fixes.Apply`) and read the switch per call. "would" counts only with the switch off, "fixed" only with it on.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `callpetpass` | on | 116876 would / 116877 fixed / 116878 errors | cancelling a second, waiting "call in" no longer takes the door pass from the pet that is already walking |
| `tipexact` | on | 116879 would / 116880 fixed | a tip of exactly the family's money is paid (pool table show, street art mural) |
| `moundtrout` | on | 116883 would / 116884 fixed | the Sim celebrates the rainbow trout like every other find |
| `moundtwo` | on | 116886 would / 116887 fixed | a second Sim sent to a mound where somebody digs gets his order ended after the walk |
| `pedestalwalk` | on | 116889 would / 116890 fixed (in use) / 116891 errors / 116892 refused after the walk | the PlumBot pedestal: a buyer is no longer let in while somebody is at it, and room and money are asked again after the walk |

Slots 116876-116905 are reserved for this doc (`kCounterSlots` 116906). Used: 116876-116880, 116883-116884, 116886-116887, 116889-116892. The rest is spare (116881-116882 and 116885, 116888 are not used: an earlier plan for tipexact used 116882, the final code does not).
All five switches are default on: EA bug fixes. A switch can be turned off in the settings; the hook then does nothing.
Not built: `ghostrestorepay` (a lead for this batch). Open PR #1863 already has a switch of that name (default on, slots 103069-103071), so a second one here would clash. Its other half, `bindghostcap` (default on), is in open PR #1629.

## callpetpass

- Cause: when a Sim calls a pet in, or out, through a door, the pet is given a pass through locked doors for that one order. Each order writes back at its end what the pass was when it started. A second call that is still waiting never started and saw "no pass", so cancelling it writes "no pass" back and takes the pass from the first call, which is walking right now.
- What the player sees: a pet that was called in is stopped at a locked door on the way, although the player called it. It stays outside.
- Fix: EA's clean-up always runs. Afterwards the pass is put back only if it was on before and another order in the Sim's running list has EA's pass and turned it on itself. An order that has ended has left that list, so its own clean-up still ends the pass. Destroyed pets are skipped. No lock, tomb or privacy code is touched.
- Counters: 116876 would (switch off: a pass was taken from a walking order), 116877 fixed (switch on: it was kept), 116878 errors (EA's result stands then).
- Default: on.
- Downsides: none found. The pass is never longer than EA's own order. A door locked for this pet is also passed by EA's call itself; we only keep that until the same order ends.
- Same bug, same fix: "go outside" has the same code and is hooked too.

## tipexact

- Cause: EA's pool table show and the street art mural take the tip only when the family has MORE than the tip. With exactly the tip, nothing is taken, and the tip still counts as received. EA's street performer tip (a different class) pays at exactly enough, so the two disagree.
- What the player sees: a Sim with exactly 10 tips 10 and the performer gets nothing, the Sim keeps his 10, and the game counts the tip as given (for the mural: as earned by the skill).
- Fix: EA's order runs in full. Right after it we look: if exactly the tip was there before and is still there, EA's check refused it, and we do EA's own pay steps (pool table: both families' money; mural: both families' money, the painter's street art earnings, and the street art event). EA has no wait between its check and the end of the order, so nothing can come between.
- Counters: 116879 would (switch off: a tip of exactly the money was not paid), 116880 fixed (switch on: paid by us).
- Default: on.
- Downsides: (a) With LESS money than the tip, EA still counts the tip as received and takes nothing; we do not change that (a first plan did, it was dropped). (b) A Sim whose money changes during the order and only then equals the tip stays with EA's result. (c) If nobody is shooting or painting any more we take no money. (d) In theory a wrong second payment: money exactly the tip before, an income of exactly the tip during the walk, EA pays, and exactly the tip is left; we would pay again. Not seen, only read from the code.
- Save in mid tip: the running order is saved as EA's own class. With our mod, a frame in our hook or in EA's kept body is found again at load (`SavedStacks.cs`, read in code, not tested). Without the mod I expect the game to reset that Sim (from a comment in that file). The save test (below) looks at this, for the pool table only.

## moundtrout

- Cause: of the finds at a conspicuous mound only the rainbow trout is made without the celebration.
- What the player sees: the Sim digs up a gem and cheers; digs up a rainbow trout and just goes on.
- Fix: the trout gets the celebration too.
- Counters: 116883 would (switch off: a trout without celebration), 116884 fixed (switch on: celebrated).
- Default: on.
- Downsides: none. A review found no fault.

## moundtwo

- Cause: nothing in the game refuses a second Sim at a mound. The first Sim to finish destroys the mound, and that breaks off the other Sim's dig.
- What the player sees: a second Sim walks to the mound, joins in, and loses his dig when the first one finishes (both stand in the use list).
- Fix: after the walk the second order ends when somebody digs there (EA's own "in use" exit reason) or the mound is dug out. Every early exit returns false, as EA's own failed walk does. We add no wait.
- Counters: 116886 would (switch off: a second Sim dug, counted before the walk), 116887 fixed (switch on: his order was ended, counted after the walk; this also counts an order that ended because the mound went away during the walk).
- Default: on.
- Downsides: the second Sim walks to the mound for nothing. EA's body walks again after ours from the same spot; no visible step is expected, but this was not looked at. Two Sims who pass the check in the same moment can still both dig.

## pedestalwalk

- Cause: the PlumBot pedestal ignores the "check in use" its orders ask for. The buy order asks for room (EA's limit of eight in a household) and money only before the walk. With seven humans two buyers can both pass the test before their walks, and the second bot goes over EA's limit. Money is the same. (Found in the code, not seen.)
- What the player sees: a buyer who is let in while somebody else is at the pedestal; a household over the limit; money asked for before and not after.
- Fix: in use: the order ends, as at EA's other pedestals. The buy order's own test (room, price) runs again after the walk; when it fails, EA's text for the failure is shown and no bot is made. We only read EA's test and never write the limit or the money.
- Counters: 116889 would (switch off: the buyer went on although somebody was there), 116890 fixed (switch on: in use, order ended), 116891 errors (EA's result stands), 116892 own test failed after the walk, order ended (room or money).
- Default: on.
- Downsides: a Sim who only looks at the pedestal now makes a buyer's order end, as at EA's other pedestals. When the second buyer is refused while the first still buys, EA's clean-up of the refused order puts the pedestal back to its hologram look; EA does the same when a buyer says No. This is read in EA's code, not seen (see Limits).

## Test

Repros `callpetpass-force`, `tipexact-force`, `moundtrout-force`, `moundtwo-force`, `pedestalwalk-money-force`, `pedestalwalk-full-force`, `pedestalwalk-used-force`, and the save test `tipexact-saveload`. Queues `force-<name without -force>-1223` (eight, `force-tipexact-saveload-1223` for the save test). Agent steps `callpetpass_force`, `tipexact_force` (what: none = pool table, `mural`, `save`, `loaded`), `moundtrout_force`, `moundtwo_force`, `pedestalwalk_force` (what: `money`, `full`, `used`). The agent commands start with Smlf (the name Sfd is taken by open PR #1399 in the same class). Ops: `start`, `step`, `read`, `undo`; the run only moves on at `step`. Speed x1.
Each repro starts with `SmallFindsCheck run` (`hooks missing: none; verdict: OK`), runs switch off and on, and makes its controls first: a wrong control, or a counter moved in a control, ends the run with `error`. Off must give `verdict: BROKEN`, on `verdict: FIXED`, errors 0. `NOBUG` is a real finding (the case did not show the bug, or the fix did nothing).

- callpetpass: a test cat of the played family is called in through locked outer doors. Controls: one call; two calls with a reset on the way (pass gone is right). Case: two calls, the waiting one cancelled while the cat walks. Off: pass kept False, cat stays outside; on: True, cat inside, pass off afterwards in both.
- tipexact (SIMULATED since 12-24: no show and no painting; performer, state and tip jar are entered by hand, the giver stands at the jar, EA's own tip order runs in his queue): three tips of 10 from a family with 11 and 20 (controls: paid by EA, no counter moves), then with exactly 10. Off: left 10, the other family 0; on: left 0, the other 10. The mural is read in EA's code, not forced in game: EA's order for it (`GraffitiSurface.Tip.Run`) has the same faulty check (more than the tip instead of at least the tip) and our hook asks the same rule (`SmfTipLeft`), but its pay steps are its own and have not run; in the test the giver never got through the last step to the jar.
- moundtrout (SIMULATED since 12-24: nobody digs): EA's own step that makes the find is called directly for the played Sim, for a pot of gold (control: celebrated) and for a rainbow trout. Its answer decides in EA's order whether the Sim celebrates. Off: no; on: yes.
- moundtwo (SIMULATED since 12-24: the first digger is only entered at the mound as its user): a Sim who stands at the mound gets EA's digging order through his queue, alone (control: he digs) and with the first digger entered. Off: he digs too; on: his order ends.
- pedestalwalk (SIMULATED since 12-24): a buyer 4 m from the pedestal gets EA's buy order through his queue; with room and money he is asked (control). Then `money`: the money goes in the tick in which the order starts, after the last test of EA's queue; `full`: the household is filled up in that tick; `used`: another Sim is entered at the pedestal as its user. The buyer always answers No. Off: the buyer is asked; on: not asked. In the run of 12-24 the change came as soon as the buyer had moved: in both runs with the switch on EA's order was over before the fix looked, so they showed nothing about the fix.
- Save test `tipexact-saveload` (switch on only): a family with 10 tips 10 at a pool table show; the game stops in the tip animation, saves under the scratch name Repro-h1223-tipexact, loads it in the same session. `verdict: OK` when the tip order is over and either left 0 and received 10 or more, or left 10 (the order was dropped at the load). `UNEXPECTED` = money lost. The scratch save is deleted at the end.
- A line `error ...` ends a run without a verdict (for example `no lot has room for a ...`). No verdict on the fix then.

## Limits

- Not tested in game. Nothing of this has run: no forced repro, no save test, no run of the fixes themselves. Everything above is read from code (decompiled, not seen).
- Objects of the tests are made by their keys (read from the game's own packages, type OBJK, used as OBJD, as `fix/partystage1223` does for the stage). That this works for each object is not seen.
- moundtrout: the test shows EA's answer "celebrate", not the animation. The finds go into the pockets of the played Sim (what others put in their pockets is destroyed). Undo takes them back, and the collecting skill if he had none; not wishes.
- pedestalwalk, in use: the other Sim is only entered as the user. The test shows our check, not how often the case comes up in play. Whether two Sims can stand at the one routing slot in play is not known; if the engine makes the second wait, only the room and money cases matter.
- pedestalwalk look: the game has no call that reads the pedestal's look. That a refused buyer sets the free look although the first Sim is still there is read in EA's code, not observed; only a picture would prove it. The line says it in words from the code.
- pedestalwalk: the buyer answers No in the cases under test, so a real ninth household member is not shown, and the refused buyer is not a played Sim, so EA's "household full" text is not shown.
- callpetpass: whether the engine asks the door again for a route already planned was read in code (the door asks `IsAllowedThrough` when the Sim reaches it, and path planning asks too), not seen. If it did not ask, the pet got through anyway and the fix changes nothing visible. The test needs a played family at home with room for a pet and a door to the outside.
- tipexact: the save test covers the pool table, not the mural. It has no run with the switch off and none without the mod, so it checks our own fix, not an EA bug. Downsides (a) to (d) above are read from code.
- Only callpetpass and pedestalwalk have error counters; in the other three an exception goes to EA's order handling.
- undo keeps the raised street art level of a painter who had the skill before. Never save after these runs, except in the save test, which uses its own scratch save.
- Our own numbers (EA gives none): tips of 10 from families with 10, 11 and 20 (EA's tip sizes are 5, 10, 15); both families set to 5000 before the tip; a street art level of 4 for the painter (tip 10); kDigFindChance set to 1 and the find weights set to one find, put back afterwards; first Sim moved 1.2 m aside at the pedestal; buyer money set to the price plus 5000, and to the price minus 1 for the money case; a played family with room for a pet.
- Conditions: save Baseline-BP-Spring. Pets for callpetpass; Showtime for the pool table; Into the Future for the mounds and the pedestal.
- Checks: the hook check (`hook-target-check`) found 0 problems and lists none of our hooks as computed at run time; its line "2 computed at run time" is not ours, but which ones they are was not found out. `registry.ts check` ends with exit 1 and 28 problems, none in the range 1168xx-1169xx. `selftest-all --ci` was not run. The dry runs of the nine queues stop only at the missing save Baseline-BP-Spring on the build machine.
- Other mods: none of our seven hooked methods is hooked in any of the open PR branches we hold (searched by changed file; the branches as last fetched, not fetched again). Near by: #1947 hooks `RouteToTipJar` of the pool table and the mural; our tip bodies call it, so its hook still runs. #1734 (`botbuypay`) hooks `PurchaseBot.Run`, which calls our `RouteToPedestal`; when we refuse, no bot is made and it has nothing to settle. #1673 hooks `GraffitiSurface.Start.Cleanup`, #1752 and #1858 other pool table methods: different methods.
- Siblings not built (read only by search, not by code): the same ">" for money in `Violin.cs` (line 713, store content) and for a price exactly the family's money in `Hospital.cs` (lines 72, 99, 176, 252, 326), `RockClimbingWall.cs` (119, 305), `GumballMachine.cs` (138), `OnlineGiftingWizardModel.cs` (597). No other class was found that saves and restores a Sim flag the way the door orders do.
