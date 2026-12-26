# 12180. Autonomy rows that keep free will away from an object (2026-12-22)

Status: built from code, runs in game see Repros. Source `mods/ts3fixes/src/EmptyRows.cs`, checks in `EmptyRowsChecks.cs`. No number of its own: rows of EA are copied or opened in memory, no file changes. All code claims are [verified, decompiled] unless marked
otherwise.

**How a row is found.** `AutonomyTuning.GetTuning` takes the first row going up from the object's own class. An empty row of the class
itself wins over a full one of a parent class, and an action without outputs is in no lot's map of what satisfies which need, so free
will never sees it.

**How a row is changed.** In memory, after the game has loaded its rows, and in the row object itself: every action that holds the row
sees the change at once. Objects that are in the world already are taken out of the need map of their lot or pocket and put in again,
objects that come later need nothing. The pass runs after every load. With a switch off it puts EA's row back.

**Who wins.** Only a row that is still as EA shipped it is changed. When a mod has given the bathtub any output, the forum post any advert
above 0, or has opened "Play With", nothing is done.

**The three bath rows of the other tubs.** All 11 other EA tubs advertise for "Take Bath" and "Bubble Bath" and allow both from child to
elder. "Scuba Adventure" is for children only in all 11 other rows, and its code refuses everybody else. The row of the Into the Future tub
allows it for teens and older only, so nobody can play it there. That is the untouched default of a new row.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `futuretub` | on | 112100 / 112101 / 112102 | Sims bathe in the Into the Future bathtub by themselves, and a bath there fills Hygiene while it runs |
| `holoforum` | on | 112103 / 112104 / 112105 | the inappropriate forum post at the holo computer has the adverts it has at the normal computer |
| `teddyauto` | on | 112106 / 112107 / 112108 | children and toddlers may pick Play With at the teddy bear by themselves |

112109-112119 are spare.

## futuretub

- Cause: the rows of its three bath actions have no outputs. So no Sim bathes in it by himself, a bath that is cut off has given no Hygiene and no Fun, and the length of the bath, which EA works out by dividing by the Hygiene gain, is a division by zero.
- When: Every home with this tub (Into the Future).
- Fix: an empty row takes over the whole row of `BathtubModern`: outputs, ages, visitors and community lots, checks. EA left no numbers for this tub and no row for its parent class `BathtubExpensive`; `BathtubModern` is a tub of the same parent class with a row for each of the three actions. That choice of donor is ours. "Take Bath" is then worth Hygiene 185 (gain 260 an hour) and Fun 25 (gain 100), as there. "Bubble Bath" opens to children, and "Scuba Adventure" is for children instead of for nobody.

## holoforum

- Cause: EA added two adverts to this action for the normal computer in a later pack, and the row of the holo computer was made without them. Its own row advertises nothing above 0, so free will never picks it.
- When: A Sim with the Inappropriate trait and a holo computer (Into the Future).
- Fix: the outputs that the row of the normal computer has and this one lacks are copied: "be uninhibited" 150 (gain 50) and "juiced" 10. Only when the row has no advert above 0. The trait lines stay at 0 as EA's note in the file wants it.

## teddyauto

- Cause: the row advertises Fun 40, Social 40 and 200 for Childish Sims, but is marked as not autonomous. The same action on the imaginary friend doll is open.
- When: Every teddy bear.
- Fix: the "not autonomous" mark is taken off the row. All its numbers are EA's and stay. Babies, who are in its list of ages, are taken out while it is open, as in EA's own open row of the same action on the imaginary friend doll.

## Overlap

- simler90's core mod (UPDATE242) ships no autonomy row at all, for these or other actions, and changes no method of the bathtub, the teddy bear, the forum post or the row loader. With and without it the three switches do the same.
- NRaas Retuner and other mods with rows of their own win, see "Who wins".
- #1467 and #1468 are about traits and needs without a row of their own. No row in common.

## Looked at and left alone

- `LaserHarp` "Dance" has an empty row too, but EA's note there says it is not believed to be in use.
- The trait outings (library, gallery, gym and others) advertise 200 but refuse free will in code. That is explicit, so it stays.
- Why EA closed the teddy bear is not known; there is no note in the file. The user of this fork decided on 2026-12-23 that the game should work this way, so `teddyauto` is ON by default. What changes for the player: children and toddlers with low Fun or Social pick the teddy bear instead of another toy or a talk.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`teddyauto-force`: Run r22-new2e (2026-12-23) with the old default: off BROKEN, on FIXED.
