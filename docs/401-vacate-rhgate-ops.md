# 401 Harness ops: vacate_home and rhunseen (2026-12-10, built, NOT RUN in game)

Two hollow Steam tests (Rodney 12-10): `bp-saveload` offered 0 deferrable lots (`cloudedsaveload: mark source=save lots=0 vacant=0`), and the SV careers `rhgate` step printed `unseen 0 held 0` (no unseen worker parked).

## vacate_home (ts3agent, `StoryHandlers.cs`, args `count` default 1)

EA path [verified, decompile of the game assemblies]: story action `MoveInWithPartner.Execute` = `MidlifeCrisisManager.OnMoved(sd)`, `sd.Household.Remove(sd)`, `Partner.Household.Add(sd)`, `sd.SendSimHome()`.
`Household.Remove` of the last member runs `HandleLastSimsDeath` = `MoveOut()` + `Destroy()`, so the old home has no household and keeps its objects: a vacant residential home, the row `CloudedSaveLoad` lists (`VacantRow` with `Occupied == no`, `kCloudedVacant` default on).
The op runs exactly those calls for every member of one NPC household whose members all have a partner in another NPC household with a home lot (smallest households first).
Exemptions in code [verified in the op]: no active household = unknown scope = refuse; never the active household, a household with a selectable / selected Sim, the active lot, a player-home, vacationing, service, dorm or apartment lot; partner households that are active, service or lot-less are not targets. No candidate = `McpException` (fail fast). Result: `{"moved":n,"homes":[{"household","lot","vacant":true}]}`.
`force: true` (12-10, 1208v: a fresh Bridgeport had 0 partner-in-another-household candidates, `candidates 0`, the repro was hollow): the same EA calls without the partner rule, every member of the smallest eligible NPC household moves into the smallest other eligible NPC household with room (<= 8), the last `Remove` vacates the home; same exemptions. Used by `clouded-saveload-bp` and `careers-settle-saveload-bp`. Agent package `ts3agent.package.repro-1208v-fails-1210`.
Not the EA `MoveToLargerHouse` path (`lot.MoveOut` + `lot2.MoveIn`): Bridgeport has no free furnished lot, and a move would fill a second lot.
The story action's own `IsValid` was not replayed [inferred: the op skips EA's candidate scoring]; the calls themselves are EA's.

Repro `clouded-saveload-bp`: step `vacate_home` {count 2, waitS 20} after Play and the first status, before the pause + censusdump + save, so the census, the save and the defer list agree; `mustMatch` `"moved":[1-9]\d*,"homes":\[\{.*"vacant":true` (regexCases in the repro entry). Queue `clouded-saveload-source-1209` job `bp-saveload` needs `needs: ["deferrableHomes"]` (docs/400, added by `feature/harness-precheck-1210`; queue.ts of this branch's base does not know the key, so it is not repeated here). The existing logRequire `mark source=save lots=[1-9]\d* vacant=\d+` and `defer-list-written lots=[1-9]` stay.

## rhunseen (ts3fixes `CloudedRhGate.cs`, reflect_call `CloudedBornCheck` op `rhunseen` / `rhunseen:advance`)

Picks an unseen NPC worker: `RhScope == kUnseen` (no household, no created Sim; unknown scope counts as household), young adult or older, a `Career` (held job or manager job) with a work day and level, whose `CareerLoc.Owner` is a `RabbitHole` more than 150 m from the camera (`camnear` counts the rejected). `:advance` then moves the clock to one hour before the career start with EA `SimClock.AddOneHour` (the same loop as agent `clock_hour`).
Answer: `cloudedborn: rhunseen pick sim=.. rh=.. start H.H hour h cand n camnear n unseen True held True|False` + the rhgate counters; no worker: `rhunseen none cand 0 camnear n`, which fails the step's `mustMatch` at once.
Repro `careers-park-all-sv`: `rhunseen:advance` (mustMatch `cand [1-9]`), `set_speed normal` 20 s, then the existing `rhgate` step, whose `mustMatch` already requires `unseen [1-9]`. Nothing loosened.
Limit [inferred]: the op makes the worker a candidate, it does not park it. Parking is EA's load fixup (`CareerManager.OnLoadFixup` with the rabbit hole out) and the re-cloud detach (rabbit-hole lots are refused by the object pin). If SV has no rabbit hole out at load (docs/400: SV has no world-builder data, `wbData=false`), `held` stays 0 and `rhgate` fails honestly: the answer line then names the candidates for the triage.

Self-check: `node tools/selftest/householdexempt/run.ts` (new site listed), `node tools/harness/fix-repro-check.ts` (regexCases), both ts3agent and ts3fixes compile.
