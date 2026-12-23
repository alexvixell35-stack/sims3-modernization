# 12171. A household of eight: six things that count only one member (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FullHouse.cs`, checks in `FullHouseChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Two gardeners.** `gardencredit` concerns two or more members with the self-employed Gardener career (Ambitions). The Gardening skill alone is not enough: without the career a sale adds nothing. The household gets the price itself once in any case; what doubles is the money and experience in the career.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `curfewwarnall` | on | 112050 / 112051 / 112052 | the curfew warning names every child or teen who is out |
| `dogpaperreader` | on | 112053 / 112054 / 112055 | the dog brings the paper to somebody who is awake and can read it |
| `curfewmovebreak` | on | 112056 / 112057 / 112058 | a teen who is moving house no longer ends the curfew pass for the teens after him |
| `petpotionowner` | on | 112059 / 112060 / 112061 | the pet's Young Again potion never goes to a Sim the pet does not know |
| `gardencredit` | on | 112062 / 112063 / 112064 | a harvest sale counts for one self-employed gardener of the house, not for each |
| `callpetshome` | on | 112065 / 112066 / 112067 | 'Call Everybody Home' also calls the family's pets |

112068-112079 are spare.

## curfewwarnall

- Cause: the warning looks for the first child or teen of the household who is out without an adult, shows the notice for that one and stops.
- When: Two or more children (or teens) of the household are out at the warning hour. The player hears of one; the police bring the others home.
- Fix: the same test runs over the whole household. When more than one is out, one notice shows EA's own sentence for each of them, line by line, because no text of the game holds several names. With one Sim out, EA's method runs.

## dogpaperreader

- Cause: the dog chooses the human at home whom it likes best and looks at nothing else, so it also picks one who is asleep, a baby or a toddler. The order to pick the paper up then waits until that Sim wakes up, or is dropped, and the paper stays on the floor beside the bed.
- When: A dog that brings in the paper early in the morning, or whose favourite is a toddler.
- Fix: when EA's pick is asleep, or too young by the age the game's tuning gives for reading the paper, the dog takes the best-liked one of the others at home who can. When there is nobody, it lays the paper down inside the front door, as EA does when nobody is at home. A Sim who asked for the paper still gets it. In all other cases EA's method runs. When there is no way to the chosen Sim, or he already has two orders of at least that rank, the paper stays where the dog laid it, as with EA; `fixed` is counted only when a Sim who is awake has the paper in his inventory.

## curfewmovebreak

- Cause: the pass that sends teens home at the curfew leaves the loop at a teen who is moving house, where it should only skip him.
- When: A family with a teen is moving during the curfew: all teens after him in the list of Sims in town stay out until the next pass.
- Fix: EA's pass runs first. The teens after the one who is moving then get EA's own rule: the same tests, the same exceptions for rebellious and "bad" teens, and the same priority.

## petpotionowner

- Cause: a pet's potion should go to the human it likes best. The search starts with the first member of the household and moves on only when both he and the next one have a relationship with the pet, so a first member who does not know the pet is never replaced.
- When: A household in which the first member has never met the pet, for example one who moved in later or a newborn who became the first in the list.
- Fix: only when the first member has no relationship with the pet and another member has one, the potion goes to the one the pet likes best. In all other cases EA's choice is right and its method runs.

## gardencredit

- Cause: when a harvest is sold, EA books the sale in the gardening journal of the seller, but then credits the full amount to the career of every member of the household who has the self-employed Gardener career: money earned and career experience.
- When: Two or more members of the household have the self-employed Gardener career (Ambitions). The Gardening skill alone gets nothing from a sale.
- Fix: the sale goes to the gardener EA booked it for, which is the one whose income from gardening EA raised in the same sale. The credits to the other gardeners are held back. When EA booked it for none of them, for example because the seller does not have the career, everything stays as EA does it. EA does not note on a harvest who grew it, so the fix does not guess.

## callpetshome

- Cause: the call goes through the human members of the household only.
- When: A dog, cat or horse that is out with the family, or was left there, stays there after the call.
- Fix: after EA's loop each pet of the household that is on another lot gets the same "go home" order with the same priority. EA uses this order for pets in other places. A horse that is being ridden and a pet that is carried are left out, because they come with their Sim.

## Overlap

- simler90's core mod replaces none of the methods swapped here.
- `gardencredit` hooks `Skill.UpdateXpForEarningMoney`, as `nectarcredit` (#1589) does, and `GameObject.NotifySellBase`, as `salecredit` (#1632) does. EA's sale method always runs in full here, so the order does not matter.

## Looked at and left alone

- When only pets are out, the phone does not offer "Call Everybody Home", because its test counts humans only. Left as it is.
- The automatic change of the game speed when everybody is asleep (`LotManager.SetAutoGameSpeed`) counts pets and babies who are awake, so one awake cat keeps the speed down. That is EA's way and is left alone.
- Nectar sales have the same double credit; `nectarcredit` (#1589) covers them.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
