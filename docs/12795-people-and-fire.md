# 12795: people and a fire at home

Status: decompiled, built 2027-01-02. `firepanicend` and `firefamilyfight` **shown in game** on 2027-01-02 (forced, run multi-29i). `firecoat` failed in that run, was repaired and is **shown in game** in run multi-29m of the same day. Changed after those runs, **built, not yet run in game**: whose put-out order counts in `firefamilyfight`, and the log lines about a start (see "Update of 2 January 2027"). Needs docs/12748 (`PafFireHook` in `PetsAndFire.cs`) first. Mutation run: skipped.

## What was wrong

A fire calls everybody within 65 m every 3 minutes (`FireSource.FireReaction`). Who is neither brave nor a firefighter panics in a loop that ends only with the last flame (`ReactToFire.RunPanicAnimation`).

- Our own `firesafe` (docs/12150) leads a child out of the burning house and into that same loop. In a winter night the child stood there for hours without a coat. The social worker comes for a child at a temperature of -90.
- A person who stands outside, 10 m and more from every flame, panics just as long. In practice this is mainly the child whom `firesafe` keeps outside. An adult is first sent to 1.5-3 m from the nearest flame and panics there, so he is that far away only in rarer cases (a guess: when the flames near him have gone out).
- Nobody puts the fire out unless he is brave, fireproof, a firefighter or ordered by the player.
- No log line said where a fire began or how long it burnt.

## Switches

| Switch | Default | Rule | Counters |
|---|---|---|---|
| `firecoat` | ON | a child or older person held by the fire (or let out by `firepanicend`), outside, without any order in the queue, for whom the game's test of `Sim.ChangeIntoOuterwear` says yes, gets that order once per fire | 126190-126192 |
| `firepanicend` | ON | outside and at least 10 m from every flame for 15 sim-minutes without a break: let out, and not called again while that stays so. A visitor whom the fire has held at some time then gets `Sim.MakeSimGoHome`, asked at every call until he may go, at most 3 times per fire | 126193-126195 |
| `firefamilyfight` | OFF | the fire is 30 sim-minutes old and nobody is at work on it (the put-out order is the current one, or has waited less than 10 sim-minutes): one teen or older of the home whose current order is the panic gets `Fire.Extinguish` | 126196-126198 |

Counters are would / done / errors. 126199 counts log lines that could not be written.

`firefamilyfight` is off because it changes what the played family does without being told. Left out: cowards, mummies, everybody who is pregnant (not only in labour), burning Sims, and Sims with an order of the player in the queue. The way is planned first, so a locked door stops it; the 3 nearest flames are tried in one call. Each Sim has its own limit of 30 failed plans in a row, and somebody who found no way at all is asked again after 9 sim-minutes. (Before, the limit was 30 plans for the whole fire, so somebody shut in could use it up for the others. That was not the cause of the flame left over in multi-29u: in multi-29w only 4 ways had been planned, and there was no way to the last flame. The check now sets up only where she has a way to all four.) At most 10 orders for one Sim and fire, and none after the player has cancelled one (`CancelledReason` is `UserCanceled`).

## Panic or order of the player?

They can be told apart exactly. The panic is always made from `FireSource.ReactToFire.Singleton`, and no menu offers it. Its priority and its `Autonomous` flag look like those of an order, which is why a test of the priority takes it for one. `firepanicend` cancels that definition only; every other order in the queue stays.

The coat order is made as free will (`isAutonomous: true`), like the game's own. The tuning of `Sim.ChangeIntoOuterwear` in `GameplayData.package` says `DisallowUserDirected="True"`, so the game's test refuses it as an order of the player, when it is made and again in the queue. The first build made that mistake. Our own order still counts as an order in `FpOrdered`, so `firefamilyfight` and the way home wait for it.

The coat order has a higher priority than the panic, and `InteractionQueue.RemoveLowerPriorityInteractions` cancels every earlier order below it, so a waiting Go Home of the player would be lost. `firecoat` therefore waits while anything but the panic and free will is in the queue, and asks again at the next call.

A person who was let out and has left the burning lot counts as safe, also indoors, and one on the way home after our order is not called, also when the way passes a flame. So a visitor from next door is not called back out of his own house.

## How it works

All three switches run in `PafFireHook.FireHook` on the fire's own call; no new timer. The memory is one entry per burning lot (`sFpBlazes`), taken out when the last flame is gone. Nothing is saved, and the memory is cleared whenever a world is loaded; after a load in the middle of a fire the time counts from the first call. When a call is left out, a grown mermaid still gets Drying Up as in the game's own call.

Two small hooks give the log lines. `Fire.CreateFire`, for the first flame of a lot, writes three:

- `fire: starts on lot ... at x/z level N, outside (or room N), day and time`
- `fire: round it: ` the nearest thing within 3 m that can start a fire (cooking appliance that can burn, so no microwave, toy oven, food synthesizer or fireproof stove; fireplace or fire pit, bonfire, cake, fireworks, leaf pile), then everything within 1.5 m on that level, nearest first, at most 8 names. A cooking appliance also shows how many Sims use it and the food on it with its state and overcooked minutes
- `fire: people near: ` everybody within 12 m with the current order

`FireManager.RemoveAllRoofSmokeVfx`, which the game calls only when the last flame is gone, writes the end (length, most flames seen, people called). The lines name what was there, not what lit the flame. The time in the end line counts from the start of our memory of the fire.

## Not covered

