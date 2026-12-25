# 12403: npc_census, what the townies do all day

2026-12-25. Test tooling only, nothing for players. Built from EA's decompiled code. The day-long repros ran once per arm and world on
2026-12-25; the part on why they do nothing (below) has **not yet run in game**.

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
| `asleep`, `at_work`, `reacting`, `walking`, `talking`, `no_action`, `using`, `other` (`_pct`) | share of the time by state; the first that fits, in this order. Work includes school, `walking` includes a ride. `no_action` = nothing in hand, which includes Sims the game has faded out at home; lines written before this was renamed say `idle` |
| `starts`, `starts_per_sim_hour`, `autonomous` | actions begun; those of his own free will. The other half of someone else's social does not count |
| `trait_fits`, `trait_against` | autonomous starts that one of his traits speaks for or against: a trait's gain or loss in the action's tuning, for socials the traits EA requires or encourages |
| `talks`, `talks_by_played`, `talk_minutes_avg` | talks begun, those a played Sim began, average length |
| `talks_partner`, `_friend`, `_acquaintance`, `_enemy`, `_stranger` | what the first two are to each other when first seen |
| `no_action_max_min` | longest stretch without an action of one Sim |
| `nothing_all_hour` | Sims watched for 50 minutes or more of an hour who began nothing and were idle for 95% of it |
| `sims`, `kinds`, `kinds_per_sim` | total only: Sims met, different actions, different actions per Sim |

Each sim hour writes two log lines, `npc census (arm) hour N time:` and `... acts:`; the end writes two `total` lines. The `status`
answer holds the totals and the 25 most frequent actions.

## Why they do nothing

`mods/ts3agent/src/plugin/Handlers/NpcCensusWhyHandlers.cs`. `op: part` counts under a name from then on, a name used before goes on where it
was. Each part ends in lines `npc census (arm) part NAME ...`:

| Line | Meaning |
|---|---|
| `speed` | sim-minutes, real seconds, and `seen_at_once`: townies on screen on average |
| `idle seen`, `hidden_home`, `hidden_elsewhere`, `unseen_shown` | time without an action by who could see it. Hidden: the game fades an unwatched Sim indoors on a home lot to nothing (`SimUpdate`) |
| reasons in it, first that fits | `off` autonomy off; `action_queued` something waits in his queue; `blocked` a situation rules out the only search far Sims get; `found_nothing` he has searched since his last action, without result (he may be waiting for the next search); `waiting_search` in EA's queue for his first search; `searching`; `pause` EA's 5 sim-minutes after an action; `other` |
| `run_*` | how long he had been idle by then, sim-minutes |
| `search` | searches by near (`high`) and far (`low`) simulation: found something, went home, nothing; the wait in EA's queue; `lost` = marked as queued for an hour, yet in no list |
| `off_by_min` | minutes of `off` and `blocked` with the Sim's first situation. EA does not record who switched autonomy off, so this is a hint |
| `seen time`, `seen acts` | the table above for the seen Sims only, talks and relations included |
| `seen gaps` | idle sim-minutes between two actions, share in near simulation, indoors, on the active lot |
| `seen does` | what they did, minutes/starts, the 40 longest |

`op: look` puts the camera on the public lot with the most townies, never the same twice, and holds it there. If fewer than two are left for
half an hour, it moves on (`lot_changes`).

| Repro | What |
|---|---|
| `npccensus-why-seen-off`, `-on` | Bridgeport 18:00 to 2:00, normal speed, four hours at each of two busy lots, a look every sim-minute |
| `npccensus-why-away-off`, `-on` | Bridgeport 17:00 to 1:00, camera at home, sim hours at normal and highest speed in turn (parts `normal`, `ultra`) |

EA searches for one Sim a pass, so at high speed Sims wait longer in sim time: a wait that shrinks from `ultra` to `normal` is the test's own doing.

## Limits

- Seen means on screen and near the camera; a wall in between is not noticed.
- `went_home` includes a trip home he chose himself.
- The two arms may look at different lots: the busiest one is picked at run time.
- **Actions shorter than the 2 minutes between two looks are missed**, short talks too. That holds for both arms, but a fix that adds short
  actions looks weaker than it is.
- Talk lengths run from the first to the last look, so they are up to 4 minutes short.
- Who began a talk is right only if nobody has left before the first look.
- Relations are read just after the talk began, so its first words may already count.
- Favourites (food, music, colour) are not measured: no link to them was found in the tuning classes read.
- One run per arm. Small differences are chance; run a pair again before drawing a conclusion from one.

## Places

Each part also writes one line per lot type (`place <type>:`, EA's type of the community lot, `home` or `street`): hours of townspeople in view, talks
that began there in view, how many of them were within one household, and how many Sims outside the starter's household were free for a talk on
that lot at that moment (awake, not at work there, in no other talk; the partner counts): average, highest, and talks with nobody else free. A
family talk with nobody else around says nothing about townspeople keeping to themselves.

## The two arms

`tools/harness/sets/npc-census-switches.txt` lists the switches (88 since 2026-12-25). **Both arms run on the combined build**, which holds all of these fixes.
ts3fixes says nothing about a switch it does not know, so on another build the arms could be the same without anyone noticing. The first step
(`op: check`) therefore looks up the setting of each name in the loaded ts3fixes, writes `npc census switches: 88 of 88 are in this build`,
and fails the repro with the missing names otherwise. The second step sets the arm and asks ts3fixes for the state of each switch. The switches
go back at the end (`op: restore`).

A fix that is hooked in only when it is on at load is there in both arms: all are on by default, and the off arm turns them off after the load.

| Repro | World | Arm |
|---|---|---|
| `npccensus-off`, `npccensus-on` | Bridgeport | off, on |
| `npccensus-off-sv`, `npccensus-on-sv` | Sunset Valley | off, on |

These four run 24 sim hours from 6:00 at the highest speed. Queue: `tools/harness/queues/npccensus-1225.json`. After a change to the list, run
`node tools/harness/gen-npc-census.ts`; `--check` reports repros or a queue that no longer match it.
