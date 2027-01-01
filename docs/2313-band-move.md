# 2313. A band breaks up when its household moves to another town

Switch `bandmove`, on by default. Code: `mods/ts3fixes/src/BandMove.cs`.

## What the player sees

Two or more Sims of a household are in a band (Late Night). The household moves to another town. There the band is gone: no band name, no band
gigs, and the members have to form a new one. The gig numbers of the old band are still in the skill journal.

With NRaas Traveler part of the household keeps the band. Members who stand behind the first child or teen in the household's list still lose it.

## Cause

A household moves as a library copy. The export of the band skill writes the gig statistics, but not the band (`RockBand.ExportContent`,
`mBandInfo`), and nothing builds it again.

Traveler stores the band itself and puts it back, but its loop ends at the first child or teen (`LiveModeStateEx.Startup`). In EA's own loop
that is right, because that loop only shows a lesson. Traveler's copy of the band also still names members who stayed in the old town.

## Fix

While a move is going on, the export notes each member's band in memory. When the household stands in the new town, the members who came along
form the band again under its old name. Members who stayed behind are out. One member alone has no band, as when everyone else leaves a band.
Members are matched by full name, because the move gives them new ids; two members with the same name are skipped. Nothing is added to the save.

## Test

`bandmove-force`, Steam 1.67, Traveler 90 and simler90's core loaded. Four real moves in one game: Bridgeport, Riverview, Sunlit Tides, Hidden
Springs, Lucky Palms. The band has two household members, with a teen between them in the list, and one town Sim who stays behind.

| move | switch | band in the new town |
|---|---|---|
| EA's own | off | nobody |
| EA's own | on | both members, band of 2 |
| Traveler's | off | the first member only, in a band of 3 with two Sims who are not there or not in it |
| Traveler's | on | both members, band of 2 |

EA's own move was called with Traveler installed, past Traveler's code. A game without Traveler was not run.
A household that is saved to the library by hand and placed again still has no band; that is not part of this fix.
