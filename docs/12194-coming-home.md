# 12194. A house nobody looks at, and coming home (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ComingHome.cs`, checks in `ComingHomeChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What wakes a lot.** `Lot.Simulate` handles the broadcasters only while the lot is shown, holds the selected Sim or is a community lot. `mLastTime` is kept over the pause, so only homes are concerned, and only once they have been awake since the load.

**Not measured yet.** No time per search is known for this case, so nothing is claimed about the gain of `broadcastcatchup`. Its repro prints the number of searches and the ms for the first 500 ticks, off and on, with ten dirty plates and 8 missed hours. If that shows less than 1 ms saved, the switch goes to default off.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `broadcastcatchup` | on | 113700 / 113701 / 113702 | a lot that wakes looks for Sims once per dirty plate, not once per missed minute |
| `sitterhalfhour` | on | 113703 / 113704 / 113705 | the sitter leaves after a parent has been at home for EA's shipped half hour |
| `sitternochild` | on | 113706 / 113707 / 113708 | a sitter in an empty house leaves when the small children are out with their family |
| `fridgekeepplayed` | off | 113709 / 113710 / 113711 | the 3:00 cleaning leaves the fridges of families the player has played alone |

113712-113719 are spare.

## broadcastcatchup

- Cause: a lot that is not shown stands still, and on waking EA hands the whole gap to each reaction broadcaster (dirty dishes, spoiled food, music, smells). It takes one minute off per tick and searches for Sims each time, so 8 hours are about 480 searches in 480 ticks in a row for each of them, instead of one per game minute.
- When: The player follows the family to work or town for 8 hours and then comes home, or moves the camera to another house he has looked at before. After a load the first waking is free of it.
- Fix: the lot's own step is followed by one pass, only when more than 2 minutes were handed over: each broadcaster keeps the part of a minute it had, plus one round for each group of Sims its search has found but not asked yet (EA asks up to 10 per round by default, and those rounds do not search again). So everybody who is there at waking is asked as quickly as before, and after that the search is back at once per minute. The lifetime of the broadcaster still gets the full time, so one with an end still ends. EA's repeat time already held back second reactions during the row of searches. One small difference: a Sim who walks into the smell in the first seconds after waking is noticed within a minute, as at any other time, not at once.
- Together with `lotpasslite` / `lotfar` (`LotIdlePass.cs`, docs/2975, #2237; 2027-01-02): that fix lets a lot with no alarm due wait and hands the time over on a later pass. When the waking pass was the one that waited (about 1 of 2, by the count of passes), `broadcastcatchup` saw the missed hours in a pass where EA had not got them yet, and EA got them in a pass that looked short, so nothing was cut. Now a pass of more than 2 minutes takes that permission to wait away (`ChmWakeNow` sets `sLpCur` to null, found by name once at load) before the lot's own step runs. The missed time reaches EA at once, as in the shipped game, and is cut in the same call. Normal passes are far below 2 minutes and wait as before. Without `LotIdlePass.cs` in the build the field is not there and nothing happens.

## sitterhalfhour

- Cause: the look every 3 minutes ends the job as soon as one teen or adult of the family is on the lot. The shipped value for this, `kParentsHomeWaitTime` = 0.5 ("Time after which babysitter should leave if a parent is home (hours)"), is read by no code.
- When: A parent or the teen drops in for a few minutes and leaves again: the sitter is gone and the toddler is alone.
- Fix: the first look that finds a parent is remembered, and the job ends at the first look after `kParentsHomeWaitTime` (read from the tuning) with a parent there at every look. When no parent is there at a look, the count starts again. A house without a family ends the job at once, as before. The butler uses the same class but only changes his task there; he keeps EA's behaviour. After a load the half hour starts again.

## sitternochild

- Cause: EA's test whether the job is over asks only whether the family has a child, not where it is.
- When: A parent comes back for the toddler and takes it along within the first half hour, or one parent takes it from the garden: the sitter waits in the empty house until somebody returns.
- Fix: when EA's test says "go on", no teen or adult is at home, and every child of the family is a baby or toddler who is on one and the same other lot with a teen or older of the family, the sitter leaves by EA's own step for a family without children. A child of school age can come home alone, so with one in the family the sitter waits as before. The same goes for a child that is on its way or at day care.

## fridgekeepplayed

- Cause: at 3:00 EA empties the fridge of each family that is not the active one, and makes no difference for families the player has played.
- When: A player who rotates families comes back after one night: all food and ingredients are gone.
- Fix: default off, because it is a choice. The list of played families is the one the save cleanup already keeps. For those families the fridge is left out of the cleaning; the rest of the cleaning, and all other families, stay as they are. It covers EA's method, simler90's version of it and our cleaning in small steps (`easpreadlots`, on by default). Without ts3native's store the list only knows the families played since the game was started. Food in such a fridge still spoils by EA's rules.

## Overlap

- `broadcastcatchup`: no other fix of ours removes the row of searches. `bcastorder` (docs/3208) makes one search cheaper, `autoffbcast` moves it to another thread, and `broadcast` / `unseenbroadcast` skip pulses only far from the player, while a lot that wakes is in view. `fix/simbroadcastreset1222`, `fix/dishbcastend` and `fix/bcastdispose` are about broadcasters that are left over. No method in common. `farobj` (`FoLotHook`) and, through it, `lotpasslite` / `lotfar` (#2237) sit inside it on `Lot.UpdateReactions`; see the fix above. Keep the name `sLpCur` in `LotIdlePass.cs`, or change it in both files.
- `sitterhalfhour`, `sitternochild`: `fix/babysitpets` changes `ParentsAreHome` (a pet is no parent), which both ask; `fix/sitterwrap` changes the time to leave while the parents are still at home. Merge in any order.
- `fridgekeepplayed`: `campfridge` (docs/10700, `fix/camptrip1222`) keeps the active family's fridge at a base camp and changes the same line of `EaSpread.cs`. A merge keeps both tests: `!CtrKeepFridge(h) && !ChmKeepFridge(h)`. The two never mean the same family.
- simler90's core mod: his `CleanUpLotsAndInventories` empties the same fridges with the same test, and his `CheckForChild` still asks `ServiceTerminated`, so both fixes work with his bodies. His `Babysitter` classes leave the other methods used here as they are. No row for `Lot.UpdateReactions` or `ReactionBroadcaster`.

## Looked at and left alone

- **Small pets age and starve only while their home is shown** (`MinorPet.DeathUpdate`): the check runs every 24 hours and is lost when the home is not the shown lot at that moment. EA's code asks for it explicitly, and a fix would let pets die that live on today. Open question, nothing changed.
- **No burglar for a house that was empty before 21:00** (`Burglar.CheckForBurglarSpawn`): the roll is made only when a Sim falls asleep or leaves the lot. A roll at 21:00 would mean more burglaries. Open question, nothing changed.
- **The stink of a litter pile after a load** was reported as lost. It is not: `ScriptCore.VisualEffect` saves whether an effect was running (`PersistPreSave`) and starts it again after the load (`PersistPostLoad`), and an alarm that has not rung yet is saved too. Not a bug.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`broadcastcatchup-held-force` (2027-01-02, not yet run): the waking pass while `lotpasslite` holds it back, 8 missed hours and 59 normal passes. The fix is on in both arms; arm old takes its look at `lotpasslite` away. Old `verdict: BROKEN` (480 minutes held, more than 300 left to make up), new `verdict: FIXED` (none held, a few left). It needs a build that also holds `LotIdlePass.cs`; otherwise it answers `verdict: NOTHERE`.

First run in game (2026-12-23): `sitterhalfhour-force` read BROKEN with the switch off and then stopped with "left after 29 minutes". That was the test: the sitter's own look every 3 minutes ran between setup and trigger, so the half hour had begun before the test counted its 29 minutes. The sitter is now made in the trigger. `sitternochild-force` looked where the parent and the toddler are in the same call that moved them, and could put them on the street; it now takes a place on the lot itself and looks in the trigger. Neither has a result with the switch on yet.
