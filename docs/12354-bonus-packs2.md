# 12354: traits and rewards that later packs and Store items forget, part two (2026-12-23)

Built, NOT RUN in game. Read in EA's C#; the bodies the fixes touch also in IL. All three switches ON, EA's own values, read per call. `mods/ts3fixes/src/BonusPacks2.cs`, check `BonusPacks2Check run|result`.

## neatcleanpacks: a Neat Sim has fun at seven more cleaning orders
- EA's trait text promises fun while cleaning. `TraitFunctions.SetFunMotive` does it: no fun lost, plus `TraitTuning.NeatCleaningFun` per hour (shipped 30). EA calls it only for orders whose definition carries `CleanableComponent.ICleaningInteractionDefinition`.
- Seven later orders do not carry it: box stall, beekeeping box, fish bowl (`CleanOut`), Plumbot oil puddle, and the Store's teppanyaki grill, deep fryer and ice cream maker. IL of all seven: no call of `SetFunMotive`.
- Why fun is LOST at the grill (shipped -20 per hour): its order does call `CleanStart`, but the interface test in there fails. The interface alone would not be enough: the grill calls `CleanStart` after `BeginCommodityUpdates`, and a motive that already runs is not begun again, so the loss would stay beside the gain. At the stove EA calls `CleanStart` first.
- Fix: for exactly these seven types `SetFunMotive` is called right before EA's `BeginCommodityUpdates`. The change is an entry of the running order (`InteractionInstance.MotiveDeltas`); `Motive` reads only the current order's entries, so it ends with the order, also after a cancel or a reset.
- Fish bowl and oil puddle take minutes, so the gain is small there. At the beekeeping box the fun also runs on for the short moment in which bees attack.
- Left out: collecting fertilizer at the self-cleaning stall (derives from the same order, no cleaning); the lower limits at which a Neat Sim breaks off cleaning (`Motives.StressExitCheck`, same interface).

## routinerepairshock: the Store routine machine shocks only for a repair that fails
- `RoutineMachine.Repair` throws the answer of `RepairableComponent.StartRepair` away (IL: `pop`). Whoever has not finished the repair is singed and shocked: also a Sim the player stops, also an Electrician. A repair that `StartRepair` decided to fail runs its whole time and succeeds.
- Fix: the order keeps the answer, as the karaoke machine and the other machines do. Failed: the machine's own shock at once. Stopped: the order ends, the work done so far is kept. Finished: as before.
- **Costs the player something:** until now an unskilled Sim who let the repair run to its end was never shocked here. Now EA's chance counts (by Handiness level, luck, puddles), as at every other electrical object.
- An Electrician is not shocked, with one exception that is EA's on all objects: a Sim who is still singed by electricity fails every electrical repair unless he is Handy.
- No repair here kills: neither EA's order nor the fix has a death.
- EA's second `StopRepair` after a finished repair (its times are already cleared then) is left out.
- With the switch on our own version of the order runs in place of EA's.

## brushmasterdrawing: Brushmasters draw twice as fast
- `Easel.GetTotalPaintTime` halves the time for a Brushmaster (30 paintings, shipped). `SketchBook.DoPracticeSketching` (45 minutes) and `DraftingTable.Canvas.DoResearch` (240 minutes) do not ask. A finished draft counts towards the title as a medium painting; a sketch does not, so for the sketch book the evidence is the title's text.
- Fix: the work of a minute counts twice for a Brushmaster.
- Drafting table: career experience (`kXpGainPerMinuteOfResearch`, shipped 0.5 for one of the two tuning files, 0 in the other) and skill go by the minute, outside the changed function. Per hour they stay the same; a draft gives half as much and there are twice as many drafts. That is why it is on.
- The progress bar needs nothing: EA reads it from the progress itself, no end time is shown.
- Left out: the Plumbot efficiency chip, which halves the easel time in the same line.

## Not built
`trancesleepplaces` (Meditative Trance Sleep and the Sleeping Elixir in the tree house and the resort room).

## Repro
`neatcleanpacks-force`, `routinerepairshock-force`, `brushmasterdrawing-force`; queue `tools/harness/queues/bonuspacks2-1223.json`. Each off arm, on arm and a Sim without the trait or title.
- neat: oil puddle to its end, grill cancelled and grill reset, EA's classes on the body of a base game object. The other five orders are not played.
- routine machine: needs the Store item's animations. Without them the run ends with "setup:" and shows nothing.
- brushmaster: the two functions are called directly on the real objects; the whole order and the experience per hour are read in code only.
