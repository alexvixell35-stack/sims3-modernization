# Household leftovers that keep a lot from paging out (2026-12-24)

Branch `feature/household-leftovers-1224` from `merge/follow-up-fold-1224` @4213112333. Stopped at the context limit after the fact step.
No code, build, selftest or queue. Claims are read from code, not run. Paths under `mods/ts3fixes/src/`.

## What the check tests
`OhRefusal` / `OhHousehold` (`CloudedOwnedHold.cs:26-73`) walks every object of the page and everything inside it (Sims aside).
An object holds the lot for the first of these:

| reason | test | is it a household leftover? |
|---|---|---|
| grave | urn whose original household is the active one (or unknown) | yes, but must stay |
| recorded | id taken out of a household inventory, OR new on a foreign lot while a household Sim was there (`CloudedHouseholdMade.cs`, `HmSettle`) | mixed: the second half also takes in other Sims' food, trash and service objects; the record cannot tell the two apart |
| unknown-origin | no whole sidecar record: any carriable thing belonging to the lot, not spawned, not a shelf book | not proven: mostly the lot's own things |
| no-owner | no owner lot | not proven |
| household-owner | owner lot's household is the active one (or active unknown) | yes |
| empty-or-bought-home | owner lot is an empty home or a bought property | not proven (any empty home counts) |

So the check is a "could be the household's" test. Only `GetOwnerLot() == ActiveHousehold.LotHome` is proof.
Which reason dominates in play: not measured (no census result in committed docs; `CloudedOwnedHoldCheck("census")` gives it).
The one recorded hit is a probe on a `TrashcanOutside` whose owner the test had set (docs/handoff/clouding-gap-rerun-1219.md).

## Kinds and the decided action (act only when owner lot == household home)
Counts: not measured for every kind.

| kind | how it gets there | action |
|---|---|---|
| food, dishes (`PreparedFood`) | brought from home, dropped | delete (perishable); unspoiled `Cake`: return |
| food bought or cooked on the lot | owner = that lot, holds as `recorded` | leave |
| trash (`TrashPile`) with home as owner | dropped | delete |
| newspaper | brought from home | return |
| homework, books, instruments, toys, collectibles, placed decor, tent, stroller (if it has `ItemComp`) | carried and put down | return |
| any `Vehicle` (car, bike, boat, broom) | parked | leave |
| `Plant` the household grew | planted | leave |
| `Urnstone` | death or placed | leave |
| item inside an inventory or container that is not itself being acted on (consignment register, bin) | placed on purpose | leave |
| thing on a lot the household owns (home, business, vacation home, deed) | - | leave (`kHouseholdProperty` already refuses) |
| Sim, minor or stray pet Sim | - | not part of this check |
| object of a household Sim who is there or has a queued interaction on the lot | in use | leave |
| anything without `ItemComp` that is not trash or food | - | leave |

## Design to build
- Switch `cloudedleftovers` (`Instantiator.kCloudedLeftovers = true`, case in `Fixes.cs` near line 2603). Write Rodney's 2026-12-24 approval at
  the code and in docs/1024.
- Pure `CloudedLeftoversCore` (leave / return / delete, lot gate) plus shell `CloudedLeftovers.cs`.
- All or nothing: plan every held object first; one `leave` = touch nothing. A slot child (`x.Parent == g`) or inventory content that is not
  in the plan also means `leave`. Act deepest first.
- Lot gate: household known; lot is not home, household-owned, deeded (`HhDeedHolds`) or active; no `UdPlayer` Sim on it; no household Sim with a
  queued interaction (`InteractionQueue.InteractionList`) whose target stands on it.
- Returns first: `Household.SharedFamilyInventory.Inventory.CanAdd` for all, then `TryToAdd`, then verify `Contains` (both unparent and remove
  from world inside EA). Any failure: stop, delete nothing. `Destroy()` only after every return is verified.
- Hook in `CloudedRecloud.cs`: (a) pre-decide, about line 1597: do not refuse when the plan resolves every held object; (b) about line 1750,
  where `OhRefusal` is the last gate to answer: act, then still refuse this attempt with "(retry)" so the next one takes a fresh census.
  Note `RhRecloudGate` and `CiOutGate` run after that point and can still refuse the retry.
