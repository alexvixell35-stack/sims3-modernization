# 9203. Sims carry on with the job the player gave them (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/JobCarryOn.cs`, checks in `JobCarryOnChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Rules, the same for all careers:

- Only a job that the player accepted, that is set up and not done. The Sim never picks a job, a style, a talk or anything that costs money.
- An order of the player always wins. Nothing is added while one is in the queue, and nothing while something the game itself put there has not ended (a reaction, the walk to the job). What is added has a priority just below an order, so EA takes it off by itself the moment the player gives one. It shows in the queue and can be cancelled like any order.
- What counts as an order: all that the player picks in a pie menu, on an object, the ground ("go here"), the map or the phone, and what follows from it (EA's flag `UserDirected`, set in `PieMenu` and handed on by `SetAsContinuation`); and what has the priority level `UserDirected` without the flag (the home button, a yes to an invitation, a number dialled on the smartphone), except the other half of a talk that another Sim began. EA's reactions have neither, although they are not autonomous. The walk to this job is never another order, whoever began it; only when it is cancelled on the way, the Sim is left alone.
- After any other order, or after the player cancelled such a step, the Sim is left alone (the look comes once a game minute: an order that is over before the next look is not seen). It starts again when the player does the work by hand (vaccinate, promote ...) or sends the Sim to the job again.
- Nothing is added while a need is in EA's red range, while the Sim takes care of hunger, bladder, energy or hygiene, or while he sleeps.
- The way back to a job only when the Sim left on his own, in working hours, and once each time he leaves (again when a reaction pushed it out of the queue).

One look a minute at the played household, and only while one of them has such a job; it costs nothing otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `doctorcarryon` | on | 79180 / 79181 / 79182 | a doctor takes the next patient, comes back from a break, and goes back to the hospital |
| `filmcarryon` | on | 79183 / 79184 / 79185 | a film star promotes to or auditions the next Sim, and comes back from a break |
| `stylistcarryon` | on | 79186 / 79187 / 79188 | a stylist comes back to the client after a break |
| `jobfrommap` | on | 79189 / 79190 / 79191 | "go to the job" on the map starts at once, also during the shift at the workplace |

79192-79209 are spare.

## doctorcarryon

- Cause: after each patient the doctor waits for the next click, although EA wrote a method that finds the nearest patient; after a job outside the hospital only the film career sends its Sim back to work.
- When: A clinic of two hours needs a click for every patient, and a TV near by wins against them. After it the doctor stands in the park, "missing work", until somebody notices.
- Fix: the nearest waiting patient is next, also the first one after the arrival; at a house call the exam is given to the patient who waits. After a job outside the hospital, in working hours, EA's own trip to work follows, unless the player has queued something.

## filmcarryon

- Cause: the same as for the doctor: every promotion and audition is a click of its own, and an errand in a rabbit hole does not lead back to work, because EA takes the errand itself for the way there.
- When: A promotion job asks for several Sims one by one; the star chats or dances between two of them.
- Fix: the nearest Sim on EA's list for the promotion or audition is next. An errand in a rabbit hole leads back to work, too.

## stylistcarryon

- Cause: a Sim who leaves a job for a need stays away, and nothing sends him back.
- When: The stylist goes home to eat and then watches TV, the client waits, the time of the job runs out.
- Fix: EA's own trip to the job. The makeover itself stays with the player.

## jobfrommap

- Cause: the button of the message for a new job ends the shift at the hospital or studio for the trip; the entry of the map tag for the same job only waits behind it.
- When: The player clicks the map tag of a clinic at noon; the doctor sets off when the shift is over.
- Fix: the shift is ended for the order, as the button does it. This is the only switch here that ends something that is running, and only for the player's own click.

## Overlap

- docs/9200 (`jobshiftend`, `jobontheway`) and docs/9201 (`clinicagain`, `clinicclosing`) make the same jobs safe against the end of the shift and cancelled trips; all hooks stack in any order.
- Ghost hunter and investigator belong to docs/9100 and up. The driver has one list of careers (`CrySlot`); a career can be added there.
- `lifeguardsurvey` and `perfectdayxp` swap `Job.OnCompletion`, too; they stack.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- Architect: every step (talk, design, turn in) is a choice of the player; taking measurements goes on by itself already.
- Starting the next job on the list: the player's choice.
- Teachers and the self-employed have no jobs on the map.

## Repairs

- Until now every action that is not autonomous counted as an order. So the walk to the job, the player's or ours, and every reaction to a SimBot, mummy, ghost or death stopped the help, often right at the arrival: the first patient or fan was not taken. Now only an order of the player does (1 Jan 2027, proven in game, run solo-1768w).
- A reaction that comes while the Sim does a step we added takes that step off the queue (EA's `RemoveLowerPriorityInteractions`, reason `HigherPriorityNext`). That looked like a cancel by the player and ended the help. Now the step is tried again after the reaction, at the job and on the way back; the player's click on the cross still ends it (1 Jan 2027, proven in game, run solo-1768w). A walk the player ordered himself is not repeated: when a reaction pushes that one out before he is on the lot, it is gone, as in EA's game.
- The way back to the hospital or studio at the end of a job asked the same loose question: a waiting reaction or our own next step counted as other plans of the player, and he was not sent. Now only an order does, and the way to work is put behind a waiting reaction (1 Jan 2027, proven in game, run solo-1768w).
- One step that came to nothing (a failed walk, a partner who did not answer, a person whom EA's test refuses just now) counted as a cancel by the player and ended the help for the whole job. Now only his click on the cross does (`PlayerClick.cs`, the same file as in docs/9103). That person is left out for five minutes and the next one is taken; the way back is tried again after five minutes. After three such steps in a row the help ends until the next arrival or until the player does the work by hand (1 Jan 2027, proven in game, run solo-1768w).
- The click on the cross counts at any time: also in the middle of a talk (EA counts the patient, fan or actor when the talk begins), and also when a reaction comes before the Sim has stopped. It stays in force when he leaves the lot and comes back by himself, until the player does the work by hand or sends him to the job again. A click that takes away the work he ordered by hand counts the same, and so does a click that is followed by another order. A step counts as failed when nothing more was done and EA has not struck that person off itself (1 Jan 2027, proven in game, run solo-1768w).
- The nearest patient is now looked for like the nearest fan: on the lot, awake, in the world. EA's own search also names one who cannot be talked to or is not on the lot yet, so it is not used any more; EA brings those to the doctor itself, except one who waits within 5 tiles of him just outside the lot: he is taken too (1 Jan 2027, proven in game, run solo-1768w; no forced test for the one outside).
- A talk of ours that led the doctor over the edge of the lot was taken for an order of the player, and he did not come back. Now it stays ours (1 Jan 2027, proven in game, run solo-1768w; no forced test covers this one).

## Needs of occults and robots (corrected 2026-12-22)

The first version did not see that a vampire who left the workplace to drink was seeing to a need, and could send him back before he had drunk. All fixes that let a Sim carry on now ask one shared helper, `UrgentNeeds.cs`: hunger, sleep and bladder, and what stands in their place, a vampire's thirst, a mermaid's hydration, an alien's
brain power, a Plumbot's battery and upkeep, a PlantSim's water, and a SimBot's short circuit. It uses EA's own moodlets and thresholds (shipped motive tuning: Hungry and Thirsty both begin at -36, the
stress limit for hunger is -62). The file is the same on every branch that has it (#1768, #1779, #1782, #1795), so they merge in any order. No switch and no counter of its own.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `doctorcarryon-force` also proves, with the switch on, that a reaction only delays the next
patient while a click and the home button end the help (op `marks`). The whole
way in one piece (the click on the map tag, EA's own walk, a break, the way back; op `way`) is NOT shown: three runs ended before the doctor
arrived, because the test Sim dropped the order and did something else. The op stays in the agent, the repro no longer runs it. Op `pushed` (also in `stylistcarryon-force`, for the way back) lets a
reaction, a click or a cancel take our step off the queue; its kinds `begun`, `gone` and `late` are a click on the cross in the middle of the talk, when the
patient has just stopped asking, and before a reaction. Op `missed` lets three steps in a row fail, op `far` puts one on another lot on EA's list. Op `plans` asks the question of the end of a job; that the doctor then goes
back to work is not covered by a forced test.
