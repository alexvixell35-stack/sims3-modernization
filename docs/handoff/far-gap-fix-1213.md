# Far gap fix 1213 (G1 placeholder paged out, G2 save with no active household, G3 evicted household)

Branch `bugfix/far-gap-fix-1213` from dev `feature/far-sim-1212d` @bff4049bf. Findings: `docs/handoff/far-gap-hunt-1213.md`
(branch `docs/far-gap-hunt-1213`), section 1. Ledger: docs/51 §849. State: ts3fixes compiles against the EA 1.69 and the Steam
1.67 assemblies, self-tests green, game NOT RUN, no build registered in builds.json, not folded into any integration branch.

Both findings were checked again before any code (our source at bff4049bf, EA members as IL in EA 1.69) and both hold; see §849
for what is verified and what is inferred. No new switch: both fixes sit inside features that are off by default
(`farsimt4`, `unloaddesim`).

## G1: our EA placeholder pages out with its home
- `FarSimT4.cs` `Ft4UnloadLot`, called as the last question of `ClearArea` (`UnloadDesim.cs`): every record whose live placeholder
  stands on the lot becomes a clouding take (placeholder destroyed, `sUhNoPh` set, stored spot kept). A record of household,
  selected or unknown scope keeps the lot loaded instead (rule `UnloadDesimCore.PlaceholderOnUnload`). Log line
  `farsimt4: placeholder to take sim= lot=`, counter 5558.
- Belt `Ft4Orphans`: an exact-type `Sim.Placeholder` that no record of ours owns, that no `AgeUpNpcSituation` names, whose
  description has a Sim or a far record and is not household, selected or unknown scope, is destroyed (rule
  `UnloadDesimCore.PlaceholderOrphan`). Called at the end of both paths of `CbFinish` (`CloudedBorn.cs`, after every census and
  save-guard check of that page-in) and at the top of `UdReinstate` (once after a load). Log line
  `farsimt4: orphan placeholder destroyed sim= lot= why= record=`, counter 5559.
- Known limits, on purpose:
  - A placeholder whose description has no Sim and no record (a save that an unfixed test build already damaged) is left: it is
    then the only mark of that Sim. Those saves come only from builds 1212c / 1208z / far-sim-1213-ea169, which are flagged not save-safe.
  - An orphan on the lot of the active household is left (scope rule). It is an invisible object; decide whether to lift this.
  - If `ClearArea` answers yes and the page-out is then refused for another reason (route, object in use), the record stays a take
    on a loaded home. It is rebuilt by the same paths as every other take (wake radius, flush, save).
- 2026-12-31 fix of the same-pass case (read from code and the homewake-force-1230 log, fix NOT RUN in game): the lot census
  is listed before `ClearArea`, so `RcObjectsRefusal` saw the just-destroyed placeholder and refused as final. The re-cloud
  now answers `placeholder taken (retry)` when `sFt4PhTakes` moved during `ClearArea`; the next ask lists the lot again.

## G2: a save with no active household skipped every NPC we removed
- `UnloadDesimCore.SaveScope`: with no active household only a description with no household (or none at all) counts as unknown
  scope; with one, `IsPlayerDesc` as before. `DesimSave.cs` `DsPlayer` asks it in `DsDecide`, in the fade-in-flight loop and in
  the drain test of `DsBeforeSave` (the last two are the same fault for a Sim whose fade is still running: its destroy alarm
  would be written into the file). `IsPlayerDesc` itself and every other caller are unchanged.
- Detection: the `desimsave: held ...` line gets the tail ` no-active-household=1`; counter 9363 (`fixes-9363`) counts the NPCs
  made in such saves.

