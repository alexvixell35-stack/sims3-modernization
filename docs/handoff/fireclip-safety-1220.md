# fireclip household safety (v0.3.6 blocker), 2026-12-20

Run v036rc4-fire-1220, job v036-fireclip-arms-steam (rc4b-steam167, 5 rounds per arm, 8 s samples).

## Verified
- Lala died (or began dying) in OFF round 3, not ON round 3: list_sims at off #3 (01:08:21) already shows her selectable:false, absent from on #3 onward (all later rounds, off ones too). Grim Reaper tasks appear in ts3native.log (ufplan "Grim Reaper"). No death/burn line names Lala; her last routefail lines are at the mailbox (1265,1751) with ReactToFire / Extinguish plans failing (NoDestinationSpecified / DestinationPortalLocked). No fireclip repair is counted for her in round 3 (react repaired is 5 in the whole run, all in ON rounds).
- v0.3.5 shipped kFireClip=True (NPCs) and kFireClipHh=False (git show v0.3.5:tools/setup/build-fixes.ts lines 954-955). rc4 turns the household half ON (build-fixes.ts 1210). With it OFF in v0.3.6 players keep exactly the v0.3.5 behaviour.
- Fire clip FireClipCheck: cases 0, fireclip put-out path never acted; only the react half acted (repaired 5, would 35 during off rounds). RemoveFire half never reached.
- react half (FcrRepair in FireClip.cs): only after EA's PlanToNearestFire failed; it re-plans a normal route (1.5-3 m ring in any room, else nearest place within 6 m). It never cancels, resets, teleports or clips; it cannot cancel a flee or extinguish by itself. Worst case it walks a Sim toward the fire edge (<= 3 m / nearest <= 6 m) that EA would have left standing.

## Inferred
- "Fire!!!" standing after a repair: ReactToFire is pushed again by the fire each time; the repair gives a plan to a place near the fire (goal level 1 room 10 vs Sim on level 0 via stairs), the Sim arrives and stands in the Fire!!! animation inside the burning range. Repaired again and again is plausible (react repaired 3 in on #1 and #5 rounds) but not counted per Sim. 8 s sampling cannot separate it.
- Lala's death cause unknown; the ON arm cannot have caused it (it began in OFF round 3).

## Unknown
- Why the Sim died (burn vs other); Lala's position at death; per-Sim time in Fire!!!; whether ON keeps Sims near fire longer. 5 rounds cannot show it.

## Recommendation
Household half OFF in v0.3.6 (kFireClipHh=False, as v0.3.5); NPC half stays ON. No proof of benefit (no cases handled, fire left: off 3, on 5; Fire!!! standing off 1, on 3; but the only death sits in an OFF round). Re-enable household only after a rerun that logs, per Sim, time in Fire!!! and until the fire is out, and the death cause.

## Rerun v036-fireclip-rerun1-1220 (chain pid 7752)
Same single job and same fire-clip-arms repro (5 rounds per arm), pinned rc4b; it cannot answer "safe and helps": no time-until-out, no per-Sim Fire!!! duration, no death cause, no statistics. NOT replaced here (context ran out); a better queue still has to be written on this branch (repro: log per-Sim queue every 2 s, fire-out time, >= 15 rounds per arm, cause on death via sim_details moodlets/burn). Est. 15 rounds x 2 arms x ~66 s = ~35 min plus ~3 min load.
