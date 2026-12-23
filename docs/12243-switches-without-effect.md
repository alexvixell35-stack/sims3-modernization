# 12243. Switches that did nothing when they were turned on

2026-12-23, branch `fix/deadswitches1223`. Read in the source and checked offline; NOT RUN in game. No default changes.

## 1. Hooks chosen before the tuning is loaded

`Fixes.Apply()` runs in `Instantiator`'s static constructor. EA's tuning loader fills the `[Tunable]` fields later, so a switch
tested there always reads its C# default. Of all bool tunings (about 1550) four chose their hooks that way:

| Switch | What happened with True in the package | Now |
|---|---|---|
| `kSwapInvokeDiag` | the hook on `MonoMethod.Invoke` never went in; only the line at the script error was written | installed from `Fixes.ApplyTuned` (app startup). The diag kit's own request still installs it in `Apply` |
| `kCloudedStableIds` | half on: descriptions of urns were held, but the three lookups that find them again (`SimDescription.Find`, the homeless list, the genealogy purge) were missing | not usable yet; the runtime part (`CiOn`) stays off while the three hooks are not in. `kCloudedBornUrns` needs it, so it stays off too |
| `kCloudedMapTags` | half on: tags could be clouded without the hooks that serve them | not usable yet; the runtime part (`MtOn`) stays off while its hooks are not in |
| `kCloudedRabbitHoleHousehold` | nothing: it keeps household job lots in when its readers are missing | text only |

The clouded three are not wired on purpose: docs/370 lists them as built and never run. A test package built with `--on` for
`kCloudedStableIds` or `kCloudedMapTags` now does nothing for them instead of half.

Open for `kSwapInvokeDiag`: `Patch` refuses a method that is already compiled. Whether something calls `MonoMethod.Invoke`
before app startup is unknown. The startup log answers it: `tuned: kSwapInvokeDiag on: MonoMethod.Invoke patched` or `MISSING`.

## 2. OFF switches without a line in the tuning XML

17 switches had a field and no line in the package's XML, so there was no value to flip and `build-fixes.ts --on` refused them.
Each has a line now with its present default, False: `kLevelPin`, `kLevelPinHousehold`, `kPetStartleSkip`, `kPetArrivePoint`,
`kStrayLeave`, `kLwishLog`, `kBalloonDepth`, `kCarTrip`, `kCarTripLog`, `kRhImportCacheVerify`, `kTaxiWarm`,
`kShoreMemoVerify`, `kServiceWarm`, `kServiceChurnLog`, `kFireGreet`, `kInUseSweepLog`, `kResetCleanupLog`.

16 number tunings have no line either. They keep their code default and are not changed here.

## 3. Household switches that are ignored

Since docs/1024 the main switch of many fixes covers every Sim. Their household switch is still in the package, is ON, and
setting it to False does not spare the household. No behaviour changed; the text of each switch now says so.

- The main switch decides for every Sim: `kCelebImpressHousehold`, `kSibStaleHh`, `kHorseJumpLoopHh`, `kStandWaitFixHousehold`,
  `kStandWaitLockedHousehold`, `kViewLenientHousehold`, `kUnstuckHousehold`, `kStairAdjHh`, `kStairObjPassHh`,
  `kLadderKeepHousehold`, `kSpiralKeepHousehold`, `kStairChainHousehold`, `kStairFlowHousehold`, `kLaneWaitSpotHousehold`,
  `kFridgeShareHh`, `kRhShareHousehold`, `kShareLanesHousehold`, `kLadderShareHousehold`, `kSpiralShareHousehold`,
  `kSeatClashHh`, `kPenWaitHh`, `kTendClipHh`, `kAutographFanHousehold`, `kServingShareHousehold`.
- Household and selected Sims always keep EA's code (save data): `kFertilityBuffHh`, `kCelebWaitReactHousehold`.

The list comes from a text scan and from reading each scope test, not from a full data-flow check. Household switches that
are OFF by default were not marked; several of them are ignored in the same way.

## 4. Check

`tools/tuned-gate-check.ts` (runs in CI with `--self-check`) now fails on a bool tuning without an XML line, besides hooks
chosen before the tuning is loaded. The three clouded switches stay on its list of known cases, with the reason.
