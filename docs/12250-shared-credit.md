# 12250: both Sims get the credit, and nobody pays for what did not take place

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/SharedCredit.cs`, checks `SharedCreditChecks.cs`,
repros `ForceSharedCreditHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `woohoobathboth` | on | 115190 / 115191 / 115192 | WooHoo in the all-in-one bathroom counts for the partner too |
| `photoboothboth` | on | 115193 / 115194 / 115195 | a photo for two and Try for Baby in the photo booth count for the partner too |
| `fireworkcancel` | on | 115196 / 115197 / 115198 | a firework show whose order is cancelled is not booked and not paid |
| `routinegnome` | on | 115199 / 115200 / 115201 | the Egyptian gnome from the routine machine is really made |
| `boothrefund` | on | 115202 / 115203 / 115204 | the fee comes back when the partner does not join in (photo booth, love tester) |

115205-115219 are spare.

## woohoobathboth and photoboothboth

- Cause: `AllInOneBathroom.WoohooInAllInOneBathroom.Run` sends `kWooHooInAllInOneBathroom` for the Sim who started; the partner's own
  order sends nothing. `PhotoBooth.TakePhotoWith.Run` does the same with `kTakenPhotoInPhotoBooth`, and the Try for Baby branch of
  `PhotoBooth.WooHoo.Run` with `kWoohooInPhotoBooth`. The WooHoo branch right beside it sends the event for both.
- When: the partner has the wish for WooHoo in this bathroom, for a photo in the booth or for WooHoo in the booth. It stays open.
- Fix: the missing second event, once, with the roles swapped.
- Who gets it: only a partner who took part to the end. EA's Run of the asker must have returned true, and the partner must still be
  busy with his half of the order or have ended it well himself. After a reset of either Sim nothing is sent.
- EA sends its event right after the animation; the partner's comes when the asker's Run ends, so a little later.
- General WooHoo credit (`RunPostWoohoo`) already goes to both and is not touched.

## fireworkcancel

- Cause: `CityHall.ScheduleFireworkShow.InRabbitHole` keeps the result of its wait, but books the show, takes the money and sets both
  alarms without looking at it.
- When: the order is cancelled inside the city hall, by the player or by a stronger need. Oasis Landing only (EA's own test).
- Fix: the wait is done first. Cancelled: nothing else runs. Otherwise EA's own body follows; its wait ends at once because the reason
  that ended the first one is still set, so the show takes as long as before, and the changes are begun and ended once.

## routinegnome

- Cause: `kGnomeList` of the routine machine says `MagicGnomeEypt`. That find gives nothing.
- Proof of the name: the name maps in the game's own packages hold MagicGnomeEgypt, MagicGnomeChina, MagicGnomeFrance,
  MagicGnomeInventor, MagicGnomeSculptor and MagicGnomeCelebrity. MagicGnomeEypt is in no name map and no catalogue entry.
- Fix: that one entry is put right in memory when a rare find is worked out. Chances stay as they are.
- `drillgnome` (#1721, docs/8206) does the same for the drill hole, which has a list of its own. Neither needs the other.

## boothrefund

- Cause: `TakePhotoWith.Run` (community lots) and `LoveTesterMachine.UseWith.DeductFundsIfMaster` take the fee before the partner has
  joined in, and keep it when he does not.
- EA's own case for giving it back: a plastic surgery that is cancelled in Create-a-Sim is paid first and paid back in full.
- Fix: exactly the fee that was taken goes back when the step returns false after the payment. Also when the asker himself breaks off in
  that moment. A photo or a test that has begun costs what it costs.
- Rare: the partner has to drop out within a short time.

## Overlap

- `photoboothfunds` (docs/561, in main) hooks the same `TakePhotoWith.Run` for a Sim without money; that way out is before the payment.
  Both call the body that was there before, so they stack in any order.
- `photoboothstay` (#1892) and `photoboothother` (#1748) hook `PhotoBooth.WooHoo.Cleanup`, not `Run`.
- docs/data/mod-method-diff.csv lists none of these classes, so simler90's core mod does not replace the methods as far as that list shows.

## Looked at and left alone

- Two Sims can order a firework show at the same time: the second pays too and his show replaces the first in the notes. EA tests for a
  booked show only when the order is given.
- Leaf pile, box stall, pet house, fairy house, caravan, cave and wardrobe send their event for both already.

## Repros

`<switch>-force`, queues `force-<switch>-1223`, for the other three switches.

- `woohoobathboth` and `photoboothboth` have no repro: read in EA's code, not forced in game. EA sends the event at the end of an order in which two Sims walk
  to the object and play their parts together, so no single call reaches the case.
- `fireworkcancel-force` runs EA's method at the town's city hall for an NPC whose order is cancelled, and takes booking and money back.
- `routinegnome-force` makes sixty rare finds that are always a gnome. With seven or eight gnomes in the list the wrong one is all but
  sure to come up in the off arm (it would be missed about once in 3,000 runs).
- `boothrefund-force` runs the love tester's payment. The photo booth's half of `boothrefund` has no forced repro: it uses the same rule.
