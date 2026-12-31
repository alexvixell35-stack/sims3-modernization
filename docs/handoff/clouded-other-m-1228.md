# Handoff: clouded other Sims, package M (2026-12-28)

Branch `feature/clouded-other-m-1228` from `6e82d30a5`. Compiles on 1.67 and 1.69. Not run in the game, not gated, not registered.
Everything is off: `kCloudedOtherSims` is False, no new switch.

## Files
`CloudedOtherSimsMover.cs`, `CloudedOtherSimsTied.cs`, new `CloudedOtherSimsMoverCore.cs`, new `tools/selftest/othersims-mover/`
(`node tools/selftest/othersims-mover/run.ts --mutate`). No shared or older file changed.

## Rules
| Sim | Answer | `why=` |
|---|---|---|
| Unicorn, first id of EA's pool, this body | leave by `UnicornPool.DespawnNPCUnicorn()` | `unseen, EA's despawn` |
| Unicorn, else | hold | `no unicorn pool`, `not the pool's first unicorn`, `not the body EA would send away` |
| Driver or passenger (one type, one name) | hold | `in vehicle`, `getting into a vehicle` |
| Rider, horse | hold | `riding`; `ridden` |
| Carried Sim, carrier | hold | `carried`; `carrying` |
| Homeless | hold | `not proven that EA makes the body again` |
| Tie | hold, `type=tied` | `tie:` + `situation with the household`, `running situation`, `guest`, `call`, `queued`, `opportunity`, `pregnant`, `unknown` |
| Romance, best friend, boss, co-worker only | pass, the Sim's own type decides | |

- A ride is asked in `OsTiedAsk`, before the Sim's own type, so a tourist in a taxi is logged as `type=vehicle`.
- With the default `kCloudedOtherSimsHold` the horse, the carrier and the homeless Sim log `held back`, not the reason above.
- The parts of the tie test are asked one by one. `UdTieWhy` answers romance before guest and phone, and answers "no tie" when
  `clouddesimtied` is off; the new test holds either way. `UdTied`, `RvTied` and `FsExcl` are unchanged for their callers.
- `tie:call`: any household call ties every NPC until it ends (`TiePhone`, known limit).
- `tie:running situation`: every situation except the Sim's own `ServiceSituation` (package V decides) and a chat group
  (`GroupInteractionSituation`, as `DhKeeps`). With `desimsitkeep` on, a situation that names a non-service Sim holds too.
- The visitor rule still refuses a household romance through `UdOdd`/`UdTied`. For ordinary residents the relationship goes on holding
  until `VcAsk` asks `OsTiedAsk` in place of `UdTied` (owner of the visitor clear).

## Smallest shared-part changes needed (package S, not made here)
1. DROPPED (package P): no `kReset` act and no reset is built, see `clouded-held-p-1228.md`. Old text: resets after 120 sim-minutes: `OsLeave` refuses every Sim in a slot (`OsInSlot`), and `OsAskBody` does the same for `kLeave`. Add an
   act `kReset = 3` to `OtherSimsCore` that `OsAskBody` lets through before the slot test only for vehicle, rider and carrier, and that
   `OsLeave` sends to a new `OsMoverReset(s, lot, type)` before the slot test. `kReset` counts as a hold in `OsMayClear`, so nobody on
   the lot leaves in that round; the caller starts resets apart from exits. A destroy stays impossible for a Sim in a slot. Package M
   then adds the ride's start time per Sim and one `SetObjectToReset()`. A reset needs its own household test (it moves the Sim).
2. Log: `OsAskBody` drops the `why` of a pass from `OsTiedAsk`, so `tie:relationship` cannot be logged.
3. DONE in package P (`held back: <type>, <rule>`). Old text: `CloudedOtherSimsHold` is tested before the type's rule. Test it after `OsMoverAsk` to see the real reason in the log.

## Open
- EA reads: genie and pregnancy are done in the reads file, the hold on pregnancy stays (labour cleanup and pets not read). Opportunity
  and phone not read: they hold.
- Unicorn: `StartSpawnAlarm` uses `AddAlarmDay` with day mask -1 for spawn and despawn [verified, S:675114-675187]; both repeat
  daily [verified by the reads agent, S:1410965-1411655] and the spawn needs no old body (chance 0.5 a day). `DespawnNPCUnicorn` drops the result of `AddNext`: a full queue shows as `act=failed why=timeout`.
- Homeless: name the EA code that makes a homeless Sim again (docs/12392 5.4).
- `selftest-all.ts` (`CSC`) and `selftest-pure.txt` rows for `othersims-mover`, docs/12392 corrections, docs/51, PLAN.md, queue, build
  registration, gate: at the fold with package S.