- Free will stays blocked for everybody near a fire (`IsFireOnLot`), so a Sim who is let out may stand about until the fire is out.
- The walk to the flames: the game sends everybody, also from outside, to 1.5-3 m from the nearest flame. Adults indoors are not led out. `fireclip` (docs/629, ON) already sends Sims who are not played and do not put the fire out to a place beyond the 65 m when there is one.
- Brave, fireproof and specially buffed Sims and firefighters are not let out, because the game sends them to the flames.
- A family member who was let out is not sent by `firefamilyfight`; only one who still panics is.
- Nobody calls the fire brigade. In the game itself a smoke detector on the lot does (`SmokeDetector.cs`).
- The Sim who is sent does not help somebody who burns on the way: `ExtinguishBase.CheckForBurningSims` asks for a brave Sim.
- A put-out order that is the current one always counts, also when that Sim gets nowhere.

## Checks

`firecoat-force` (needs Seasons), `firepanicend-force`, `firefamilyfight-force`: a test woman 16 m from a quiet flame, called by the game's own method. She runs to the flame and the step waits until the panic loop itself plays (a state machine, no walk, still on the lot). `fireclip` is off in both arms, as it would send her out of the 65 m.

- `firecoat-force`: for one call an order with the priority of the player's Go Home waits behind the panic and must stay in the queue; after that she must change. The answer names the game's test of the order to change, which must be `Pass`.
- `firepanicend-force`: she is put back to 16 m while the panic plays. After the call at 16 minutes the step only waits; the panic must end by itself (on) or go on (off).
- `firefamilyfight-force`: the first order is cancelled as the player does it and must not come again; with a new memory it comes once more and the flame must go out.

Simulated: the moments of the call and the time gone by; the move back to 16 m; in `firecoat-force` any weather counts as cold, and the waiting order is the game's Watch Fire with the player's priority; in `firefamilyfight-force` the lot counts as her home. Not shown by a check: a visitor's way home, a child, the clearing at a load, a second flame, a burning machine in the log line.

## Update of 2 January 2027 (built, not yet run in game)

**Who counts as being at it.** The first build sent nobody while anybody on the lot had a put-out order in the queue, also one behind something that does not end. Now another Sim counts only if that order is the current one or has waited less than 10 sim-minutes, from the first call that saw it (`FpeAtWork`). `firefamilyfight` is still OFF.

**The lines about a start.** The old line gave "nearest machine" and took everything with a repairable part for one. It named a dining chair and could not name a barbecue grill, which is an `ICookingAppliance` without such a part. In run phase-20270102-1636 that read as if no stove or grill had been near. What lit that fire is not proven; food left on a grill is the best guess.

| Check | What it does | Old or off | New or on |
|---|---|---|---|
| `firefamilyfightturn-force` | a second woman panics with a higher priority, the game's put-out order waits behind it; its age is set to 0, 5 and 11 minutes | the first woman is never sent | sent at 11 minutes only, and then counts as at work however long it takes |
| `firefamilyfightmany-force` | an empty house, four quiet flames in the yard, a man in a room with every door locked, a woman outside. Both have a way before the doors are locked | nobody sent, four flames after 20 minutes | ways to the flames are planned for the man (counted) and refused, he stays inside and is not sent; the woman puts out all four. The minutes are measured, not promised |
| `firestartlines-force` | a dining chair 0.5 m and a grill 1.2 m from a flame | no off arm, a log line has no switch | the grill comes first, the chair and the woman are named |

Simulated in them: the priority that holds the second woman, all ages and times, the call every 3 minutes, the home; the man is frightened by a fifth flame in his own room, taken away before he is asked, because a panic whose walk fails ends at once. Not shown: food on the grill, flames that spread.

## Game run of 2027-01-02 (multi-29i, Sunset Valley)

| Check | Off | On |
|---|---|---|
| `firepanicend-force` | BROKEN: the panic goes on after 16 minutes at 16 m, called again. Counters 1/0/0 | FIXED: not let out after 10 minutes, let out after 16, the panic ends by itself, not called at 16 m, called at 5 m. Counters 0/1/0 |
| `firefamilyfight-force` | BROKEN: nobody sent, the flame stays. Counters 1/0/0 | FIXED: not sent after 25 minutes, sent after 31, not again after a cancel, the flame goes out. Counters 0/2/0 |
| `firecoat-force` | WRONG: she panics, the waiting order stays and she wears everyday clothes, but the would counter stayed 0 | not reached |

Why `firecoat-force` was WRONG: the game's test said no to our order (`DisallowUserDirected`, see above), so the fix would not have given a coat in either arm. The weather, Seasons and the check's own rule were not the cause; the verdict was right to refuse. The run did not print the test result by name; the cause follows from the code and the shipped tuning.

Log lines (the old form): 7 fires, each with a start and an end line, place, lot and level right. All 7 were lit by checks (`petfirefree-force` 2, these three 5), so "nearest machine none within 3 m" is right. "nearest person none" was wrong by the letter for the fires of these three checks: the test woman had been made on that spot in the same moment, and the lot did not list her yet (likely, from the code). `FpMake` now waits a moment after making her, so the line should name her. In the end lines of `firefamilyfight-force` (39 and 43 sim-min) the time is not the real one, because the check sets the start of the fire back by 31 minutes; in the other two it counts from the first call of the force step, not from the flame.

## Run of 2 January 2027, multi-29m

| `firecoat`: a woman panics at a fire in the cold | Off | On |
|---|---|---|
| Wears | Everyday | Outerwear |
| The order that was waiting is kept | yes | yes |
| Errors | 0 | 0 |
