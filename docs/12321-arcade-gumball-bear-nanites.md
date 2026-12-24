# 12321: arcade table results, gumball refill with exactly the price, the mummy teddy bear's name, the bot station's screen

**Status:** built 2026-12-23 from code. First game run 2026-12-24 (r34-big01), old tests: `mummybearname` off showed the bug (the bear has no name), `gumballexact` off showed it (paid 0 with exactly the price, paid the price with one more); no switch-on arm has run. Source `mods/ts3fixes/src/ArcadeEffectsFix.cs`, checks `ArcadeEffectsFixChecks.cs`
(`<switch> check`, `<switch> result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceArcadeEffectsHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call. "would" counts with the switch
on and off, "fixed" only with it on.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `arcadefx` | on | 116906 would / 116907 fixed / 116908 errors | at the arcade tables a win shows the win picture and a loss the lose picture |
| `gumballexact` | on | 116909 / 116910 / 116911 | refilling the gumball machine works with exactly the price in the household funds |
| `mummybearname` | on | 116912 / 116913 / 116914 | the mummy teddy bear from the display case gets the name EA made for it |
| `nanitescreen` | on | 116915 / 116916 / 116917 | the bot station's screen goes off when an order there ends early |
| `arcadeseat` | on | 116918 / 116919 / 116920 | at an arcade table the result of the second seat shows on the second seat's side |

Slots 116906-116935 are reserved for this doc (`kCounterSlots` 116936). Used: 116906-116920. The rest is spare.

## arcadefx

- Cause: at the arcade tables EA's code starts the lose picture when the game is won and the win picture when it is lost. The upright arcade machines do not have the fault: their names and their base class are swapped against each other, so the result comes out right. The tables have the names straight, so only they come out wrong.
- What the player sees: the table shows the wrong picture for the result of the game.
- Fix: for a win or a loss our hook runs EA's own steps with the right picture; for every other screen state EA's body runs unchanged. Only the table's code is touched, not the upright machines.
- Counters: 116906 would (a win or loss reached the hook), 116907 fixed (switch on: the right picture was started), 116908 errors.
- Default: on.
- Downsides: none known. What the pictures look like was not checked, only their names.

## arcadeseat

- Cause: while a game runs, EA shows its picture on the side of the seat (joint 0 or 1, by chair). When the game is over, the result is always shown on the first seat's side. With two players both sides are in use.
- What the player sees: the result of the Sim in the second seat appears on the first seat's side, although his game ran on the other side.
- Fix: a small hook on EA's result step shows the result on the side of the Sim who finished, so with two players each result shows on that player's own side. No copy of EA's code.
- Counters: 116918 would (the result of the second seat reached the hook), 116919 fixed (switch on: moved to its own side), 116920 errors.
- Default: on.
- Downsides: none known. Found from EA's code; how it looks was not checked.

## gumballexact

- Cause: EA offers the refill with exactly the price in the household funds, the Sim walks to the machine, and EA's order then does not accept funds equal to the price. It ends without a sound and nothing is refilled.
- What the player sees: the Sim walks to the machine and nothing happens.
- Fix: when the funds equal the price at the start of the order, our hook runs its own copy of the short order that accepts funds equal to the price (EA's test sits in the middle of it, no smaller hook reaches it). In every other case EA's body runs.
- Counters: 116909 would (exactly the price at the start), 116910 fixed (switch on: our copy of the order ran), 116911 errors. "would" can be higher than "fixed" (the walk failed, the machine was in use).
- Default: on.
- Downsides: the household is then at 0, as the menu promised. Funds that become exactly the price only during the walk still get EA's silent end. The copy of the order is ours; if EA changes the order, it is not followed.

## mummybearname

- Cause: when the display case turns a mummitomium and iron bars into the teddy bear, EA gives the bear its name only after the object has been let go, and so the name does not reach it.
- What the player sees: the mummy teddy bear has no name of its own.
- Fix: two hooks. One remembers the bear when it is made, the other names it at the end of the order, with the name EA made for it. The message keeps the catalogue name, because EA names the bear after the message too.
- Counters: 116912 would (a bear was made at the case), 116913 fixed (switch on: it was named), 116914 errors.
- Default: on.
- Downsides: bears made before stay nameless. The game files show that the bear object (World Adventures) uses the script class that adds a name component, and that the name texts exist for both sexes; that a bear really comes out and is named is what the repro is to show.

## nanitescreen

- Cause: when the nanite order at the bot station ends early, the screen is left on. The order for the trait chip has the same early exit, and the order that changes a bot has it when the bot does not come within the wait.
- What the player sees: the station's screen stays on after such an order.
- Fix: hooks on the three orders send "off" when they end early (the nanite order and the two siblings). A cancel by the player goes on to EA's own "off".
- Counters: 116915 would (an early end reached the hook), 116916 fixed (switch on: "off" was sent), 116917 errors.
- Default: on.
- Downsides: none known. The game has no way to read the screen's state: `fixed` proves only that "off" was sent, not that the screen is off. How "on" looks was not checked. The orders for the trait chip and the change of a bot are hooked but not tested; only the nanite order is in the repro.

## Test

Repros `arcadefx-force`, `arcadeseat-force`, `gumballexact-force`, `mummybearname-force`, `nanitescreen-force`; queues `force-<switch>-1223` (one job each, `force-<switch>`); agent steps `<switch>_force`. Each runs the switch off (BROKEN plus CONTROL), then on (FIXED plus CONTROL), then the counter line; `arcadefx` has a win and a loss. Result lines end in `verdict: BROKEN|FIXED|CONTROL|VOID`, errors 0. VOID means the scene did not come about and says nothing about the fix. A line with "setup:" is no verdict.

- arcadefx and arcadeseat are SIMULATED (from 2026-12-24): nobody walks, sits or plays. A Sim is entered in the table's list of players and EA's own step for the result (`PlayWinLoseFX`) is called; in the first run a Sim ordered to play in the second seat brought no result picture in 4 sim-hours.
- arcadefx: `force win`: off shows the lose picture, on the win picture on the first side.
- arcadeseat: `force second`: off the first side, on the second side.
- gumballexact: `force exact`: refill at 100 with 100 in the funds; off paid 0, on paid 100; control with 101 pays 100 in both arms. The gumballs are only shown: EA fills them in by events of the Store object's animation, and on the body of the arcade machine they stayed at 0 after a paid refill.
- mummybearname: SIMULATED, no Sim walks and no order runs: EA's `CreateTransfigurificatedObject` makes the object, then our step at the end of EA's order is called. That EA's own order leaves the bear without a name was seen in r34-big01 with the real order (switch off). `force bear`: the bear's name is read; off no mummy name, on the first mummy name.
- nanitescreen: `force cancel`: the nanite order gets the exit reason of an outside cancel; off BROKEN (would 1, fixed 0), on the station is free again and fixed 1.
- Log: `ts3fixes: <switch> result (switch off): would N=[1-9], fixed N=0, errors N=0` and `(switch on): would [1-9], fixed [1-9], errors 0`.

## Limits

- The changed tests have not run in game. How the effects look was not checked.
- gumballexact: the gumball machine is Store content that is not installed on the build machine. The test runs EA's order on the body of an arcade machine and borrows a tuning, so it shows EA's order on another machine's body, not a real machine; that the machine is full again afterwards is not shown. A script error or VOID there first speaks against the test, not the fix.
- nanitescreen: BROKEN and FIXED rest on our own counters, nothing independent. The trait chip and change-bot orders are hooked but not tested.
- The arcade tests swap EA's effect constructor for a recording one while they run; undo puts it back.
- Reset: the early-end hooks rely on a reset arriving as an exception in the order, as `picniccamera` does. A save made in the middle of our own refill run holds a frame of our copy; how saved stacks treat that was not looked at.
- Our own numbers (EA gives none): in the tests the win chance is forced, the game lasts 20 minutes, the bear hours are around noon with no waiting time between bears, the bear count starts at 0, skill 1, noon.
- Conditions: an awake adult of the played household at home at noon, room for the object beside the Sim. Packs: one of Showtime, University Life or Into the Future for the arcade tables; Late Night for gumballexact; World Adventures for mummybearname; Into the Future for nanitescreen. Save Baseline-BP-Spring, about 15 minutes per job (limit 45).
- Other mods: no open PR we hold hooks `CocktailTableArcadeMachine.SetScreenState`, `GumballMachine.RefillMachine.Run`, `CollectionDisplayMultiItem.CreateTransfigurificatedObject`, `Transfigurificate.Run` or the three bot station orders (read by grep over the branches of the open PRs at 05:21 on 12-23; later PRs are not in it).
- Not built, already covered: the picnic listener (`picniccamera` in upstream); the price for nothing after the last bear (`teddylimit`, open PR #1927); the placing leak (`placeleak`, an open PR branch); exactly the price at the hospital for therapy, allergy and flu shot (open PR #1198, `hospitalexactcost`, default on) and for surgery (`surgeryexact`, another branch).
- Siblings not built: plastic surgery's test and run differ at "less than" and "at most" (consequence not read); violin and graffiti tips (run wants more than the tip, tests not read); `BotMakingStation.StopScreenVFX` clears the wrong effect field (effect unread); the servobot orders `DesignSchematics` and `CreateServobot` leave the screen on only after a reset; `SetGeometryState` in the holo computer, time portal, baby monitor, futuristic wall and holographic TV (not followed).
