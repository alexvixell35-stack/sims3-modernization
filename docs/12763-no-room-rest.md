# 12763. No room: free will waits before it tries again (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-25a). Source `mods/ts3fixes/src/NoRoomRest.cs`, check `NoRoomRestChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.
A fault of the game.

| Switch | Default | Counters |
|---|---|---|
| `noroomrest` | on | 125210 orders without a spot (off) / 125211 notes made (on) / 125212 errors / 125213 offers held back for the Sim's own note / 125214 for the lot's note |

## What happens

Some orders need a free spot and search the whole lot for it: a snowman, a snow angel, an igloo, a horse's grazing. When there is none, the order ends at once, before any walk. Nothing marks it as failed: no route failed and no exit reason is set. The offer does not know either. The three snow offers only count what stands on the lot already, and the horse's offers are always open. So free will can pick the same again at once.

Each search of the whole lot takes time. Two natural runs show chains of them: 15 snowmen, 3 snow angels and 5 igloos in one, eleven tries within 5.4 seconds, with frames of 190 to 1286 ms; the other ended with a frame of 2066 ms. The log does not name the Sims: the same one again and again follows from the code, several who try once each are possible too.

For the horse this is found in the code only: grazing needs grass and never falls back to another surface, so it fails on a lot without grass. Digging and rolling have such a fallback and seldom fail. They are in the table because they work the same way.

## The fix

When an order of free will ends without success, was not cancelled, and its last search of the whole lot found nothing, a note is made for this Sim, this offer and this lot. For 120 game minutes free will scores that offer 0, and the Sim does something else. A second note for the lot holds 5 minutes, for everybody there, because the next Sim would try the same (not for grazing, see below).

- A short table leads from the order to the offer that pushed it: snowman, snow angel, igloo, raking, a horse's grazing, digging and rolling, and the laptop from the bag. Every other order counts as its own offer.
- The laptop's order is made by the game without the mark of free will; it is recognised by its rank.
- The notes are in memory only (at most 256 Sims with 64 each), and are gone when the world is left and after build or buy mode.
- A horse's grazing gets the Sim's own note only: a horse with the atomic grazer trait needs no grass, so it can find a spot where another horse found none.
- Left alone: orders of the player, a click on a moodlet, searches made by situations and socials, Sims on duty for a service, cancelled orders, socials and orders aimed at another Sim, searches that do not cover a lot, and the open land between the lots.
- A dog's digging is left to `dognospot` (open pull request #899). Both work alone and together.

The three places (`FindGoodLocationNearby`, `DeQueue`, `TestAndCalculateScore`) already have swaps of ours; this one goes around them and changes none.

Not covered: the first try of each still costs its search. Sketching, photosynthesis and the business planner use another search, which looks only around the Sim, and are as before.

## Test

`noroomrest-force`, Sunset Valley, Seasons installed. Two test Sims of the played family on the home lot. The first gets the game's own order for a snowman as free will gives it, through her own queue, with no spot for it. Then the game's own scoring is asked for both, at once and 8 minutes later. Controls: the snow angel stays open to her, a click on a moodlet still finds the snowman (the same scoring with the search type of that click), an order of the player leaves no note, and after clearing the offer is open again. Stand-ins: the search answers "no spot" for the Sim under test, and the order and the offer carry a copy of their tuning without the snow. The horse, the laptop and raking are not run.

## Result (2027-01-02, run multi-25a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `noroomrest` | A Sim picks a snowman by free will, there is no room, and the game offers the same to her and to a second Sim again at once | Neither is offered it again at once. 8 minutes later the second Sim is offered it again, the first is not. A snow angel stays open, a click on a moodlet and an order of the player are never refused, and after build mode the notes are gone |

Forced: the place search was made to answer that there is no room, and the offers were asked for by the check. Not played: a horse that grazes, raking, digging, and the two hours to their end.
