# 12317: Invite Others at contests with too few places, bake sale purchases that are cancelled or can't be paid

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/VenueOrders.cs`, checks `VenueOrdersChecks.cs`
(`<switch> check`, `<switch> result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceVenueOrdersHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `contestplaces` | on | 116813 would / 116814 fixed / 116815 errors | "Invite Others" at the eating contest and the apple bobbing tank lets you pick only as many guests as there are places |
| `bakesalecancel` | on | 116816 would / 116817 fixed / 116818 errors | a bake sale purchase that is cancelled costs nothing and gives nothing; the goods stay for sale |
| `bakesalepoor` | on | 116819 would / 116820 fixed / 116821 errors | a Sim without enough money gets "Everything you have here is too expensive!" and no food |

Slots 116813-116842 are reserved for this doc. Used: 116813-116821; 116822-116842 are spare (a fourth switch, `makeoverclosed`, was
taken out completely; open PR #1769 covers it).
"would" counts only with the switch off, "fixed" only with it on.

## contestplaces

- What the player sees: at the eating contest and at the apple bobbing tank the menu "Invite Others" always lets you pick three guests. With contestants already there, one of the guests (or the host) finds no place and just walks off.
- Cause: both contests keep their contestants in a list of four places. EA's menu offers three guests whatever the number of Sims who already have a place, and the inviting Sim needs one too.
- Fix: after EA has built the menu, our hook lowers the number of guests you may pick to the places that are free (four, minus the contestants, minus one for the host unless he is already in), never below one: EA already hides the order from three contestants on, so with the menu open there is always at least one place. The four places are EA's own number.
- Hooks: the two contest classes are internal to EA's assembly, so the hooks are found by name when the game starts. If a name were missing, `ts3native.log` says "FAILED contestplaces: not found: ..." and nothing else is touched. The hook target check can't look them up (it reports them as "computed at run time"), so it has no word on them; the first step of the test (`rows=True, hooks=True`) proves that both are in.
- Counters: 116813 would (switch off: the menu offered more guests than there are places), 116814 fixed (switch on: the number was lowered), 116815 errors.
- Default: on.
- Downside: no spare guest in case one doesn't come.
- Hot dog stand: the same class as the pie stand, so the same fix applies; it is not tested by itself.

## bakesalecancel

- What the player sees: if a purchase at a bake sale table is cancelled (by the buyer or by the seller), the money has moved and the food is gone anyway, and the sale counts as made.
- Cause: the buyer's order and the seller's order are linked. A cancel by the buyer ends his look and is passed on to the seller; a cancel of the seller stays with him. Either way the seller's order goes on to the till, and the till does not ask whether the order was cancelled.
- Fix: at the till our hook checks whether either order was cancelled. If so, nothing is sold: no money, no goods, no "bought" count. The seller's order ends as finished and the buyer's with it; the order's mark as the seller's is put back before the clean-up, the plates are freed, and the seller keeps his table posture as after EA's own "no sale".
- Counters: 116816 would (switch off: a cancelled purchase went through), 116817 fixed (switch on: it was stopped), 116818 errors.
- Default: on.
- Downsides: the Sim may still make the paying gesture. Cancelling the seller's order ends the sale too.

## bakesalepoor

- What the player sees: a Sim without enough money still gets the "bought" notice and an Eat order on food nobody paid for.
- Cause: EA tests the money only when the order starts; the till does not test it again, so a Sim whose funds are short by then is served anyway.
- Fix: at the till our hook tests the funds against the price: nothing leaves the table; the buyer gets EA's own notice "Everything you have here is too expensive!" and no food. A Sim with exactly the price still buys (EA's own test is "less than"). An autonomous buyer takes the text as his reason and goes home; the player's Sim is not sent home.
- Counters: 116819 would (switch off: a buyer without enough money was served), 116820 fixed (switch on: he was not), 116821 errors.
- Default: on.
- Downsides: none known.
- Shared with bakesalecancel: both ride the same two hooks (the bake sale order's `Run` and the table's `PurchaseBakedGood`), so they stand or fall together; the log line names both.

## Test

Repros `contestplaces-force`, `bakesalecancel-force`, `bakesalepoor-force`; queue `force-venueorders-1223` (three jobs, each about 8 minutes, estimates); agent steps `contestplaces_force`, `bakesalecancel_force`, `bakesalepoor_force` (setup|trigger|read|undo). Each runs every case with the switch off, then on, and ends with the switch on (the default). Result lines end in `verdict: BROKEN|FIXED|CONTROL|NOBUG|VOID`, errors 0.

- SIMULATED since 2026-12-25: no order goes through a queue and nobody walks. The earlier form stopped in its set-up (the test Sim did not take EA's first order), so it gave no result.
- First step of each: `<switch> check (switch on): rows=True, hooks=True; verdict: FIXED` (BROKEN with the switch off is fine).
- contestplaces: cases `eating`, `tank`, `control`. One Sim is put in EA's list of contestants by hand; EA's menu method (with our hook) says how many guests may be picked; they and the host get the free places by hand, and EA's `JoinContest` is asked for whoever is left over (it refuses before any walk). Off: 3 guests, one Sim refused, BROKEN. On: 2 guests, nobody refused, FIXED. Control: an empty stand, 3 guests and 4 places, nothing lowered, CONTROL.
- bakesalecancel: cases `buyer`, `seller`, `control`. The two linked orders are built by hand and one is marked as cancelled; then the fix's step at the till and, unless it declines, EA's `PurchaseBakedGood`. Off: money moved, food gone, goes on as bought, BROKEN. On: money, jar and plates unchanged, the next purchase works, FIXED. Control: no cancel, sold in both arms.
- bakesalepoor: cases `player`, `auto`, `control`, the same call with the buyer's funds at the price minus one. Off: nothing paid, yet it goes on as bought, BROKEN. On: nothing sold; a townsperson keeps EA's own ending with its reason, FIXED. Control: funds exactly the price, sold.
- A line with "setup:" is no verdict. NOBUG is a real finding.

## Limits

- Not tested in game. The test in its present form has not run.
- Read in EA's code, not covered by the test: how the till hook finds the seller's running order (by the running task), the notice and the meal after the till, and that the seller stays at his table.
- The hook target check finds nothing wrong, but it can't look up the two contest hooks (computed at run time, EA's classes are internal); see contestplaces.
- Numbers of our own (EA gives none): in the tests only. Bake sale price 2 and money 1,000 for the buyer. The four places are EA's, not ours.
- The test makes the stands from the resource key (group 0x78000000, type 0x319E4F1D): apple bobbing tank 0x98B048, pie stand 0x98B058, hot dog stand 0x98B057 (read from the Seasons package). The hot dog stand is not tested by itself.
- Conditions: save Baseline-BP-Spring (missing on the build machine, the queue dry run says so), Seasons for the contests, Ambitions for the bake sale table, an adult of the played household and up to four adult townspeople on lots, room for the stand (else the next lot with room). Packages of this commit: ts3fixes and ts3agent both.
- Not covered by a repro: the hot dog stand by itself; every case that does not appear above.
