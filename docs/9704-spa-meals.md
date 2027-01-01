# 9704. Meals outside the bistro, spa coupons and the fund for the future (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SpaMeals.cs`, checks in `SpaMealsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `eatoutsideevents` | on | 84120 / 84121 / 84122 | a meal at the tables of the bistro counts for each companion |
| `spacoupontravel` | on | 84123 / 84124 / 84125 | a day spa coupon survives a trip |
| `spacouponfree` | on | 84126 / 84127 / 84128 | a free spa treatment in the resort does not use up a coupon |
| `donatecancel` | on | 84129 / 84130 / 84131 | a cancelled donation to the fund for the future is not paid |

84132-84139 are spare.

## eatoutsideevents

- Cause: the event for a companion is sent only when a table is full and the next one begins, for whoever sat down last; a party that fills its last table to the last seat gets no event at all; a Sim alone gets the event for company.
- When: Two friends eat outside: the wish "eat out with a friend" does not come true. Inside it does.
- Fix: EA's own method seats the party; then the events of a meal inside are sent, one for each companion who has a seat. A party that fills the last seat exactly counts as seated.

## spacoupontravel

- Cause: the way out never finds the treatment, because it compares two new objects; the way in accepts only shops, and a spa is none; a world without a spa drops the coupon.
- When: A coupon for a massage is in the pocket, the family goes to China for a day: the coupon is gone.
- Fix: the treatment is found by its kind and level, on the way out and on the way in. In a world without a spa the coupon stays in the pocket and keeps running out; at home it is good for the spa again.

## spacouponfree

- Cause: the coupon is looked for and taken before anybody asks whether the treatment costs anything.
- When: The guest of a resort gets a free massage, and the coupon for the spa at home is used up for it.
- Fix: coupons are marked as in use during a free treatment, and EA's search leaves those out.

## donatecancel

- Cause: the money is taken after the visit, whether it was finished or not.
- When: The player clicks the 10,000 donation by mistake and cancels it in city hall: the money is gone all the same.
- Fix: the stay comes first. When it was cancelled, the money is not taken and the donation does not count, neither for the wish nor for the
  Philanthropist statue. A finished donation goes through the game's own code.
- Repair: the first version let the game take the money and then gave it back. The donation still counted, so the donation part of
  the Philanthropist statue (it also needs a lottery win) cost nothing, and a family with less money than the donation got more back than it had paid (1 Jan 2027, proven in game, run solo-1804r).

## Overlap

- `eatoutsidecount` (docs/569) fixes the count of guests the leader waits for, in another method.
- The spray tan fixes sit on another class of the spa.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

- A meal inside adds EA's tuned friendship for each companion, a meal at the tables outside does not. This looks intended: inside nobody can talk, outside the Sims sit at a table and talk, which builds friendship in the usual way. Nothing was added.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `donatecancel-force` has no queue and no agent step of its own: `DonatecancelCheck cancel` runs
one cancelled and one finished donation in one command.
