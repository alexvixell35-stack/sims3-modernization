# 12403: npc_census, what the townies do all day

2026-12-25. Test tooling only, nothing for players. Built from EA's decompiled code. **Not yet run in game.**

Many of our fixes want the same thing: townies that do more, with more people, that suit them. Each has its own forced test. This one
measures the sum: the same day twice from the same save, once with all of these switches off and once with all on.

## What it looks at

Agent step `npc_census` (`mods/ts3agent/src/plugin/Handlers/NpcCensusHandlers.cs`). It looks at every Sim that nobody plays about once per
2 sim-minutes, at most 8 Sims a tick, and gives him the sim time since the last look. Pets, babies and toddlers are left out. Staff
(an active role, or a service on call) only adds to `staff_hours`. It only reads; an exception is counted, never thrown. No Sim names in lines or answers.

| Number | Meaning |
|---|---|
| `sim_hours`, `staff_hours` | hours watched, all Sims together |
| `seen_pct` | on screen and within 100 m of the camera or its target |
| `home`, `other_home`, `community`, `street` (`_pct`) | share of the time by place |
| `asleep`, `at_work`, `reacting`, `walking`, `talking`, `idle`, `using`, `other` (`_pct`) | share of the time by state; the first that fits, in this order. Work includes school, `walking` includes a ride |
| `starts`, `starts_per_sim_hour`, `autonomous` | actions begun; those of his own free will. The other half of someone else's social does not count |
| `trait_fits`, `trait_against` | autonomous starts that one of his traits speaks for or against: a trait's gain or loss in the action's tuning, for socials the traits EA requires or encourages |
| `talks`, `talks_by_played`, `talk_minutes_avg` | talks begun, those a played Sim began, average length |
| `talks_partner`, `_friend`, `_acquaintance`, `_enemy`, `_stranger` | what the first two are to each other when first seen |
| `idle_max_min` | longest idle stretch of one Sim |
| `nothing_all_hour` | Sims watched for 50 minutes or more of an hour who began nothing and were idle for 95% of it |
| `sims`, `kinds`, `kinds_per_sim` | total only: Sims met, different actions, different actions per Sim |

Each sim hour writes two log lines, `npc census (arm) hour N time:` and `... acts:`; the end writes two `total` lines. The `status`
answer holds the totals and the 25 most frequent actions.

## Limits

- **Actions shorter than the 2 minutes between two looks are missed**, short talks too. That holds for both arms, but a fix that adds short
  actions looks weaker than it is.
- Talk lengths run from the first to the last look, so they are up to 4 minutes short.
- Who began a talk is right only if nobody has left before the first look.
- Relations are read just after the talk began, so its first words may already count.
- Favourites (food, music, colour) are not measured: no link to them was found in the tuning classes read.
- One run per arm. Small differences are chance; run a pair again before drawing a conclusion from one.

## The two arms

`tools/harness/sets/npc-census-switches.txt` lists the 50 switches. **Both arms run on the combined build**, which holds all of these fixes.
ts3fixes says nothing about a switch it does not know, so on another build the arms could be the same without anyone noticing. The first step
(`op: check`) therefore looks up the setting of each name in the loaded ts3fixes, writes `npc census switches: 50 of 50 are in this build`,
and fails the repro with the missing names otherwise. The second step sets the arm and asks ts3fixes for the state of each switch. The switches
go back at the end (`op: restore`).

A fix that is hooked in only when it is on at load is there in both arms: all are on by default, and the off arm turns them off after the load.

| Repro | World | Arm |
|---|---|---|
| `npccensus-off`, `npccensus-on` | Bridgeport | off, on |
| `npccensus-off-sv`, `npccensus-on-sv` | Sunset Valley | off, on |

Each runs 24 sim hours from 6:00 at the highest speed. Queue: `tools/harness/queues/npccensus-1225.json`. After a change to the list, run
`node tools/harness/gen-npc-census.ts`; `--check` reports repros or a queue that no longer match it.
