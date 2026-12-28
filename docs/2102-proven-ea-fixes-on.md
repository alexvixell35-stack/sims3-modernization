# 2102: EA fixes on by default after an off/on test and a save check

#1312 turns on the fixes that restore what EA meant and leaves out those that change save data, wait for a save check or had no test. This is the test for ten of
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
| `boatroutenull` | a boat without a routing part looks for land: NullReferenceException | the answer is "no way", as in EA's other boat code | `eaon4-force` (#2190) |

The free vacation, `preferredservice`, `eanullguards`, `showstagethrowables` and `firepitchair` were tested without a core package, because a repaired copy of simler90's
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

## Not turned on here

- `vacreturnskip`: its case was not reached. When an adult leaves the household during the trip, EA itself ends the trip and the other adult comes home, with the switch off too.
- `vacteendelete`: no difference seen. When the teen is deleted during the trip, the adults come home either way. #1312 turns it on.
- `vaclistenerpad`: no opportunity in the game has more than three events (`vacation-listener-pad`). #1312 turns it on.
- `vaclistenernull`: #1312 turns it on.
