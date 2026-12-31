# 12392. Clouded lots: the other Sims (role, service, unicorn, vehicle, rider, homeless, tied)

2026-12-28, branch `feature/clouded-other-sims-1228` (from `65a8bec6a`, the visitor counter). **Design only: no product
code, no build, no game run.** Builders work from section 9. For the clouding release (planned 01-02).

Markers: [verified] = line read by me in this session; [agent] = line read by a read-only static agent in this session
(EA 1.69 IL, `game-copy/il-ea169`), not re-read by me; [inferred] = not read. Paths without a folder are in
`mods/ts3fixes/src`. New inferences: section 11 (to be copied into docs/51 by the first builder; no ledger number is
reserved yet).

## 0. Rule and scope

Rodney's rule (2026-12-28): a lot with household Sims on it is never clouded. Every other Sim must be cloudable: it may
not keep a far, unseen lot loaded. Selected Sims and Sims of unknown scope count as household.

The Alienware builds the first part (townies, children and occults with a home, strays, wild horses, off-duty service
Sims) on `feature/clouded-visited-lots-1228`: switch `kCloudedVisitorClear`, per-Sim question `VcAsk(Sim, Lot, carriers)`,
files `CloudedVisitorClear.cs`, `CloudedVisitorClearCore.cs`, `CloudedRecloudTrigger.cs`. That branch is not pushed, so
nothing here is read from it.

This document covers the types it leaves out:

1. Role Sims (shop staff, tourists, paparazzi), deer and raccoons, genies.
2. Service Sims on duty.
3. Unicorns, vehicle drivers and passengers, riders and carriers, homeless townies.
4. Non-household Sims tied to the household (relationship, pregnancy, romance, phone, opportunity).

What holds a lot today, for every type [verified]: `RtNpcHold` (`CloudedRecloudTrigger.cs:435-457`) refuses the lot while
any Sim stands on it (`s.LotCurrent == lot`), uses an object on it, or routes to it. It has no type test. The unload
fade never fades role Sims, genies and imaginary friends (`UdNoReturn`, `UnloadDesim.cs:54-63`), and a Sim a running
situation names keeps its body (`DhKeeps`, `DesimRefs.cs:374`). So each of the types above holds its lot for as long as
it stands there.

## 1. The clouding household test (shared, package S; Rodney 2026-12-28)

`Fixes.IsPlayerSim` (`PlayerSims.cs:28-37` [verified]) is true for: null or destroyed Sim, no description, the selected
Sim, any selectable Sim, a description with **no household**, **no active household**, the active household, and any read
that throws (`PlayerScopeCore.cs:8-18` [verified]). It is not changed. Teleports, faked results and save-data changes
outside clouding keep it.

For the clouding question only ("may this Sim keep a far, unseen lot loaded, and may it leave") a narrower predicate is
added. The Alienware's `VcAsk` types may call it.

### 1.1 Signature (exact)

New files `CloudedScope.cs` (game reads) and `CloudedScopeCore.cs` (pure, selftested). Prefix `Cq` (free: no `Cq*`
method exists in `mods/ts3fixes/src` [verified by grep for `Cs`; the builder greps `Cq` before the first line]).

<!-- docs-code: ok -->
```csharp
public static partial class Fixes
{
    // true = household scope for the clouding question. why = CloudScopeCore.Name(code), never null.
    // Sim thread only. No allocation when the answer is "active household" or "other household".
    internal static bool CqHousehold(Sim s, out string why);
    // the same for a Sim without a body (page-in, save); body may be null
    internal static bool CqHouseholdDesc(SimDescription d, out string why);
    // forget the "was household" memo: called at world load and world unload only
    internal static void CqReset();
}

public static class CloudScopeCore
{
    // household answers (0..10), then the two non-household answers
    public const int kGone = 0, kThrew = 1, kNotLive = 2, kNoActive = 3, kSelected = 4, kNoDesc = 5, kActiveHh = 6,
                     kWasHh = 7, kKin = 8, kLinked = 9, kRecord = 10, kOtherHh = 11, kNoHh = 12;
    public static int Decide(bool gone, bool live, bool activeNull, bool selected, bool descNull, bool hhNull,
                             bool sameHh, bool wasHh, bool kin, bool linked, bool record);
    public static bool Household(int code);   // code <= kRecord
    public static string Name(int code);      // "gone", "threw", "not-live", "no-active", "selected", "no-desc",
                                              // "active-hh", "was-hh", "kin", "linked", "record", "other-hh", "no-hh"
}
```

### 1.2 Order of the conditions (first hit decides)

