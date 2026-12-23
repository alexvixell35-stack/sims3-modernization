# 10301. Drinks and seats, part 2 (2026-12-22)

Status: built from code, NOT RUN in game. Stacked on docs/10300. Source `mods/ts3fixes/src/DrinkSeats.cs`, checks in `DrinkSeatsChecks.cs`. A
swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `glassrows` | on | 90020 / 90021 / 90022 | a Sim keeps his seat, or looks for one, to drink a glass from the Into the Future bar or a juice keg |
| `carryseat` (docs/10300) | on | 90000 / 90001 / 90002 | also at the movie screen: with no seat free he goes to the cone before it, as for TV |
| `tvsip` (docs/10300) | on | 90006 / 90007 / 90008 | also at the Store's movie screen (`MovieScreen.WatchMovie`) |

90023-90029 are spare.

## glassrows

- Cause: the tuning of `FutureBarGlass.DrinkHeldGlass` and `JuiceKeg.Glass.DrinkHeldGlass` has no posture rows.
  `InteractionQueue.ProcessOneInteraction` then asks the posture for its way to standing up.
- When: a Sim sits at the future bar, orders and gets off the stool to drink. A Sim who takes a glass from a keg at home stands with it next to
  a free sofa.
- Do the animations fit: yes. Both glasses run EA's `EatHeldFood` with the state `Loop Drink Glass`, the same as the base game's juice, which
  EA lets a Sim drink in a seat (Sitting 1, Standing 0.3). `EatHeldFood` sets the pose for chair, sofa and bar stool.