- Log kind, id, lot, returned or deleted (`ShortcutLog` + `DiagLine`). One `StyledNotification` per lot per session with the returned names
  (see `CloudedSaveBarrier.cs` `SgNotice`); clear that set in `HmWorldQuit`.
- Selftests: every row above, unknown kind returned, return fails, container with contents, Sim on the way, object in use, owned lot.
- Queue (not armed): book, plate and instrument with home as owner on a community lot, page out, check family inventory and lot, save, reload.
  Start from `OhPark` and `tools/harness/queues/lenovo/coh-1214a.json`.

## Limits of the design
- A lot with one `recorded`, `unknown-origin`, `no-owner` or `empty-or-bought-home` thing stays refused. Without a whole record that may be most
  community lots, so run the census before judging the gain.
- A return that fails after earlier returns succeeded leaves those in the family inventory (logged, not lost).

## 2026-12-24, build agent 1 (stopped at the context limit)
Step 1 (owner lookup) is in as WIP. `CloudedLeftoversCore.Who` gives household / other / unknown; only household refuses
(`OhHousehold` in `CloudedOwnedHold.cs`, also used by the born-lot hold `CldHeld`). Household = its grave; owner lot is the active
household's home or deeded property; or taken out of the active household's inventory. Made on the lot while a household Sim was
there, no owner lot, no whole record = unknown. Everything else = other. `sHmMine` now stores the taking household; made things go
to `sHmMade` (memory only); `HmSave` writes only taken ids.

What the old hold protected (docs/2016): no named breakage; the drop destroys the object and page-in makes it again from EA's
writer with the same id. Unchanged at page-in and after save/reload: inferred from the re-cloud design, not run.

State: package builds (`TS3_REF_DIR` = main checkout `game-copy/assemblies`); `cloudedleftovers` selftest 13/0, mutants 9/0;
`cloudedcensus --quick` exit 0; `householdexempt` FAILS:
- `sites.json`: replace the old rows for `CloudedBorn.cs` `if (HmRecorded(all[i]...`, `CloudedOwnedHold.cs` `if (u != null && ...GraveHold`
  and `if (OhHousehold(g, lot, ah, ref spawned) != ...`; add the new `OhHousehold(..., out who)` lines; fix the census row's text.
- `run.ts`: anchor `: owned by a household lot ("` is now `: the household's ("`; anchor `held: a held reason lets the born lot go`
  is not unique/missing; mutant `reason: grave named recorded` survives (add `return grave ? CloudedCore.kOwnGrave` to the order check).
- `CloudedIdentityUrn.cs` `bool player = alive && UdPlayer(w.G);` pinned-site FAIL: file not touched here, check against 944ab73aaf.
`/tmp` edit scripts are throwaway. `selftest-all` not run.

Left: the above; then steps 2-6 of the brief (return/delete, switch `cloudedleftovers`, message, per-object log and per-owner-result
counts, approval note at the code and in docs/1024, queue, dry-run, registration, docs/2016 part 3, PLAN.md, docs/index.md).
For step 2: delete only when the owner lot is the household's; a thing that is household only by the taken record is returned, never
deleted (older sidecars also hold made and unknown-origin ids). Check `HmTaken`: it counts any household's shared inventory
(`IHouseholdInventory`), so an NPC family's fridge item could be recorded as ours; require the active household's.

## 2026-12-24, build agent 2 (stopped at the context limit)
Done: step 1 green (`householdexempt`), step 2 (switch `cloudedleftovers`, default ON; `CloudedLeftovers.cs`, core `Act` / `LotOk` /
`Run`), and the census per-owner lot counts ("ownedhold census lots with household|other|unknown things=N"). Package builds.
`cloudedleftovers` 38/0, mutants 33/0; `householdexempt` ok (inventory 610, mutations 134). `selftest-all` not run.

Choices made (narrower than the design above):
- moved or deleted only when the owner lot is the household's home or deeded property and not this lot; the taken record alone
  never moves anything (such a lot stays in);
