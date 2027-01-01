# 9103. Career Sims carry on with the job (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CareerCarryOn.cs`, checks in `CareerCarryOnChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How far EA's own free will carries a job is not known yet; no run has measured it. The repro `ambcarryon-play` (queue
`force-ambcarryon-1222`, about 26 minutes) plays one job of each kind with all switches off and then on. Each Sim gets one order and
is left alone. The log says how many tasks were done after the click, by EA's free will and by these switches, and the minutes idle.
Snoop For Clues is not in it, because it needs a drive across the town.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `carryonfire` | on | 78105 / 78106 / 78107 | firefighters carry on with the next open task of the emergency |
| `carryonghost` | on | 78108 / 78109 / 78110 | ghost hunters carry on with the next ghost or spirit |
| `carryonpi` | on | 78111 / 78112 / 78113 | private investigators carry on with the next open part of the case step, and with the next report |
| `carrychild` | on | 78114 / 78115 / 78116 | a firefighter at a fire carries the next trapped child or toddler out |
| `carrygnome` | on | 78117 / 78118 / 78119 | a firefighter grabs the next angry gnome |
| `carrybanish` | on | 78120 / 78121 / 78122 | a ghost hunter banishes the next ghost, also after a scan that revealed some |
| `carryspirit` | on | 78123 / 78124 / 78125 | a ghost hunter captures the spirits that a scan revealed |
| `carrysnoop` | on | 78126 / 78127 / 78128 | an investigator looks for clues at the next marked place |
| `carrydust` | on | 78129 / 78130 / 78131 | an investigator dusts the next marked object |
| `carryreport` | on | 78132 / 78133 / 78134 | an investigator writes the next stakeout report |
| `carryonlog` | off | 78135 / 78136 / 78137 | writes one line for every finished job action: ordered, by itself or carried on, and the minutes idle |

78138-78149 are spare.

## carryonfire

- Cause: every task of these jobs needs an order of its own where EA left the action out of free will.
- When: One switch for the whole career.
- Fix: switch for `carrychild` and `carrygnome` together.

## carryonghost

- Cause: every task of these jobs needs an order of its own where EA left the action out of free will.
- When: One switch for the whole career.
- Fix: switch for `carrybanish` and `carryspirit` together.

## carryonpi

- Cause: every task of these jobs needs an order of its own where EA left the action out of free will.
- When: One switch for the whole career.
- Fix: switch for `carrysnoop`, `carrydust` and `carryreport` together.

## carrychild

- Cause: EA wants firefighters to work on their own at an emergency and gives them a need for it; fires, doors, rubble, gas leaks and grown-ups answer to it, but the data of Carry Out answers to nothing, although the code has a rule for doing it alone.
- When: A large fire with children: the firefighter puts the fires out and then stands there, or goes to watch TV, until every child has been clicked.
- Fix: when the firefighter has nothing to do at the lot of the emergency, he carries the nearest trapped child, toddler or baby out. A child another firefighter is going for is left to him. Teens and adults are left to EA's free will, which covers them.

## carrygnome

- Cause: the data answers to the need of the job, but does not allow the action without an order.
- When: A gnome invasion has two to four gnomes, and one grab in seven misses: each needs a click.
- Fix: after an ordered grab the nearest angry gnome of the job is next. A gnome that was missed vanishes for a moment; the Sim waits a sim-minute for it when there is no other. That minute is on the world's alarm list: as the Sim's own alarm it was dropped by a reset in the street, and he then never waited again until the next load.

## carrybanish

- Cause: the data does not allow the action without an order and does not name the need of the job either.
- When: A ghost invasion has two or three ghosts, and up to three in ten attempts fail: each needs a click. The same for the ghosts that a scan reveals.
- Fix: after an ordered banish or scan the nearest ghost of the job is next. After a failed attempt the ghost insults or slaps the hunter first, and the Sim waits until that is over. The scan itself is not repeated: going through the rooms is the player's search.

## carryspirit

- Cause: the need that lets him capture on his own exists only during a job, not while he scans for spirits at night.
- When: Scan For Spirits reveals several: each needs a click.
- Fix: after an ordered scan or capture the nearest visible spirit within the range of a scan (15 m) is next.

## carrysnoop

- Cause: the case marks up to three places, and the clue is at one of them; after a search without a result the action ends.
- When: Missing Flamingo, Missing Book and Spa: the investigator stands at the first place until the next one is clicked.
- Fix: the nearest marked place that has not been searched is next, also when it is on another lot; the Sim goes there as after a click. Which place has the clue is not given away. (The lead said three searches on one lot; the data marks up to three lots.)

