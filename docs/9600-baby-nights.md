# 9600. Nights with a baby (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BabyNights.cs`, checks in `BabyNightsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

How a night goes in EA's game: every quarter of an hour the crying reaches all Sims on the lot. Everybody from child age up who sleeps, except Heavy Sleepers, gets the moodlet, gets up, walks to the baby and is angry at it. Then each free teen and adult looks for something to do, and "look after the baby" is far ahead of everything else for all of them. The wake-up itself and the moodlets stay as they are.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `babyneedfirst` | on | 83000 / 83001 / 83002 | a hungry, dirty or lonely baby on the floor is cared for first, the crib comes after |
| `babyoneclaim` | on | 83003 / 83004 / 83005 | while one teen or adult takes care of a baby or toddler, the others neither go there on their own nor stop what they chose themselves because of it |
| `babywalkone` | on | 83006 / 83007 / 83008 | at night one teen or adult walks over to the crying baby, not everyone who was woken |
| `backtobed` | on | 83009 / 83010 / 83011 | a Sim woken by noise at night goes back to the same bed when it is quiet |

83012-83059 are spare.

## babyneedfirst

- Cause: care of a baby is scored by how bad the need is, but the crib gets the full score for every baby on the floor.
- When: The factor is 0.2 for a hungry baby, 0.5 for a very hungry one or a full diaper, and always 1 for the crib. So the baby is picked up, put into the crib, picked up again for the bottle, and so on. It cries through all of it.
- Fix: the most urgent open need gets the score that EA gives the crib (1), and the crib gets 0 until no need is open. So the baby is attended to at least as soon as before, but with the right action first. Hunger and hygiene are open as soon as EA's own curves score them, company with EA's "Lonely" and "Desolate". No file value changes: the two scoring methods are corrected in code. It applies only to a baby that lies awake on the floor while a free crib is on the lot. Once it is in somebody's arms EA's scores apply as before (a full diaper next, then the crib when the arms must be free). Toddlers, sleeping babies and the player's orders keep EA's rule.

## babyoneclaim

- Cause: a child is refused only when somebody holds it already; until then every free teen and adult picks the same child, and EA ends whatever they chose themselves so that they can.
- When: All grown Sims stop what they do and walk to the same baby, one picks it up, and the others have walked for nothing.
- Fix: while a teen or adult has an action for this child at the head of the queue, holds it, or the child eats in the high chair (EA lets nobody take it out then), the other teens and adults cannot help. For them two things change:

  - the child scores 0 for their own choices, so they do not go there;
  - EA's question "is this Sim leaving a child unattended?" is answered with no, so they keep on with what they chose themselves. EA ends such an activity at the first look while a child of the household is awake and at Hunger -35, Social -60 or Hygiene -60 or below, so that the Sim goes and helps. Without this half they would stop, find the child taken, pick something and stop again.

  Children in a crib or high chair count too. Feeding in the high chair and taking a child out are actions on the furniture, not on the child, and a toddler in there is not attached to it, so the child's posture tells where it sits. Cleaning the chair is not looking after the child.

  **When the claim ends.** Nobody writes a claim down: the queues are read each time. So the child is free again, and EA's rule calls the others again at their next look, as soon as the action is done, interrupted, cancelled or fails on the way, and when the Sim is reset, leaves the lot, dies or is gone. For a Sim who is stuck with the action still in the queue there is a limit: after EA's own time for waiting for another Sim (`kNumMinToWaitOnPreSync`, 30 game minutes in the shipped tuning, read at run time) the claim lapses, unless the child is already taking part in the action. EA's behaviour is back from then on. That time is noted in memory only and starts again after a load.

  Who goes is EA's own scoring. The claim covers the whole child, not only one need: EA lets one Sim at a time hold it. The next need is open to everybody as soon as the first one is done. A player's order ignores the claim and also counts as one.

## babywalkone

- Cause: every Sim whom the crying wakes walks up to the baby to be angry at it, however many are there.
- When: Six Sims stand around one crib at three in the morning.
- Fix: in EA's bedtime hours of the woken Sim, the walk to the baby is left out when another teen or adult is walking over, looks after it or holds it. The Sim is awake and has the moodlet as before. If the one who goes gives up, the others are free to go. Children do not count as "somebody goes".

## backtobed

- Cause: the noise gets everybody out of bed, but going to bed without being tired is allowed only with Energy at 50 or less.
- When: Whoever has slept for half the night is above that: the whole family stays up after the first cry, and the player sends each of them back to bed.
- Fix: the Sim, the bed and the kind of sleep are noted when the noise wakes somebody in EA's bedtime hours. Once a game minute it is checked whether the moodlet is gone, the Sim holds no child and does nothing he needs. Then EA's own sleep action for the same bed is added as his own, cancellable choice, with EA's tests (noise in the bedroom, coffee, bed taken). EA's question "may he go to bed without being tired?" is answered with yes for him until he sleeps, so his own choice may also take him there earlier. Entertainment he picked himself in the meantime ends, the way EA's autonomy replaces an action by a much better one. Any order or cancel by the player, the wake-up time, full Energy or leaving the lot ends it. After three failed tries he stays up. It needs Free Will. Works for beds, tents, pods, coffins and every other place to sleep, and for noise from stereos and TVs.

