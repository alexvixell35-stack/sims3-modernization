# 12753. A Sim with a house who counts as homeless (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-21b). Source `mods/ts3fixes/src/NewHomes.cs`, check `NewHomesChecks.cs`. No tuning file changes. One bug of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `litehome` | on | 124980-124982: records left with a wrong home (off) / filled or emptied (on) / errors |

124983-124999 are spare.

## What happens

For travel the game keeps a small record of a Sim (`MiniSimDescription`). The full one takes the home lot from the Sim's household. There is also a short one, made in two places, and it holds only the Sim's number, the family tree and "is in the world":

- `SimDescription.GetMiniSimForProtection`, when a Sim is to be marked as protected, or asked whether it is. This happens in normal play without any trip: for every member of the family you play, for Sims with a role, a job partner or an opportunity, and for every Sim whom story progression considers for a big step such as a move or a job.
- `MiniSimDescription.UpdateOtherMiniRelationship`, when a full record is made or refreshed while a Sim is packed away, and a relationship is copied to a Sim of the town without a record. The records made at the start of a trip do not come from here; they are full ones.

`SimDescription.LotHomeId` asks the record first. So a Sim with a house answers "no home", and the lot is never filled in: a trip fills every other field and leaves this one. Only joining a household writes it.

`HasSameHomeLot` compares two such answers:

| Two Sims | The game says |
|---|---|
| Two neighbours with short records | They live together |
| One with a short record, and a Sim without a home | They live together |
| Two housemates, one of them without a record or with a right one | They do not live together |

"Move in with" and "Visit the home of" are then thrown away, and "Sleep at the house of" and "Upgrade something for" can never be fulfilled, because they compare the lot with the Sim's home.

`minihomelot` (docs/266) puts such records right at the next world load and after a household moves to another house. Until then they are wrong.

The game has the opposite gap too: when a household loses its house and stays in town without one (`Lot.MoveOut` calls `Household.SetLot(null)`), nothing empties the home in the records. A full record then still names the old house, and its Sim counts as living with the next family there. A short record had no home to lose. If this fix only filled the home, it would bring that fault to every short record, so the fix empties it too.

## The other fields

The short record also has no name, age, home world, household, traits or kind of death until the first trip. In the places found by reading, they are only asked for a Sim who is not in the town, and a Sim who is there answers for itself. They are left as they are.

## The fix

After the game's own code in both places, an empty home lot is filled with the lot of the Sim's household, as the full record does. The rules are those of `minihomelot`: not while the game changes worlds, only for a Sim whose home world is this one, only a real lot. A wrong record from before is filled when its Sim is next asked for protection.

When a household loses its house, the home in its members' records is emptied right after the game's own `Household.SetLot`. This has a hook of its own beside that of `minihomelot`. A record that still names a house although the household has none is emptied when its Sim is next asked for protection. Both hold for full records too. A record that names another house than the household's present one is left to `minihomelot`.

The home lot is a field of the game's own and is saved by the game as always.

Not covered: what was thrown away already does not come back by itself. Two Sims who really have no home still count as living together, as in the game. Residents of apartments have no home lot in the full record either.

## Test

`litehome-force`, with four test Sims that are deleted again with their records: a family of two, a neighbour and a Sim without a home. The records are made by the game's own code. The home test is asked between all of them, and three wishes from the game's own list go through the game's whole test or judge. An old wrong record is asked again, a relationship is copied, the neighbour's household loses the house to the Sim without a home, and a Sim without a home and a Sim of another world must be left alone. Simulated: the two homes are empty houses that only the test households know of, the neighbour's record is given the house by hand before it is lost, and waking up at the neighbour's is the game's event without the sleep.

## Result (2027-01-02, run multi-21b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `litehome` | A neighbour and a Sim without a home count as living with her, a housemate does not. "Move in with" and "Visit the home of" are thrown away, a night at the neighbour's does not count. After a family loses its house its records keep the old address | Every answer is right, both wishes are offered and the night counts. Old empty records are filled, and the address goes when the house is lost |

Forced: four test Sims in two houses that stay unsold; the game's own code makes the records and answers the wishes. Sims without a home and Sims of other worlds are left alone in both arms. Not shown: a wish that comes up by itself, a real move out.
