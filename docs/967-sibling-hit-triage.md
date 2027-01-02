# 967. Sibling-rule hit triage (2026-12-04)

The 2026-12-04 agents wrote sibling rules for their fixes and listed the hits as leads. This doc runs those rules again
over the decompiled gameplay code (`game-copy/decompiled`: Systems, Objects, Store) and `mods/`, ranks the hits, hand-reads
the top ones, and fixes the confirmed bugs (default off). Sources (origin branches, not changed here):
`post/robust-1204` (docs/990 §5c/§5d/§7), `post/hotcall-1204` (docs/960 §7), `post/idlegap-1204` (docs/935 §4),
`post/hhwait-1204` (docs/953 §4), `post/dooradj-1204` (docs/914 §5), `post/loophunt-1204` (docs/958 §5/§7).

Marks: [verified] = read in the ilspycmd decompile where a tool pointed; [inferred] = from the code shape, not proven.
Proof status of every fix below: **built from code, not yet run in game** (ts3fixes compiles with Roslyn on Linux; offline
self-check `tools/selftest/sibhits`, 332 checks ok).

## 1. Method

- Rules run with `semgrep --no-git-ignore` (the decompile is under an ignored folder) and `ast-grep scan`.
- Ranking: each hit's enclosing method gets the docs/958 hotness (`tools/static/hotness.py` on `post/robust-1204`: call-graph
  depth from per-tick roots, usage rank, repeating alarms), plus the run evidence of its type: the run-end invariants scan
  (`invariants.jsonl` of 1,106 runs: `dead_listener_target`, `dead_listener`, `growth`, `dead_alarm`, `etderef`) and the
  managed frames of the run logs (124 distinct frames). Callers come from the managed call graph (`callgraph/index.json`).
- Only the top hits and the ones the ranking could not sort were hand-read. Ranked lists and classifications stay outside
  the repo (they quote EA names and lines).

Hit counts on upstream main `c72e8c62` (they differ a little from the source docs: `mods/` is included here):

| Rule (branch) | Hits | Real, new | Already fixed / covered | Not the bug |
|---|---|---|---|---|
| `semgrep-robust/listener-field-overwrite.yml` (robust) | 96 in 59 files | 2: `TV` disc listener (§2), `WeatherStone` stuck after a summon (§5) | 3 occult (`occultlistendup`); `NpcSeasonalPartyManager` (our `npcseasonalparty`) | 37 run once per owner (startup, load, constructor); 15 fresh owner per call (interaction, situation state, buff instance); 12 remove first through a helper (`UnregisterCelebrityEvents`, `RemoveListenerFromTracker`, `UnregisterForIntroductionTNS`); the other 26 were read or caller-checked (call graph), none confirmed: guarded by a field or list test the rule misses (`Stylist.Makeover`, `OnlineDatingRecord`, our `SeasonsLogic`), the earlier listener is completed (`Opportunity` suspend/resume), or one caller per owner (`Igloo`, `CookingProcess`, `Job`, time-travel records); `DaycareChildManager` and the dynamic-challenge circumstances not read (no hotness, no run evidence) |
| `semgrep-robust/global-listener-instance.yml` (robust) | 242 in 104 files | 1: `DeepFryerVegas` fritter event (§3) | every type with run evidence: `TraitListener` (312 run rows, `traitlistenerdeadsim`), `Motives.OnSeasonTransition` (9 runs, `SeasonListenerLeak` on main), `Occupation`, occults, `Medical`, `SnowAngel` (docs/990 §5d) | 158 in files that remove the listener; 27 static managers; 14 ours (static handlers, or `steadygigmiss` on robust). 43 in object files with no remove at all (store fryer, ice cream maker, wood-fire oven, teppanyaki grill, moon dial, mosquito spawner ...): a deleted object keeps its listeners; robust's `deadlistenerowner` pass removes listeners of destroyed targets, so no second fix here |
| `hotcall-fgl-retry.astgrep.yml` (hotcall) | 48 | 0 | - | 34 take a new start per try (random point, loop item); 9 more read by hand: new start or a growing set of placed objects (`MoneyTree`, `TrashPile`, `TimePortal`, `ChildUtils` corners, `SocialInteraction` list walk, `Boat.GetAlternativeLandPositionForSim`: two tries, water point then Sim point); 5 jig placements (`OccultMermaid`, `OccultFrankenstein`, `BuffExhausted`, `SimTemperature`, `Sim` fainting) retry the same start at most 3 times because the route after it can fail: bounded, cost only |
| `idlegap-siblings.semgrep.yml` (idlegap) | 43 | 0 | 11: `SimQueue.WaitForTurn` (linewake), the seven hand-off sites (`handoffwake`), `GenericPrivacySituation` (`privacyshoo`); `InteriorDesigner` evaluation wait stays a lead (docs/935) | 32 activity or timer loops (career, rabbit hole, stirring, research, training): the poll is the activity's tick |
| `hhwait-siblings.semgrep.yml` (hhwait) | 85 | 1: `AllInOneBathroom` / `SonicShower` lines (§4) | bathroom lines (`Shower`, `ShowerOutdoor`, `ShowerPublic_Dance`, `Bathtub`: lineswitch, facilityplan, bathtwin); fridges (fridgeshare) | dressers, mirrors, bars, kegs, bookshelves, computers: lines by design, leads in docs/953 |
| docs/914 placement leads (dooradj) | 4 groups | 0 built here | - | leads stay (§7): they extend `dooradjport`, which lives on `post/dooradj-1204` |
| docs/958 leads (loophunt) | 1 left | 0 | the three freeze waits and the ten sibling waits are built on `post/loophunt-1204` | `Tablet.GetBooksOnMyLot` world scan: cost of a menu, not stability (lead) |