| # | Condition (read) | Answer | Code |
|---|---|---|---|
| 1 | `s == null` or `s.HasBeenDestroyed` | household | `gone` |
| 2 | any read below throws | household; the lot is asked again next round | `threw` |
| 3 | `!GameStates.IsLiveState` (Edit Town, CAS, build/buy from Edit Town, travel, load) | household | `not-live` |
| 4 | `Household.ActiveHousehold == null` (load, family switch, no selected Sim) | household | `no-active` |
| 5 | `s == PlumbBob.SelectedActor` or `s.IsSelectable` | household | `selected` |
| 6 | `s.SimDescription == null` | household | `no-desc` |
| 7 | `d.Household == active`, or `d.Household == GameStates.TravelHousehold` | household; the id is put in the memo with the active household | `active-hh` |
| 8 | `d.Household != null` (another household) | **not household**; the id leaves the memo | `other-hh` |
| 9 | no household, and the memo holds the id for the current active household | household | `was-hh` |
| 10 | no household, and a parent, child, sibling, spouse or partner (`d.Genealogy`, `d.Partner`) is in the active household | household | `kin` |
| 11 | no household, and `HhLinkedNpc(s, s.InteractionQueue's running interaction)` (`PlayerSims.cs:58` [verified]: its interaction is linked to a household Sim's, or it shares a situation with one) | household | `linked` |
| 12 | no household, dead (`d.IsDead` or `d.DeathStyle != None`), and its grave's `Urnstone.mOriginalHouseholdId` is the player's by the born-urn rule (`BuOwnId`, `CloudedBornUrn.cs:466-471` [verified]: 0, the active, travel or NPC household, or a played household) or the grave is `PlayerMoveable`, or no grave is found | household | `record` |
| 13 | no household, none of 9-12 | **not household** | `no-hh` |

Row 8, as built: EA puts urn ghosts (`GhostSpawn`) and lamp genies (`CreateGenie`) in the NPC household [verified, EA 1.69
S:1292501, S:552485], so for a dead Sim or a genie the NPC household counts as no household and rows 9-13 decide.

Row 7 uses the plain `Household.ActiveHousehold`, not `DsActive()` (`DesimSave.cs:600`, which remembers the household
while no Sim is selected): with no selected Sim the answer must stay "household" (row 4).

The memo: `Dictionary<ulong, Household>` (description id to the active household it was seen in), memory only, filled by
row 7, emptied by `CqReset`, an entry dropped by row 8. `was-hh` holds only while the stored household is the current
active one, so after a family switch the old family's entries decide nothing. Nothing of it is saved. After a load the
memo is empty; rows 10-12 are the links that survive a load.

`CqHouseholdDesc` runs rows 2-4 and 6-13 with `d.CreatedSim` for row 5 and row 11 (no body: row 11 is false).

### 1.3 Log line

One line per Sim and change of answer, not per ask (a `Dictionary<ulong, byte>` of the last code; at most 32 lines per
real minute, then a count):

`cloudscope: sim=<description id hex> name=<name> household=<0|1> why=<Name(code)> lot=<lot id hex or 0>`

Regex for queues: `^cloudscope: sim=[0-9A-F]+ name=.* household=[01] why=(gone|threw|not-live|no-active|selected|no-desc|active-hh|was-hh|kin|linked|record|other-hh|no-hh) lot=[0-9A-F]+$`.
Switch for the line: `kCloudedScopeLog` (diagnostic, default OFF). The predicate itself has no switch: it is only called
by code that is behind `kCloudedOtherSims` (section 2) or `kCloudedVisitorClear`.

### 1.4 How a Sim of the player can readably have no household, and what keeps it

| Case | When the description has no household | Kept by |
|---|---|---|
| Death | EA removes the description from the household while the ghost body and the reaper sequence still run [inferred]; afterwards the body is destroyed | `was-hh` in this session; after a load `record` (grave with the household's id) or `kin` |
| Urn ghost of a Sim that died in the household, haunting at night | always (dead, no household) | `record`; an urn on the home lot is also covered by the home rule |
| Birth | between `Genetics.MakeBaby` and `Household.Add` [inferred: same call, no yield]; no body yet | `kin` (the parent); a body exists only after the add |
| Adoption (child, pet from the pool or a stray) | between leaving the pool or NPC household and the add [inferred: same call] | `linked` (the adoption interaction or the social worker's situation names a household Sim); `kin` after the add |
| Moving in or out, marriage, kicked out, household split | between `Remove` and `Add` [inferred: same call]; a Sim moved out by the phone gets its new household in the same call | `was-hh` until it readably has another household, then `other-hh` (correct: it left) |
| Travel (trip, university, future) | the travellers are the active household in the other world; at home only records remain; during both loads there is no active household | `not-live`, `no-active`; `TravelHousehold` in row 7 |
| Boarding school | the child keeps its household, its body is removed [inferred] | no body: it holds no lot; the description answer is `active-hh` |
| Edit Town | no live state; a household moved to the bin loses its bodies | `not-live` |
| Family switch | no selected Sim for some frames | `no-active`; the new family then decides |
| A Sim that is created for the household (SimBot, imaginary friend made real, plant Sim, clone, freed genie, resurrected ghost) | until the add | `linked` (the making interaction belongs to a household Sim); always beside a household Sim, so the lot rule holds the lot too |
| A read fails half way | - | `threw` |

Second line of defence for every row: "not household" never means "delete". A household-less Sim then gets the homeless
rule (section 5.2), which lets only a Sim leave that is alive, has no items, is in no situation and is returnable.

### 1.5 Tests (selftest `tools/selftest/cloudscope/run.ts`, pure core; one case per row of 1.2 and 1.4)

Each must fail when its row is removed (mutants named in the core): `gone`, `threw`, `not-live`, `no-active`, `selected`,
`no-desc`, `active-hh` fills the memo, `other-hh` empties it, `was-hh` true only for the same active household,
`was-hh` false after `CqReset`, `kin` for each of the five relations, `linked`, `record` for id 0 / active / travel /
played / `PlayerMoveable` / no grave, `no-hh`. Order tests: `no-active` wins over `other-hh`; `selected` wins over
`other-hh` (a selectable guest Sim); `other-hh` wins over `kin` (a married-out child is not household). A source check:
`CloudedScope.cs` contains no call of `IsPlayerSim` except through `HhLinkedNpc`, and `PlayerSims.cs` is unchanged
(hash of the file in the selftest).

Game test: agent command `cloudscope <sim id>` prints the line of 1.3 (test-only); repro `cloudscope-cases` kills a
household Sim on a far lot (cheat death), checks `why=was-hh` for the ghost, saves, loads, checks `why=record`.

## 2. Shared mechanism (package S)

### 2.1 What exists and why it does not fit these types

The unload fade (`UdStart` / `UdFade`, `UnloadDesim.cs:171-222` [verified]) removes an unseen NPC's body with EA's
reset plus `FadeOut(false, true)`, notes it in `DsRec` (memory only, `DesimSave.cs:29-30` [agent]), and our return makes
the body again at the home entry (`DesimReturn.cs`), before a save (`DsMake`, `DesimSave.cs:472` [agent]) and at load
(`UdReinstate`, `UnloadDesim.cs:518`). That return needs a home lot (`DrReturnable`, `DesimReturn.cs:68-72` [verified])
and refuses role Sims, genies and imaginary friends (`DrDecide`, `DesimReturn.cs:57-63` [verified]). The types of this
document are exactly the Sims this path refuses (`UdOdd`, `UnloadDesim.cs:43-49` [verified]: carried, carrying, role,
genie, opportunity tie, household tie, situation).

So the rule for all types here: **the Sim leaves by EA's own exit for its type, and EA's own manager for that type
brings a body back. We keep no record that a save must carry.** Where EA has no manager that brings the Sim back and
our return cannot (no home), the type is held (the lot stays loaded) until a later release.

### 2.2 One question per Sim

New files `CloudedOtherSims.cs` (game side, prefix `Os`) and `CloudedOtherSimsCore.cs` (pure). Exact signatures:

<!-- docs-code: ok -->
```csharp
public static class OtherSimsCore
{
    // types (one rule, one log name, one hold-back name each)
    public const int kNotMine = 0, kStaff = 1, kTourist = 2, kPaparazzi = 3, kDeer = 4, kRaccoon = 5, kGenie = 6,
                     kService = 7, kUnicorn = 8, kVehicle = 9, kRider = 10, kCarrier = 11, kHomeless = 12, kTied = 13;
    public const int kTypes = 14;
    public static string TypeName(int type);   // "none", "staff", "tourist", "paparazzi", "deer", "raccoon", "genie",
                                               // "service", "unicorn", "vehicle", "rider", "carrier", "homeless", "tied"
    // acts
    public const int kHold = 0, kLeave = 1, kPass = 2;   // kPass: not one of these types, the caller's own rule decides
    // first matching type wins, in this order: tied, service, genie, deer, raccoon, unicorn, paparazzi, tourist, staff,
    // rider, carrier, vehicle, homeless, none
    public static int Type(bool tied, bool onDuty, bool genie, bool deer, bool raccoon, bool unicorn, bool paparazzi,
                           bool tourist, bool role, bool rides, bool carries, bool inVehicle, bool homeless);
    // the lot level: every holder must leave or pass, else nobody is asked to leave
    public static bool LotMayClear(int holders, int hold, int household);
    public static bool HeldBack(int type, string holdList);   // kCloudedOtherSimsHold, comma separated type names
    // the entry that holds this Sim, as `type` or `type.sub`; null = not held
    public static string HeldBy(int type, string sub, string holdList);
}

public static partial class Fixes
{
    internal struct OsAnswer { public int Type; public int Act; public string Why; }
    // read-only. Household scope (CqHousehold) is asked first: such a Sim answers kHold, why "household:<code name>".
    internal static OsAnswer OsAsk(Sim s, Lot lot, Dictionary<Sim, bool> carriers);
    // starts the exit of the type; false = could not start (the lot stays, logged as act=failed). Never called for kHold.
    internal static bool OsLeave(Sim s, Lot lot, OsAnswer a);
    // per-type rules, each in its package's own file; S ships them as stubs that answer kHold "not built"
    internal static OsAnswer OsRoleAsk(Sim s, Lot lot, int type);        internal static bool OsRoleLeave(Sim s, Lot lot, int type);
    internal static OsAnswer OsServiceAsk(Sim s, Lot lot);               internal static bool OsServiceLeave(Sim s, Lot lot);
    internal static OsAnswer OsMoverAsk(Sim s, Lot lot, int type, Dictionary<Sim, bool> carriers);
    internal static bool OsMoverLeave(Sim s, Lot lot, int type);
    internal static OsAnswer OsTiedAsk(Sim s, Lot lot);                  internal static bool OsTiedLeave(Sim s, Lot lot);
}
```

`carriers` is the map the unload already builds (Sims that carry or are ridden by another, `UdOdd`); the Alienware's
`VcAsk(Sim, Lot, carriers)` has the same three arguments, so at the fold `VcAsk` calls `OsAsk` for a Sim it does not
handle and acts on `Act` (one line in `CloudedVisitorClear.cs`, written by its owner).

Stubs: package S declares the eight per-type methods as `static partial` hooks in `CloudedOtherSims.cs` with a default
body in `CloudedOtherSimsStubs.cs`; each type package deletes its two stub methods from that file in its own commit (the
only shared-file edit, one hunk per package, no overlap).

### 2.3 The pass (until the fold)

`OsStep`, on the existing clouding tick, modelled on the visitor counter's read-only pass (`RvLot`,
`CloudedVisitorCount.cs:103-150` [verified]): for every loaded lot that is far and unseen by the trigger's own tests
(`RecloudTriggerCore.Far`, `RtSeen`, not pinned, not far-exempt) it lists the holders with the holder tests of
`RtNpcHold`. Then:

1. Any holder with `CqHousehold` true: the lot is left alone (Rodney's rule, first half).
2. Each other holder is asked `OsAsk`. Any `kHold`: nobody on this lot is asked to leave (no visit is ended for nothing).
   `kPass` holders count as hold in this pass (they are the Alienware's; at the fold `VcAsk` owns the lot decision and
   this pass is switched off by `kCloudedVisitorClear`).
3. All `kLeave`: `OsLeave` for each, at most `kCloudedOtherSimsPerRound` (4) Sims per round, one lot per round.
4. The pass never clouds a lot. The trigger clouds it in a later round, when `RtNpcHold` finds nobody
   (a fading body is still a Sim on the lot [verified: `RtNpcHold` skips only destroyed Sims]). A lot one of our exits
   started on is also named in `sOsLeaving` (lot id to round number) and `OsLeavingHolds(lotId)` returns true for the
   round of the exit and the next one; the trigger's owner adds that call at the fold. This is the "never page out in the
   round of the fade" rule twice: once by the body, once by the round number.
5. A started exit that has not removed the body after `kCloudedOtherSimsLeaveMin` (30 sim-minutes) is logged
   `act=failed why=timeout` and the Sim's type is held for the rest of the session on that lot. Nothing is forced.

Time bound: `RecloudTriggerCore.kSliceUs` per tick, as the counter. Seen Sims never leave by fade: every type rule
answers `kHold "seen"` when `!TownieUnseen(s, null)`.

### 2.4 Switches and the log line

| Switch | Default | Meaning |
|---|---|---|
| `kCloudedOtherSims` (`cloudedothersims`) | OFF until game proof, then ON (clouding feature) | on: `OsAsk` answers by type; off: every Sim of these types answers `kHold "off"`, which is today's behaviour |
| `kCloudedOtherSimsHold` | `"genie,service.butler,vehicle,rider,carrier,homeless,tourist,staff.rolehours"` (the types with verdict NOT SAFE in sections 3-6; the services with verdict NOT SAFE other than the butler hold in their own rule, 4.2) | comma list of names that answer `kHold "held back: <entry>"`; one bad type is held back alone by adding its name. An entry is a type name (`service`: all of them) or `<type>.<sub>`: `service.<EA ServiceType>` (`service.butler`, `service.maid`, `service.pizzadelivery`) or `staff.<EA Role.RoleType>`. Whole names, case ignored; other types have no sub-names |
| `kCloudedOtherSimsOwnPass` | OFF | the pass of 2.3 (test driver until the fold) |
| `kCloudedScopeLog` | OFF | section 1.3 |

One line per decision that changes, plus one per exit and return:

`other-sims: type=<TypeName> sim=<name> id=<hex> lot=<hex> act=<hold|leave|left|back|failed|pass> why=<text without newline>`

Queue regex: `^other-sims: type=(none|staff|tourist|paparazzi|deer|raccoon|genie|service|unicorn|vehicle|rider|carrier|homeless|tied) sim=.* id=[0-9A-F]+ lot=[0-9A-F]+ act=(hold|leave|left|back|failed|pass) why=.*$`.
A forbidden line for every queue: `other-sims: .* why=household-touched` (written if `OsLeave` is ever reached with a
household-scope Sim; `OsLeave` asks `CqHousehold` again and refuses).

### 2.5 Requirements, and where each is met

| Requirement | Met by |
|---|---|
| Household, selected, unknown scope exempt | `CqHousehold` in `OsAsk` and again in `OsLeave`; throw = household |
| No lost Sims, jobs, relationships, pregnancies, items, services | per type, sections 3-6; a type that cannot prove it answers `kHold` |
| No doubles | no body is made by us; EA's managers make it and they test `CreatedSim` (per type) |
| No Sim placed on a lot that is not loaded | we place nobody; EA's makers place off screen beside a lot and walk in, which pages the lot in through the existing arrival hooks (`CloudedArrive.cs`, `CloudedVenues.cs:319-337`) |
| No mod data in saves | no record; `sOsLeaving` and the failure memo are memory only |
| Never page in to save | nothing here pages in; a save sees role, pool and service Sims without bodies, which EA writes itself every night |
| Player actions never refused or made to wait | no dialog, no refusal; a player who goes to the lot pages it in as today, and the type's EA manager refills it |
| No value of our types in a frame that sleeps | `OsAsk` / `OsLeave` run on our tick, start EA interactions or alarms and return; no hook of ours wraps an EA method that yields |
| One rule and one log line per type | 2.2, 2.4 |

## 3. Type group 1: role Sims, deer and raccoons, genies (package R)

### 3.1 EA facts (EA 1.69, `Sims3GameplaySystems.il`, line numbers of the dump; all [agent] unless marked)

| Fact | Lines |
|---|---|
| `Role.mSim` is the description; `SimInRole` is `mSim.CreatedSim` | 655405, 655506 |
| `StartRole` (alarm): returns at once while `mIsActive` is true; with no body it makes one (`Instantiate` at `SelectRandomLotForNPCMoveIn`) | 656404, 656427-656436 |
| Base `EndRole`: clears `mIsActive`, restores motives and outfit; no go-home, no destroy | 656625-656695 |
| `RoleManager` pass (every 120 sim-minutes about): **in role hours a role without a body is removed** (`RemoveSimFromRole`) unless a start is pending; outside role hours the role is kept when `IsSimGood` and the giver is null or `InWorld` | 2621384-2621408, 2622019-2622111 |
| `RemoveSimFromRole`: `EndRole`, alarms off, `AssignedRole` null, role outfits removed, giver's `CurrentRole` null, role dropped; no career, household or description change in its own code | 656704-656737 |
| Refill skips descriptions that have a role; a kept role is counted, so no double | 2623108, 2621412-2621443 |
| `OnLoadFixUp` strips a role whose giver id or product version is invalid; the base restore passes `SimInRole` (may be null) to `giver.AddRoleGivingInteraction` | 656341-656389 (throw on null: [inferred], not read) |
| Deer, raccoon (`NPCAnimal`): `EndRole` sends home, then `FadeOut`; start makes a body and picks a new lot; `IsSimGood` is always true; load guards null | 1778210-1778259, 1778684-1778695, 1778275, 1778661 |
| Paparazzi: start, end and load guard a null body | 2434496, 2434773, 2434471 |
| Tourist: an inactive role is "not good" and is removed at any hour | 2276626-2276640 |
| Pianist: `EndRole` passes a null Sim to the giver | 2278138-2278142 |
| Explorer: `SimulateRole` guards null | 2276747 |
| Genie: the description of a lamp genie is in `GenieLamp.mGenieDescription`; the lamp timer queues `ReturnToLamp`; with no body the timer only clears its alarm; `PlayReturnToLamp` has no null check | 2665918, 2666311-2666337, 2666228-2666250 |

Not read by anyone: `Sim.Destroy` against `AssignedRole`, the giver's add/remove interaction code, `InWorld` of a giver on
a clouded lot, role-hours tuning, other role subclasses (bouncer, proprietor, mascot, special merchant, ...), the rest of
the lamp code, `OnFreedFromLamp`.

Ours [verified]: role-giver lots stay loaded (docs/370 §43.5, read in docs/12387 0.5), so staff at work never hold a
lot that could cloud. `ScRoleTick` (`StrayCap.cs:240-274`) already ends a deer or raccoon role over the cap with
`role.RemoveSimFromRole()` and refuses household scope and a busy player (`IsPlayerSim(s) || ScPlayerBusy(s)`).

### 3.2 Rules

| Type | What holds the lot today | Rule | How it leaves | Kept, and where | How it comes back |
|---|---|---|---|---|---|
| `deer`, `raccoon` | body on the lot (`RtNpcHold`); never faded (`UdNoReturn`: `AssignedRole`) | leave when unseen and `!ScPlayerBusy(s)` | `role.RemoveSimFromRole()`: EA's `EndRole` sends it home and fades it (the same call `ScRoleTick` makes) | description in the pet pool (EA) | EA's role refill gives a pool animal a new role, a new body and a new lot |
| `staff`, `paparazzi`, `tourist` = explorer only (`RoleExplorer`), and every role type not named in this table | body on a lot that is not its giver's lot | leave only **outside role hours** (`!role.IsActive`), unseen, next role start at least 60 sim-minutes away, giver null or `InWorld`, every inventory item is an initial object (5.2) | EA fade only: `SetObjectToReset()` then `FadeOut(false, true)` (the two calls of `UdFade`), with no `DsNote` (our return refuses role Sims) | description, household, home, role, job: untouched | EA's `StartRole` alarm makes the body at the next role start; a Sim with a loaded home is also made by nothing else, so until then it has no body |
| the same in role hours | body | **hold** `why=role hours` | - | - | - |
| `tourist` (WA tourist role), pianist | body | **hold** `why=role type` (EA removes the role of a body-less tourist at any hour; the pianist's end passes null to its giver) | - | - | - |
| `genie`, lamp genie (no household) | body | household scope: `CqHousehold` row 12b below; the lot is held | - | - | - |
| `genie`, free genie with a household and a home | body; our return refuses `IsGenie` (`DesimReturn.cs:62`) | **hold** `why=genie` in this release | - | - | - |

Added to section 1.2 as row 12b (package S builds it): no household and `d.IsGenie` = household, code `record`. A lamp
genie belongs to whoever holds the lamp, we cannot read who cheaply, and unknown scope counts as household.

Why not "fade the body, keep the role" for deer and raccoons (the open point from the Alienware): in role hours EA's own
manager pass removes a role without a body within 120 sim-minutes (2621384-2621408), and a body destroyed while
`mIsActive` is true blocks `StartRole` until `EndRole` has run (656404). The end state is the same as
`RemoveSimFromRole` and the way there has one more broken state. So the role is ended the EA way.

Why not `RemoveSimFromRole` for staff and paparazzi: the role is the job. The refill may pick another Sim, and whether it
makes a new description each time was not read; that could grow the town's population on every clouding.

### 3.3 Save, load, second load, load without the mod

- Deer, raccoon: after the exit the save holds a pool description without a role and without a body. That is EA's own
  state between two roles. Nothing of ours is in the save. Same with or without the mod, first or second load.
- Staff, paparazzi, explorer outside role hours: the save holds a role Sim without a body and an inactive role. EA's
  manager keeps such a role outside role hours (see table) and `StartRole` makes the body. Load: `OnLoadFixUp` base
  restore passes a null `SimInRole` to the giver [agent]; **whether that throws is not read**. This is the gate for
  this row: the builder reads 656381-656389 and the giver's method first. If it can throw, the row becomes "hold" for
  roles with a giver and stays "leave" for roles without one (paparazzi guards null, 2434471).
- No record of ours exists, so a load without the mod sees the same save.

### 3.4 Failure cases

| Case | Result |
|---|---|
| Role start fires while the off-hours fade runs | prevented by the 60 sim-minute margin; if it still happens EA removes the role in role hours (staff loses the job): counted `other-sims: ... act=failed why=role lost` by a check one manager pass later (`d.AssignedRole == null`) |
| The refill sends the new deer to the same far lot | the lot pages in through the arrival hook and is held again; bounded by one exit per lot and round. `wildlotskip` (docs/646) and design A step 1 of docs/12387 are the pick-side cures, not built here |
| Deer is the household's target (being watched, fed, hunted for a photo) | `ScPlayerBusy` and the `tied` rule (6) hold it; seen animals never leave |
| `RemoveSimFromRole` throws | caught, `act=failed`, nothing else done; the body and role are as EA left them |
| A role Sim is also a resident of the far lot | it leaves by the fade; the home may cloud; `StartRole` places it at a random lot and it walks to work. It gets no body at its home before the next role start: accepted, noted for Rodney (8) |

### 3.5 Static tests that must fail without the fix (selftest `tools/selftest/othersims-role/run.ts`)

Pure core `OtherSimsRoleCore.RoleAct(type, inHours, minutesToStart, giverNull, giverInWorld, onlyInitialItems, seen, busy)`:
deer and raccoon leave only unseen and not busy; staff leaves only outside hours, margin 60, giver ok, no items;
59 minutes holds; tourist and pianist always hold; genie always holds. Mutants: each condition removed. Source checks:
`CloudedOtherSimsRole.cs` calls `RemoveSimFromRole` only inside the deer/raccoon branch (regex on the file);
it never calls `DsNote`, `UdFade` or `Instantiate`.

### 3.6 Game test

Existing agent commands where they exist (`cloudedborn farstate`, the visitor counter line); new test-only command
`othersims ask <sim id>` (prints the `other-sims:` line without acting) and `othersims lot <lot id>` (runs the pass for one
lot). Repro `othersims-deer` (Appaloosa Plains): wait for `visitor-count` `deer=` or `raccoon=` above 0 on a held lot,
turn the pass on, expect `act=leave` then `act=left`, the lot clouded at least one round later, pool count unchanged
(`straycap` census line), `scriptErrorsMax: 0`, household save untouched. Repro `othersims-role-night` (Bridgeport):
paparazzi or bartender on a far lot outside hours; expect `act=left`, then after the next role start
`AssignedRole` unchanged and a body (`act=back`). Save, load, second load in both; one load in the no-mod Bin state.

### 3.7 Verdict

| Type | Verdict |
|---|---|
| deer, raccoon | **SAFE FOR THIS RELEASE**: EA's own end-of-role path, already used by `straycap`; EA keeps the description and refills |
| staff, paparazzi, explorer outside role hours | **SAFE after one read** (3.3: the null-body load restore); otherwise only roles without a giver |
| the same in role hours | **NOT SAFE**: held. EA removes a role without a body in role hours. Cure (later): a hook on the manager pass that treats our Sims as "start pending", plus a forced `EndRole`; about 2 h of build and its own proof |
| tourist, pianist | **NOT SAFE**: held (role removed at any hour; null passed to the giver) |
| lamp genie | not a case: household scope |
| free genie with a home | **NOT SAFE in this package**: held. One-line cure belongs to the Alienware's occult rule (let `DrDecide` return genies that have a household); needs proof that a re-made genie keeps its occult state |

## 4. Type group 2: service Sims on duty (package V)

### 4.1 EA facts (EA 1.69; S = `Sims3GameplaySystems.il`, O = `Sims3GameplayObjects.il`; all [agent] unless marked)

| Fact | Lines |
|---|---|
| `FindAssignment` tries the active home, then every lot; requests are keyed by lot id | S:404362-404414 |
| Firefighter and babysitter requests have no household test, so they run on NPC lots | S:1809789-1809800, 1772354, 1704325 |
| Maid, butler, repairman, pizza: `NeedsAssignment` has no household test; an NPC lot has them after a family switch [inferred] | S:2099077, 2428711, 3017807, 1759914 |
| Repo man and social worker are armed only for the active household; the alarm does not test again | S:12852, 12346, 12883, 12405 |
| Burglar spawn tests `HouseholdOwnsResidentialLot`; police for curfew go to the lot of an active-household teen | S:2558317, 1161841-1161903 |
| Mail and newspaper: the active Sim's home or `Lot.IsActive` | O:768490-768504, 767014-767032 |
| **`situation.EndService()`** (virtual) does **not** make the worker leave (corrected 2026-12-28, same in 1.67): every override that writes `mDestroyWorkerOnExit` sets it to **false**, so `CleanUp` skips the fade and `MakeSimGoHome`; EA uses it for "stay and socialize". No charge call, no yield seen; a worker body is required (a null `Worker` or `Motives` throws) | S:2100850-2100863, 395525-395558, 395760-395774, 395081, 395508 |
| The body goes only through `Exit`, `OnExit`, `Service.OnAssignmentFinished`, which queues `Sim/DestroyMyself` only when the worker's household is the NPC household, `DeathStyle` is 0 and the situation is not socializing. Any other worker stays on the lot without a service | S:404006-404164, 205141 |
| `ButlerSituation.EndService` skips `UnsetButlerBed` (which `SetToLeave` runs). The butler has no day test: with a recurrent request the rule loops, without one the family loses its butler for good; `kIsRecurrent` is tuning data, not read | S:2429692, 2429633, 2428710 |
| `Service.EndService(desc)` also removes the Sim from the pool: **not used** | S:403472 |
| Non-recurrent requests are cleared when the worker is made; the maid comes once a day; a firefighter is sent again while the fire count asks for it | S:404556-404570, 2099092-2099100, 1772130-1772169 |
| Burglar: goods are in `BurglarSituation.StolenObjects`; only its Leave states settle them; `ReturnAllStolenGoods(sim)` exists | S:701935-701973, 703004-703049, 702824 |
| Repo man destroys each object and lowers the debt as it goes; police holds `mBurglar`; the reaper's `EndService` only enters Leave | S:1757281-1757317, 1166554, 1770255-1770268 |
| A worker's body destroyed from outside: the situation exits, and `CleanUp` reads `Worker.SimDescription` before its destroyed test (null dereference possible [inferred]) | S:304201, 395406-395416, 395510-395512 |
| `Situation.PostLoad` drops only situations that already exited; no test for a missing worker | S:383380-383385 |
| Off duty the description stays in the service pool; `FindSimForAssignment` takes pool Sims without a body and `CreateSim` makes them | S:403319-403325, 405140-405170, 404784 |

Ours [verified]: `DhKeeps` (`DesimRefs.cs:374-392`) keeps the body of any Sim a running situation names, and the script
reason holds the lot (docs/12387 0.6, `scripted=`). A service's `CreateSituation` and `DoRouteToLot` page the lot in
(`CloudedVenues.cs:319-337`, read in docs/12387).

Conclusion from the facts: the body is never removed from outside (the Alienware's inference is confirmed: it exits the
situation through a path that can dereference null). The only safe early end is the situation's own `EndService()`,
only for services with nothing to settle, and only for a worker that `OnAssignmentFinished` then destroys (second
corrected row above).

### 4.2 Rules

A Sim is `service` when `d.IsServicePerson` and `s.Service != null` or a `ServiceSituation` names it as `Worker`
(off duty = `kPass`, the Alienware's). The Sim must be unseen and the lot must have no household-scope Sim (the pass
tests that first).

| Service | Rule | Why |
|---|---|---|
| Any worker below whose household is not the NPC household, whose `DeathStyle` is not 0, or whose situation is socializing | **hold** `why=body would stay` | tested first: `EndService()` would leave the body on the lot without a service (4.1) |
| Maid, repairman, pizza | **leave**: `situation.EndService()`; the body goes through `OnAssignmentFinished` | nothing to settle, no bill without an active household on the lot |
| Butler | **hold** by `service.butler` in the default hold list (2.4) | his recurrence (`kIsRecurrent`) is not read: the rule could loop or the family could lose him for good; his bed is not given back (4.1) |
| Babysitter | leave only when no child, toddler or baby body is on the lot any more (they are the Alienware's and leave first; asked again each round) | EA sends a new babysitter while children are alone: without this order it loops |
| Firefighter | leave only when the lot has no fire (`lot.FireManager` empty; the builder names the read) | EA sends firefighters again while the fire count asks for it; a fire is never left |
| Burglar, police, repo man, reaper, social worker, mail, newspaper, and every service type not named here | **hold** `why=service type` | goods, pairs or debt to settle, or they only serve the player's household, where the lot is never clouded |

How it comes back: EA's service makes a worker from the pool at the next request (4.1 last row). Nothing is kept by us.
A recurrent request (the daily maid of a family the player left) sends a new worker the next day; the existing hooks
page the lot in for it and this rule ends it again when the lot is far and unseen. That is one page-in a day for such a
lot; the cure (skip the assignment for a clouded, unseen, non-household lot) is a later lane and a decision (8).

Lost on purpose: the rest of the NPC household's cleaning or repair on a lot nobody sees. No money moves.

### 4.3 Save, load, second load, load without the mod

After `EndService()` the situation has exited and the worker (NPC household only, 4.2) has `DestroyMyself` queued. A save then holds what EA writes
after any finished service. A save during the leave walk holds a service Sim with a body walking off, as in the normal
game. No record of ours. Same without the mod.

### 4.4 Failure cases

| Case | Result |
|---|---|
| `EndService()` throws or is not overridden as expected | caught; `act=failed`; the type goes to the session hold memo for that lot |
| The worker does not leave within 30 sim-minutes (route fails) | `act=failed why=timeout`; held; EA's own `OnAssignmentFinished` queues `DestroyMyself` for service-household Sims later [agent S:404115-404142] |
| The player goes to the lot during the leave | the lot is not clouded (body, then viewer); the service is over for that visit; the next request sends a new worker |
| Household Sim on the lot (a teen caught by curfew, a household toddler at a neighbour's with a babysitter) | never reached: the lot rule and `CqHousehold` come first; also `HhLinkedNpc` for the worker |
| A situation of a mod (NRaas) with its own `ServiceSituation` child | type not in the leave list: hold |

### 4.5 Static tests (selftest `tools/selftest/othersims-service/run.ts`)

Pure core `OtherSimsServiceCore.Act(kind, seen, childrenOnLot, fireOnLot)`: kinds maid, repairman, pizza leave;
babysitter leaves only with 0 children; firefighter only with no fire; every other kind (including an unknown type name)
holds. The butler's own rule may be written, the hold list keeps him. A worker whose body would stay holds for every
kind (4.2 first row). Mutants: each condition, and "unknown kind leaves". Source checks: `CloudedOtherSimsService.cs` contains no
`FadeOut`, `Destroy`, `SetObjectToReset` or `Service.EndService(`; the kind is taken from the situation's exact type
name, not `is` (a mod's subclass is unknown).

### 4.6 Game test

Repro `othersims-maid`: test household A hires a maid; switch to household B far away (harness family switch on a harness
test save, after `backup-docs.ts`); next morning the maid is on A's lot; expect `type=service ... act=leave`, the maid
gone, the lot clouded a round later, the pool unchanged (`Service` pool count before and after, new test-only command
`othersims services`), `scriptErrorsMax: 0`. Repro `othersims-fire`: a fire on a far NPC lot (cheat object), expect
`act=hold why=fire` until it is out, then `leave`. Save, load, second load, and one load without the mod.

### 4.7 Verdict

| Service | Verdict |
|---|---|
| Maid, repairman, pizza | **SAFE FOR THIS RELEASE** after the game proof above, for a worker in the NPC household: EA's own end call, nothing to settle; any other worker is held |
| Butler | **NOT SAFE**: held by `service.butler` until `kIsRecurrent` is read |
| Babysitter, firefighter | **SAFE** with their condition; the hold before it is bounded (children leave first; a fire ends) |
| Burglar, police | **NOT SAFE**: held. Stolen goods and the police pairing must be settled in order (`ReturnAllStolenGoods`, burglar before police); rare on a non-household lot; the situation ends by itself within about 2 sim-hours |
| Repo man, social worker, reaper | **NOT SAFE**: held. Only on a lot of the player's former household after a switch, or unknown (reaper: `KillSim.Run` not read); each ends by itself |
| Mail, newspaper | not a case: player lots only |

## 5. Type group 3: unicorn, vehicles, riders and carriers, homeless townies (package M)

### 5.1 EA facts (S = `Sims3GameplaySystems.il`; all [agent] unless marked)

| Fact | Lines |
|---|---|
| Unicorn: `UnicornPool.StartSpawnAlarm` arms spawn (08:00, chance 0.5) and despawn (18:00), each only if its handle is invalid, never persisted. No IL caller: it is named in the game's initializer data, so it is armed at every world load [inferred]. The callbacks do not arm again; the alarms repeat daily [inferred] | 675114-675187, 2959507 |
| Unicorn: no "spawned" flag and no stored Sim. `SpawnNPCUnicorn` takes the first pool id and instantiates off screen; `Instantiate` returns an existing body; despawn without a body does nothing | 674665-674758, 2069940-2069945, 674796 |
| Unicorn: the description is an id in the pool and a member of the pet household. `public static UnicornPool.DespawnNPCUnicorn()` queues `UnicornDespawn` (animation, then `FadeOut`) | 671286-671350, 674760, 2191499-2191503 |
| EA bug, not fixed here (naming rule): the despawn callback clears `sSpawnAlarm`, not `sDespawnAlarm` | 675089 |
| Vehicle: `SittingInVehicle.OnReset` calls `Vehicle.GetOut` and `SetObjectToReset`; an owned car can go back to the inventory. No destroy override: a bare destroy only releases the reference; other vehicles may stay on the road [inferred] | 1191685-1191719, 304130-304153, 827791 |
| Rider: `RidingPosture.OnReset` unparents and resets; `BeingRiddenPosture.OnReset` only clears its alarms | 1383198, 1384721 |
| Carrier: `CarryingChildPosture.OnReset` resets itself and the other Sim's posture; neither sets a position; `Sim.DoReset` calls `AttemptToPutInSafeLocation` for a Sim without a parent | 2732210, 1381361, 298093-298131 |
| **`GameObject.Destroy` destroys every object in its containment slots**, and these postures have no destroy override: destroying a horse or a carrier can destroy the other Sim's body [inferred from 78997-79033] | 78997-79033 |
| Homeless: `MakeSimGoHome` does nothing for non-playable ghosts and mummies; `GoToVirtualHome` can divert to a resort tower; `GoToVirtualHomeInternal.Run` has six `FadeOut` sites including the last fallback; no fade for the active household, tourists (`SendTouristHome`) and a chained autonomous action | 323027-323232, 200132-200180, 199425-199809, 199543, 199556, 199596-199669 |
| Inventory: `Sim.Destroy`, `Sim.Dispose` (from 304050) and `Instantiate` move and restore no items; `Instantiate` only calls `AddInitialObjects`. Items go with the body [inferred] | 298218-298346, 2069922-2070200, 2070069 |

Ours [verified]: `UdOdd` (`UnloadDesim.cs:43-49`) keeps every Sim with `s.Parent != null` (in a vehicle, on a horse,
carried) and every carrier. Our unload stash for homeless Sims puts items into the NPC household's shared inventory with
an owner table in memory only (`UnloadDesim.cs:310-328` [agent]; docs/370:1550 says a world quit leaves the items there).
This design does not use that stash for any type.

### 5.2 Rules

| Type | What holds the lot | Rule | Comes back by |
|---|---|---|---|
| `unicorn` | body on the lot from 08:00 to 18:00; non-human, never taken | leave when unseen and not tied (6): `UnicornPool.DespawnNPCUnicorn()`, EA's own despawn, called early | EA's daily 08:00 roll (50 %), as on any day; the pool and pet household keep the description |
| `vehicle` (Sim with a vehicle as `Parent`, driver or passenger) | body in a car on or crossing the lot | **hold** `why=in vehicle` while it lasts; the Sim is asked again under its real type when it is out. After `kCloudedOtherSimsStuckMin` (120 sim-minutes) in the same vehicle on the same lot: `s.SetObjectToReset()` once (EA's reset runs `GetOut`), then asked again next round | not removed by this rule |
| `rider` (Sim on a horse) and the horse | both bodies | the same: hold, then one reset of the **rider** after 120 sim-minutes; never a fade of either while one is in the other's slot | not removed by this rule |
| `carrier` and the carried Sim or pet | both bodies | the same: hold, then one reset of the **carrier** after 120 sim-minutes; the carried one is placed by EA's safe-location step | not removed by this rule |
| `homeless` (`d.Household != null`, household has no home lot, not service household, not pet pool; or `CqHousehold` answered `no-hh`) | body on the lot | leave when: unseen, alive (`!d.IsDead`, not a ghost, not a mummy), not a tourist, no situation (`!DhKeeps`), not pregnant, **every inventory item is an initial object** (below), not in a slot and nothing in its slots. Exit: EA's `Sim.MakeSimGoHome(s, false)`, which for a Sim without a home ends in EA's fade | EA: the description stays in its household; EA instantiates homeless townies again when it needs them [inferred, see 5.4] |

Hard rule for every type in this document, as a test in package S: **`OsLeave` refuses a Sim that has a parent or has a
Sim in a containment slot** (`s.Parent != null || carriers.ContainsKey(s)`), because a destroy takes the slot's Sim with
it.

Initial objects: `OsOnlyInitialItems(Sim)` is true when the inventory is empty or every item's type is one that
`SimDescription.AddInitialObjects` (S:2070069) adds. The builder reads that method and writes the type list as a
constant with the line cite. Anything else (a gift, a stolen object, a book, a harvested plant) = hold `why=items`.
This is the "exclude Sims with items" answer to the stash question: no item of ours is parked anywhere, so nothing can be
missing after save and load. A homeless Sim with items is held until EA's own autonomy sends it home, which loses the
same items in the normal game.

**No reset (package P, 2026-12-28; replaces every "one reset after 120 sim-minutes" in this section).** `Sim.DoReset` can place the
Sim on its home lot while that lot is not loaded (S:297282-297340). Rider: EA's `PushRiderToDismount` after 120 sim-minutes. Carried
child: EA's put-down. Carried pet, driver, passenger: hold. Built in `CloudedOtherSimsPairs.cs`, see
`docs/handoff/clouded-held-p-1228.md`. The next sentences are history.

The stuck resets are in the default hold list (`vehicle,rider,carrier` in `kCloudedOtherSimsHold` means: hold only, never
reset). They are built and tested offline, and turned on per type after game proof.

### 5.3 Save, load, second load, load without the mod

- Unicorn: a pool unicorn without a body is EA's state every night. The spawn alarm is not persisted and is armed by
  the world load; an early despawn changes no stored state (no flag exists).
- Vehicle, rider, carrier: nothing removed. After a reset the Sims stand as after any EA reset.
- Homeless: a homeless townie without a body is EA's state after every `GoToVirtualHome`. The save has no body for it,
  as in the normal game. No record of ours.

### 5.4 Failure cases

| Case | Result |
|---|---|
| Unicorn is being befriended, ridden or adopted by a household Sim | `tied` or `rider` rule first: hold |
| `UnicornDespawn` does not run (queue blocked) | `act=failed why=timeout`, held; EA's 18:00 despawn still comes |
| The reset of a carrier leaves a toddler on the floor of an unseen lot | the toddler is then a child with a home (the Alienware's rule fades it, `UdStart` fades small Sims at once) or homeless (rule above). Seen lots are never touched |
| A vehicle stays on the road after a reset | EA's reset path; an NPC car without a driver is EA's cleanup. Not proven: reason the reset stays held back |
| `MakeSimGoHome` takes the "chained autonomous action" branch and does not fade | the Sim stays; `act=failed why=timeout` after 30 sim-minutes; held for the session on that lot |
| Our `GoHomeHook` (`UnloadDesim.cs:773`) changes the call for a homeless Sim | the builder reads the hook first; if it diverts, `OsMoverLeave` calls `GoHomeOrig` |
| EA never instantiates the homeless Sim again | it stays a description in its household, as every homeless townie EA faded itself. **Not read: which EA code makes homeless townies again** (lot attraction, role refill, parties, phone). Gate for the homeless row: the builder names that code with a line, or the row stays in the hold list |
| The Sim becomes household between ask and leave | `OsLeave` asks `CqHousehold` again |

### 5.5 Static tests (selftest `tools/selftest/othersims-mover/run.ts`)

Pure core `OtherSimsMoverCore`: `UnicornAct(seen, tied)`; `SlotAct(minutesInState, stuckMin, heldBack)` gives hold below
the limit, reset once at it, hold after the one reset; `HomelessAct(seen, dead, ghostOrMummy, tourist, situation,
pregnant, onlyInitialItems, inSlot, hasSlotSim)`. Mutants: every condition; "reset twice"; "fade with a slot Sim".
Source checks: `CloudedOtherSimsMover.cs` contains no `FadeOut(` and no `.Destroy(`; `SetObjectToReset` appears only in
the stuck branch; no use of `SharedFamilyInventory`.

### 5.6 Game test

`othersims-unicorn` (Appaloosa Plains, hour 9, harness sets the spawn chance tuning to 1 in the test package only):
expect the unicorn on a far fishing lot, `act=leave`, `act=left`, the lot clouded a round later, the pool id still
listed, a unicorn again on a later day. `othersims-homeless` (Bridgeport): `visitor-count` shows a homeless holder;
expect `act=left`; `SimDescription.Find(id)` still answers (command `othersims ask`); a homeless Sim given an object by
test command answers `hold why=items`. `othersims-slot`: an NPC rider on a far lot is held, never faded, both bodies
alive after 3 rounds. Save, load, second load, one load without the mod.

### 5.7 Verdict

| Type | Verdict |
|---|---|
| unicorn | **SAFE FOR THIS RELEASE**: EA's own public despawn, no stored state, daily respawn by EA |
| vehicle, rider, carrier: hold while the state lasts | **SAFE** (nothing done); the lot stays for the length of the ride or carry |
| vehicle, rider, carrier: forced end by reset | **NOT SAFE without game proof**: built, held back. Vehicle cleanup and the carried child's place are inferred |
| homeless townie without items | **SAFE after one read** (who makes homeless townies again, 5.4); EA's own go-home fade, no stash |
| homeless townie with items, pregnant, in a situation, ghost, mummy, tourist | **NOT SAFE**: held until EA sends it home itself |

## 6. Type group 4: non-household Sims tied to the household (package M, file `CloudedOtherSimsTied.cs`)

### 6.1 Facts

Ours [agent, `mods/ts3fixes/src`]: `UdTieWhy` (`FarSimRebuild.cs:144`) refuses the fade for any pregnancy, a romance
with a household Sim, a guest or invited Sim, and any Sim while a household phone call runs (`:181-183`); `FqOppTie`
(`FarSimSearch.cs:322-330`) for the target or source of an accepted household opportunity; `HhLinkedNpc`
(`PlayerSims.cs:58` [verified]) for a linked interaction or a shared situation; `FsExcl` (`FarSimShadow.cs:527-575`,
far-Sim only) also refuses boss, co-worker, romance and best friend. A removed resident comes back at its home entry,
with its inventory; buffs and motives are not kept in `DsRec`.

EA [agent, S]: a relationship is between descriptions (2748948, 603316-603322) and survives the body. The pregnancy
object hangs on the description (1372545) with Sim references `mMom`, `mDad` (1371461-1371463); its hourly alarm is added
through the mother's body (1372534) and `HourlyCallback` uses `mMom` without a null test (1373111); `Sim.Destroy` does
not clear the pregnancy (298219-298346); `Sim.OnCreation` calls `Pregnancy.Continue`, which binds the parents and adds
the alarm again (288698, 1372480-1372541). **`Sim.Dispose` up to 304050 is not read.** Opportunities have
`TrySuspendOpportunity`, `TryResumeOpportunity(Sim)`, `mSuspendedSim` (2107470, 2107584, 2105967; bodies not read).
The phone code was not read (O:664095, S:46109).

### 6.2 Rules

A tie is tested only for a Sim that is not household scope by section 1. First hit decides.

| Tie | Rule | Ends |
|---|---|---|
| Linked interaction or shared situation with a household Sim (date, outing, visit, party, group): `HhLinkedNpc` | **hold** `why=tie:situation`; this is household scope while it lasts | when the situation or interaction ends |
| In a phone call with a household Sim (the caller or the called one), not "any call anywhere" as today | **hold** `why=tie:call` | when the call ends (minutes) |
| Invited guest on the way to a household lot | **hold** `why=tie:guest` (it is walking away from the far lot anyway) | at arrival or when the invitation ends |
| Target or source of an accepted household opportunity: `FqOppTie` | **hold** `why=tie:opportunity` | when the opportunity ends; no limit if it has no deadline |
| Pregnant (any father) | **hold** `why=tie:pregnant` | at birth, at most the pregnancy length |
| Relationship only: friend, partner, spouse living elsewhere, family, boss, co-worker | **not a tie for leaving**: `kPass`, why `tie:relationship`; the Sim's own type decides (resident with a home: the Alienware's rule; homeless: 5.2) | - |
| A queued interaction that targets a household Sim, not yet linked | **hold** `why=tie:queued` | when it leaves the queue |

For the Alienware: `OsTieHolds(Sim s, out string why)` is the narrow list above as one call, to be used by `VcAsk`
instead of `UdTied` for the relationship clause (today a household romance alone keeps the body, and so the lot).

### 6.3 Save, load, and the rest

Every "hold" row does nothing, so there is nothing to save. The relationship row removes a body through another type's
rule; relationships are description data and are written by EA.

### 6.4 Failure cases

| Case | Result |
|---|---|
| The player phones a Sim without a body, or invites it | EA makes the body for the visit [inferred: far-Sim ships Sims without bodies today and the same EA path serves them; the phone code is not read]. Open question 3 |
| A partner of a household Sim loses buffs and motives with the body | as for every resident the unload fades today (`DsRec` keeps neither); known, not new |
| An opportunity without a deadline holds a far lot for good | counted in the log (`act=hold why=tie:opportunity`), reported; the cure is EA's suspend and resume once their bodies are read |
| A pregnant NPC is held on a far lot up to three sim-days | accepted for this release; a frozen pregnancy (alarm on the body) is worse |

### 6.5 Static tests (selftest `tools/selftest/othersims-tied/run.ts`)

Pure core `OtherSimsTiedCore.Tie(linked, inHouseholdCall, guest, opportunity, pregnant, queuedOnHousehold,
relationship)` returns the first tie; only `relationship` passes. Mutants: each tie removed; "relationship holds";
"any call holds" (the old wide rule) must fail a case where a call runs between two other Sims.

### 6.6 Game test

`othersims-tied`: the household Sim's partner lives on a far NPC lot: expect `act=pass why=tie:relationship` and the
lot clouded after the partner left by the resident rule; relationship value equal before and after (existing
relationship read command), also after save and load. A date in progress with the partner sent to a far lot by test
command: `act=hold why=tie:situation`. A pregnant NPC: `hold why=tie:pregnant`, the baby is born on time.

### 6.7 Verdict

| Tie | Verdict |
|---|---|
| Relationship only | **SAFE FOR THIS RELEASE**: nothing body-level is tied to it; the leave itself is another type's proven rule |
| Situation, call, guest, queued interaction | held by design: household scope while it lasts, minutes to hours |
| Pregnant | **NOT SAFE**: held. Needs `Sim.Dispose` read and a birth for a Sim without a body |
| Opportunity target | **NOT SAFE**: held, possibly without limit. Needs EA's suspend and resume bodies read |

## 7. Pre-mortem (it failed in the game; why?)

1. A staff Sim lost its job: its role start fired during our off-hours fade, EA found an active role without a body.
   Guard: 60 sim-minute margin, `act=failed why=role lost` check, repro `othersims-role-night` over a role start.
2. A role Sim with a giver broke the load: null passed to the giver at `OnLoadFixUp`. Guard: gate read in 3.3 before the
   row ships; no-mod load in the repro.
3. A lot paged in and out all day: the refill sent the next deer, or the daily maid, to the same lot. Guard: one exit
   per lot and round, the counter line shows `left` per lot per day; queue fails above 6 per lot and sim-day.
4. A toddler or a rider was destroyed with its carrier or horse. Guard: the slot rule in `OsLeave` (package S test), no
   `FadeOut` in the mover file, mutant "fade with a slot Sim".
5. A Sim of the player was treated as an NPC: died on a far lot, or was between households. Guard: section 1.4 cases
   each with a test; `OsLeave` asks again; forbidden log line `why=household-touched`.
6. Homeless townies slowly vanished from the town: nothing instantiated them again. Guard: the 5.4 gate; the repro
   compares the count of homeless bodies over 3 sim-days with the pass on and off.
7. The lot was paged out in the round of the fade and the fade alarm fired into an unloaded lot. Guard: a fading body
   is a holder; `OsLeavingHolds` for two rounds.
8. `EndService()` on a mod's situation subclass did something else. Guard: exact type names only.
9. The narrow household test let a throw through. Guard: one try block around all reads, `threw` = household, mutant.
10. The pass cost time each tick. Guard: `kSliceUs` bound as the counter, `max-us` in the counter line, one lot per round.
11. The unicorn's alarm state: an early despawn plus EA's alarm bug (675089) left no despawn alarm. EA's bug exists
    without us; our call does not touch the handles [agent]. Repro runs two sim-days.
12. Our own pass and the Alienware's `VcAsk` both acted on one lot after the fold. Guard: `kCloudedOtherSimsOwnPass`
    stays OFF in every shipped ini; with `kCloudedVisitorClear` on, the pass does not run (test in package S).

## 8. Types that are not safe for this release, and decisions for Rodney

Held (the lot stays loaded while the state lasts), with the reason and the cure:

| # | Type | Why | How long it holds | Cure, effort |
|---|---|---|---|---|
| 1 | Role Sims in role hours (paparazzi, staff away from their giver, explorer) | EA removes a role without a body in role hours | the role hours of the day | hook on the manager pass plus forced `EndRole`, 2 h build and a game proof |
| 2 | Tourist, pianist | role removed at any hour; null passed to the giver | while on the lot | the same hook; tourist also needs `SendTouristHome` read |
| 3 | Free genie with a home | our return refuses genies | while on the lot | the Alienware's occult rule plus one line in `DrDecide`; proof that the genie state survives |
| 4 | Burglar, police, repo man, social worker, reaper | goods, pairs, debt | until the situation ends itself (about 2 sim-hours) | ordered end (`ReturnAllStolenGoods`, burglar before police), 1.5 h plus repro |
| 5 | Forced end of a ride, carry or vehicle state | vehicle cleanup and the child's place are inferred | the ride or carry | built, held back; one game proof each |
| 6 | Homeless townie with items, pregnant, in a situation, ghost, mummy | items go with the body; pregnancy alarm is on the body | until EA sends it home | item sidecar is refused by "no mod data in saves" unless items are re-made from a readable file: own design |
| 7 | Pregnant NPC | alarm on the body, `Sim.Dispose` not read | up to three sim-days | read, then a birth without a body |
| 8 | Opportunity target | EA suspend and resume not read | until the opportunity ends, maybe never | read 2107255-2107700, then allow |

Decisions:

1. Types 1-8 ship as "held" in the release? Recommended: yes; each holds one lot for a bounded time except 8.
2. A role Sim that lives on the far lot gets no body at home until its next role start (3.4). Recommended: accept.
3. An NPC household's cleaning, repair or babysitting on an unseen lot is cut short. Recommended: accept (no money moves).
4. Later lane: skip service assignments and animal lot picks for clouded, unseen, non-household lots (pick side), so
   nothing pages such a lot in. Recommended: yes, after the release.
5. Section 1.2 row 12: a dead Sim whose grave has household id 0, or has no grave, counts as household. That keeps
   world-file graveyard ghosts as holders at night. Recommended: keep (the player's dead are never guessed).

## 9. Build packages

Four packages. S first; R, V and M branch from S's commit and touch only their own new files plus one hunk each in
`CloudedOtherSimsStubs.cs` (deleting their own stub methods). Nobody edits `CloudedVisitorClear.cs`,
`CloudedVisitorClearCore.cs`, `CloudedRecloudTrigger.cs`, `FarEvent*.cs`, `CloudedSave*.cs`, `PlayerSims.cs`,
`UnloadDesim.cs`, `DesimReturn.cs`. No counter slots (log lines only, as the visitor counter). Switches as in 2.4,
all OFF until game proof.

| Package | Branch | New files (owner) | Brief |
|---|---|---|---|
| **S** shared, first | `feature/clouded-other-sims-s-1228` from this head | `CloudedScope.cs`, `CloudedScopeCore.cs`, `CloudedOtherSims.cs`, `CloudedOtherSimsCore.cs`, `CloudedOtherSimsStubs.cs`; the four tunables in `Instantiator.cs` and their ini rows (the only package that edits shared files); `tools/selftest/cloudscope/`, `tools/selftest/othersims/`; agent commands `cloudscope`, `othersims ask|lot|services` | Sections 1 and 2 with the exact signatures of 1.1 and 2.2, row 12b of 3.2, the slot rule of 5.2, `OsOnlyInitialItems` (read S:2070069 first), `OsLeavingHolds`, the pass of 2.3 behind `kCloudedOtherSimsOwnPass`, the log lines and regex cases. All eight type hooks are stubs answering `kHold "not built"`. Verify before building: the [inferred] rows of 1.4 marked "same call" (read `Household.Remove`/`Add` callers for death, birth and adoption). About 2 h. Push the commit hash to the three others |
| **R** roles | `feature/clouded-other-sims-r-1228` from S | `CloudedOtherSimsRole.cs`, `CloudedOtherSimsRoleCore.cs`, `tools/selftest/othersims-role/`, repros `othersims-deer`, `othersims-role-night`, queue `clouded-other-sims-r-1228.json` | Section 3. Read first: 656381-656389 and the giver's `AddRoleGivingInteraction` (gate of 3.3), `Sim.Destroy` against `AssignedRole`, how to read the next role start time. Deer and raccoon first (own commit), then the off-hours row. About 1.5 h |
| **V** services | `feature/clouded-other-sims-v-1228` from S | `CloudedOtherSimsService.cs`, `CloudedOtherSimsServiceCore.cs`, `tools/selftest/othersims-service/`, repros `othersims-maid`, `othersims-fire`, queue `clouded-other-sims-v-1228.json` | Section 4. Read first: that `EndService()` of the four leave kinds does not yield and what `mDestroyWorkerOnExit` holds; the fire read for a lot. Exact situation type names only. About 1.5 h |
| **M** movers and ties | `feature/clouded-other-sims-m-1228` from S | `CloudedOtherSimsMover.cs`, `CloudedOtherSimsMoverCore.cs`, `CloudedOtherSimsTied.cs`, `CloudedOtherSimsTiedCore.cs`, `tools/selftest/othersims-mover/`, `tools/selftest/othersims-tied/`, repros `othersims-unicorn`, `othersims-homeless`, `othersims-slot`, `othersims-tied`, queue `clouded-other-sims-m-1228.json` | Sections 5 and 6. Read first: which EA code instantiates homeless townies again (gate of 5.4), `GoHomeHook` for a homeless Sim, the phone call read for `tie:call` (who is in a call with a household Sim). Unicorn first (own commit). About 2.5 h |

Every package: correctness queue (BP 10 min, switch read-back, `scriptErrorsMax: 0`, household-save-untouched,
`gateBranch`), `regexCases` for the two regexes of 1.3 and 2.4, dry-run, build registered as
`fixes.clouded-other-sims-<s|r|v|m>-1228`, EA 1.69 and Steam 1.67 line numbers both (this document cites EA 1.69 only),
new inferences into docs/51, PLAN.md row. Game runs (separate, after the fold with the Alienware's branch): 7 repros
of about 10-15 min each plus save, load, second load and one no-mod load per package: about 3 h of machine time.

## 10. Static review (of this design against the rules; the builders repeat it on their diffs)

| Rule | Check | Result |
|---|---|---|
| Household, selected, unknown scope exempt | `CqHousehold` first in `OsAsk`, again in `OsLeave`; throw, no active household and non-live state = household | met by design; S test |
| `IsPlayerSim` unchanged | no edit of `PlayerSims.cs`; file hash in the selftest | met |
| No mod data in saves, no sidecar needed | no record survives a tick except memory-only memos (`was-hh`, `sOsLeaving`, failure memo) | met |
| Never page in to save | no page-in anywhere in the design | met |
| No Sim placed on an unloaded lot | we make and place no body | met |
| Player never refused or made to wait | no dialog, refusal or wait | met |
| No own-type value in a sleeping frame | all calls from our tick; `EndService`, `RemoveSimFromRole`, `DespawnNPCUnicorn`, `MakeSimGoHome` return without yielding [inferred for `EndService`: package V reads it] | open for V |
| Fade and page-out never in one round | body holds; `OsLeavingHolds` two rounds; the pass never clouds | met; needs the trigger owner's one line at the fold |
| One rule, one log line, one hold-back name per type | 2.2, 2.4 | met |
| Switches default OFF | 2.4 | met |
| No doubles | EA makers test `CreatedSim` / `AssignedRole` [agent 2069940, 2623108] | met for role, unicorn, service pool; homeless: gate 5.4 |
| EA code not committed | line numbers and names only | met |
| Not reviewed | Steam 1.67 line numbers; NRaas (Register, StoryProgression, Overwatch) reactions to early role ends and despawns | open, package S notes docs/386 |

## 11. Inferences to move into docs/51 (first builder)

1. EA removes a description from its household at death before the ghost body is destroyed (1.4).
2. Birth, adoption and moves change households inside one call without a yield (1.4).
3. `StartSpawnAlarm` is called from the initializer data at every world load; its alarms repeat daily (5.1).
4. `FadeOut(false, true)` destroys the body (all types).
5. Items in a Sim's inventory go with the body; EA keeps none for NPCs (5.1).
6. EA instantiates homeless townies again by itself (5.2, gate).
7. The base role restore at load can throw on a null body (3.3, gate).
8. Maid, butler, repairman, pizza run on NPC lots only after a family switch (4.1).
9. A fading body counts as "on the lot" until destroyed (2.3).
10. The phone path makes a body for a called Sim without one (6.4).

### 11.1 Package S as built: differences from this design (2026-12-28)

- The slot rule in `OsLeave` refuses every Sim in a slot, so the 120-minute resets of 5.2 (vehicle, rider, carrier) cannot start. They
  stay in the hold list.
- `OsOnlyInitialItems` counts the inventory against what `Sim.AddInitialObjects` (S:291858) gives a new body now (type, count, grant
  condition; `OtherSimsRoleCore.Given`). Any book, cane, umbrella, broom, unlock and future item still holds. Not seen: state kept on an item.
- The "same call" rows of 1.4 are not closed for death (`KillSimExecute` sleeps after `Remove`) and for
  `NeighborAdoption.FinishAdoption` (a sleep before `Add`).
- `OsLeavingHolds(Lot)` is the trigger's form of `OsLeavingHolds(ulong)`: null = free, else a reason that ends in `(retry)`; a throw
  refuses the lot.

## 12. Open questions

1. Alienware: exact signature and return type of `VcAsk`, and whether it applies `UdOdd` as a whole (then the
   relationship clause of `UdTied` must be replaced by `OsTieHolds`). Will the trigger call `OsLeavingHolds`?
2. Alienware: is the free genie with a home taken by the occult rule (verdict 3 in section 8)?
3. Phone and invitations for Sims without a body (not read; O:664095, S:46109).
4. `Sim.Dispose` before 304050 (pregnancy, role).
5. Does `InWorld` of a role giver stay true on a lot that is clouded? Giver lots stay loaded today, so not needed now.
6. Ghosts (non-playable, from NPC graves) and imaginary friends are in nobody's list; here ghosts are held
   (`homeless` rule: not alive) and imaginary friends are held by `UdNoReturn`.

## 13. Handoff

State at the last commit of this branch: design complete for the four groups; no code, no build, no queue, no game
run, no gate. The four static agents ended at their context limit with the gaps named in "not read" above. Nothing of
this is in PLAN.md yet (the first builder adds the row with package S). No background run is alive.

## 14. Item id probe (package I, 2026-12-28, built, NOT RUN)

Question: do objects inside a shared family inventory keep their object id over save, load, save, load? The homeless leave
rule depends on it. `Fixes.ItemIdCheck` (`ItemIdCheck.cs`, pure part `ItemIdCore.cs`) is called only by `reflect_call` from
repro `itemid-saveload-bp`; queue `itemid-saveload-1228-ea169` (RUN FIRST). `put` adds three tomatoes (a stack), a goldfish
and an emerald to the empty shared inventory of one non-household family; `print` is read-only.

- Answer: the end of the two `itemid: result` lines, "ids stable" or "ids changed". Both are a pass.
- Fail: a missing line, a control id that changed, items that vanished without a new one, or no real load in between.
- Control: three objects of the active household's lot, doors first. Their ids are kept (docs/344 §2.2).

Pre-mortem (the job gave a wrong or no answer; why?)

1. The load did nothing and the same objects were read again. Guard: the control object must be another managed object.
2. The static list did not live through the load. Then items=0, "no answer (no list)", FAIL. That statics live on is stated
   in `CloudedCarry.cs`, not measured here [inferred].
3. A control object was removed before the save. Doors are taken first; the job fails, it does not answer wrongly.
4. EA empties the family inventory at load: "items gone", FAIL. That would be a finding of its own; read the item lines.
5. No other family has a home and an empty shared inventory in Baseline-BP: `put` refuses and the job fails.

Static review: no switch, no hook, no caller in play. `put` refuses the active household, special households and any family
with a player Sim; a Sim that cannot be read counts as player. It writes only the scratch saves Repro-ItemId1 and 2.
Families whose Sims all have no body are accepted, since no Sim is there to test. No teleport and no faked result.

## 15. recloud-first asks further lots (2026-12-30, harness only, NOT RUN in game)

Change (9fd9a51ee9, carried from 50c6dc0ba8): when the re-cloud of the first pick is refused, `recloud-first` asks up to
4 further lots one by one (`tools/harness/save-matrix.ts:112-139`): homes `recloud-would` accepts, then community lots.
Why: a removed resident with GoHome kept the picked lot (household cancel), and that one refusal ended every case.

### Pre-mortem (the test passed, yet the save is broken; how?)

1. The first lot can never be re-clouded (the product fault the refusal shows) and a later lot passes. The verdict is
   then PASS and does not name the refusal. Catch: only the log line `recloud-first: refused (n): ...`. Read it in every
   run; a household refusal that repeats is a finding of its own, not noise.
2. The lot that passes is a community lot with no Sim near it. `objects>=1` proves a lot with objects went out, not that
   a household home did. Catch: the PASS line names the lot; compare it with `list_lots`.
3. `other-left` accepts an `act=left` line of any lot (`save-matrix.ts:87`), so the Sim that left need not belong to the
   lot that went out. True before this change; more likely now. Catch: compare the two `lot=` values in the log.
4. An ask that times out leaves its job running; the next ask waits while the mod answers busy, and the first lot may go
   out unreported. This cannot make a PASS: the PASS needs the next ask's own `recloud out` answer.

### Static review (diff b687877be2..9fd9a51ee9 and the code it calls)

- PASS still needs `recloudFree` ok, which needs `^recloud: recloud out lot=... objects>=1` (`save-matrix.ts:111`, `:138`).
  All refused gives `FAIL: hollow repro` with every reason, and no case runs (`:1274-1283`).
- Bound: at most 5 asks (first pick and `RECLOUD_MORE` = 4), each at most 180 s; each listed lot once (`shift`).
- `list_lots` gives decimal ids, `household` only when set, `type` `community:...`
  (`mods/ts3agent/src/plugin/Handlers/ControlHandlers.cs:289-308`, `Util.cs:28`); `BigInt` and the hex padding match.
- `recloud-would:<id>` is read only and answers `... accept` or `... refuse <why>`
  (`mods/ts3fixes/src/CloudedRecloud.cs:2934-2941`, `RcHomeRefusal` `:3329-3340`, refuses the active household).
- `recloud:<id>` goes through `RcOutList` to `RcOut` (`CloudedRecloud.cs:3112`, `:3147-3170`), so the product's own
  refusals apply to community lots too. The household cancel text is `CloudedFrozenPageOut.cs:546`.
- `recloud pick lot=` is written at `CloudedRecloud.cs:3411`. The harness takes the last one in the log tail; a stale
  one only skips or repeats one lot, never changes the verdict rule.
- Self-check (`save-matrix.ts:463-471`) covers pick skipped, second lot passes, all refused. Not covered: the bound of 4,
  the `recloud-would` filter for household homes, the order homes before community.
- Result: no fault that gives PASS without a lot out. The limits are pre-mortem 1 to 3. Not run in game.

## 16. Save matrix asked for a line that cannot appear (2026-12-30, `bugfix/othersims-matrix-keepline-1230`, harness only, NOT RUN)

- Cause [verified]: `RecloudCore.Unchanged` returns false (docs/370 §75.10), so every re-clouded lot is a page row and `RcSaveLoad` pages it in before a save. `recloud save keep` is never written.
- Second fault [verified]: no job armed the Sims-gone-at-load census, so the reload case failed with "save_census gave no armed counter".
- Fix: queue `othersims-savematrix-rerun1-ea169-1230` requires `recloud save page-in`; `save-matrix.ts` arms `sim_gone_load` and re-clouds before the reload case's ON save, failing by name when no lot is out. No shipped code, switch or default changes.

### 16.1 Static review

- Diff: `tools/harness/save-matrix.ts`, the new queue, docs. Test-only; no game-side code. The re-cloud runs only with `recloud-first` set and reuses the put-out step the run already starts with.

### 16.2 Pre-mortem

- No lot can be put out again after the save (visitor, reservation): the job fails by name, not hollow.
- Only the reload case re-clouds; the other cases still save with the lot already paged in.
- The clouded lot's objects are not compared after reload (open).
- Also (triage of chain142): `recloudFirst` counted a re-cloud still running at 180 s as refused and asked another lot, so a late success was lost. Now waits 600 s, and a job still running then fails the case with no further lot asked (self-check added). Job timeout 40 min still covers it.

## 17. The EA pin was a Steam build (2026-12-30, chain141, NOT RUN)

- [verified] `ts3native.asi.clouded-sims-join-1228-ea169` (c9c06b09679e) holds the Steam host refusal string and no EA string: built without `/DTS3A_TABLE`. On EA it logs `SKIP all` and nothing runs.
- Replacement `ts3native.asi.clouded-sims-join-1228r2-ea169` (300c6566e4e0): same native source (`git diff ccf3d9c8f -- native` empty), `CL=/DTS3A_TABLE`, holds `EA app 1.69.47`, no Steam string; `ts3addr-check.ts` ok. Repinned: `kinds`, `kinds2`, `savematrix-rerun1`. The superseded `othersims-savematrix-ea169-1229` keeps the old pin and is now refused.
- Guard (`queue.ts` preflight): launch or queue `edition` ea with a Steam asi fails "Steam asi on EA launch"; steam with an EA asi fails "EA asi on Steam launch". Selftest cases in `queue.ts --self-check`. Static review: reads the pinned file only; `tested` and `none` skipped; no shipped code or switch changed.
- Pre-mortem: a queue without `edition`, run without `TS3_LAUNCH`, is not checked; an asi older than the host-name refusal line (EA builds before 2026-11-15) would read as Steam.

## Handoff: forcing the situation for the save matrix (2026-12-30, branch bugfix/othersims-place-1230)

Not built. No harness code changed. The HOLD on `tools/harness/queues/othersims-savematrix-rerun2-ea169-1230.json` stays.

### Facts

- `visitorclear make` and `put` are not on this branch (they are on `dev/bugfix/cvl-make-pick-1230`) and not in the pinned `ts3fixes.package.clouded-sims-join-1228r4-ostest-ea169` (no `VcPut` name in the decompressed assembly).
- The pinned package has `CbIndex`, `RcIsOut`, `PlHeld`, `FarLotExempt`, `RtSeen`, `CldDist`, `RtOutM`, `RtCamM`, `OsDeathPass` and `CqHousehold`. The pinned agent `ts3agent.package.clouded-sims-join-1228r3-ea169` has `PlaceSim`, `ListSims`, `CameraView` and `ReflectCall`. No new build is needed for these.

### Proposed setup step (between recloud-first and otherLeft in `tools/harness/save-matrix.ts`)

1. Pick an NPC from `list_sims {scope:"world"}`: in world, not selectable, not in `list_sims {scope:"household"}`, human, teen or older.
2. Move it with `place_sim {sim, x, z}`. `reflect_call` reaches private statics, and a string argument `@obj:<object id>.LotCurrent` resolves to the lot.
3. Read back, all required, else HOLLOW with the reason:
   - `CqHousehold(@obj:<npc>, null)` is false (true covers household and unknown scope).
   - `LotCurrent.LotId` is the target and is not the recloud-first lot.
   - `CbIndex(id)` is -1; `RcIsOut(id)` and `PlHeld(id)` are false.
   - `FarLotExempt(lot)`, `RtSeen(lot)` and `OsDeathPass(lot)` are false.
   - `CldDist(@obj:<household sim>.Position, lot) >= RtOutM()` for every household Sim in the world.
   - Camera: `reflect_call Sims3.SimIFace.CameraController.GetTarget` and `GetPosition`, x/z distance to the Sim minus 91 m >= `RtCamM()` (91 m is the 64 x 64 lot diagonal).

### Open

- Where x/z of an empty target lot comes from: `list_lots` returns no position. Check either an indexer path to the lot in `ReflectHandlers.ResolveOwner`, or the lot teleport in `setup_sims` (`ReproHandlers.SetupSimsAt`).
- Self-check cases (good, household Sim, clouded lot, no answer), one `// mutant:` row per guard, then the queue HOLD.

### Pre-mortem

- The Sim routes home before the own pass runs (120 s harness quiet): read back again when the wait starts; a Sim that is gone makes the job HOLLOW.
- A household Sim is routing toward the lot: the far check above uses positions only, so the product may keep the lot and `otherLeft` reports hollow.
- No loaded lot is far enough in the world: HOLLOW, not FAIL.

### Static review

Read from source only, not run in game: `OsPass`, `OsFarUnseen`, `OsMayClear`, `PlaceSim`, `ReflectCall`, `ConvertTo`. The argument resolution and the Vector3 result shape are inferred.

### Open question settled (source read only)

`place_sim` x/z comes from `reflect_get Sims3.Gameplay.Core.LotManager.AllLots[n].Position`: the path indexer takes any enumerable, and the same path without `.Position` passes the lot to the product predicates. No new build. Not used: `setup_sims` takes a lot by name only together with `near` or x/z, and `camera {lot}` would move the camera that the far check reads.

### Built (NOT RUN in game)

`placeOther` in `tools/harness/save-matrix.ts` runs between recloud-first and `otherLeft`; a failed step is a HOLLOW `other-place` row. Self-check and the queue dry-run passed; the queue HOLD is removed. Mutant rows added, mutants not run.

Inferred until a game run: `Lot.Position` lands the Sim on the lot; the `{x,y,z}` shape of a Vector3 answer; the `@obj:` and `AllLots[n]` argument resolution; `null` for the `out` parameter of `CqHousehold`; a 64-bit lot id read as a JSON number matching its `list_lots` string by rounding; the Sim is still there when the own pass runs (no second read-back at that time).

## 18. The placed tourist was held by the shipped hold list (2026-12-30, `8fc6050806`, harness only, NOT PROVEN IN GAME)

`16e98d136f..8fc6050806` changes `tools/harness/save-matrix.ts`, adds the queue `othersims-savematrix-rerun3-ea169-1230`, and adds the rerun2 result rows. No mod code, shipped switch or default changes.

- `placeOther` now places a tourist with the agent's `os_role` on the chosen lot, in place of picking a world NPC and `place_sim` (this supersedes steps 1 and 2 of the handoff above).
- `holdWithoutTourist` takes `tourist` out of `kCloudedOtherSimsHold` for the run, reads it back, and restores it after the cases or on an uncaught error.
- The raw answers for `kCloudedOtherSims` and `kCloudedOtherSimsOwnPass` are logged after set, after `placeOther` and at the end.

Verified: the shipped list holds `tourist` (`Instantiator.cs:1205`); the run of 2026-12-30 09:06 UTC (build `16e98d136f+dirty`) was hollow in `other-left`, and both switches were reported "not on at the end" (`docs/data/results/2026-12-30-save-matrix.md`). Inferred (chain197 triage, not rechecked here): the hold list is why the placed tourist stayed.

### 18.1 Pre-mortem (how the test can still mislead)

- The tourist is held again: the list change did not reach the pass, or another hold word or predicate applies to it. `other-left` then reports hollow, which says nothing about the product.
- A PASS shows a tourist leaving with `tourist` taken out of the list. The shipped list still keeps tourists, so it does not show that a tourist leaves in a release.
- The two switches did not read True at the end of that run. The cause is open; the raw values are only logged. If they were off during the cases, the cases did not test the feature.
- A killed harness process does not restore the list; the changed value lasts as long as that game process.

### 18.2 Static review

- `tools/harness/save-matrix.ts:121`: an unread list is not written; the change is read back and a mismatch makes the job hollow.
- `tools/harness/save-matrix.ts:138`: restore on an uncaught error; `:1544`: restore after the cases, a failure is its own `hold-restore` row.
- `tools/harness/save-matrix.ts:211`: a lot from `os_role` other than the target is hollow.
- Read from the diff only. Self-checks and mutant rows are in the file; mutants were not run for this section. Not proven in game.

## 19. The matrix now follows the placed Sim and its lot (2026-12-30, harness only, NOT PROVEN IN GAME)

`tools/harness/save-matrix.ts` changes, and the queue `othersims-savematrix-rerun4-ea169-1230` replaces rerun3:

- `other-left` counts only the placed Sim leaving the placed lot, in lines after the placement. A hold over 60 s places again on another lot.
- The placed lot is clouded before the first case and before the ON save (the same lot again on a refusal, objects at least 1).
- The stable objects of that lot and the Sim's household are compared after reload. No stable object is HOLLOW; a Sim gone from its household FAILs.
- Both switches must read `True` after the placement, after the leave and before each case.
- The travel case is out of the queue and the claim (`release-0-trip-smoke` covers the trip).

Claim on PASS: a far, unseen lot with a tourist lets the Sim leave, is clouded and saved, and its stable objects and the Sim's household membership survive the reload.

Open: why the switches read not `True` at the end of chain197 is not known. `os_role` always picks the first tourist, so a held Sim is moved, not replaced; another Sim needs a new agent package.

### 19.1 Pre-mortem (how the test can still mislead)

- The only stable objects may be fixed build objects; they show the lot's records survive, not every item.
- A tourist may leave the game for its own reasons; the household check then FAILs without a product fault.

### 19.2 Static review

- Read from the diff only. `save-matrix.ts --self-check` covers the placed-Sim filter, the retry on the same lot, the census and Sim checks, and the switch check. Mutants were not run. Not proven in game.

## 20. The placed Sim no longer depends on a tourist being in town (2026-12-30, `fc53a398a5`, test agent and harness, NOT RUN in game)

Rerun4 was hollow: `os_role` found no tourist (`docs/data/results/2026-12-30-save-matrix.md`, 12:25 UTC). This section supersedes the tourist-only placement of sections 18 and 19. No product mod code, shipped switch or default changes.

- `mods/ts3agent/src/plugin/Handlers/OsRoleHandlers.cs`: `os_role place` takes `skip` (ids of refused candidates), and its hollow answer carries the candidate counts.
- `tools/harness/save-matrix.ts` (`placeOther`): the placed Sim is a staff role Sim, a tourist when no staff Sim passes. A candidate is accepted only if `OtherSimsCheck` says the product lets it leave; each refused one is logged.
- `holdWithoutTourist` takes `tourist` and `staff` out of `kCloudedOtherSimsHold` for the run and restores the list after the cases.
- Queue `othersims-savematrix-rerun5-ea169-1230`: new agent package `ts3agent.package.othersims-tie-1230-ea169`; asi, ini and the `kCloudedOtherSims` test fixes package as rerun4.

### 20.1 Pre-mortem (how the test can still mislead)

- A PASS is for a hold list without `tourist` and `staff`. It does not show that either leaves in a release.
- It proves the role Sim exit only. A plain resident of another household is held by the test pass and stays unproven.
- No candidate passes (none in town, all refused, or 24 Sims tried): the job is hollow and says nothing about the product.
- A refused Sim stays on the lot it was put on. One candidate per lot keeps it from holding the next try.
- A killed harness process does not restore the list; the changed value lasts as long as that game process.

### 20.2 Static review

- `OsRoleHandlers.cs`: `skip` and the returned `id` use the same `ToString("X")` form; household and selectable Sims are still excluded before the skip test; held types are still never picked.
- `save-matrix.ts` `placeOther`: at most 24 skipped Sims and 600 lot indexes; an `os_role` error drops that role, so the loop ends.
- Read from the diff only. Mutants were not run for this section. Not proven in game.

## 21. The tourist leaves, the lot goes out, the save reloads (2026-12-31, Steam 1.67, PASS)

Run on a played Bridgeport save with a Steam 1.67 build of this branch, `kCloudedOtherSims` and `kCloudedOtherSimsOwnPass` on for the test. The build also held the cancelled-newspaper fix (#2309) and the household walk fix (#2324).

| Job | Result |
|---|---|
| reload: saves with the fixes off and on, both loaded | PASS. The placed tourist left (`act=left why=off the lot`), its lot of 89 objects went out, objects and Sim record equal after the reload |
| control, identical | PASS, 3 of 3 cases |

Five faults of the test had to go first. No product code changed for them.

- The target lot could be one the household itself refers to (a science lab and a subway). It can never go out. `placeOther` now asks `RcPickOk` first.
- Role Sims of a played town carry books, umbrellas and cameras, and 5.2 keeps such a Sim. EA hands them out itself (`Sim.SeedNPCInventory`, `Photography.OnSkillAddition`). `os_role` with `strip` takes them from the placed Sim.
- `os_role` took only young adults; adults hold the same roles.
- A tourist that goes home is no longer in a household: EA ends the role and packs the Sim into a `MiniSimDescription` (`SendTouristHome`). `simHome` looks there too. A Sim with no record at all still fails.
- A page-in put off until after the save (`rc-fail`, then `census=equal`; docs/405) counted as "was not out". The save wrote the lot from its page, so `assertPagedIn` takes `recloud save paged ... page=N` as well, and rerun5 forbids `threw` only, as the other queues do.

Not shown: a staff role Sim (30 of 38 role Sims were on duty at 12:00, none was free), a resident of another household, EA 1.69. In a played Icopolis save 27 of 39 role Sims carried a book, 20 a camera and 17 an umbrella, and 5.2 keeps each of those; the feature acts rarely there.
