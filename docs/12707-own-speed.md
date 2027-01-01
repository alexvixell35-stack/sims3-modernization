# 12707. Less time in our own fixes (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2422a). Sources `mods/ts3fixes/src/OwnSpeed.cs` and `OwnSpeedChecks.cs`, and small changes in the files named below. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `detailpriotick` | on | 123190-123193: asks that went through the household again in the same tick (off) / asks answered from the list (on) / errors / times gone through (on) |
| none (`bathroomwait`) | - | 123194-123196: passes / passes ended at the bladder / Sims put through the list of reasons |

Only `detailpriotick` can give another answer than before, so only it has a switch.

**Counted in game (1 Jan 2027):** about 30 lots ask in one tick, not the 5 that the code suggested. See the result at the end.

## What was slow

Shares of the simulation thread from two captures of one world with all our fixes; times per call from earlier game runs.

| Where | Measured | Why |
|---|---|---|
| `DpScan` (`detailprioexact`) | 1.7 and 2.1 % | Each lot goes through the whole household: 3.3 us per lot with six members, about 1,300 lots a second |
| `BathroomWaitLoop` | 0.65 % in one capture, not seen in the other | Every 10 ticks each member went through all reasons not to be sent, also with a full bladder bar |
| A switch asked by name | 0.85 and 1.4 % for all of them | 240-260 ns by name, 58 ns by slot |

## What changes

- **`detailpriotick`**: `DpExact` keeps the lots on which members of the played household are (not in a rabbit hole) for one tick. The list is made again in a new tick, after 100 ms (the pause has no ticks), for another household and for another number of members. It is emptied at world load. So the list can be one tick old, 100 ms in the pause. A lot that simulates asks again in the next tick. A lot that does not simulate asks only about every 30 ticks: when a member enters or leaves it in the very tick of its question, after the list was made, its level of detail follows about 30 ticks later. The answer only sets how much detail a lot is drawn with. A null description still means the game's own code. The older switch `detailprio` (off) has the same idea but builds the game's two lists each time and stands aside in the pause.
- **`bathroomwait`**: the bladder is asked first. For a Sim who is not waiting nothing else matters while it is fine, so the answer is the same. When nobody of the household waits and nobody has to go, the list is not copied and sorted either; what is left of a Sim who died or moved out does not count.
- **Slots instead of names**: `permamemo` (about 1,800 asks a second), `bridgeguard` in `Sim.LoopIdle`, `venueintensity`, `alarmzeroperiod`, and `unseenhouseboatview` in the test whether a Sim is seen. Same answers. The bodies released before stay under `..._v037`.
- **Names as literals** in `StairNear.cs` and `DeadTuning.cs`: a name put together while the game runs is never found in the switch cache and fills it. The two helpers choose the literal, so the released hook bodies stay as they were. Both are called rarely, so this is tidying, not speed.

## Measured and not changed

- **The hash of the switch cache.** `names` times the letters used now against the identity of the name, in 4,096 and in 16,384 places. The cache stays as it is until that shows a gain.
- **The use lists in the sweep for deleted Sims** (`UseListGone`). `uselists` counts how many objects have somebody in a list, and times skipping the empty ones.

Read and left alone: `Autonomy.Update` and `CalculateSimEnvironmentScore` (about 30 calls a second, two or three names each), `PulseSims` (0.02 %), the tooltip hook (0.03 %, one name), `NextPlan`'s log switch (only after an action was found), `FacilityPlan` (names only for kitchen and bathroom objects). `PatchCounters()` called twice is one field read and not worth a change. No text or boxing was found on their usual path.

## Test

`detailpriotick-force`: `force` asks for every lot of the town through the game's own method and compares with the game's own rule, `later` reads what the game asked by itself in the time between. `names`, `moodlets`, `bathroom` and `uselists` compare the answers and time old against new, in both orders.

## Result (2027-01-01, run solo-2422a)

Sunset Valley, normal speed, household of six, simler90's core installed. No errors, no wrong answers against a fresh look.

| | Off | On |
|---|---|---|
| All 92 lots asked once | household looked through 92 times | once |
| One lot | 3.1-3.4 us | 0.25-0.26 us from the list |
| The game's own asks during the check | looked through again within a tick 16,692 of 17,823 times | never; 30.1 asks per look |

30 asks a tick at 2.8-3.1 us each are about 0.09 ms saved per tick with six members. The estimate of 5 asks per tick was too low, so `detailpriotick` stays. `bathroomwait`: in all 1,558 passes of the on arm the bladder ended the question, so the reasons (2.3-3.7 us a Sim) were never needed. By slot a switch costs 61 ns, by name 196 ns. The time of whole frames was not measured.
