# 9600. Nights with a baby (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BabyNights.cs`, checks in `BabyNightsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How a night goes in EA's game: every quarter of an hour the crying reaches all Sims on the lot. Everybody from child age up who sleeps, except Heavy Sleepers, gets the moodlet, gets up, walks to the baby and is angry at it. Then each free teen and adult looks for something to do, and "look after the baby" is far ahead of everything else for all of them. The wake-up itself and the moodlets stay as they are.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `babyneedfirst` | on | 83000 / 83001 / 83002 | a hungry, dirty or lonely baby on the floor is cared for first, the crib comes after |
| `babyoneclaim` | on | 83003 / 83004 / 83005 | a Sim's own choice leaves a baby or toddler alone while somebody is on the way to care for it |
| `babywalkone` | on | 83006 / 83007 / 83008 | at night one teen or adult walks over to the crying baby, not everyone who was woken |
| `backtobed` | on | 83009 / 83010 / 83011 | a Sim woken by noise at night goes back to the same bed when it is quiet |

83012-83059 are spare.

## babyneedfirst

- Cause: care of a baby is scored by how bad the need is, but the crib gets the full score for every baby on the floor.
- When: The factor is 0.2 for a hungry baby, 0.5 for a very hungry one or a full diaper, and always 1 for the crib. So the baby is picked up, put into the crib, picked up again for the bottle, and so on. It cries through all of it.
- Fix: the most urgent open need gets the score that EA gives the crib (1), and the crib gets 0 until no need is open. So the baby is attended to at least as soon as before, but with the right action first. Hunger and hygiene are open as soon as EA's own curves score them, company with EA's "Lonely" and "Desolate". No file value changes: the two scoring methods are corrected in code. It applies only to a baby that lies awake on the floor while a free crib is on the lot. Once it is in somebody's arms EA's scores apply as before (a full diaper next, then the crib when the arms must be free). Toddlers, sleeping babies and the player's orders keep EA's rule.

## babyoneclaim

- Cause: a child is refused only when somebody holds it already; until then every free teen and adult picks the same child.
- When: All idle grown Sims walk to the same baby, one picks it up, and the others have walked for nothing.
- Fix: while a teen or adult has an action for this child at the head of the queue, the child scores 0 for the other Sims' own choices. Nothing is stored: the queues are read each time, so the child is free again at the moment the action is done, cancelled or fails on the way. Who goes is EA's own scoring. The claim covers the whole child, not only one need: EA lets one Sim at a time hold it, so a second Sim for another need would walk for nothing too. The next need is open to everybody as soon as the first one is done. A player's order ignores the claim and also counts as one.

## babywalkone

- Cause: every Sim whom the crying wakes walks up to the baby to be angry at it, however many are there.
- When: Six Sims stand around one crib at three in the morning.
- Fix: in EA's bedtime hours of the woken Sim, the walk to the baby is left out when another teen or adult is walking over, looks after it or holds it. The Sim is awake and has the moodlet as before. If the one who goes gives up, the others are free to go. Children do not count as "somebody goes".

## backtobed

- Cause: the noise gets everybody out of bed, but going to bed without being tired is allowed only with Energy at 50 or less.
- When: Whoever has slept for half the night is above that: the whole family stays up after the first cry, and the player sends each of them back to bed.
- Fix: the Sim, the bed and the kind of sleep are noted when the noise wakes somebody in EA's bedtime hours. Once a game minute it is checked whether the moodlet is gone, the Sim holds no child and does nothing he needs. Then EA's own sleep action for the same bed is added as his own, cancellable choice, with EA's tests (noise in the bedroom, coffee, bed taken). EA's question "may he go to bed without being tired?" is answered with yes for him until he sleeps, so his own choice may also take him there earlier. Entertainment he picked himself in the meantime ends, the way EA's autonomy replaces an action by a much better one. Any order or cancel by the player, the wake-up time, full Energy or leaving the lot ends it. After three failed tries he stays up. It needs Free Will. Works for beds, tents, pods, coffins and every other place to sleep, and for noise from stereos and TVs.

## Overlap

- `nextplan` and `facilityplan` hook the same in-use factor (GameObject.GetInUseAutonomyMultiplier) and leave Sims out on purpose. The hooks stack in any order, and a child is only touched here.
- The baby fixes of docs/4100 to 4105 (`cryroomdrop`, `caregivermonitorlazy`, `selfpickupcarrier` and others) swap other methods. With `cryroomdrop` the crying ends in time, so `backtobed` acts sooner. Merge in any order.
- simler90's core mod replaces none of the methods swapped here.

## More to measure

Soak queue `tools/harness/queues/babynight-soak-1222.json`: a family of six (two adults, two teens, a child, a baby made by EA's own birth code), one night from 21:00 to 7:00, first with the four switches off, then on, from the same start. The agent step `babynight` writes one line per night: trips to the crib, grown Sims who got up and how often, hours slept per Sim, minutes the baby cried and was hungry. One night each is a sample; repeat both jobs when the difference is small.

## Looked at and left alone

- A crying baby does not end what a parent does for fun: EA's rule, kept.
- A parent who carries a child scores the crib with 1 when the arms must be free: correct as it is.
- The Megaphone wakes Sims on purpose: no return to bed.
- Pets woken by noise walk away from it; they have no bedtime.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