- Fix: after `PushDrinkAsContinuation` of the two glasses the queued drink, and only that one, gets the rows of `EatHeldFood` on `Bar+Glass`
  from the loaded tuning. One who sits keeps his seat. For one who stands the best seat near him is looked for with EA's scoring, once, when the
  drink is about to start: the same room and at most 10 m away (EA's `Bar.MakeDrink.kMaxDistanceToMoveAwayWhenFinished`, as in `drinksit`).
  With no seat there, at a party, or with an order waiting behind the drink he drinks on his feet, as EA has it. Without that limit EA's search
  weighs every seat of the lot: in r22-sv2b he got up from beside the free test sofa and was in the elevator 22 s later. A SimBot's Servo Juice is
  another interaction and stays as it is.

## Bar stools: who sits, who keeps the stool

- One drink ordered at a professional bar: `BarProfessional.RouteToBar` picks the nearest of the stools and the bar itself, stools with a
  bonus, and sends the Sim to the stool with EA's `Sit`. He orders there. `PushDrinkAsContinuation` puts the glass posture under the sitting
  one, the drink rows have a Sitting row, so **he keeps the stool while he drinks**. Nothing to fix.
- A round (more than one drink): EA prefers standing. After the drinks are handed out everybody stands; `drinksit` then seats them,
  the group together where the seats allow it (docs/10300).
- A friend somebody orders for (`WaitForOrderedDrink`): no posture rows, he gets up and comes over. That is EA's scene. Afterwards `drinksit`
  gives him a seat again.
- A drink carried to a Sim (`Hand Over Drink`): the receiving side of a social has no Sitting row, so he gets up to take it. Afterwards
  `drinksit`.
- Base game bar, juice pourer of a show venue: `Bar.Glass` has rows; he sits down by EA's rules. The venue's server leaves a Sim on a stool
  or dining chair where he is.
- Drinks made by the Sim himself, and glasses from a tray: standing first, then `drinksit`.

## A parent with a child in the arms

There is no seated pose for it, so nothing was built. The CarryToddler machine has no seat actor and no isSitting parameter; CarryGeneric, used
for glasses and plates, has both. The rocking chair is EA's only seated place with a child, with its own machine. EA's rules would allow a
seat (`Sit` has a CarryingChild row, WatchTV's Sitting row has MayCarryChild), but how the arms of the walking pose look in a sofa is not known.
The same goes for a stuffed animal and small pets: StuffedAnimalCarry has no seat parameter either. A holo pet is sent away by `Sit`.

## Which orders hide a better seat behind a "holding something" row

`tools/static/posture-rows.py` over all 1,067 shipped interactions with posture rows:

| Interaction | Holding rows | Seated rows | Standing | Verdict |
|---|---|---|---|---|
| WatchTV, WatchTVAutonomously (all six TVs) | CarryingObject 0, CarryingChild 0 | Sitting 1, Relaxing 1.5 | 0.5 | fixed by `carryseat` |
| Store: WatchMovie, WatchMovieAutonomously | the same | Sitting 1, Relaxing 1.5 | 0.5 | fixed by `carryseat`, the same rule |
| SeatedSocialInteractionA | the same | Sitting 1 (CanGroupChat), InHotTub 1 | 1 | nothing lost: standing is worth as much |
| SeatedChat | CarryingObject 0 | Sitting 1 | none | nothing in the code starts it |
| FirePit.LightFirePit | CarryingChild 0 | Sitting 1 (already at this fire) | 0 | needs a child in the arms, see above |
| Stand | all | Sitting 1 | 0 | the way to stand up; not a choice of seat |

So one rule covers the fault: `carryseat` acts on any order with a Sitting row with a view that is worth more than Standing. There is no list of
interactions in the code.

The other things asked about do not have it:

- Book, newspaper, tablet, plate, snack, coffee cup: no posture of their own; the Sim counts as standing and all rows are compared.
- Phone: no "holding" posture. Browsing, streaming and studying on a smart phone have a Sitting row for a Sim who sits already
  (PreferIfCurrentPosture), calls stand. Guitar and bass: no "holding" posture and no seated rows.
- Baby bottle: given to the child in the arms or in the crib; no choice of seat.
- Umbrella, cane, backpack, jetpack, hoverboard: EA compares all rows each time (own `GetTransition`).
- Radio, fireplace, watching darts, chess, dominoes, arcade, a performer: no seated rows. Playing chess and dominoes: the seat is a must, and
  the glass is put away for it, because there is no CarryingObject row. EA design.
- Home movie (`WatchHomeMovie`): Sitting only, no CarryingObject row. The Sim sits down and puts the glass away.

## Overlap

simler90's core mod does not replace the methods hooked here. It lets Sims who order use the counters next to the bar too
(`BarInteraction.Run`, useExtendedBar); `drinksit` keeps only the bar's own two stools free.

## Repros

- `glassrows-force`, queue `force-glassrows-1222`: on the sofa he gets a glass of the future bar: he keeps the seat. Standing he gets one from a
  keg: he sits down. Needs Into the Future and University Life.
- `drinkstools-force` (switch `drinksit`), queue `force-drinkstools-1222`: a bar with two stools, a TV and a sofa are set up on free ground of a
  community lot. The Sim tastes his drink next to the sofa; he must take a stool 7 m away. Then a Sim on a stool gets a new glass with EA's push
  to drink it, as at the end of an order, and must still be on the stool (the same in both arms).

The repros hold the camera on the Sim and write PICTURE lines (docs/10300).

The first run (r22-c1, 2026-12-22, Bridgeport test save) gave: `glassrows` off: stands with both glasses, would 2, errors 0: BROKEN; the on arm did
not start, because a talk took the Sim off her seat. `drinkstools`: no verdict, a fault of `drinksit` (corrected in docs/10300) and a glass that ran dry
during the test. The steps now run at normal speed with full needs, no work and a quiet family.

Second run (r22-d1): `drinkstools` off: she stands, and a Sim on a stool keeps it with a new glass (seen in the pictures too), but `drinksit` had
not asked for a seat (would 0), so no verdict. The step now makes sure that the whole set lies on the community lot, and prints why `drinksit` kept
her standing. `glassrows` off: stands with both glasses; then the step waited for a glass that was already empty. Corrected. Both on arms have not
run yet.

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Not in a repro: a whole order with a bartender, the movie screen, a professional
bar with counters.

Third run (r22-sv2b-0100, 2026-12-23, an older commit): `glassrows` off BROKEN; on: he keeps the seat with the glass of the future bar; with the keg's
glass the fix did act (fixed 2, the walk to a seat began), but to a seat far away, so he was still under way at the end. Corrected as above.
`drinkstools` off BROKEN; on: he took the bar stool and drank there (STATE lines), then the test ordered him to sit on the stool he sat on, which EA
refuses. A fault of the step, not of `drinksit`; it now names the other stool. Neither corrected version has run yet.
