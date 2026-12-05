# 948. NRaas stability sweep: errors, resets and stuck Sims with NRaas in the stack, and by-name checks that miss mod subclasses

2026-12-04. Question: with the NRaas mods most players use (Overwatch, ErrorTrap, StoryProgression, Traffic, Register,
MasterController), do our runs show script errors, resets or stuck Sims where NRaas code is in the stack or acts, and are any
of them ours, caused by our code meeting theirs, or purely NRaas bugs that hit our players?
Sources: every run log in the runs folder (`phase-*/ts3native*.log`: 1,886 logs load NRaas ErrorTrap V100 + Overwatch V123),
the 282 player logs, every collected ErrorTrap file (25 runs with a `scripterrors/` folder, 2026-12-02 on, and two test
prefixes), `known-script-errors.ts --buckets` (docs/901 §4.3), NRaas source (github.com/Chain-Reaction/NRaas, commit
`2f57186`; read, never copied), decompiled EA. Static tools: grep / ast-grep over NRaas and over our `Patch` targets.
Open NRaas PRs checked first so nothing is duplicated: #45, #46, #48, #49, #50 (maintainer) and #51-#55 (ours).

## 1. What the runs show [measured]

| signal | count | verdict |
|---|---|---|
| script exception with an NRaas frame (ErrorTrap files, ts3fixes catch-site lines, stall-watch error paths) | 0 | none in any run or player log |
| ErrorTrap "Destroyed Object Found" (doors, ClothingPileDry, PhoneCell, Fish, combo rabbit holes) | same set at every load of a save, in default and fixes-on runs alike | save-carried dead references from EA code (`etderefdiag` names the holders: `WelcomeWagonSituation+Prepare.mFrontDoor`, `InventoryItem.mObject`, `FishBowl.mFishInBowl`, alarm timers); already covered by docs/552 §11 and docs/336; ErrorTrap clears them, nothing to fix on either side |
| Overwatch resets (`owreset:`) | 1,131 re-made, 83 destroyed (homeless) | callers measured in docs/903: StuckCheck "Stationary" (fixed by `owidlehome`), CleanupElevators (`owelevidle`), Stuck Check V2 counting probe plans (`overwatchprobe`, NRaas #49); the homeless destroy is NRaas design (`ResetSimTask.Perform` destroys a Sim with no home) |
| stuck in an NRaas interaction (`npcstallend`) | 4 lines, 2 Sims, `GetMailEx+FakeDefinition` | Overwatch's `GetMailEx.Run` is EA's `GetMail.Run` line for line (only `GrabMail` differs); EA's own fake get-mail stalls the same way: not NRaas |
| NRaas on top of sim-thread stalls | load-time only (`AddAllInteractions`, ErrorTrap load checks, `CleanupGenealogy`) | cost, not stability; covered by #45 / #46 and `errortrapspread` / `overwatchspread` |

StoryProgression, Traffic, Register and MasterController are in no run (no test set installs them), so they were checked
statically (§2, §3).

## 2. Ours: by-name interaction checks miss mod subclasses [verified, source]

Some fixes recognise a private or internal EA interaction by its class name. A mod that replaces the interaction with a
subclass (it calls the EA base or copies its body) has another name, so the check fails and our fix silently does nothing
for that Sim. Found with a grep of our `GetType().Name ==` checks against the NRaas classes deriving from those names:

| our check | EA class | NRaas subclass | effect with the mod installed |
|---|---|---|---|
| `strayleave` "already on a trip" (StrayLeave.cs) | `StrayGoToLot` (internal) | GoHere `StrayGoToLotEx` | a stray walking to a lot counts as idle; after `kStrayLeaveHours` the switch can push EA's go-home on it mid-trip |
| `woohoosnap` bed waiter (WooHooSnap.cs, default ON) | `EnterRelaxing` (internal, Bed) | Woohooer `EnterRelaxingEx` | the Sim waiting in bed for its WooHoo partner is not seen, so a partner whose route fails is not snapped in |
| `facilityplan` toilet (FacilityPlan.cs, default ON) | `Toilet+UseToilet` (private) | Shooless `UseToiletEx` | toilet lines are not planned |

Fix: `ModSubclassCore.Match(type, name, isEa)` walks the base classes; a base of that name counts only when it comes from an
EA assembly (`Sims3Gameplay*`, `Sims3StoreObjects`), so a mod's own class of the same name never matches. The class itself
still matches by name as before.
- `strayleave` (off by default) always accepts a subclass: that only makes it leave more strays alone. No switch.
- `woohoosnap` and `facilityplan` (ON by default) accept a subclass only with the new switch **`modsubclass`** (tuning
  `kModSubclass`, default off): the mod's Run is not touched, but our decision then acts on its Sims, which no test has seen.
  Off, the checks count what they would accept.
- Counters 6140-6179 (docs/registry.md): [6140] strayleave trips seen through a subclass, [6141] / [6142] woohoosnap subclass
  accepted / would (off), [6143] / [6144] facilityplan subclass accepted / would (off). Agent read-back `modsubclass_*` and
  `Ts3Fixes.Fixes.ModSubclassCheck`.
- Proof status: built (Roslyn, local), offline self-check `node tools/selftest/modsubclass/run.ts` (EA class, subclass,
  subclass of a subclass, same-named non-EA base, null). **Not run in game**: the subclasses exist only with GoHere,
  Woohooer or Shooless installed, and no test set has them (nraas.net asks for no automated downloads).

### 2.1 Sweep of every by-name and exact-type check (2026-12-04, follow-up)

Searched all of `mods/ts3fixes/src` and `mods/ts3agent/src` for `GetType() ==` / `!=`, `GetType().Name` / `.FullName`, `typeof(X) ==`,
names compared after `string n = x.GetType().Name` or `Type t = x.GetType()`, and string name compares (1,067 lines; 59 stored
`GetType()` results). Each compared EA name was looked up in the decompiled code: a `sealed` EA class cannot be subclassed, so
its check is safe (`UseAllInOneBathroom`, `Fridge_CleanOutBadFood`, `Fridge_EatLeftovers`, `HangOutOn`, `PianistPerform`,
`UseInternal`, the `TryForBaby` classes). `is` tests already accept subclasses.

| site | EA class (open) | was | now |
|---|---|---|---|
| unseen fallback pre / finish (UnseenFallbackFinish.cs), unseen boat, boat land, wide (UnseenBoat*.cs) | deny lists by full name (Jog, Walk, GoHere, boat trips ...) | a mod's subclass of a denied EA trip was **not** denied, so the fallback could act on it | always denied too (only skips more) [6145] |
| objfailmemo `OfmOwnedElsewhere` | `DisposeOutside`, `EmptyTrash` | a subclass was memoised by this switch instead of being left to trashoutsidefallback | always left (skips more) [6146] |
| residentspawnslot door kind | `Turnstile` | a subclass counted as a plain door | judged by its own rules like EA's (more careful) [6146] |
| sharelanes portal kind, pool ladder owner, ladder climb | `StairsPortalComponent`, `DoorPortalComponent`, `NonAnimatedDoorPortalComponent`, `LadderPortalComponent`, `StaircaseSpiralPortalComponent`, `PoolLadder`, `Ladder+PortalClimb` | mod subclass skipped | with `modsubclass` [6147/6148] |
| stairflow portal kind | stairs, ladder, spiral components | mod subclass skipped | with `modsubclass` [6149/6150] |
| unseenservice88 bar orders, bartender step | `OrderDrink`, the conversation / food order types, direct subclasses of `BartenderInteraction` | mod subclass skipped | with `modsubclass` [6151/6152] |
| fridgeshare short use | `ServingContainer_CleanUp` | mod subclass counted as a long use | with `modsubclass` [6153/6154] |

Exact type tests in the table above still exclude EA's own subclasses (`ModSubclassCore.TypeMatch` accepts only a non-EA class).

Left as they are, on purpose:
- Lists that trust the EA class's own code: the autonomy shadow / offload lists (AutShadow*), unseen loop-skip families
  (LoopSkip632), RabbitHoleDirect and NextPlan (they compare the method body by handle). A mod's subclass may change that
  code, so it must stay outside the list.
- `SocialReach.SrExact`: exact `SocialInteractionA` / `B` is part of the coverage rule; a mod's social can route differently.
- `MakeBedBoth.MbPlain` (exact `BedData` / `BedSingleData`) and `InstProbe` (exact `Sim`): exact by design.
- `BathroomWait` (substring `UseToilet`), `ViewLenientCore` (base-chain strings), DoorMirror `Proprietor` (walks the chain),
  WooHooSnap `WhsIsWooHoo` (`IIsWooHoo` or a name pattern): already accept subclasses.
- Logging, diagnostics, memo keys and census names (RouteFailLog, BoatTaxiMemo, DishPileCap, EaFixes, LoopIdleBridge,
  ServiceLeave state names, BlockedUse `BuLot`, AptLeave names), and `DoorSeat.DsSit` (a test command).
- ts3agent: every hit is in the test plugin's handlers (repros, census, sweeps); none decides what a Sim does in play.

Proof status: built (Roslyn), offline self-check extended (`TypeMatch`: exact, mod subclass, EA subclass excluded, mod
subclass of an EA subclass; `DeniedOrSub`: EA name, mod subclass of a denied type, allowed types). Not run in game: no test set
holds a mod subclass of these classes.

## 3. Other cross-checks, nothing to change [verified, source]

- Every `Patch(typeof(X), "M")` target of ts3fixes (942) against overrides or static copies in the six NRaas mods: the known
  ones are handled in CompatResolveCore (harvest copies, CAS rows, wish update, occult helper). New since the 11-22 audit
  (docs/318): MasterController's `CASHairEx` / `CASMakeupEx` refill the grids themselves; they call `ItemGrid.Clear`, which
  aborts a `casgrid` fill (off by default), so no clash. StoryProgression Skill's `Excavate` copies
  `DigSite.ExcavateSomething`, so `digsiteemptypick` does not apply to its digs (a behaviour fix, not stability; noted only).
  StoryProgression's `MassVisitLot` calls `VisitCommunityLot.Run` through `base.Run`, so our visit hooks run.
- NRaas Singleton swaps (`GetMailEx`, `AgeUpEx`, `HarvestEx`, StoryProgression instrument and tip interactions, Register
  `ShowStageTendEx`): no ts3fixes code compares against those Singletons.
- Overwatch StuckCheck adds its `Route.PostPlanCallback` in `OnPreLoad`, which NRaas Common runs once per session
  (`sPreLoaded`), so there is no per-load callback leak.
- ast-grep "collection modified inside its foreach" over Overwatch, ErrorTrap, StoryProgression, Traffic, Register,
  MasterController and the shared library: 7 hits, all `break` or `return` right after the removal, except
  `CleanupRelationships`, which is NRaas PR #52.
- `CleanupReactionBroadcasters` checks exit callbacks against the enter table (docs/data/external-bug-leads-1115.md D): a
  broadcaster is dropped as a duplicate only when its exit callback equals an enter callback on the same object; no EA
  broadcaster passes the same delegate for both (decompiled, all 70 four-argument constructors), so it never fires in play.

## 4. NRaas upstream

No new NRaas-only bug that affects our players was found beyond the open PRs (#45, #46, #48-#50, #51-#55). No upstream draft.
