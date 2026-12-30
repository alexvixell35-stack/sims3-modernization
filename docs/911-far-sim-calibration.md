# 911. Far-Sim model calibration from the FS-4 shadow data (2026-12-04)

Static analysis of the FS-4 shadow runs of 2026-11-29 (issue #795) plus EA decompile; model and shadow changes built
and selftested, **not run in game**. Branch `feature/farsim-calib-1204`. Rerun queue `farsim-calib-1204` (§5).
Read first: docs/345 (machine), docs/354 (shadow build), docs/341 §1.7 (LOD), docs/347 §2 (EA visits).

## 0. Verdict

- **Half of the reported disagreement is measurement, not model.** EA's far Sims never report `IsSleeping` (0 of
  15680 hour samples): their motives run on the auto-satisfy curve, so they are at home awake at night. Counting the
  model's `FarSleep` against EA "home" as agreement lifts the hour agreement from **20 / 16 / 25 %** (BP / IP / SV) to
  **53 / 44 / 65 %** with no model change.
- **The top model error is time out of the house.** After that fix, 75-80 % of the remaining disagreement is EA
  having the Sim out (venue or street) while the model has it at home. The model keeps far Sims home 82-83 % of the
  time; EA keeps them home 42-62 %. v1 gives a jobless Sim at most one 1-3 h venue trip a day at 40 %.
- **Need tails are EA's camera, not the model.** Bladder, Hunger and Energy reach 149-160 off at the maximum while Fun,
  Hygiene and Social stay at 0: EA runs a far Sim at high LOD whenever it is outside and on screen, decays its needs
  for real, and draws a new curve phase when it drops back. A hidden far Sim never has that.
