# 12310. Watching and dancing outdoors on public lots

Status: built 2026-12-25, NOT RUN. Switch `outdoorwatch`, ON by default. Counters 119986-119988.

**What EA does** [decompiled]. Each order's data row has five lot flags that can allow it away from home. With all five off one last line of `Autonomy.CheckAvailabilityOnLot` still allows it, but only to a Sim who stands indoors on that lot. On a terrace, a lawn or in an open pavilion the order does not exist, by free will or in the menu.

**The seven orders** with all flags off whose partners are open: karaoke watch and dance (singing is open), dance at a wall speaker (a stereo is open), watch pool (watching skee ball is open), scan art (viewing it is open), hacky sack "play with" (playing alone is open), splash in puddles by free will.

**That EA did not mean it is our reading**, not proven. It rests on the partner orders and on rows that name needs only public lots have ("be in dance club", "be in arcade", "be in gallery").

**Do such objects stand outdoors?** Counted in the lots of the 14 world files of this install (rough: "open sky" = no roof above the tile; roofed terraces count as covered, so these are minimums):

| Order | Outdoors on shipped public lots |
|---|---|
| Karaoke | 1 machine: Starlight Shores, `C30_FishingHole`, an open pavilion on columns |
| Wall speaker | 4, on the columns of the same pavilion |
| Pool table | 1: Sims University, `Pool`, upper floor, open to the sky |
| Hacky sack | 4: Sims University, `Quad` 3, `Stadium` 1 |
| Art | sculptures on many lots, 9 at the art museum of Sunset Valley alone; only art appraisers have the order |
| Puddles | wherever it rains; EA's own run takes outdoor puddles only |

Lots that players build or download come on top.

**Fix.** A hook on `CheckAvailabilityOnLot`. Only when EA said no, for one of the seven orders, a public lot that is not the Sim's home, and a Sim who stands outdoors on it: EA's test runs once more with "allowed on public lots" set. Closed venues, forbidden rooms and strays are still refused by EA. No loaded tuning is changed. Cost: one more call per lot test; the rest only after a no.

**Not changed:** Sims indoors, home lots, other people's yards, Sims who are not on that lot. Scores, advertised values and EA's limits for watchers (a free place within reach, the number of Sims a karaoke call reaches) stay.

**Together with others:** `watchjoin` (#2084) works on the score and only sees orders this test lets through: the two add up outdoors. #889, #1051 and #1159 do not touch this test. The background scorer runs the hooked body, which only reads.

**The menu too:** EA's test does not ask who orders, so a played Sim standing outdoors gets these orders in the menu as well.

## Repro

`outdoorwatch-force`, SIMULATED, one command: a townsperson is set down for the length of the call outdoors on an open public lot, with made objects, and EA's own test is asked. Expected off `0000000`, on `1111111`. Controls, the same in both arms: indoors there all 1, a neighbour's yard all 0, his own lot all 1, the public lot asked while he is elsewhere all 0. It does not show anybody walking up and watching, or how often it happens.
