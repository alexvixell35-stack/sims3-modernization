# Handoff: clouded other Sims, part R (roles, deer, raccoon; 2026-12-28)

Branch `feature/clouded-other-r-1228` from `6e82d30a5`. Compiles against 1.67 and 1.69. Not run in the game, no gate, not pushed.
Everything sits behind `kCloudedOtherSims` (off). EA line numbers: 1.69 `Sims3GameplaySystems.il`, read in the 1.69 IL only.

## State after the third session (2026-12-28)
Compiles (1.67 references; not compiled against 1.69 this time). `othersims`, `othersims-role` (both `--mutate`) and `hookbodies` pass. No game run, no gate, not pushed.

**Role start [verified, read; not run].** `Role.StartRole` is not hooked any more. The decision is `OsRolePick`, asked first inside `NpcPickHook`
(CloudedBorn.cs). It returns a lot that is in, drawn by EA's own body with the predicate "not out", and skips the page-in.
- Who asks: `StartRole` calls the pick only for a Sim without a body, with a null predicate (656431). Two others pass null too: the fire
  fighter's work day (1533114) and the Frankenstein reward (2351638). They keep the old path.
- Staff: EA runs a timed start in the role's own one-shot task (`mStartRoleOneShot`, 656084-656135). The role whose task is the current
  task is the asker. The rule acts only when this rule sent that Sim out (`sOsStaffOut`).
- Deer, raccoon: the refill calls `CreateRole` > `StartRole` in `RoleManagerTask`, before the role is listed. The rule acts when an animal was
  sent out and a pool animal has a role, no body and no active state. [inferred] A human refill in the same pass could take that lot instead: harmless.
- Role object out of the world: EA's `StartRole` returns before the pick (656417-656421), and the role manager takes the Sim out of the
  role (2621360-2621391). So a start that reaches the pick has its object in the world or has none.
- Saved stack: EA's pick has no path to a yield (docs/data/swap-stack-audit.csv; with a null predicate no delegate runs). `Instantiate` runs after
  our frame is gone. On the other path `NpcPickHook` pages in as before; whether `CbPageIn` can sleep was not checked.
- `NpcPickHook` changed, so its released body stays as `NpcPickHook_v035`.
- The marks last for the session. After a load, the next start of such a Sim pages the vacant lots in, as every role start does today.

**All weights 0 [verified, read].** `GetWeightedRandomObjectFromList` draws `GetFloat(0)` = 0; the loop returns the first entry whose running sum is
>= the draw, so always the first lot of the list. One entry is returned without a look at its weight. An animal could go to a clouded lot.
`OsAnimalLotHook.VisitHook` turns a clouded pick into null. It is swapped after wildlotskip, so EA's draw and the redraw both pass it.
`ChooseAndVisitNewRandomLot` does nothing on null and asks again at a later role tick.

**Wild horses.** `WhLists` leaves clouded lots out, the fallback list too; all three callers accept null. Not covered: `FindOrig`, which runs
when `wildhorselot` is off or throws.

**Tuned value [verified, read].** `ApplyOtherSimsRole` runs in `Fixes.ApplyTuned` (app startup, else first world load), after the package tuning is read.
Switching `kCloudedOtherSims` on later in a session installs nothing: roles then hold with "role start not hooked".