- **Changed (model v2):** venue trips (up to 2 a day, 2-6 h, 75 %), the visit weight (EA's VisitLot candidate rule),
  and four shadow measurement fixes (§2). **Not changed:** night outings, the go-far anchor, IP drift, coverage
  (`noHome`, `timedBuff`), the near table (§4).
- Expected after the rerun (§5): hour agreement BP 50-60 %, IP 45-58 %, SV 60-68 %; distance between the model's and
  EA's state shares 34 / 45 / 24 points down to about 19 / 26 / 7.

## 1. Data

| Run (2026-11-29) | Build | Length | Hour samples | Near samples |
|---|---|---|---|---|
| `farsim-shadow-1129-local` BP / IP / SV | master 6ca0b4ec, ts3native 0.36.308-m395, model v1 | 10 min normal | 56 / 89 / 23 | 22 / 13 / 10 |
| long BP (`farsim-shadow-long`, local repro) | same | ultra, 20887-31187 sim min (7.2 d) | 3942 | 732 |
| long IP | same | 21836-32591 (7.5 d) | 5115 | 577 |
| long SV | same | 20769-35350 (10.1 d) | 6623 | 1052 |
| visits try BP (12 townies set to liking 100) | same | 5.9 d | 3741 | 721 |

All numbers below are from the three long runs (`summary end` lines of each `ts3native.log`, kept locally); the
10-minute runs agree but are too small (n 23-89). Harness seed 12345; the model's own world seed is drawn per session
from the clock (`FsStart`), so no rerun repeats a trace: compare tables, not Sims.

Hour table, model state (rows) against EA activity (columns), BP:

| model \ EA | home | sleep | transit | work | venue | visit |
|---|---|---|---|---|---|---|
| FarHome | 530 | 0 | 385 | 21 | 510 | 4 |
| FarSleep | 1249 | 0 | 257 | 3 | 256 | 3 |
| FarTransit | 84 | 0 | 70 | 4 | 60 | 3 |
| FarWork | 12 | 0 | 37 | 180 | 57 | 0 |
| FarSchool | 16 | 0 | 7 | 0 | 12 | 0 |
| FarVenue | 84 | 0 | 48 | 6 | 44 | 0 |

IP and SV have the same shape (EA sleep 0 everywhere; IP `FarHome` x venue 1126, SV `FarSleep` x home 2590).

Shares of the hour samples (home includes sleep):

| | model home | EA home | EA transit | EA venue | EA work | distance (half the sum of share gaps) |
|---|---|---|---|---|---|---|
| BP | 81.6 % | 50.1 % | 20.4 % | 23.8 % | 5.4 % | 34.2 |
| IP | 82.4 % | 42.0 % | 18.5 % | 35.1 % | 4.0 % | 44.7 |
| SV | 83.2 % | 61.9 % | 10.4 % | 20.8 % | 6.9 % | 23.6 |

EA by time of day, using the model rows as the clock (`FarHome` rows = awake and free, `FarSleep` rows = night):

| | day: EA home / transit / venue | night: EA home / transit / venue |
|---|---|---|
| BP | 36.6 / 26.6 / 35.2 % (n 1450) | 70.6 / 14.5 / 14.5 % (n 1768) |
| IP | 24.1 / 22.4 / 53.1 % (n 2119) | 67.7 / 13.6 / 18.2 % (n 2097) |
| SV | 48.3 / 18.2 / 32.4 % (n 2438) | 84.2 / 3.8 / 11.8 % (n 3075) |

## 2. Measurement errors (shadow, not model)

### 2.1 Sleep is not observable on a far EA Sim [verified decompile; fixed]

`Motive.Update`: when `!sim.Autonomy.IsRunningHighLODSimulation` (or more than 1 h passed) the value is
`AutoSatisfyMotive`, i.e. `Tuning.AutoSatisfyCurve.Fx(MotiveTimeDelta + hour)`, with no decay [verified]. `IsSleeping`
reads `mIsSleeping`, set by `Sim.SetIsSleeping` from a sleep interaction [verified]; a Sim whose Energy follows the
curve does not pick one [inferred]. EA sleep is 0 in all 15680 hour and 2361 near samples [measured]. `FarSleep` stays a model state (go-live at night), but for the
comparison home and sleep are one class.

- Change: `FarSimModel.Confusion.Add`, agreement when `EaSleep` and `EaHome` are mapped to one class on both sides.
  The matrix rows are unchanged.
- Effect on the 11-29 data: hour 20.9 -> 52.6 % (BP), 16.5 -> 44.3 % (IP), 25.7 -> 64.8 % (SV); near 15.2 -> 22.7,
  11.6 -> 21.8, 20.2 -> 32.5 %.

### 2.2 A route inside a lot was counted as transit [code; fixed]

`FsEaClass` returned `EaTransit` for `s.IsRouting` before looking at the lot, so a Sim walking to its own fridge was "in
transit". Night samples show it: 14.5 % (BP) and 13.6 % (IP) of the `FarSleep` rows are EA transit, at an hour when
almost nobody commutes. Now transit = no lot or the world lot; a route on a lot counts as that lot. Upper bound of the
effect: +16.3 / +14.8 / +8.5 points of hour agreement if every home-row transit sample was on the home lot; the rerun
measures the real share.

### 2.3 Place of a transit block [code; fixed]

The model's `FarTransit` place is the destination lot, so its place error is the remaining distance by construction.
`FsCompare` no longer takes a place sample for `FarTransit` (state samples stay). 221 / 288 / 256 hour samples.

### 2.4 Need tails are EA's level of detail [verified decompile + log pattern; fixed]

docs/341 §1.7: a Sim outside and on screen runs at high LOD, wherever it is. At high LOD `Motive.Update` sets
`AutoUpdated = false` and decays the motive for real; back at low LOD, `AutoSatisfyMotive` first draws a **new**
`MotiveTimeDelta` (random +-1 h) and only then follows the curve. The snapshot keeps the phase of go-far. Pattern in the
logs: Fun, Hygiene and Social (flat or slow curves, little decay) have meanabs 0-1; Bladder, Hunger and Energy have
meanabs 11-28 with buckets spread from le2 to over40 and max 149-160 (the curve span).

- Change: `FsCompare` skips the error row of a motive whose EA value is off the curve (`!AutoUpdated`) or on another
  phase than the snapshot; the count is printed as `lodSkipped` at the end of the `needs` line. `goLiveBelow40` /
  `eaBelow40` still use every motive (they matched within 1 in every world).
- The live model owns the phase (docs/345 §6.1) and hides the Sim, so this EA effect does not exist there.

### 2.5 Not changed, but read the tables with them

- **Near table = selection.** A far Sim gets near in the shadow because EA walked it near (near EA mix: transit
  49-54 %, home 15-33 %). A live far Sim is not moved by EA, so this table measures EA's movement, not the model.
  Use the hour table for calibration.
- **`eaArrivals` counts every NPC** on the household lot (service, role, tie, situation Sims), so it is not the
  number to put next to `proposed`. 11 / 8 / 25 arrivals in 7.2 / 7.5 / 10.1 days.
- **Exclusion counts are transitions**, cumulative over passes (BP `noHome` 1179 with 101 Sims). At the end 75 / 77 /
  79 % of the records were `Excluded`. Coverage, not accuracy: excluded Sims never enter the error tables.
- **Per-sample agreement has a ceiling.** EA's autonomy and the seeded plan are independent draws, so within one time
  slot the expected agreement is the sum over classes of model share x EA share; a model that always says "home" wins
  that score whenever home is EA's most common class. The calibration target is therefore the share table (§1), and
  agreement is reported beside it.

## 3. Model errors and changes (model v2)

### 3.1 Too little time out of the house [fixed: `FarSimModel.BuildPlan`, venue part]

After §2.1, EA out while the model has the Sim at home or asleep is 1432 of 1869 disagreements on BP (77 %), 2271 of
2849 on IP (80 %), 1746 of 2329 on SV (75 %). By day (table in §1) EA has the free Sim out 52-76 % of the time; v1 gives
a jobless Sim one try at the start of its free block: 40 % x 60-180 min, about 50 min a day.

EA side: community-lot visits come from the meta-autonomy `VisitLot` pass (docs/347 §2.2-§2.3): a per-venue, per-hour
desired-Sims curve times intensity, no distance or travel-time term. There is no
closed-form daily rate in the script DLLs (the curves are in the MetaAutonomy tuning resource), so the rate is fitted
to the shadow shares; the venue choice stays uniform over the open community lots, which matches "no distance term".

| | v1 | v2 |
|---|---|---|
| tries per free block | 1, at its start | up to 2, each after a seeded 0-120 min at home (new slot 7 `venueGap`) |
| a "stay home" draw | the block stays home | the Sim stays home 2 h, then the next try |
| `VenueGoPct` | 40 | 75 |
| stay | 60-180 min | 120-360 min |
| trips a day | 2 (1 on a shift day), but one per free block | same cap, now reachable in one block |
| draw keys | slot 2-4, block index in bits 8-15 | slot 2-4 and 7, block bits 8-15, try bits 16-23 |
| `kModelVersion` | 1 | 2 (new slot; old `S` / `D` / `E` sidecar lines are dropped, docs/343 §4) |

Selftest (tools/selftest/farsim, recorded inputs): 243 min a day at a venue over 4000 plan days, 1256 days with two
trips, plans stay within 12 blocks, D2-D5 (same seed, shuffle, budgets, lazy = stepped, catch-up) unchanged and PASS.
Estimated in game (shares of §1 with the model's free time split 45 % home / 38 % venue / 17 % transit): model home
share 66 / 64 / 66 % (EA 50 / 42 / 62), share distance 34 -> 19 (BP), 45 -> 26 (IP), 24 -> 7 (SV). Hour agreement
moves little by itself (independent timing, §2.5): BP 52.6 -> 51.8, IP 44.3 -> 48.8, SV 64.8 -> 60.7 %.
Same-lot share of the place table falls a few points (fewer model-home x EA-home pairs): BP about 50 %, IP 41 %, SV 60 %.

Risk: more venue blocks mean more shared venue blocks between far Sims who know each other, and each shared block draws
-1..+2 of drift. Rough estimate: model drift on BP 31 -> 40-100 against EA 28. If the rerun shows model drift above
2 x EA on BP or SV, the owner picks one of §4 item 3.

### 3.2 Visit weight [fixed: `FarSimShadow.FsSnapTake`]

v1: `VisitPm = 2 x best liking` toward the household, 0 for liking 0. EA (docs/347 §2.3-§2.5, verified): liking is not
in the score; any Sim who knows the lot may come, a liking below 0 toward a member vetoes, the household lot takes at
most one autonomous visit start per 24 h, and a visitor at most one per 3 days. v2: candidate = has a relationship with
a member and none below 0; `VisitPm = 1000 / max(3, Sims who know the household)`, an equal share of the one daily
slot. Shortcut in the code: the 3 neighbour households (who know the lot without a relationship) are not added.

Calibration is still not possible on these saves: 83-141 candidate far hours (3.5-5.9 record-days) give an expected
0-2 proposals. A save with far friends, or the `pick_sims` filter from the visits try (home lot past `R_far`), is needed.

## 4. Left for the owner

1. **Night outings.** EA has far Sims out 16-32 % of the night (venue 12-18 %); the model sleeps everyone from
   `W - 8 h - j`. Options: a later bed time on non-work days, or letting the second venue try end after bed time.
2. **Go-far anchor.** At go-far the snapshot knows where EA's Sim is (venue, work, home), but `F(t)` starts from the
   seeded plan. Starting the episode with the current place (a stay of the seeded length, then home) would make the
   first hours of each far stretch agree (about 5 hour samples per stretch). It needs a sidecar field (docs/343), so it
   is a format change.
3. **Drift.** IP: model 18 against EA 1 over 1730 pair-days (BP 31 / 28, SV 24 / 28). Per pair-day EA drifts 0.012 /
   0.0006 / 0.009. With v2 venue time: count only work and school blocks as shared, or draw -1..+1 per venue block.
4. **Coverage.** `noHome` (homeless townies stay EA's by design, docs/324 §5.1) and the strict `timedBuff` rule
   (any buff with a timeout) exclude most NPCs; 75-79 % of records end `Excluded`.
5. **Rabbit-hole class.** EA school is 0 in every table and `FarWork` x EA venue is 47-72: a Sim in its own work or
   school rabbit hole outside the shift counts as venue. A class by rabbit-hole owner would separate them.
6. **A share table by hour of day** in the shadow (model and EA class per sim hour) would replace the row-as-clock
   proxy of §1.

## 5. Rerun

Queue `tools/harness/queues/farsim-calib-1204.json`: 3 jobs (BP, IP, SV), repro `farsim-shadow-long` (now in
`repros.json`: the 11-29 local long variant, ultra, 15 + 15 min around the far trip), harness seed 12345, the 11-29
native (0.36.308-m395) with this branch's ts3fixes in `game-copy/farcalib1204/`, so only ts3fixes differs from the
baseline. Dry run: `preflight: ok`, `queue farsim-calib-1204: 3 of 3 jobs (dry run, nothing touched)`.

| | hour agree | model home share (EA) | share distance | need meanabs B / H / E | visits |
|---|---|---|---|---|---|
| BP 11-29 | 20 % | 82 % (50) | 34 | 26 / 21 / 24 | 0 |
| BP expected | 50-60 % | 60-70 % | about 19 | <= 2, `lodSkipped` > 0 | 0-2 |
| IP 11-29 | 16 % | 82 % (42) | 45 | 28 / 28 / 16 | 0 |
| IP expected | 45-58 % | 60-70 % | about 26 | <= 2 | 0-2 |
| SV 11-29 | 25 % | 83 % (62) | 24 | 22 / 19 / 11 | 0 |
| SV expected | 60-68 % | 60-70 % | about 7 | <= 2 | 0-2 |

The household counters must stay 0 in every job, as in FS-4.

## 6. Files

- `mods/ts3fixes/src/FarSimModel.cs`: `kModelVersion` 2, slot `SlotVenueGap` 7, `Cfg.VenueGoPct` 75, `BuildPlan`
  venue loop, `Confusion.Add` home class.
- `mods/ts3fixes/src/FarSimShadow.cs`: `FsEaClass` (no `IsRouting`), `FsCompare` (no `FarTransit` place sample;
  `lodSkipped`), `FsSnapTake` (visit weight), needs line.
- `tools/selftest/farsim/FarSimTest.cs`: version-bump vectors use `kModelVersion + 1` (they hard-coded 2, now the
  current version); venue-share check; home-class agreement check.
- `tools/harness/repros.json`: `farsim-shadow-session` regexes accept any model version; new `farsim-shadow-long`.
- `docs/345`: venue row of §6.2 and slot 7 in §8.3.
