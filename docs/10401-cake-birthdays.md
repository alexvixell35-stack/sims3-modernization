# 10401. Birthdays of babies and toddlers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CakeBirthday.cs`, checks in `CakeBirthdayChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `cakecarrierawake` | on | 91060 / 91061 / 91062 | the Sim who got the order carries the baby or toddler to its birthday cake, else somebody who is awake and free |
| `birthdaykeepview` | off | 91063 / 91064 / 91065 | a birthday without a cake leaves selection, camera and walls as the player has them |

91066-91119 are spare.

## cakecarrierawake

- Cause: EA gives the job to the one on the lot whom the baby likes best: also when he sleeps, works or is a guest, and whoever got the order.
- When: You tell the father to hold the birthday, and the mother gets out of bed for it.
- Fix: when the Sim who got the order is on the lot of the cake and may pick the child up (EA's own test: human, teen or older, friendly enough, a Plumbot with the Robo-Nanny Chip), he does it. Otherwise it is EA's choice, the one the child likes best, among those who may pick it up, are awake and are not at work; babysitters and butlers may do it too. When nobody is left EA's choice stands, so the order is never lost. The carrying, the notice and the birthday itself are EA's.

## birthdaykeepview

- Cause: at about nine in the evening EA selects the birthday Sim, moves the camera there and cuts the walls away, in the middle of whatever the player does.
- When: Every birthday in the family that you do not celebrate with a cake.
- Fix: three calls are left out when they come from the Sim's own birthday without a cake: select him, move the camera, cut the walls away. The notice with the Sim's picture stays, and so do the walk aside of the others, the cheering and the growing up. Your own clicks run elsewhere, so you can select and follow the birthday Sim at any time. If he is selected already he stays selected. It is OFF by default because EA shows the birthday on purpose; whether to miss it is a matter of taste.

## Overlap

- `cakecarrier` (docs/2091, #1183) was meant to keep pets from being chosen. EA's list of the Sims on a lot (`Lot.GetSims`) has no animals, so that never happens and the switch has nothing to do; its forced repro is removed. `cakecarrierawake` uses the same hook and does not depend on it.
- Another open branch hooks `Camera.FocusOnSim` too; the hooks stack in any order.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- Household members before guests: not built. EA's liking decides among those who are free.
- Growing younger (`AgeDown`) takes selection and camera in the same way. It follows an order of the player (potion, reward), so it stays.
- A birthday with a cake never moves the camera.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. Both are simulated: `cakecarrierawake` calls EA's `HaveBirthdayFor.Run`
and reads who got the order; `birthdaykeepview` runs only EA's calls that take selection and camera, on a toddler's own task.
