# 12375. Sitting on after a meal, and dishes in the dishwasher (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EverydayMeals.cs`. The swaps always go in; the switches are read at each call.
No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `mealchatorder` | on | 118761 / 118762 / 118763 | after a meal the Sim chose for himself, a waiting order of the player ends the sitting-on for company |
| `dishwasherabsolve` | on | 118764 / 118765 / 118766 | a finished wash in the dishwasher or the food synthesizer counts for a child or teen in trouble |

118767-118790 are spare.

## mealchatorder

- Cause: a meal by free will gets the player's priority, which is right for the meal. After the last bite the same order goes on for up to 20 sim-minutes (shipped) while others are at the table. A click has the same priority, so it doesn't end it and waits.
- Fix: EA's own step of the sitting-on, every 5 sim-minutes, ends it with EA's own reason when an order of the player waits. So it takes up to 5 sim-minutes, not the same moment. The plate and everything after it is EA's normal end. The others at the table are not touched.
- Which orders: those with EA's "user directed" mark: everything picked in a menu, a click on a moodlet, and what such an order pushes. Not the Sim's own ideas, not orders the game pushes. A few buttons outside the menus make orders without the mark; those wait as in EA's game.
- A meal the player ordered never sits on in EA's game. EA's 20 minutes stay.

## dishwasherabsolve

- Cause: `Sink.WashDishes` calls `Punishment.ApplyAbsolvingActionToSim` after a finished wash; `Dishwasher.UseDishwasher` and `FutureFoodSynthesizer.WashDishes` don't. EA sends a Sim to the dishwasher when it is nearer than the sink or a little further. Generations.
- Fix: the same call, once per wash that EA finished with a plate in the hand (EA's order answers true only after it destroyed the plate; the plate itself still says it exists right after `Destroy()`, so it is not asked). No credit when the wash was cancelled, as at the sink. Points and "Forgive" are EA's.
- Only for a Sim who has trouble points or is being punished.

## Repros

`mealchatorder-force`, `dishwasherabsolve-force`, queue `everyday-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `mealchatorder-force` asks EA's step directly, with different orders in the queue. No meal is eaten and nobody sits at a table; the plate afterwards is not shown.
- `dishwasherabsolve-force` runs two real washes: one in trouble, one without trouble. That a broken off wash does not count is checked by the rule only (`DishwasherabsolveCheck run`): a wash that somebody breaks off could not be caught in a run. The Sim gets each plate only when he has no order left: EA puts away what a Sim holds when the order before ends, so in the run of 12-23 he washed nothing. It needs an awake child or teen in the played household; without one the setup makes a test child, and undo takes it away. EA also takes trouble points by the clock (10 a day); the test takes that share off before it judges: in the run of 12-24 (`r36-big01`, switch off) the clock alone had taken 5.8 points and the test read them as credit for the wash. The food synthesizer is not shown.
