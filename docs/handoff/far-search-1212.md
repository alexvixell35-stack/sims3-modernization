# Far-Sim must-fixes 2 and 5: opportunity search and occults (2026-12-12)

Branch `bugfix/far-search-1212` from `merge/integration-1212d` @e8593fa72. Compiled, selftested, not run in the game, not registered.

- **M2** `FarSimSearch.cs` / `FarSimSearchCore.cs`, switch `farsimsearch` (off). Hook on the 5-argument
  `SocialComponent.FindSimsOfRelationshipType`. Away Sims come from `FqSource`; the unload stub adds its own source to `sFqSources`
  (interface: `Place` gives a spot that needs no page-in, `MakeLive` builds there).
  A Sim named by an accepted household opportunity does not go far (`FqOppTie` in `FsExcl`'s tie rule, same switch).
- **M5** `FarSimWho.cs` / `FarSimWhoCore.cs`, switch `farsimoccult` (off = occults refused), counters 9266-9288, inside `Ft4AgeOk`.
- **No page-in inside the search** (`FarSimSearchCore.Place`): own spot when its lot is in; else an off-screen footpath near the home
  (`VfwRoadSpot`, EA's query), kept there (no safe-spot move). EA's answer stays, counted at [9289], when there is no footpath, the footpath
  is on a lot that is out, a placeholder stands on a lot that is out, or the home is out as a vehicle proxy: `CbProxyHome` pages that
  home in at every `Instantiate`, wherever the Sim stands [verified, code]. [9290] counts a lot paged in during the build, must be 0.
- At most 8 places are asked per search (`kPlaceTries`).

## Checks
`tools/selftest/farsimsearch/run.ts`: 187 cases plus source lines. Mutants: search core 31 of 31 killed, who core 6 of 6 killed.
`householdexempt`: 6 new rows, ok, 87 of 87 mutations killed. Queue `far-search-1212` (draft, placeholder pins for 1212d): dry-run with
`--no-preflight` plans both jobs. Repros `farsim-search-off`, `farsim-search`, `farsim-search-clouded` with regexCases.

## To do
1. `node tools/selftest-all.ts --changed --max-hours 1`: not run. It refused because two checks had no class; `farsimsearch` and the base
   branch's `recloudtrigger` are now listed PURE. Expect the unregistered 1212d pins of the draft queue to be reported until the repin.
2. Fold into integration-1212d, register, repin the queue (version regex too), run it. Build `ts3agent` (new switch names; not compiled here).
3. docs/51 section for the inferences below: no ledger number reserved yet.

## Pre-mortem and open
- [inferred] `World.FindPlaceOnRoadOffScreen` draws no script random number; if it does, the sequence also changes after a refused footpath.
- [inferred] Every caller of EA's search tolerates a Sim built during it.
- Clouded homes with a vehicle proxy may be common: then [9289] is high and the search gains little there.
- Search types not handled: VacationLocal, SimOnSpecificLot, FamilyMemberOfSource, BoyfriendOfSource.
- The FS-7 park (`farsimt3`, body kept) still takes occults. The stub ignores `FqOppTie` and still removes an opportunity's target.
