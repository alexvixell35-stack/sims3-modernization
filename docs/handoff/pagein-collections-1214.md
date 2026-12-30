# Collections a page-in changes outside EA's load moment (2026-12-14, AW24, offline only)

Base `test/clouded-save-fix-steam-1214` 8974e549c. Trigger: "Collection was modified" in ErrorTrap's load scan when a lot paged
in during the scan (docs/370 §227, ledger I-1213-20). EA changes these collections only inside its world load, before any script
task walks them; a clouded page-in changes them mid-game, while other tasks (ours, EA's, other mods') may be inside a `foreach`
that sleeps. The game's old Mono `List` / `Dictionary` enumerators throw on the next `MoveNext` after any add, remove, clear or
`RemoveAll`; arrays from `GetObjects` and copies never throw.

Marks: [verified in code] read in this repo; [inferred] not checked; NRaas and EA sources are not in this repo.
Check: `tools/selftest/pageincollections/run.ts` (PURE, 10 rows, 12 mutants killed). Its verdict assumes the page-in runs
inside the walk; "Reach" says whether it can.

| # | Collection | What the page-in does (where) | Other readers | Reach | Can throw |
|---|---|---|---|---|---|
| 1 | ErrorTrap per-type reference lists (`ObjectLookup` raw lists) | EA's `PersistReader` reports every read reference, ErrorTrap appends it. With `kCloudedErrorTrap` our read collects into fresh lists and `Merge` puts a longer copy in (`ErrorTrapCloud.cs:162-190`, `ErrorTrapCloudCore.cs:52-66`) [verified in code] | ErrorTrap `DereferenceController.Perform`, `ObjectLookup.BuildReference`: `foreach` with a sleep per object (docs/370 §227) | yes, seen | no (the scan keeps the old list) |
| 2 | ErrorTrap type -> list Dictionary itself | `Merge` adds the key of a type not known yet (`if (was == null) { lists[e.Key] = add; ...}`) and sets present keys [verified in code] | the same scan, if it walks the Dictionary live [unknown: NRaas loop shape] | yes, when a page-in reads a type the scan had no list for | **yes, if the scan walks the Dictionary live**; a set on a present key also throws if old Mono's `set_Item` bumps the version [inferred] |
| 3 | Same lists, read **not** through the sliced read swap | ErrorTrap appends to its live list (docs/370 §229 "without that swap the error can still happen") [verified in docs] | as 1 | yes, any page-in whose read is not `CloudedReadSlice`'s | **yes** (the known error) |
| 4 | `sCbChecks` (ours, `List<CbCheck>`) | `CbPageIn` appends at the end of a page-in (`CloudedBorn.cs:1766`) [verified in code] | our save flush walks it live and calls `CbWorldStartReplay` / `CbWbdLateKill` per entry (`CloudedBorn.cs:1870`, `1878`); a pass in `CloudedWorldTypes.cs:87`; `CloudedSaveAll.cs:112` (no call in the body) | only if a replay step reaches a page-in; the first steps of `CbWorldStartReplay` are object fix-ups with no page-in call (`CloudedReplay.cs:92-135`) [inferred for the rest] | yes if reached (caught: "save flush threw", the remaining forced replays are skipped) |
| 5 | `sCbEnsureHeld` (ours, Dictionary) | removed in `CbEnsure` | `CbEnsureLate` walks a copy of the keys [verified in code] | yes | no |
| 6 | Lot object lists (native vectors, lot caches) | EA's load adds; ours moves objects between object managers (`CloudedBorn.cs` `CbHomeInventories`, `CloudedRecloud.cs` `RcFxOnList`) [verified in code] | managed readers get `GetObjects` arrays (ours: every loop in these two) | yes | no (arrays) |
| 7 | `Mailbox.InvisibleObjectList` (List) | `CbMailboxFixup` `RemoveAll` at the page-in's finish (`CloudedBorn.cs:1624-1628`) [verified in code] | EA mailbox code [unknown: not read] | yes, at every page-in of a lot with a mailbox | yes if an EA reader walks it live across a sleep [inferred] |
| 8 | Alarm tables (`AlarmManager.Global`, lot managers: `mTimers`, `mTimerQueue`) | carried and held timers go back with EA's `InternalAddAlarm` (`CloudedAlarmCarry.cs:62`, `CloudedBornScript.cs:190`); paged objects' `OnStartup` add their own [verified in code] | EA `AlarmManager.Simulate` (vanilla callbacks add alarms, so it copes [inferred]); other mods that walk timers by reflection [unknown] | yes; a pre-hook page-in (`Lot.MoveIn`, NPC lot pick) can run inside an alarm callback [inferred] | not for EA's loop [inferred]; yes for a mod walking the timer table live across a sleep |
| 9 | One-shot alarm list (`mAlarmOneShotList`) | nothing of ours changes it inside our walk (`CloudedAlarmCarry.cs:401-406`) [verified in code] | our page-out scan | n/a | no |
| 10 | Lot timer Dictionary in the catch-up | callbacks fired by the catch-up add and remove timers | the catch-up reads the Dictionary into a snapshot list and fires from the list, never inside the walk (`CloudedCatchUp.cs:218-224`) [verified in code] | yes | no |

Not changed by a page-in [verified by grep of `Clouded*.cs`]: no Sim is instantiated (no `Instantiate`, `AddSim`), so
`LotManager.Actors`, household and description lists do not change; no lot is added to or removed from the lot table
(code reads `LotManager.GetLot(id)` for lots that are out). Event listener table: paged objects' `OnStartup` register listeners
as objects bought mid-game do (EA's normal moment); not a page-in-only change [inferred].

## Open, by risk
1. Row 2: `Merge` adds a key to ErrorTrap's Dictionary during the scan. Fix if the scan walks it live: add new types only after
   the scan (`sEtcScanDone`) or keep a fresh Dictionary copy. Needs the NRaas loop shape first.
2. Row 3: every page-in read path must go through the read swap (not checked here for every caller).
3. Row 7: `RemoveAll` on a list EA may walk; a copy-replace (new list without the stale items) would be safe if EA reads the
   field each time [inferred].

## Questions
- NRaas ErrorTrap: does `DereferenceController.Perform` / `BuildReference` walk the type Dictionary live, or each type's list?
- Game mscorlib (ilspycmd): does `Dictionary.set_Item` on a present key bump the version?
- EA `Mailbox`: who walks `InvisibleObjectList`, and does that loop sleep?
