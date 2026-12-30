# pagein-hold-1231: the unbound hold no longer grows with the number of lots (release blocker)

Branch `bugfix/pagein-hold-1231` from b9175ca0db (contains `bugfix/pagein-starve-1231`, replaces it for the fold). Built and tested offline, NOT RUN in game, build not registered, not pushed.

## What the hold protects
- Before its replay, a page-in check waits while the lot is "unbound": an object of its own list has neither a started nor a queued script, above the mark's script-less count (`CloudedCore.CheckHoldUnbound`, `CbEnsureState`) [read in code].
- rc1219 C2 (docs/370, docs/51 §865): judged and replayed before the start-up, a born lot was short (SoilAutoPlant plant + seed, 18/26) and EA's world-start fixups ran on objects without scripts [count timing verified there; cause inferred].
- 60 is `kCheckMaxPasses`, the older check ceiling reused, not measured [no measurement found in code or docs].
- No real end condition found: "never gets a script" and "not started yet" look the same (no proxy, no pre-init proxy), so the ceiling stays.

## Change
- The hold's age is the number of `CbRunChecks` calls (one per `CbStep`, the simulate step the start-ups run on) since the check was made, not the check's own visits (`CloudedSlicedCore.HoldAge`, `CbCheck.Step`). Ceiling still 60.
- Frames, not elapsed time: start-up follows simulate steps, so a slow machine keeps the same slack. One lot alone: unchanged.
- Pre-start and re-cloud rows: still visits. 600 data-object ceiling (see "Data object that stays"), unknown origin, `CheckReady` (2 passes): unchanged. The save drain does not call this hold.
- The hold is before the replay, so "since the replay ended" does not apply.

## Expected times (inferred from visit counts, not measured)
- 1 lot: 60 steps + 1-2 visits, as before (2-3 s at 20-30 fps).
- 20 lots together, 1-2 visits a frame: offline model 90 to 130 calls (before about 1200), about 3-7 s at 20-30 fps; replay frames may cost more.

## Pre-mortem
- The host may need more than 60 steps to start the scripts of 20 lots: replay runs early, lot short. One lot today has the same 60 steps. Detection: `judge-late`, `ensure-late`, `rc=-21`; `CbEnsureLate` still runs EA's step late but does not replay again.
- A second data object or twin that appears after a check finished is not caught, is saved, shows as a round-trip difference [inferred]. With many lots this window is now larger (checks finish hundreds of steps sooner); with one lot it is as before.
- A parked or frozen check ages too; parked ones are already past the replay.

## Data object that stays (fixed 2026-12-31, NOT RUN in game)
- Was: `CbWbdLateKill` never destroys a data object on the active household's lot, so the check waited all 600 visits and finished `wbd-pending` [read in code].
- Now: `CbWbdStays` (CloudedBorn.cs, `CloudedSlicedCore.WbdStays`) finishes it on its first check after the replay; `CbFinish` logs `wbd-pending lot=` (only when the count differs). Nothing on the lot is destroyed by this. Same for a normal lot's data object that was there before the page-in (never late-killed).
- Review fix: an object noted in `sCbWbdOurs` is waited for (the world-wide sweep removes it, also on the household lot when lots page in together); the wait ends at the 600 ceiling at the latest. Built 2026-12-31: cloudedsliced, bornensure, cloudedcensus, householdexempt, hhaudit exit 0; package not registered, NOT RUN in game.
- Still waits: unknown scope (it can become known and then an NPC home's kill is allowed), unknown origin (surplus kill at 600), pre-start before world start (EA's StartupComplete destroys it), made by this page-in on a normal lot, dropped twins, objects already destroyed and still leaving.
- The world-wide `CbWbdSweep` is unchanged: it can still destroy a data object first seen between a page-in and its replay, on any lot. A sweep postponed by other unreplayed checks still runs; with no check left it waits for the next page-in or the save flush.

## Only a game run can prove
Times for 20 lots; that start-ups land within 60 steps (`cloudedborn: judge-late`, `ensure-held` / `ensure-late`, `rc=-21`); no second data object after a finish (`cloudedborn: wbd-late`, `wbd-sweep`, `wbd-pending`, round-trip rows `diff extra WorldBuilderDataObject`).

## Tests (offline)
All pass: cloudedsliced 25/25 mutants (wiring assert for WbdKillDue fails for both reversions), bornensure 42/42, cloudedcensus, cloudedlotjournal, cloudinggates 183/183 core + 29/29 shape. Data-object-that-stays fix: cloudedsliced, bornensure, cloudedcensus, cloudedlotjournal, hhaudit, householdexempt (2 sites added to sites.json), cloudinggates exit 0; cloudedsliced fails with either the core or the wiring reverted. Package built, sha256 e31152e512beb54b..., not registered. docs/51 entry not added (no number reserved).