## carrydust

- Cause: each object is an action of its own; and when the way to an object is blocked EA marks a new one, but the Sim does nothing with it.
- When: A case with up to three objects to dust for prints, or one whose object is behind something.
- Fix: the nearest marked object on this lot is next. This covers the object EA marks when the way to the first one was blocked.

## carryreport

- Cause: several reports can wait, but the action ends with the first one.
- When: Three stakeouts, three reports: each needs a click at the computer.
- Fix: the next report is written at the same computer while reports are waiting.

## carryonlog

- Cause: there was no way to see how many clicks a job needs.
- When: A tool to see how far EA's own free will carries a job, and how much the other switches add.
- Fix: off by default. The line in ts3native.log has the action, how it began, the three counts, and the minutes with an empty queue. Its counters are tasks done after a click / without a click / errors.

## When it stops (corrected 2026-12-23)

It stops when the player orders something else, clicks his own order away, or clicks two carried actions away. The first version told that by the
exit reason `UserCanceled`, but EA's own `CancelAllInteractions` (lightning, a meteor, an answered phone) leaves the same reason, so the Sim also stopped
carrying on after those. Now `PlayerClick.cs` notes which orders were clicked away in the queue on screen (EA's `HudModel`: an order, the picture of the
partner, the picture of the seat). In doubt it counts as the player's click; so does every cancel if those hooks are not in place. After an order that EA
cancelled the Sim goes on with the nearest task, also the one he was called away from. The file is the same on every branch that has it. No switch and no counter of its own.

## Repairs

- Until now every action that ended early struck its target off, also when the Sim was only called away (a reaction, a low need, EA's own cancel). So a report
  was not taken up again at the same computer, and the last trapped child, ghost or marked place was forgotten. Now a target is struck off only when the walk
  or the target itself was the trouble (also a ghost that breaks off first, EA's reason `CanceledByScript`), when the player clicked the action away, or when the Sim was called away from it four times in a row (1 Jan 2027, proven in game, run solo-1779t).

## Overlap

- #1754 (docs/9000): `ordersfirst` and `emergencyorders` tell the orders of the player by EA's UserDirected mark. A carried action has no such mark, so it is cleared with the call as before, and never stands in the way of an order that is kept. Both swap the queue in different methods.
- `fix/ghosthunter1222` (docs/8800): `ghostjoblot` makes the work at a second job lot count; with it a carried banish there counts too. Merge it first. `spiritspeed` sets how long a capture takes.
- `fix/ghostpi1222` (docs/9102): `ghostdrive` keeps EA's own need for the second job; `carry...` fills what the need does not cover.
- `fix/firejobs1222` (docs/8801), `fix/fireresponse1222` (docs/9100): no method in common.
- `InsertInteraction` and `DeQueue` are swapped by other fixes too (`inserttraitorder`, `autonomyinuseblock`, the clouded venues); this one only looks at the result after the installed body has run.

## Looked at and left alone

- Scanning the next room by itself: that would play the search for the player.
- Exorcise, capture during a job, extinguishing, doors, rubble, gas leaks: EA's free will has them. The log and the play repro show whether it is enough; if not, they can be added to the same list.
- Smash Burning Object: optional for the job, and it destroys things of the residents.

## Needs of occults and robots (corrected 2026-12-22)

The first version knew only the needs of a human, so a thirsty vampire went on until thirst was critical (-81), where a human stops at the first hunger moodlet (-36). All fixes that let a Sim carry on now ask one shared helper, `UrgentNeeds.cs`: hunger, sleep and bladder, and what stands in their place, a vampire's thirst, a mermaid's hydration, an alien's
brain power, a Plumbot's battery and upkeep, a PlantSim's water, and a SimBot's short circuit. It uses EA's own moodlets and thresholds (shipped motive tuning: Hungry and Thirsty both begin at -36, the
stress limit for hunger is -62). The file is the same on every branch that has it (#1768, #1779, #1782, #1795), so they merge in any order. No switch and no counter of its own.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. Except for `carryreport-force`, each also ends a second order by hand the way
EA's `CancelAllInteractions` leaves a running one: "carries on after EA cancelled an order" is False with the switch off and True with it on. No real
lightning or call is played. `carryreport-force` ends a begun report in three ways: called away (taken up again three times in a row), the click on the cross, and no way to the
computer (both: nothing is added). For the click the test Sim is the selected one during EA's own call.