- trash = `TrashPile`, or `PreparedFood` spoiled or with no food left; other food of ours is returned;
- anything holding something, or with something on it, stays (no deepest-first);
- `HmTaken` records only the active household's Sims and its own family / fridge inventory.

Left:
- approval note in docs/1024; docs/2016 part 3; docs/index.md; PLAN.md; fix ledger;
- queue (not armed): book, instrument, spoiled plate with home as owner on a community lot; page out; check family inventory and
  lot; unknown-origin object unchanged after page-in and after save and reload (only inferred); census. `regexCases`; HOLLOW
  (not PASS) when no lot had such an object (require `lots with unknown things=[1-9]`); dry run;
- build registration, `selftest-all`, `gate-check.ts`;
- unchecked in code: `CoHolds` scans all lot objects per held thing; a `TryToAdd` that returns false is assumed to leave the object
  where it was [inferred]; in game nothing has run.

## 2026-12-24, agent 3
Docs, test ops (`CloudedOwnedHoldCheck` "fam" / "unknown"), repro `cloudedleftovers-sv`, queue and build written; the two
`cloudedownedhold` repros now run with `cloudedleftovers` off. Open: see the PLAN.md row; nothing run in game.

`selftest-all` (incremental, 682 scripts) on 97e5b93ff6: 682 compile ok; 534 PASS, 3 FAIL, 2 TIMEOUT. Not green, so no stamp.
- FAIL `tools/selftest/farlease`, `tools/selftest/farview` (one shows "travel: scene and bus flush before the early return"): cause not checked, probably the base branch's travel-save commits.
- FAIL `interaction-sweep-report.ts`: repros.json entries after the `sweep-*` block (last sweep index 1890 of 1901; ours is at 1714, so inherited).
- TIMEOUT `pr-preflight.ts`, `cloudedhouseboats`: not rerun alone.
Next: check those against base 4213112333, rerun `selftest-all --failed`, `gate-check.ts --branch` (never run), record mutants 33/0.

Fold 12-24: merged bugfix/followup-fold-selftests-1224 (fc738f4284), repros.json union checked; farlease, farview, unloaddesim, sweep self-check, pr-preflight self-check pass; dry run of household-leftovers-1224 exit 0 (WARN: pinned package older than the last ts3fixes source change). No selftest-all, gate, game, build or push.

## 2026-12-24, review-fix agent
Fixed the rule review of 979b4f8fd5: `cloudedleftovers` off now gives the old hold, record and sidecar write (`CloudedCore.OwnedHold`
and its self-check restored, so the six `owned hold:` census mutant anchors exist again); sidecar keeps every taken id; a throw in
`CloudedLeftoversCore.Run` logs "FAILED"; header, PLAN.md wording, docs, `sites.json` cites and 3 unlisted harness sites.
Run: `cloudedleftovers`, `cloudedcensus`, `householdexempt` with `--quick`, all ok; package builds. NOT run: their mutants, `selftest-all`,
gate, game. Left: `ts3-rule-reviewer` on the final sha; the registered build (builds.json) predates these source changes, register again.

## 2026-12-24, second review-fix agent
- Take made while `ActiveHousehold` is null: recorded again, as household 0 = counts as ours (`CloudedLeftoversCore.Ours`); memory only,
  the sidecar holds object ids, so old sidecars read the same.
- "TryToAdd true, Contains false, original deleted": not real. Read `Inventory.TryToAdd` / `AddInternal`: it moves the same object (no
  copy); the one destroy in it needs an NPC Sim owner, and the family inventory's owner is no Sim. `Run` destroys nothing unless every
  return was seen by `Contains`, and destroys only trash.
- `cloudedleftovers` 42/0, mutants 36/0 (this check runs its own mutants); `cloudedcensus`, `householdexempt` `--quick` ok.
- Build `ts3fixes.package.household-leftovers-1224b` (from c23850d028), queue repinned, dry run exit 0.
- Left: mutants, `selftest-all`, gate, game run (third-fold merger).
