# 12580. Wishes and memories that wait for something the game never says (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2219a). Source `mods/ts3fixes/src/WishWins.cs`, check in `WishWinsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. simler90's core (UPDATE242) has the same bodies. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `wishsweetmove` | on | 120665 would / 120666 fixed / 120667 errors |
| `memoryfairygift` | on | 120668 / 120669 / 120670 |
| `memorywarnplayed` | on | 120671 / 120672 / 120673 |

120674-120680 are spare.

## How they were found

All 2,877 rows of the game's wish and memory table were compared with the events the code sends. Rows whose event is never sent were then looked up in the wish trees: most are not offered to anyone. The two arena wishes of this kind are PR 1462.

## wishsweetmove

"Do Sweet Move at Gig" (172590936) is in the Late Night wish tree and waits for `kPerformSweetMove`. Nothing sends it. `JamController.UpdateStateForJammers` is the step where a sweet move ends: it reads `SweetMoveSuccess` of each player and goes back to normal playing. The hook notes, before that step, the players whose sweet move worked and whose current interaction is a gig (`PerformGig` of guitar, bass, drums, piano or laser harp), and sends the event for them after it. A failed move, or one while jamming at home, does not count.

## memoryfairygift

`SocialCallback.OnBestowFlightOfFelictyAccept`, `OnBestowGoldenToadAccept` and `OnBestowInnerBeauty` send `kGotAFairyGift` for the receiver. The memory "Gave a Fairy Gift" (203586950) waits for `kGaveAFairyGift`, which nothing sends. The giver now gets it at the same place and under the same conditions, with the receiver as target. For Inner Beauty it is sent just before the game's own body, which waits for the outfit.

## memorywarnplayed

A Sim with 400 visible memories makes `LifeEventManager.ShowWarningDialog` open the "too many memories" window. The game keeps memories for every Sim in town and does not ask here whether the Sim is played, so the window can open about a townsperson whose memories the player cannot see. It now opens for played Sims only. Nothing is marked as shown, so the window still comes if that Sim is played one day.

## Test

`wishwins-force`: the game's own three steps on a real guitar and two real Sims, one made a fairy, with listeners counting the events: a sweet move at home, a failed one at a gig, a good one at a gig; two gifts from the fairy and one from a Sim that is no fairy; the window for a townsperson. With the switch off only the decision about the window is read, because the window would open and wait for a click. Not forced: Inner Beauty (it waits for an outfit) and a whole gig played to its end.

Run solo-2219a (Bridgeport):

| | switch off | switch on |
|---|---|---|
| good sweet move at a gig told (home and failed ones: never) | 0 | 1 |
| two fairy gifts: receiver told / giver told | 2 / 0 | 2 / 2 |
| window for a townsperson | would open | stays closed, not marked as shown |

Errors 0 in both arms.