## Overlap

- `Motives.IsSimLeavingInfantUnattended` is hooked by no other branch so far; a later hook there stacks.
- `nextplan` and `facilityplan` hook the same in-use factor (GameObject.GetInUseAutonomyMultiplier) and leave Sims out on purpose. The hooks stack in any order, and a child is only touched here.
- The baby fixes of docs/4100 to 4105 (`cryroomdrop`, `caregivermonitorlazy`, `selfpickupcarrier` and others) swap other methods. With `cryroomdrop` the crying ends in time, so `backtobed` acts sooner. Merge in any order.
- simler90's core mod replaces none of the methods swapped here.

## More to measure

Two more repros for `babyoneclaim`, each with its queue: `babyoneclaim-chair-force` (off and on: a toddler in the high chair, one Sim gives baby food, what may the other one do) and `babyoneclaim-free-force` (on only: the claim is taken and then ended by an interruption, a reset, no way to the child, leaving the lot, and the time limit for a stuck Sim; each time the other Sim must be held off before and free to go and called by EA's rule after). Both are SIMULATED: the claim is put straight into the first Sim's queue and everything is read in the same command. The first three ends are EA's own queue calls; for leaving, the Sim only counts as off the lot; for the time limit, the start of the claim is put back.

Game run of 2026-12-24: `babyoneclaim-force` passed. In `babyoneclaim-chair-force` the toddler never got into the chair, in `babyoneclaim-free-force` the first Sim's order was over before the next step looked, and in `babywalkone-force` the second Sim did not move, so none of them showed the case. Now the toddler is set into the chair (SIMULATED), the claim does not wait for EA to accept the order, and `babywalkone-force` is SIMULATED: one Sim counts as on his way to pick up the baby, and the question of the fix at the start of EA's walk is asked directly for a second Sim at bedtime. Off: he walks there too. On: he stays. That he stands still in the game is not shown.

`backtobed-force` is SIMULATED since the run of 2026-12-24, in which the Sim never fell asleep (likely EA's refusal "not tired" at Energy 60). Now nobody sleeps or walks: a free Sim with Energy 60 at bedtime is noted as woken the way the hook on the noise does it, then EA's question "may he go to bed without being tired?" is asked and one minute of the fix is run. Off: no, and no order to sleep. On: yes, and EA's sleep order for the same bed is in his queue. That the noise wakes him and that he then falls asleep is not shown.

Soak queue `tools/harness/queues/babynight-soak-1222.json`: a family of six (two adults, two teens, a child, a baby made by EA's own birth code), one night from 21:00 to 7:00, first with the four switches off, then on, from the same start. The agent step `babynight` writes one line per night: trips to the crib, grown Sims who got up and how often, hours slept per Sim, minutes the baby cried and was hungry. One night each is a sample; repeat both jobs when the difference is small.

## Looked at and left alone

- EA ends an activity that a teen or adult chose by free will while a baby or toddler of the household is awake and hungry, dirty or lonely (`Motives.IsSimLeavingInfantUnattended`). A player's order is not ended by it. That stays as it is for everybody who can help; only a Sim who cannot, because another one does already, is left alone (`babyoneclaim`).
- That rule also counts Hygiene from -60 on, while a diaper change is scored only near -100, so for some hours it calls Sims who then find nothing to do. Not changed here.
- A parent who carries a child scores the crib with 1 when the arms must be free: correct as it is.
- The Megaphone wakes Sims on purpose: no return to bed.
- Pets woken by noise walk away from it; they have no bedtime.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Install order of the score hook (2026-12-23)

`ScoringFunctionsForBabiesAndToddlers.PutBabyOrToddlerInCrib` is a `[ScoringFunction]`. EA's `Autonomy.FindAllScoringFunctions` binds every such method to a delegate during the
start-up event [verified, decompiled], and EA's handler for that event runs before ours. The hook used to go in from `ApplyTuned`,
after that, and `Patch` refused it in every logged load ("already compiled", 3 of 3 on 12-22): that part of babyneedfirst did nothing.
It now goes in from `Apply` (static constructor, before the event), as main's wish delegate hooks do; those were accepted in
every logged load. `ApplyTuned` arms it when the switch is on. Not run in game since this change; the applied log must say `PutBabyOrToddlerInCrib: ok`.

In r40-big01 (2026-12-24) the off arm was BROKEN, and with the switch on the Sim was allowed back to bed but got no order (no error). Read in code, not proven: `BbnStep` came as far as EA's test of the bed, or the queue refused the action. EA's test refuses a Sim's own choice also for a bed with another owner, a loud device in the room or a coffee buff; then the fix asks again a minute later, for a played Sim too. The repro now takes a bed without an owner, removes such buffs, and ends with "setup: EA's own test refuses this bed for another reason: ..." when EA still says no. In r41-big01 (2026-12-24) the off arm was BROKEN again and the on arm stopped with "a loud device in the room": a TV or stereo was on. During the test's one call the bed now counts as in no room, which EA's question about loud devices answers with no; the devices stay on, and in the game EA's refusal stands. Not run in this form yet.