## Rules (`CloudedOtherSimsRoleCore.cs`, log `why=role <RoleType>[: <reason>]`)
| Type | Leaves | Holds |
|---|---|---|
| staff, paparazzi, explorer, special merchant | body fades, role stays | role hours, role active or starting, start unknown or under 60 min, giver not InWorld, would age out, any inventory item, with the player |
| tourist, pianist, time traveler | never | `role type` |
| deer, raccoon | `RemoveSimFromRole` | role not active (EA's `EndRole` then does nothing and the body stays), with the player |
| genie | never | `genie` |

`staff.<RoleType>` (package S's later hold list) is the hold name per role; the base commit has type names only.
Special merchant: `EndRole` ran with the body before the rule can fire, because an active role holds. So the map tag removal and
the story-progression unprotect are done by EA [coordinator's read, S:2277119-2277130].

## What the refill does [verified, read]
- No double: `GetNPCAnimalDescription` (1778760) returns a pool animal without a body and without a role, or null. It never makes one.
- `Role.StartRole` makes the body on the lot of `SelectRandomLotForNPCMoveIn`: see "Role start" above.
- Animals choose lots by `ScoreLot`. `OsAnimalLotHook` returns 0 for a clouded lot; Deer and Raccoon call this base method.
  The refill therefore moves an animal between loaded lots only, at most once per manager pass.

## Open
3. A birthday that falls due after the exit is not seen (`OsAgesOut`, shortcut comment). Read: build list 2 below.
4. Done (fifth session): start items, see below. In the game: not seen how many staff still hold with `carries items`.
7. Concessions stand merchant: its `StartRole` has no direct base call; read whether its parent makes the body.
8. An animal that does not get home within `kCloudedOtherSimsLeaveMin` (30 sim-minutes) logs `failed` and its type holds that lot.
9. Wild horses with `wildhorselot` off: a clouded pick of `FindOrig` is not refused.
10. In the game: a staff start and an animal refill after an exit, with no vacant lot paged in.

## Left for the fold
Row in `tools/selftest-all.ts` and `tools/selftest-pure.txt` for `othersims-role`, docs/12392 corrections, docs/51, PLAN.md, queue, build row, gate.

## Fourth session (2026-12-28): reads only, no code changed
Stopped at the context limit after the EA reads of open points 3 and 4. Nothing compiled, no test run. The next builder starts at the build lists; no more
wide reads are needed. All lines: 1.69 `Sims3GameplaySystems.il`.

### Build list 1: start items (open point 4)
EA's rule [verified, read]: `SimDescription.Instantiate` (2069922) calls `AddInitialObjects` (291858, call 2070069) for each new body, with NPC seeding when the
Sim is not selectable. `Destroy` moves no items (docs/12392 5.1, inferred there).

| Item | Given to a non-selectable Sim when | Same again with a new body? |
|---|---|---|
| phone (`IPhone`; `GrantCellPhone`, ends 289799) | teen or older or child, no pet, has none | yes, but the type is chosen anew |
| `MagicWand` (290089 up) | EP7, witch, teen or older, has none | yes, always `magicWandClassic` |
| `SculptureWallFireAxe` (290089) | service type 0x800 | yes |
| `Diploma` (291858) | graduated, EP with flag 0x80, has none | yes, from the description |
| `VampireFruit` (290779) | EP3 vampire above teen, up to `kVampireFruitCountInNpcInventory` | yes, up to that count; more = hold |
| `carUfo` (290850) | alien, flag 0x8000 | yes |
| `ComputerLaptop`, `StereoCheapContemporary`, `PicnicBasket` (290887) | by trait, above child | yes, one of each while the trait is there |
| `MedicalJournal` (291127) | occupation level has a journal | yes, for the present level only |
| trait books, one random book (291127) | up to `kMaxNumNPCBooks` | a book again, but another title |
| `Cane` (291011) | `kNPCUseCaneChance` | no, by chance: hold |
| umbrella (290747) | `Umbrella.PossiblyCreateUmbrellaForNpc` | body not read: hold until read |
| broom, `GrantUnlockObjects`, `GrantFutureObjects` (290361-290654) | not read | hold until read |
| trait skill books (290127), fruit for the trait of 290887 | selectable Sims only | hold |

Code: replace `OsOnlyInitialItems` (`CloudedOtherSims.cs:277`) by a walk over the inventory; each item must fit a "yes" row, at most the count EA gives, and the grant condition
must be true for this Sim now. A second item of a row, an unknown type or a null inventory = hold. Put the count rule in the pure core (`OtherSimsRoleCore`), with
one mutant per condition. Decision left open: books. EA gives a random title, so a player's gift book cannot be told from a start book: hold (recommended).
Not checked: whether an item holds state worth keeping (a gift with the same type, a renamed phone); the count rule does not see that.

### Build list 2: birthday after the exit (open point 3)
Pattern in this repo: docs/1056 section 3 (far teens and elders), `AgeUpAbort.cs`, `AgeUpDupInst.cs` (#553). The "seven known paths" were not found under that name.

- Not lost [verified, read]: the alarm hangs on the global alarm manager (1219688-1219700) and its callback passes for a Sim without a body (1222636: null Sim = allowed).
  `AgeUp.Execute` (1230200) then calls `AgeTransitionWhileUninstantiated`: alarms cancelled, `SimBuilderTaskDeferred` = true. The class is `Persistable` and the field carries no
  other attribute. The next `Instantiate` calls `PreInstantiateSim` (1223790), which ages the Sim one step and clears the flag.
- **Twice is possible [inferred from these reads, not run].** The deferral does not reset the years since the last birthday; only `AgeTransitionCompleted` does (1223353). So the
  day pass (1219470) sees the Sim as old enough again and sets a new alarm. `PreInstantiateSim` does not cancel alarms; EA's normal age-up does (1229364). If the staff start falls
  between that day pass and the evening alarm, the Sim ages at the start, and the alarm then ages the body again: its callback (1222540) does not test the age.
  Read first: `IsAgingStateValid` (ends 1220071), it may refuse a deferred Sim. EA has the same gap for every townie without a body.
- Fix: in `AgeUpAbortHook.PreHook` (`AgeUpAbort.cs:31`), when the flag was true before and is false after the original, call `AgingManager.Singleton.CancelAgingAlarmsForSim(state)`.
  Description only, so no save data of ours. The hook runs under `Instantiate`, which can sleep and be saved: add no new method of ours to that stack. `PreHook` is a released
  body: check whether it needs a `_v035` copy as `NpcPickHook` did.
- Exit during a birthday: `AgeTransitionStarted` cancels the alarms before the age changes. Hold when `AgeUp` is running or queued or the Sim is in `AgeUpNpcSituation` (not
  checked whether an existing rule already holds these). Mutant: that condition removed.
- `OsAgesOut` can stay. When the next age does not fit the role, EA takes the role away with or without a body (655800-655860): not a lost birthday.
- Elder [verified in docs/1056]: without a body EA's old-age alarm kills nobody and only cancels the alarms. An elder in a role would die later than in the normal game.
  Not covered above; hold an elder whose death alarm is set (`AgeTransitionWithoutCakeAlarm` valid), or accept EA's townie rule.

### Not started
The queue for open point 10.

## Fifth session (2026-12-28): build list 1 built
`OtherSimsRoleCore.Given` / `GivenAgain` (pure) and `OsOnlyInitialItems` (moved to `CloudedOtherSimsRole.cs`). `othersims-role --mutate`: 19 rules,
24 item conditions, 32 text mutants, none survived. Compiles with 1.67 and 1.69 references. `othersims` and `householdexempt` run too. No game run.
- Still holds: any book, cane, umbrella, broom, unlock and future items, trait-skill books, trait fruit, one item too many, unknown types.
- Stricter than EA on purpose: exact class and, for wand, UFO, laptop, stereo and basket, `ObjectInstanceName` equal to the name EA creates.
  [inferred] that the name of such an object reads back as that string; if not, the Sim holds.
- [inferred] A journal loaded from a save keeps the same `Data` object as `BookData.MedicalJournalDataList`; if not, the Sim holds.
- Build list 2 (birthday) is open; `AgeUpAbort.cs` untouched.

Quiet window (freeze measurement) stopped the last run. Left: `node tools/selftest/householdexempt/run.ts` (runs its mutants; over 180 s on a loaded laptop). Before the row for
`CloudedOtherSimsRole.cs` (role start pick, from the third session) was added to `sites.json`, it failed on that unlisted site only (136/136 mutants killed);
not rerun since. `othersims`, `othersims-role --mutate` and both compiles ran after the last source change.

## Sixth session (2026-12-28): build list 2
- Built: staff and animals hold with `birthday running` while an `AgeUp` interaction is running or queued, or an `AgeUpNpcSituation` names the Sim (`OsBirthday`).
  All Sims the role rule asks about. Not compiled, no selftest run (freeze measurement).
- Second age-up: not built here. `dev/master` already has it (ageupabort, docs/512 section 6: `AuCancelLeftover` cancels the aging alarms after a deferred age-up
  finishes, all Sims, switch `ageupabort`; released in v0.3.7). This branch predates it: the join takes `dev/master`'s `AgeUpAbort*.cs` unchanged.
- Not built: hold for an elder's death alarm. A bodyless elder follows EA's townie rule, so it dies no earlier than its next body. Decision for Rodney.
- [inferred] NRaas' own age-up interaction is not an `AgeUp` (the class is sealed), so only its situation, if any, is seen.
- Checks to run: `node tools/selftest/othersims-role/run.ts --mutate`, `node tools/selftest/othersims/run.ts`, `node tools/selftest/householdexempt/run.ts`
  (not rerun since the `sites.json` row), compile with 1.67 and 1.69 references; after the join `node tools/selftest/ageupabort/run.ts`.

## Seventh session (2026-12-28): repro and queue written, nothing run
- Decided: an elder in a role whose death alarm is set is not held; it dies when it has a body again, as EA's townies do. (Closes the sixth session's decision item.)
- Queue `tools/harness/queues/drafts/clouded-other-r-1228.json.draft`, repros `clouded-other-r-{smoke,return,item,birthday,save,off}-sv`, born new game in Sunset Valley, lot `6C11001CBF267060`.
  Jobs (estimates): smoke 12 min (op places a role Sim, rule answers leave); return 20 (leaves, lot pages out, comes back with same items and role on another lot);
  item 13 (second phone holds); birthday 20 (queued AgeUp holds, ages once); save 28 (save and load while out); off 13 (control, switch off: no exit).
- Harness only: agent op `os_role` (`OsRoleHandlers.cs`), repro step key `freeSave` (save name must not exist).
- HOLLOW paths: every world fact is a `preNeed` or an `until.hollow` (no role Sim, not asked to leave, lot not paged out).

Open checks, in this order (freeze measurement: none run):
1. `node tools/selftest/othersims-role/run.ts --mutate`, `othersims/run.ts`, `householdexempt/run.ts`.
2. Compile ts3fixes 1.67 and 1.69 and ts3agent (`OsRoleHandlers.cs` never compiled).
3. Harness selftests for repro wiring and the `repro.ts` / `repro-loop.ts` edit; `freeSave` has no test of its own.
4. Join `dev/master`'s `AgeUpAbort*.cs`, then `node tools/selftest/ageupabort/run.ts`.
5. Register builds, add `asi` / `iniBase` / `fixesPackage` / `agentPackage` pins to the queue, `queue.ts --dry-run`, then run smoke alone first (needs PLAN.md, ledger, gate).

Uncertain (not run, not compiled): `LotManager.GetLot`, `SimDescription.Instantiate(Vector3)`, `reflect_call` on the private `ApplyOtherSimsRole` late in a session;
whether the fixed lot is far and unseen from the active household (else HOLLOW; move the camera or pick another lot); whether a born game at 2:00 has a young adult staff role;
whether `save_result` / `load_save` behave as written in the `save` job; `birthday` exercises only a queued birthday with a body, not the deferred (bodyless) one.