## G3: an evicted household's placeholder record got a body at the next save (coordinator decision 12-13)
- Finding: `docs/handoff/far-gap-hunt-1213.md` section 7 (branch `docs/far-gap-hunt-1213`).
- `FarSimT4Core.HomeLost` + `DropHomeLost`; game side `Ft4DropHomeLost` (`FarSimT4.cs`), called before the flush in `Ft4Flush`
  and in `DsBeforeSave`: a placeholder record whose description has no home (`DsHome(d) == null`) is dropped with no rebuild;
  `Forget` destroys the placeholder. Log line `farsimt4: N placeholder record(s) dropped, the household has no home: ...`,
  counter 9364 (`fixes-9364`). An unreadable description is kept and rebuilt as before.
- Only records that have a placeholder. A take with no home is a homeless townie and keeps its rules (held at its spot, skipped
  by the save as EA's pool). Limit: a record that G1 turned into a take and whose household is then evicted is not dropped; a
  save skips it (`DsDecide`: no home), only a switch-off flush would build it.
- Placing the household again [verified, EA 1.69 IL]: `Bin.PlaceHousehold` calls `Bin.ImportSim` per member, which
  instantiates only when `CreatedSim` is null, and `SimDescription.Instantiate` returns an existing Sim. With the record dropped
  the member has no Sim, so EA makes exactly one on the new lot: none lost, none doubled. If the household is placed again
  before any save, the record is still held; EA makes the Sim and the T4 frame drops the record as "built by another path" (P4).
  Without the fix the body made on the old lot would have been reused there, away from the new home.
- Test first: the three new checks in `tools/selftest/farsimt4/FarSimT4Test.cs` fail against the core without the rule
  ("3 check(s) FAILED") and pass with it. Mutants of `FarSimT4Core.cs`: 8 of 8 killed (5 new), run on scratch copies.

## D2 (baby or toddler made on the footpath at a save): not built
The asked option was the home's entry point. The code check shows both exclusions apply, so it is left as it is:
- It pages the home in during the save. `Lot.EntryPoint()` is on the lot, and `UdDescHook.PosHook` (`UnloadDesim.cs`) pages a
  lot that is out in synchronously before EA's body for every position-based instantiate (`BeforeEnter`). The D2 case is a
  home that is out (the child was removed because its home re-clouded), so every such child would page its home in on the
  save's frame. `DsMake`'s own comment says the same of its later tries.
- It can place the child in view. The entry point is used without an unseen test (`DsMake`: "the last try stays as it was: a
  save never fails over the view"); try 1 asks for an unseen footpath first for that reason.
Open option if this matters later: a free baby or toddler keeps its home loaded (`UdOdd`), so it is never removed.

## Tests
- `node tools/selftest/unloaddesim/run.ts`: rules + 8 new source pins (120 checks). `--mutate`: 108 of 108 killed, 16 new.
- `node tools/selftest/householdexempt/run.ts`: the two new `IsPlayerDesc` sites are listed in `sites.json` (inventory 492).
- `node tools/selftest/farsimt4/run.ts`, `node tools/selftest/unloaddesim/covmut.ts` (10/11, the known equivalent mutant): green.
- `node tools/selftest/farsimt4/run.ts`: G3 rule cases and four source pins.
- Not run: `selftest-all`, `run-mutants.ts`, the native build, any game job (a game chain was running).

## Left
- `node tools/selftest-all.ts` once no chain runs, then the fold (not this agent's job).
- A far-on game job that shows 5558 above 0 and 5559 = 0, and the `no-active-household=1` line (I-849-3, I-849-7). Repro ideas
  are in the hunt doc, G1 and G2 "Repro idea". No repros.json entry was added (rule of 12-13: static review, offline tests and
  a detection line are the bar).
- Register a build set if a game job is wanted: `TS3_REF_DIR=<main>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag <name>`.

## Next commands
- `node tools/selftest/unloaddesim/run.ts && node tools/selftest/unloaddesim/run.ts --mutate`
- `node tools/harness/gate-check.ts --branch bugfix/far-gap-fix-1213 --base dev/feature/far-sim-1212d`
