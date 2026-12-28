# 2102: EA fixes on by default after an off/on test and a save check

#1312 turns on the fixes that restore what EA meant and leaves out those that change save data, wait for a save check or had no test. This is the test for eleven of
those. Each one was seen to fail with the switch off and to work with it on (Bridgeport, 2026-12-27 and 12-28). They are on by default now.

| switch | off (EA) | on | test |
|---|---|---|---|
| `vacexport` | after the free vacation both adults have lost every opportunity and every promised wish | all kept (with `vacimportfix`) | `vacation-force` |
| `vacimportfix` | with `vacexport` alone the wishes are kept, but every opportunity without a time limit is lost: EA's import takes it for an expired one | all kept | `vacation-force` |
| `vacexitreturn` | a trip that is cut off while the adults are away: both adults are never made again | both are back home | `vacation-force` |
| `vacstoreguard` | a saved trip that lost its alarms never ends: the adults were still away five minutes after the load, at the fastest speed | they come home within three minutes | `bp-vacation-saves`; off: the same kind of save loaded with the switches off |
| `preferredservice` | a service lists a Sim twice; after that Sim was fired one entry is left, and the household never gets that service Sim again | no entry left | `bp-eafixes-check` |
| `eanullguards` | 4 conversation topics for a Sim who is not in the world: 4 errors; a Sim is asked to carry nothing: StackOverflowException | no error | `bp-eafixes-check` |
| `showstagethrowables` | the list of things to throw at a show leaves its models (ball, cake, newspaper and so on) outside the world; a save carries them and each load adds a set | none left | save check below |
| `firepitchair` | the chair that a fire pit makes to measure a seat stays outside the world; a save carries it and each load adds one | gone before the save | save check below, `eaon4-force` (#2190) |
| `slidehang` | a teen who hangs out on a slide keeps it past EA's longest time while another one waits for the ladder | slides down, the other one gets the turn | `slidehang-force` (#2190) |
| `residentspawnwalk` | an apartment resident from an upper floor who is called into town appears at the elevator on the ground floor, 26 m from the own door | at the own door, upstairs | `npcspawn-resident-upper` |
| `boatroutenull` | a boat without a routing part looks for land: NullReferenceException | the answer is "no way", as in EA's other boat code | `eaon4-force` (#2190) |

`residentspawnwalk` ran both ways that EA uses to make such a Sim, `SimDescription.Instantiate` (roles, firefighters, zombies) and `Service.CreateSim`: 25.9 m and 25.5 m from the door
with the switch off, 0.0 m on level 1 with it on. It only judges the spot with the rights of the resident; the selected Sim is not touched. Why: docs/582 B8 §8, docs/783 §1.

The free vacation, `residentspawnwalk`, `preferredservice`, `eanullguards`, `showstagethrowables` and `firepitchair` were tested without a core package, because a repaired copy of simler90's
core changes the same methods. With such a package EA's code is not reached and these switches have nothing to do.

`eanullguards` also covers a bribe at the velvet ropes and the needs of a pet without a household. Those two did not fail in the test (EA had made its bribe table), so they
are not proven here. They only replace an error by EA's own "no" answer.

## Save check

`showstagethrowables` and `firepitchair`: saved twice over the same file and loaded, first with the switches off, then the same town with them on. Counted before the save and
after the load, once a fire pit had measured a seat again:

| | off | on |
|---|---|---|
| test chairs outside the world | 2, then 3 | 3, then 1 (the one in use) |
| models of each thing to throw | 3, then 4 | 4, then none |

The free vacation (`bp-vacation-saves`, every vacation switch on): saved while the taxi is on its way, saved while the adults are away (new, twice over the same file, two right
after another, and at the fastest speed), then two of the saves loaded and played on. Every save was fine and both loads reached live mode. In the first one the adults came
home. The second one held a trip without its alarms, which EA never ends; the load repair of `vacstoreguard` brought the adults home.

`vacexport` writes only what EA's own travel writes (`DnPExportData`, `NeedsOpportunityImport`, the opportunity store), so by the code a
save made during the trip also loads without this mod (not tried).

Not looked into: the test also gave both adults `PoliticalCareer_Book6`, a task of a job that they do not have. That one is lost with every switch on too.

## A mod that cleans up after a load

NRaas Overwatch throws away the travel export of every Sim who is not in the world, as soon as the clock runs after a load (`CleanupDnPExportData`, `CleanupOpportunityHistory`). Adults on
a free vacation are such Sims. So a save made while they are away, loaded with that mod, lost their wishes and opportunities in spite of `vacexport`. The same happens to a trip
that starts while a question of the game still holds the clock after the load (seen in a test with EA's "place the new lots" question).

`vacexport` now keeps the export in memory too, from the moment it is made or from the load on, and puts back what is missing when the adult is made again. Nothing new is saved.

Saved while both adults were away, loaded and played on until they came home (6 and 4 wishes and opportunities before):

| | adult 1 | adult 2 |
|---|---|---|
| without the copy | 1 left (the lifetime wish) | 1 left |
| with the copy | 6 left | 4 left |

`vacation-force` throws the export away while the adults are away, as that mod does (`vacation_force {"op":"clean"}`).

## Not turned on here

- `vacreturnskip`: its case was not reached. When an adult leaves the household during the trip, EA itself ends the trip and the other adult comes home, with the switch off too.
- `vacteendelete`: no difference seen. When the teen is deleted during the trip, the adults come home either way. #1312 turns it on.
- `vaclistenerpad`: no opportunity in the game has more than three events (`vacation-listener-pad`). #1312 turns it on.
- `vaclistenernull`: #1312 turns it on.