## 2. `tvdisclisten` / `tvdisclistenhh` (EA bug, default off)

[verified, decompiled `TV.SetHomeMovieDataDisc`, `SetDataDiscDisposedListener`, `DataDiscDisposedDelegate`,
`RemoveHomeMovieDataDisc`] Picking a home movie stores a new `kEventObjectDisposed` listener on that disc in
`mDataDiscDisposed` without removing the one already there; only `RemoveHomeMovieDataDisc` removes. After disc A then disc
B, A's listener stays registered. When A is deleted later (sold, trashed), the handler only asks whether the TV has some
movie: it clears `mHomeMovie` (disc B), nulls the field (B's listener stays registered with nothing pointing at it) and
turns the TV off in the middle of B. Picking the same disc twice adds a second listener on it. Every such listener keeps
the TV reachable after the TV itself is deleted.

Fix (`SibHits.cs`, hook on `TV.SetDataDiscDisposedListener`): before EA's body, an earlier listener in the field is removed
with EA's `EventTracker.RemoveListener` and the field cleared; EA then adds the one listener it means to have. Scope by the
TV's lot: TVs on other lots with `tvdisclisten`; the active lot, the active household's lot, no lot or no active household
with `tvdisclistenhh`. Counters 6420 (earlier listeners removed), 6421 (household TV skipped, hh off), 6422 (errors).
Found by `listener-field-overwrite` (it is that rule's shape). Proof status: built from code, not yet run in game.

## 3. `fryertarget` / `fryertargethh` (EA bug, default off)

[verified, decompiled `Sims3.Store.Objects.DeepFryerVegas.OnStartup` / `OnFritterGotIceCream`, `IceCreamMaker`
`MakeIceCreamFritterEventHandler`, `EventTracker.ProcessEvent`] Every `DeepFryerVegas` (store) registers a global listener
for the "fritter got its ice cream" event (id 287454023). The ice cream maker sends it with the closest fryer as the event
target, but `OnFritterGotIceCream`, unlike the fryer's other handlers and every `IceCreamMaker` handler, never reads the
target: every fryer in the world destroys the food in its container and makes a fritter there, and a fryer with no food
container throws a `NullReferenceException`. `EventTracker.ProcessEvent` handles a throwing listener by removing it, so
that fryer never gets a fritter again this session, also when it is the closest one later (the Sim finishes, no fritter).

Fix (`SibHits.cs`, hook on `DeepFryerVegas.OnFritterGotIceCream`): when the event's target is another `DeepFryerVegas`, the
handler returns `Keep` at once; the target fryer runs EA's handler; an event with no target keeps EA's path (every fryer).
Scope: a fryer on a household lot (as §2) or a household or selected cooking Sim needs `fryertargethh`. Counters 6423
(other fryers skipped), 6424 (household skipped, hh off), 6425 (errors). Proof status: built from code, not yet run in game.

Sibling rule `tools/static/sibhits-listener-target.astgrep.yml` (an instance `ListenerAction` handler that never reads the
event's target object nor tests the event's type) plus `tools/static/sibhits-listener-target-keep.py` (keep the handlers
registered as global listeners in the same file): 132 handlers, 38 kept. Hand-read: the fryer (fixed); 34 are managers or
UI models for events meant for every listener (selected Sim or household changed, season transition, notifications,
lifetime-reward records); `OnShowedInitialTNS` (fryer, ice cream maker) and `ChangingPainting` day/night are meant for every
instance; `WeatherStone.OnWeatherStopped` is added only by the summoning stone. The `MassageTable` high-fertility buff is fixed in §6.

## 4. `lineswitchaio` (our fix's gap, default off)

docs/953 §4 lead [verified, decompiled `AllInOneBathroom`, `SonicShower` (both derive from `GameObject` only)]: lineswitch's
free-twin rule (`LineSwitch.cs`, docs/686 §25) knows `Toilet`, `Sink`, `IShowerable`, `Bathtub` (and the docs/686 §37
kinds), so a Sim waiting in the line of an Into the Future all-in-one bathroom or sonic shower waits out EA's timeout while
a second one on the lot stands free. `hhwait-siblings` finds their `WaitForTurn` lines (`UseAllInOneBathroom`,
`PutOutSelf`, `WoohooInAllInOneBathroom`, `QuickieCleanse`, `PowerCleanse`, `UpgradePowerCleanse`).

Fix: with `lineswitchaio` on, `LswKind` gives these two types their own kinds (a twin of the same type only), and the
per-minute check decides them with `lineswitchaio` instead of `lineswitch`; everything else (free test, the interaction's
own test, the plan, EA's substitution tail, player orders keep their object) is lineswitch's. Household and selected Sims
also need `lineswitchhh`. With `lineswitchaio` off these lines are not tracked at all, so lineswitch's counters and
decisions are unchanged (`SibHitsCore.TrackFuture`). Counter 6426 (waits tracked). The facility planner (`facilityplan`)
still leaves them out (`FpObjKind` -1: an all-in-one bathroom covers three needs, so it needs its own planner kind), and
`bathtwin` lives on `post/hhwait-1204`: both are follow-ups. Proof status: built from code, not yet run in game.

## 5. `weatherstonestuck` / `weatherstonestuckhh` (EA bug, default off; was a lead)

[verified, decompiled `WeatherStone.AnimateChangeWeatherStoneState` / `OnWeatherStarted` / `OnWeatherStopped` /
`OnMidnightReset` / `DoReset`, `SeasonsManager+WeatherManager.ForceRequestWeather` / `UpdateCurrentWeather`] After a
successful summon the stone asks for its weather with `ForceRequestWeather`, which only stops the current weather and stores
the request in one field, `mForcedWeather`; `UpdateCurrentWeather` starts it once the current weather has stopped. The
stone then waits with a global `kWeatherStarted` listener (kept until the summoned weather starts), next a
`kWeatherStopped` one, and only then goes to `Resting`; `OnMidnightReset` makes only a `Resting` stone ready again. A
second forced request before the current weather has stopped (the reward weather machine, a UFO, time-travel changes,
debug cheats) replaces `mForcedWeather`, so the summoned weather never starts: the stone stays after-summon (eyes glowing,
every summon greyed out with the "after successful summon" tooltip) and keeps its listener, through saves (the listener is
re-added in `OnStartup`). Only a reset of the stone ends it (`DoReset` maps after-summon to `Resting`). An ordinary weather
of the same type would also end it, by chance.

Fix (`SibHits.cs`, hook on `WeatherStone.OnMidnightReset`, after EA's body): a stone that is after a successful summon,
still holds its listener, and whose summoned weather is neither the current weather nor the pending forced one
(`SibHitsCore.WsStuck`; read through reflection) has its listener removed and goes to `Resting` with EA's own
`AnimateChangeWeatherStoneState`, as `OnWeatherStopped` does; the next midnight makes it ready. A summon whose weather is still
pending or running is never touched. Scope by the summoning Sim (`mSummoningSimDescriptionId`; unknown = household):
`weatherstonestuckhh` for household summoners. Counters 6427 (stones freed), 6428 (household skipped, hh off), 6429
(errors). Proof status: built from code, not yet run in game; self-check covers all 128 inputs plus the named cases.

## 6. `fertilitybuff` / `fertilitybuffhh` (EA bug, default off; was a lead)

[verified, decompiled `Sims3.Store.Objects.MassageTable+HighFertilityStore`, `BuffManager` (one `Buff` object per buff type,
`buff.CreateBuffInstance()` per Sim), `Pregnancy` (`kNewBaby` carries the baby's description; `kNewOffspring` is sent per
parent with the parent as actor)] The massage table's high-fertility buff gives the Fertility Treatment trait until the Sim
has a baby, but keeps that state on the shared `Buff` object:
- one `mPregoSim`: a second Sim's buff replaces the first, and the first Sim keeps the "temporary" trait for good;
- one `mAlreadyHadTrait`, set when a Sim already had the trait and never set back: every later Sim keeps the granted trait
  for good;
- one global `kNewBaby` listener: any baby born anywhere removes the trait from `mPregoSim`, usually before that Sim had one.

Fix (`SibHits.cs`, hook on `HighFertilityStore.OnAddition`): for a Sim in scope EA's body is replaced by the same steps per
Sim: grant the trait only when the Sim lacks it, and record that Sim (`SibHitsCore.FbGrant`). One `kNewOffspring` listener
(re-added when the world's `EventTracker` changes) removes the trait from a recorded Sim at its own new offspring
(`FbRemove`), as either parent. Adoption also sends `kNewOffspring`, which is close to EA's intent (a child came). The
records are not saved; EA keeps `mPregoSim` in memory only too. NPCs with `fertilitybuff`, household and selected Sims with
`fertilitybuffhh`; out-of-scope Sims keep EA's path. Counters 6430 (trait granted), 6431 (removed at own offspring), 6432
(Sim already had it), 6433 (errors), 6434 (records dropped, description gone). Proof status: built from code, not yet run in
game; self-check covers the rules and named cases (a Sim who already had it, then another Sim; another Sim's baby).

### 6.1 Household Sims back to EA's body (2026-12-20, branch `duet/sibhits-household-trait-1220`, NOT RUN in game)

Report (Alienware, PR #3 comment 7886366390): with `buffstate` off, the per-Sim path above also ran for household Sims (the
12-17 audit passed `false` for the scope, docs/1024 class3 row SibHits.cs:258). It adds the Fertility Treatment trait and removes
it only at the Sim's own next `kNewOffspring`; after a load the record is gone (not saved), so the trait stays. That changes
household save data, which docs/1024 §1 keeps exempt.

Change (SibHits.cs `ShFbHook.AddHook`, `ShFbOffspring`):
- `buffstate` on (shipped default): unchanged, `SibHitsCore.Free` is false, `AddOrig` runs (BsFertHook, then EA's body) for
  every Sim; nothing of ours is read or counted.
- `buffstate` off, `fertilitybuff` on: a household, selected or unknown-scope Sim (`IsPlayerSim`: null, destroyed, no
  description, no household, no active household, the active household, selected, selectable) runs EA's own `OnAddition`
  through `AddOrig` and is never recorded; counted [6435]. An NPC takes the per-Sim path as before.
- `[Experimental] HouseholdToo`: not honoured here. `HouseholdExempt` = `IsPlayerSim && !HouseholdLift`, so it would lift with
  the flag on; a trait in save data is a save change, which CLAUDE.md says HouseholdToo never lifts, so the site uses
  `IsPlayerSim` (the HorseshoeSolo / FightOrphan form). `fertilitybuffhh` is no longer read (dead, like the docs/1024 list).
- At a recorded Sim's own offspring: a Sim that is in player scope by then (an NPC who joined the household) keeps the trait
  and loses the record (counted [6435]); EA's own listener decides for it as for any Sim EA's body saw.

After a load (NPCs on this path) [inferred from the code; EA side read in §6, not run]: the records are memory only and are
dropped at the first grant in the new world (`ShFbListen`, new `EventTracker`); the old world's listener is gone with its
tracker. An NPC saved with a granted trait therefore keeps it for good. Vanilla does the same (its `mPregoSim` and listener are
not saved either), so this is no regression, but it is not fixed. A fix needs either saved state (nothing of ours may go in the
save) or a way to tell a granted trait from a bought Fertility Treatment reward (the same trait), which the Sim does not carry;
removing an unrecorded trait could take a bought reward from an NPC that was once a played Sim. Open item; not changed.
The buff readded after a load (or after travel) finds the trait and counts [6432] "had it", no record (same outcome).

Pre-mortem:
- A household Sim now gets EA's shared-state bugs (another Sim's buff steals `mPregoSim`, any baby in town removes the trait,
  `mAlreadyHadTrait` sticks) when `buffstate` is off. That is vanilla for household Sims, the stated aim; with the shipped
  `buffstate` on, BsFertHook fixes it for every Sim as before.
- A recorded NPC who joins the household keeps the trait for good unless EA's listener removes it: vanilla-possible outcome,
  counted [6435].
- `ShFbHook.AddHook` changed again: it was already changed since v0.3.5 (allow.txt, docs/1024), so a Sim asleep in it (weak yield
  path through `TraitManager.AddElement`, [inferred: probably never sleeps], docs/data/household-sleep-hooks.csv) restarts once at
  most, as already accepted; an rc5d tester's save with a Sim asleep in the rc5d body restarts once. `ShFbOffspring` is a
  listener, not a hook; the same weak path through `RemoveElement`.
- `IsPlayerSim` throws: it catches and answers true, so EA's body runs (safe side).

Static review: with `buffstate` on, the `&&` chain stops at `Free(...)` before the new `ShortcutOn("fertilitybuff")` and
`IsPlayerSim` reads, so the shipped path is the same call sequence (`AddOrig` once, no counter). With it off, the only new
branch is `IsPlayerSim(a)` → counter, `ours` stays false → `AddOrig` (EA). No new wait, no new collection, no LINQ/HashSet,
nothing saved; one counter slot from the file's own block (6435). Self-check `tools/selftest/sibhits/run.ts` (second part
sibhitssrc: ShFbHook, ShFbListen, ShFbOffspring and PlayerSims.cs scope tests from the source, game stand-ins): buffstate on →
AddOrig for 7 scopes x 16 switch/HouseholdToo/trait combinations; buffstate off → EA's body for household, selected, selectable,
unknown, description-less and destroyed Sims (fertilitybuffhh and HouseholdToo on or off), our path for NPCs; own-offspring
removal; the after-load case; 14 mutants killed. [not compiled against EA DLLs]

## 7. Leads (not built)

- docs/914 placement leads (`GardenGnome.RouteToGnome`, `Terrarium`, `TombTrap`, use-time jigs): extend `dooradjport` on
  `post/dooradj-1204` (follow-up there).
- `facilityplan` and `bathtwin` kinds for the all-in-one bathroom and sonic shower (§4).
- `Tablet.GetBooksOnMyLot` (docs/958 §5): a lot scan instead of the world scan, menu cost only.
- The 43 object files of `global-listener-instance` with no remove: covered by `deadlistenerowner` (robust) once a pass
  runs; an immediate remove on `Destroy` per type is not built.

## 8. Rerun

```
semgrep --no-git-ignore --metrics=off --json --config <rule>.yml game-copy/decompiled/{Sims3GameplaySystems,Sims3GameplayObjects,Sims3StoreObjects} mods
ast-grep scan -r <rule>.astgrep.yml <same dirs> --json=stream
ast-grep scan -r tools/static/sibhits-listener-target.astgrep.yml <same dirs> --json=stream > hits.jsonl
python3 -I tools/static/sibhits-listener-target-keep.py hits.jsonl
node tools/selftest/sibhits/run.ts
```
The rules of §1 live on their source branches (`git show origin/post/<topic>-1204:tools/static/<file>`).

## Decision 2026-12-10 (PR #916 review)
tvdisclisten repeats the shipped tvdisclistener (default on, no exemption, same hook); fertilitybuff repeats the shipped buffstate (default on, owns the fertility buff, no exemption). Both siblings now stand down while their shipped owner is on (SibHitsCore.Free); their code and switches stay for the case the owner is off. [verified: read both hooks]
