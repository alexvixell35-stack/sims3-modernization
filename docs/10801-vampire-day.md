# 10801. The day of a vampire (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VampDay.cs`, checks in `VampDayChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]; values are from the
shipped tuning.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `vampbedtime` | on | 95030 / 95031 / 95032 | a grown vampire of the town without fixed hours gets up at sunset, so he sleeps by day |
| `vampbedtimehh` | on | 95033 / 95034 / 95035 | a grown vampire of the household without fixed hours gets up at sunset, for what he does by free will |
| `vampgoinsidehh` | on | 95036 / 95037 / 95038 | an idle vampire of the household who heats up in the sun goes inside, with free will on |
| `vampthirststop` | on | 95039 / 95040 / 95041 | thirst ends what a vampire chose himself, at the limit EA has for hunger |

95042-95059 are spare.

## vampbedtime

- Cause: townie vampires go home to bed at 22:00, when their night begins, and by day no venue lets them in
- When: Without a job the wake-up time is 6:00 and bed time 8 hours before it. GoHome.CalculateScore adds the late push from then on, and Lot.HowMuchItWantsSimToCome refuses vampires by day.
- Fix: a grown vampire without a job or school that has fixed hours gets up at sunset, and bed time is the 8 hours before it (EA's own number). Sims on duty (roles, services) keep EA's answer.

## vampbedtimehh

- Cause: your own vampire goes to bed at 22:00 by himself and sleeps through the night that gives him his skill bonus
- When: As for townies. An order that runs, free will off, a job or school with fixed hours: EA as before.
- Fix: the same answer while free will is on and no order of the player is running.

## vampgoinsidehh

- Cause: your idle vampire stays in the sun until he collapses, unless you tell him to go in
- When: BuffHeatingUp.OnAddition shows a message and sends only townies home. The moodlet ends after 180 minutes with a knock-out.
- Fix: with free will on and nothing in the queue he goes inside with EA's own action, by EA's own test (outside, not protected, a front door). Looked at when the moodlet comes and every 10 minutes while it lasts.
- EA queues the idle animations of a Sim who does nothing as actions of priority Zero. The fix took them for "busy" and asked again 10 minutes later (r22-snfix: "still busy with Idle"); they count as idle now.
- Log: `vampgoinsidehh: not sent inside: ...` names what stopped it (busy, free will off, EA's test), once per reason.
- Repro: the first game run borrowed an NPC and the fix gave up without a count; likely he was busy. The step now makes a vampire of its own in the active household, waits until he is idle, and removes him. `vampgoinside` (docs/6603) leaves him alone, so both repros can run in one load. Not yet run in game again.

## vampthirststop

- Cause: a vampire goes on with what he chose himself until he dies of thirst; a human stops at hunger -62
- When: Motives.StressExitCheck and FunExitCheck know every other need that stands in for hunger: a horse's thirst, brain power, battery, upkeep.
- Fix: at EA's limit for hunger (-62; -82 for a Neat Sim who cleans) what he chose himself ends, and he does not choose such a thing again before he has drunk. An order goes on; EA's thirst moodlets tell the player, as before.

## Works with

- `selfemployedbedtime` (#1788) swaps `HoursUntilWakeupTime`, too. It leaves vampires out unless this fix is in the build and on. Any order.
- `vampgoinside` (#1658) does the same for townies; the two never act on the same Sim.
- `skillreturn` (#1795) takes work up again after a need; its thirst test is the same shared helper (`UrgentNeeds.cs`, the same file on #1768, #1779, #1782 and #1795).
- simler90's core mod replaces none of the methods swapped here (docs/data/mod-method-diff.csv).

## Looked at and left alone

- The birthday without a cake comes 10 hours before a Sim gets up, at 22:00 at the latest: 22:00 instead of 20:00 for such a vampire. In line with EA's note for that number.
- A vampire who works by day: his job says when he gets up.
- Teen vampires have no thirst and do not burn.
- Mermaids have no limit in EA at which a dry skin ends work; nothing shows that one was meant.
- A spell on everybody in the room, and research that goes on after a find: every order gives one result by EA's design.
- Zombie parents cannot care for babies: EA's rule.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. An NPC without a job becomes a vampire for the test. For the household switches he counts as a Sim of the player.
