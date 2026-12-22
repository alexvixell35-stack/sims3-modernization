# 9400. Emergency calls: the crew, the burglar and the fine (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EmergencyCrew.cs`, checks in `EmergencyCrewChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `emergencyfirst` | on | 81000 / 81001 / 81002 | a call to the fire department or the police is the next service in the round |
| `firecrew` | on | 81003 / 81004 / 81005 | every firefighter the fire needs is sent at once, up to four in one engine |
| `burglarwaitcop` | on | 81006 / 81007 / 81008 | a beaten burglar waits for the officer who is on the way |
| `firefighterwalk` | on | 81009 / 81010 / 81011 | a firefighter stops running when the fire is out, and does not run off duty |
| `firefinetwice` | on | 81012 / 81013 / 81014 | the fine for a false call is one step, not two |

81015-81029 are spare.

## emergencyfirst

- Cause: one service is asked every ten ticks, and a call waits for its turn like the paper or the mail.
- When: Every emergency call. With all packs about 31 services take turns, so up to about 8 sim-minutes pass, 4 on average, before anybody is sent.
- Fix: when a call comes in, the called service is moved to the next place in the round, so it is asked at the next step (ten ticks) instead of after up to 30 others. No service is skipped and there is no extra work per tick. The services are the two that EA's own data marks as emergency services.

## firecrew

- Cause: the fire department works out how many firefighters a fire needs, but sends one in each round, and each with an engine of his own; a third one gets no order and waits at the corner of the lot.
- When: Every fire on more tiles than one firefighter takes. The second and third set off up to 8 sim-minutes apart while the fire grows.
- Fix: when a firefighter is sent and EA's own count asks for more, EA's own "one more" mark is set, the one it uses for a second maid. The next firefighter takes one of the three free seats of the engine that was called in the same moment (EA's own list of passengers), so the crew arrives together. The number of firefighters and the highest number stay EA's. When the driver gives up after EA's four tries, one of the others starts EA's own way with the rest, so nobody waits for good.

## burglarwaitcop

- Cause: after a lost fight EA tells the burglar to wait for the arrest, but unless the officer already stands on the lot the next line sends him away.
- When: Call the police and win the fight while they drive. The burglar runs off, the officer finds nobody, and the reward is not paid.
- Fix: the burglar stays in EA's waiting state while an officer drives to this lot. The officer then arrests him by EA's own branch for that state, and the household gets EA's reward. The state has no way out of its own, so every half hour (the time of its sibling "wait to be fought") he is sent off when no officer is on the job any more. This also works for a burglar who waited when the game was saved. The police must have been sent: when they are called but not yet on the road he runs off as before.

## firefighterwalk

- Cause: every firefighter is told to run at full speed when he is created and nothing takes that back; the fastest request wins, so the walk that EA asks for on leaving has no effect.
- When: After a fire the firefighter sprints from one chat to the next. A firefighter who visits a park or shop on his day off sprints there too.
- Fix: the request is given back when the fire is out or the firefighter leaves, and at once for a firefighter who comes to town on his day off. During a fire EA's own fire states ask for the run themselves, so nothing changes there.

## firefinetwice

- Cause: the last firefighter of a false call charges the fine, which reports "done", and then reports "done" a second time.
- When: Order the fire department from the services list with no fire. When the family cannot pay, he is told to take an object and to drive away at the same moment.
- Fix: for the last firefighter of a false call EA's own steps are done once: the call is closed, and the charge reports "done" by itself, also after an object was taken.

## Overlap

- `firefightercount` (docs/593, on) limits the number to the size of the pool; `firecrew` keeps to the same limit.
- `burglarstuck` (#1308) helps an officer who already knows his burglar; here he does not know him yet. No method is swapped by both.
- docs/data/mod-method-diff.csv: simler90's core mod does not replace any of these methods.

## Looked at and left alone

- The fire engine may take 30 sim-minutes for the drive, the police 5 (lead `firedrive`): left alone. The 30 is not a tuning value, but EA has no other number for the fire department, so any shorter drive would be invented. The same number is also the deadline after which the game sets the car down at the kerb; with a shorter one the engine would appear in front of the house whenever traffic holds it up.
- A fifth firefighter (a fire on more tiles than four can take) finds no seat and comes as in EA's game.
- A burglar who is beaten before the police have been sent: with `emergencyfirst` that gap is about a quarter of a sim-minute.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
