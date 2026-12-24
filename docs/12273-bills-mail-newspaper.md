# 12273: a bill that is gone is not charged, a bill does not stay in the hand, the newspaper is not lost, no parcel out of an empty mailbox

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/BillsPaper.cs`, checks `BillsPaperChecks.cs`,
repros `ForceBillsPaperHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `billgone` | on | 115823 / 115824 / 115825 | "Pay all bills" does not charge a bill that was paid or taken away while the Sim was on his way |
| `billputaway` | on | 115826 / 115827 / 115828 | a payment that ends early puts the bill away instead of leaving it in the hand |
| `paperback` | on | 115829 / 115830 / 115831 | a newspaper from the pocket goes back there when the Sim can't get to his reading spot |
| `mailempty` | on | 115832 / 115833 / 115834 | a Sim sent for the mail turns away when the mailbox is empty by the time he is there |

115835-115852 are spare.

## billgone

- Cause: both "pay all" orders (`Bill.PayAllBills`, `Mailbox.PayAllBills`) make a list of bills, then walk and animate, then charge every bill on the list
  that nobody uses. A removed bill has no user and keeps its amount, so it is charged. Only the order that starts from bills in the mailbox makes
  its list again after the walk; there just the animation time is open.
- Who removes a bill in between: "pay now" on the day-2 message; a second Sim who pays; the day-3 alarm.
- Fix: `Bill.DestroyBill` is the way all three go. When another Sim of the household is paying at that moment, the removed bill gets that Sim as a user, so
  EA's own test in the loop skips it. Its amount is set to 0 for the one case that test leaves out: the bill the Sim carries himself.

What is charged, when, once:

| Bill goes away by | Charged | EA | Now |
|---|---|---|---|
| "pay now" | at the click | again at the mailbox | once, at the click |
| a second Sim | at his mailbox animation | again by the first Sim | once, by the one who came first |
| the day-3 alarm | not at all; it goes to the repo man's sum | at the mailbox as well | not at the mailbox |
| nobody | at the mailbox | once | once |

- **The repo man's rules stay.** On day 3 the bill goes to him, also when a Sim is on his way to pay it. He comes as in EA's game; only the second
  charge is gone.
- `Bill.PayBill` (a single bill) has the same fault only with the alarm, and is covered by the amount of 0. When `PayBill` itself removes its bill, the
  amount stays, because EA reads it after the removal.
- "Not enough money" is asked per bill: a removed bill no longer stops the payment of the others.
- The counter "would" counts a bill removed while somebody else pays. When he had not made his list yet, EA would not have charged it.

## billputaway

- Cause: the bill stays in the hand at two exits: too little money after the bill was picked up (money spent since the order), and a mailbox that is taken, or not
  reachable, at the second test right before the animation. Both are rare. The next order drops the bill where the Sim stands.
- Fix: after a payment that did not go through, a bill still in the hand is put away with EA's own methods: from the pocket back into the pocket, from the
  floor to the nearest surface. `Mailbox.PayAllBills` always uses the pocket, as its own exit for "not enough money" does.
- Exits where EA puts it away already are unchanged: the hand is empty then.

## paperback

- Cause: `Newspaper.StartUsingNewspaper` takes the paper out of the pocket first. When there is no room for the standing spot, or the walk fails or is
  cancelled, it returns false. The callers then put down what is in the hand, and there is nothing in it.
- When: only orders that run from the pocket while the Sim neither stands nor sits. A standing Sim takes the paper into his hand first.
- Fix: one hook, for all eleven ways to read. If the start failed and the paper is in no inventory and has no parent, it goes back into the pocket.
  The same when the Sim is reset on the way. `CheckTheChocolateReport` puts it back itself and is left to it: twice would list it twice.
- Not covered: `ClipCoupon` makes its coupon before the start and leaves it out of the world when the start fails.

**Save, today:** the lost paper is an object out of the world with no owner. Objects out of the world are written into the save (seen with a flower, docs/247 §12;
for a newspaper this is inferred). Nothing in EA's code removes it.
**Save, now:** the paper is an ordinary item in the pocket. No new kind of data. Papers lost earlier are not looked for.

## mailempty

- Cause: `Mailbox.GetMail` asks for mail only in its test, before the walk. At an empty mailbox the prop is a parcel, the animation runs, nothing is moved
  and the order counts as done.
- When: two Sims are ordered to fetch the mail, or the bills are paid from the mailbox meanwhile. While the first Sim is still at the box, the second one's walk ends with
  "in use", as before.
- Fix: the hook walks to the box as EA does, looks again, and ends the order when the box is empty. With mail in it EA's body runs; its own walk finds him on
  the spot already (EA's bill payments walk twice in the same way).
- Townies who go to an empty mailbox on purpose (`FakeGetMailDefinition`) are left alone. A booby trap on an empty mailbox no longer catches the second Sim, because he doesn't open it.

## Saves

No saved fields of ours. Five of the six hooks stand around methods in which a Sim walks, so a save made at that moment holds our frame, as with our other
walking hooks (`SavedStacks.cs`). Save test before a merge, NOT RUN:
`billspaper-save` (queue `billspaper-save-1223`, agent step `billspaper_save`), with the switches on. EA's payment fails for want of money and the start of reading is
cancelled, as in `billputaway-force` and `paperback-force`; bill and paper stay in the pocket; count, save, load, the same count. Good: both are in a pocket once, no
bill in a hand or elsewhere, the test paper nowhere else. The test paper is a flattened one without its coupon, so that the papers of the town, which come and go meanwhile, are not taken for it. The bill gets the amount 4321 to be found again.

By hand, not a repro:

1. A Sim lies in a lounger with a newspaper in his pocket and starts reading; save while he walks. Another run: save while a Sim walks to the mailbox for the
   mail, and one while he walks there to pay all bills with a bill in his hand.
2. Load each with the mod: the Sim goes on or starts anew, the paper, mail and bills are each there once, the funds are right, no script error.
3. Load each without the mod, and the save of the repro too: the same.

## Overlap

- simler90's core (`docs/data/mod-method-diff.csv`) replaces none of these methods. Its `Mailbox` rows are the making of bills, love letters and the stray pet.
- #1874 (stuck mail) hooks what happens when letters and presents are taken out; no method in common. #1911 is about the mail carrier.

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. All use a grown Sim of the household who is at home.

- `billgone-force`: bills of 100 and 200; the 200 one is removed on his first step, after EA has made its list. Off he pays 300, on 100 (and the real bills of the household in both arms; the line lists them with those in use, which EA skips). Only the money of the moment of the payment counts. Not forced: the carried bill taken by the alarm.
- `billputaway-force`: a bill of one more than the funds. The exit "mailbox taken" runs through the same hook, but is not forced.
- `paperback-force`: EA's start, cancelled at that moment. By hand: a Sim in a lounger.
- `mailempty` has no forced repro (the save test `billspaper-save` only switches it): read in EA's code, not forced in game. The hook and EA's `GetMail.Run` both begin with the walk to the box and look into it only after that, so no single call reaches the case. EA's part [decompiled]: after the walk nothing asks for mail, the prop is a parcel when there is no bill, and `GrabMail` answers "done" for an empty box. Job r33-big01 (12-24, switch off) saw the Sim use the empty box; the counter stayed 0, probably because of its rule before 6358394437 (a box empty from the start did not count), not checked. In r31, r35 and r38 the call ended as failed, cause open. By hand: two Sims.
