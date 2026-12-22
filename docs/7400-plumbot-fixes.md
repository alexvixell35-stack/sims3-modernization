# 7400. Plumbots: eight small EA bugs (2026-12-22)

Status: built from code; four of the eight proven in game (see Proof status). Source `mods/ts3fixes/src/PlumbotFixes.cs`, checks in `PlumbotFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `botshutdownclean` | `kBotShutdownClean` | on (EA bug fix) | 63000 / 63001 / 63002 |
| `botlovechipboth` | `kBotLoveChipBoth` | on (EA bug fix) | 63003 / 63004 / 63005 |
| `botchargekeep` | `kBotChargeKeep` | on (EA bug fix) | 63006 / 63007 / 63008 |
| `vacationbotnull` | `kVacationBotNull` | on (EA bug fix) | 63009 / 63010 / 63011 |
| `botstationinuse` | `kBotStationInUse` | on (EA bug fix) | 63012 / 63013 / 63014 |
| `newbotcredit` | `kNewBotCredit` | on (EA bug fix) | 63015 / 63016 / 63017 |
| `soldbotgone` | `kSoldBotGone` | on (EA bug fix) | 63018 / 63019 / 63020 |
| `arenahorsenews` | `kArenaHorseNews` | on (EA bug fix) | 63021 / 63022 / 63023 |

63024-63039 are spare. All code claims below are [verified, decompiled and shipped tuning].

## Causes and fixes

- **`botshutdownclean`**: `Sim.PowerDown` and `BuffBatteriesDepleted.ForcedPowerDown` mark the bot as shut down before their loop and take the
  mark away after it. A reset, an exception or a move in between leaves the mark, and it is saved. From then on
  `InteractionDefinitionUtilities` refuses every interaction whose target is that bot: no talks, no tune-up, no chips. The face light stays
  off too. Fix: the mark goes when the interaction ends in any way (docs/590 does this for the third user, `FearOfHumansFaint`), and when the
  bot's Sim is made anew. Look-ats that `PowerDown` had switched off come back.
  Old saves: one minute after a world load, a bot that carries the mark while none of the shut-down interactions runs on it is freed.
- **`botlovechipboth`**: `Sim.CanGetRomantic` refuses two bots only when both lack the Capacity to Love chip. The WooHoo test in the same method,
  the four phone tests and the cuddle test refuse when either one lacks it. Slow dance, bed cuddle, love tester, mistletoe and the wedding
  arch use the wrong one. Fix: both need the chip.
- **`botchargekeep`**: the Batteries Depleted moodlet cancels everything the bot does, and only then asks whether the bot is charging. So a bot on
  its way to the charger, or in it, loses the charge and the player's order. Fix: EA's own question is asked first. A bot that is charging goes
  on, and does not shut down.
- **`vacationbotnull`**: on a free vacation the chip list of a bot parent is null until the pickup. A bot that dies at the pickup, or one that was
  not picked up, throws. The first case stops the clean-up of the pickup. Fix: an empty list.
- **`botstationinuse`**: the charging station (two interactions) and the bot pedestal (three) route without a look at who is there, so two stand
  in each other. The pedestal even drops the `checkInUse` its callers pass. Fix: EA's `RouteToSlotAndCheckInUse`, as on its other one-place
  objects. The second one gives up with EA's "in use" reason.
- **`newbotcredit`**: a new bot joins the household first. If it has not started its part after 40 minutes, EA returns before the payment, the chip
  slots of the builder's level, the event for wishes and the skill credit. Fix: those four steps, with EA's price.
- **`soldbotgone`**: a sold bot leaves the household and the world, but keeps its job, its partner and its chips. It goes on as a co-worker, and its
  partner stays taken. Fix: `SimDescription.Dispose`, as the workbench does with a bot that finds no room.
- **`arenahorsenews`**: `ServoBotArena.EndCompetition` was copied from the Equestrian Center. On each day on which no player bot competes, the
  newspaper reports a rider and a horse that won, for example, the Advanced Battle bot competition. Fix: no horse event from the arena.

## Read and not built

| Item | Reason |
|---|---|
| A flat battery shuts the bot down only once | `BuffInstanceBatteriesDepleted` has an alarm, a Sim id and `DoForceShutdown` for a repeat, but nothing arms them. EA left no value for the delay and we do not invent one. |
| Full battery and maintenance after a trip | No Sim keeps its needs when its object is made anew, and docs/2036 section 8 came to the same answer. |
| `ServoBotPedestal.PurchaseBot` has the same early return as `newbotcredit` | The bot starts its part at once, and from outside the method one cannot tell whether EA has already taken the money. |
| `RouteServoBotToBeSold` removes the bot after 30 minutes even when the seller was reset | Only the last few seconds of a sale are open to it. |
| The pedestal restocks at midnight, also during a purchase | The price can change for that one purchase. Rare. |
| `BotShopRegister` (all 1376 lines) | Every fault found is covered by existing switches (curves, prices, stock leaks, returned goods). |
| `ServoBotArena` (all 1703 lines) | The rest is clean, or known (trophy, practice name). |
| All one-line "is this a robot" tests (448 lines outside the robot's own files) | A script listed them with the line that follows, and all were read that way. 44 looked odd and were opened. No new fault. |

## Works with

- `fearfaintundo` (docs/590) does the same as `botshutdownclean` for the faint of a bot that fears humans.
- `occultguards2` also swaps `OccultRobot.SetupInstantiatedSim`. The swaps chain.
- The free vacation fixes (`EaVacation.cs`, docs/210) swap other methods of `ParentsLeavingTownSituation`.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force`. They make their own Plumbots, so Into the Future must be
installed. `newbotcredit` runs the step after EA's early return, because Create-a-Bot cannot be driven. The old-save pass, the pedestal, Quick
Charge and the way back from the vacation are not forced; their counters show them in normal play.

Load of 2026-12-22: `vacationbotnull`, `newbotcredit`, `soldbotgone` and `arenahorsenews` BROKEN off, FIXED on. The other four have no verdict:
- `botshutdownclean`: the test bot had no home lot. EA's tuning allows the forced power down only at home, so the queue dropped it.
- `botlovechipboth`: the love chip's trait has no CAS group. It has to go in with `AddHiddenElement`, as EA's `TraitChip` does.
- `botchargekeep`: the bot was not at the charger after 3 s.
- `botstationinuse`: "NOBUG", with would 0. The hook counts at the start of `Recharge.Run` when the station is in use, so the bot's order never got
  that far. That says nothing about the bug. In the code it stands: neither the test nor `Run` asks for `InUse`, `RouteToSlot` does not either
  (`RouteToSlotAndCheckInUse` is the call that does), and `StandardEntry` adds the second user.
The bots of three steps now live in the selected Sim's household, a refused order stops the step with EA's reason, and every wait is polled.
`botstationinuse` now uses two real bots: one charges, the second is sent there.
