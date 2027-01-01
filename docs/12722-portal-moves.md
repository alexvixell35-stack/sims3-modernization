# 12722. The time portal after a move, and four more things lost or stuck (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-02a). Sources `mods/ts3fixes/src/PortalMoves.cs` and `PortalMovesChecks.cs`. No tuning file changes, no type of ours in a save. Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `portalmoves` | on | 123750-123753: towns left without a portal (off) / arrival set up (on) / errors / family marked as looked after |
| `portfoliokept` | on | 123760-123762: portfolios without their career (off) / linked (on) / errors |
| `robotbirthday` | on | 123770-123772: birthdays refused for the robot form (off) / form taken off (on) / errors |
| `waxhair` | on | 123780-123782: waxing offered for the wolf outfit alone (off) / not offered (on) / errors |
| `dollfuture` | on | 123790-123792: dolls that lose their child (off) / friends made at home (on) / errors |

## What happens

- **Time portal** (`TimePortal.sPortalIntroCompleted`): the game remembers that the portal has come. This is cleared only in the main menu, and a move to another town never passes it. The portal itself comes along only when it is in a pocket or the family chest, or when the furniture of the home lot is packed. Otherwise the new town never gets one, and that is saved.
- **Portfolio** (`PortfolioActiveCareer.OnDispose`): when a Sim is taken out of the world, career and portfolio let go of each other. After the free vacation of the parents (Generations) the Sim is made again with the same portfolio, but nothing links the two. No photo is offered after a job, and the order on the portfolio is missing.
- **Robot form** (`AgeUp.Execute`, `AgeUp.Test`): a birthday is refused while a Sim is transformed. All transformations end by themselves or at a moon phase, only the robot form of a Bot Fan does not. The birthday is asked for every 15 minutes and never comes, and the player is not told why.
- **Waxing** (`OutfitUtils.HasBodyHair`): the question looks at the wolf outfit too, which always has body hair parts. The removal leaves that outfit alone. So Get Waxed is always offered to a werewolf. A second waxing before the hair has grown back takes the bare outfit as the one to grow back to, and the hair is gone for good.
- **Imaginary friend** (`ImaginaryDoll.InformImaginaryFriendOfNewDollObjectGuid`): a toddler who grows up in Oasis Landing gets the friend there. At home the doll looks for a friend nobody knows there, and is taken away from the child with the whole bond.

## The fix

- **Time portal**: when live mode begins after a move, the portal is looked for in the world, in every pocket and in every family chest, and in what the game keeps for Sims who are away (the free vacation of the parents, boarding school, abroad by passport). If there is none, "has come" is taken back and the game's own `TimePortal.PostWorldInit` sets up the arrival: at noon, or at once when noon is over.
  - Families that lost it before this fix are helped after a load. They are known by the time the game keeps for the towns before this one (`GameStates.sPriorWorldTicksPlayed`).
  - Only once per family, so that a portal the player got rid of does not come back at every load. The mark is 2000 ticks, less than an hour, on top of that time. The game shows it in days and weeks only.
  - A family that moved on its first day has no such time. It is helped at the move, but not after a load.
- **Portfolio**: after the vacation, and once after each load, a portfolio in a pocket without a career is linked to its owner's career of the same kind, when that career has none. Not on vacation or in Oasis Landing, where the game keeps the two apart on purpose and links them at home.
- **Robot form**: taken off just before the game's own birthday code, when nothing else stands in the way (pregnancy, a situation that refuses, a trip that is being booked). Other transformations stay and delay the birthday as before. Whatever body `AgeUp.Execute` has is called, so a core mod that replaces it keeps its own.
- **Waxing**: body hair in the supernatural outfits alone does not count. Hair that is lost already cannot be brought back.
- **Imaginary friend**: the doll makes the friend at home with the game's own method, as the game does after a move. This is done when live mode begins after the trip: the pockets are unpacked one Sim after the other, so a doll in a parent's pocket is there before the child has got its new age, and the friend takes the age of the child. Doll, bond and owner stay. Looks, sex and name are kept as far as the doll knows them, his traits are new.

Not covered: the friend left behind in Oasis Landing stays there. A doll that was taken away on an earlier trip stays without its child.

## Test

`portalmoves-force`, `portfoliokept-force`, `robotbirthday-force`, `waxhair-force` and `dollfuture-force`, each in one command after test Sims are made. No world is left. The step of the move itself is asked directly, because the game's own would change the season; the step after a load is the game's. The parents' return runs with a neighbour's household and nobody to bring. Its stand-in for the vacation is marked as over, so that `vacreturnskip` does not end it. The doll goes through the game's own packing and unpacking, once more for a child who gets its new age only after the unpacking.

## Result (2027-01-01, run multi-02a)

Sunset Valley, simler90's core installed, in one game together with 10 other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `portalmoves` | No arrival of the portal is set up after a move, nor after a load in the new town | It is set up after the move and after the load. Not twice, not for a family that never moved, and not when a portal is in a chest, in a pocket or with a parent on vacation |
| `portfoliokept` | A portfolio cut off from its job stays dead after a load and after the vacation | Works again both times |
| `robotbirthday` | A birthday due in robot form is not ordered | It is ordered and the robot form is off. Another transformation stays, as before |
| `waxhair` | A werewolf without body hair of her own counts as hairy | She does not. The test town had no Sim with real body hair, so that case had nothing to compare |
| `dollfuture` | The doll belongs to nobody and the friend does not exist | Child, bond and friend are there. For a child who grew up on the trip a friend of the new age comes |

Forced: the game's own steps of a move, a load, a vacation and a birthday were called with test Sims. No real move or trip was made.
