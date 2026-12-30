# epvenue repro collide 1220 (handoff)

Branch bugfix/epvenue-repro-collide-1220 (from bugfix/epvenue-slot-force-1220 @7a6221db0c). Test tooling only.

Confirmed in code [verified, CloudedBorn.cs EvrStep]: the first lost answer sets sEvrLost and retries silently (queue.Insert(0), due 1 us); the line "stays in: answer lost to" is written only after the same lot loses again (EpAfter with sEvrLost). So two held takes for ONE venue lot are needed. A taken job that is refused or freed at once (household/pinned lot) gives no collision.

Done: slot_take picks lots at run time (SlotTakeCore: vacant, not the venue lot, not in sCb2Feed / sEvrQueue / sEvrKept; repro lots only as fallback, refusals try the next candidate), `pick` = held takes wanted per venue lot, `status:true` read-back (took, held, same, tried, candidates, taken, refused, fail). Reflection only, runs on the control (no 9580). Repros: 6 slot_take steps get pick (control 2, fixed 1) + value_mark; control rounds also value_check `same >= 2` with hollow text. Queue tools/harness/queues/recloud-slot-collide-1220.json (control + fixed). Selftest tools/selftest/slottake (9/9), registered in selftest-all.

Left: (1) agent build (not done, merger gate ran): node tools/harness/build-agent.ts; copy build/ts3agent.package to game-copy/ts3agent.package.epvenue-repro-collide-1220-steam167 (+ ea169 if needed); node tools/builds.ts add ... --kind ts3agent; (2) queue dry-run then shows only that pin as fail today; (3) selftest-all incremental + gate-check; (4) game run by chain owner.

## Update 14:05 PHT 12-20
Gate PASS (base bugfix/epvenue-slot-force-1220, tip fa309ca635, selftest incremental 167/0 FAIL). Chain collide-1220 armed 13:59 (after savefade-proof-rc5d-1220, which had already ended): control + fixed, then sv-savematrix-recloud-slot from epvenue-slotforce-1220. Replaced chain recloud-rest-1220 (killed by pid at 13:57 while its slot-epvenue-fixed job was in its first game minutes; orphan game 10632 killed). Open: cl-venues-hhaway-1220 (gate stamp is for 650e952ad8, tip afa103a59e: needs selftest + gate, 8 jobs, about 8 h); the pending-slot save job (sv-save-epvenue-pending-slot) is not in the collide queue.
