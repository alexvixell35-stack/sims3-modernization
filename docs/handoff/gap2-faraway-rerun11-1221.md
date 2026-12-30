# gap2-far-away rerun11 (12-21) handoff

Job: clouding-gap2-rerun7-1220 / gap2-far-away, HOLLOW: `away takes=2 claims=0 placeholder-pickable=0 away-on=0 (away-arm)`, then `FAIL: hollow repro: fewer than 3 NPCs are away with a home that is out`.

## Cause (log evidence, ts3native.log of the job)
- `clouded-desim: far state ... offered=18 pending=2 held=2 refused scope=0 excl=0 age-career=16 seen=0`
- `clouded-desim: far refusals timedBuff=0 age=12 occult=0 career=4 seen=0`
- `far switches take: ... farcareer=1 ... farsimoccult=0`
- FS-16 (`Ft4HumanAgeOk`: human YA/Adult only; `Ft4CareerOk`: not Medical, not LawEnforcement, FarSimT4.cs:62-66) refused 12 residents for age (children, teens, elders) and 4 for career. The career rule is documented as verified (beeper-page alarm dies with the Sim, FarSimT4.cs:64-65); `farcareer` is on and does not open it by design.
- Verdict: hollow repro, not a mod bug. The listed SV homes mostly hold families with children or elders. Widening FS-16 (teens, elders, Medical/LawEnforcement) is a design change: report to Rodney (only 2 of 18 offered NPCs could be far-taken at load = 11%).

## Fix (test-only)
- tools/harness/repros.json `far-away-sv`: 3 forced rounds of `CloudedBornCheck farnpc` (harness only: an eligible NPC on the next NPC home, labelled) + `recloud_free recloud-npc` before the away-arm read and the GATE. The gate (takes >= 3) is unchanged.
- Queue tools/harness/queues/clouding-gap2-rerun11-faraway-1221.json (far-away only, same pins as rerun7, gateWaived: repro-only). Dry run OK.

## Open
- selftest-all result, commit, push to dev, chain with `--after`, PR #3 comment: see the agent report; if missing, do them in that order.
- Risk: farnpc may move an NPC whose own home is not out ("placed=moved"); the take then does not count (FnrAwayCount needs the home out). If rerun11 is hollow again with `placed=moved`, place residents only (instantiate) or recloud the moved NPC's home.
