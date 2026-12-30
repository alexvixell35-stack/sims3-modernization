# 2281: One walk through the town's outfits when a Sim leaves for good (`outfitdrop`)

Status: proven in game with `outfitdrop-force` (2026-12-30, Bridgeport and Icopolis), on by default. ts3fixes `OutfitDrop.cs`, tuning
`kOutfitDrop`.

## What the player sees

The game stands still for 50 to 90 ms when a Sim leaves it for good: when NRaas Overwatch or Register clears away service Sims and tourists,
or EA drops a homeless Sim.

## Cause [verified, decompiled]

A Sim's picture data (`SimOutfit`) may be released only when no other Sim wears the same outfit. `SimDescriptionCore.ClearOutfits` and
`ClearOutfitsExcept` ask that for each outfit of the Sim with `SimDescription.SafeUncacheOutfit`, and each question walks through all
outfits of all Sims of the town. A Sim with 30 outfits makes 30 walks in one step.

## Fix

The two methods collect the Sim's outfits first. One walk through the town marks those that somebody else has, and the others are released.
The answer is the same as EA's: an outfit goes when nobody has it any more. Lists that the Sim keeps count as "somebody has it", as in EA's
code. A single `SafeUncacheOutfit` from elsewhere runs EA's code.

## Measured

`outfitdrop-force` lets the Sim of the town with the most outfits let go of them through EA's own two methods, on a copy of the wardrobe.
The copy holds one outfit of another Sim and one of its own twice. The release is recorded and not done, and each answer is compared with
EA's rule.

| | off | on |
|---|---|---|
| Bridgeport, all 18 outfits | 15.6 ms | 0.7 ms |
| Bridgeport, all but the everyday ones (17) | 14.3 ms | 0.6 ms |
| Icopolis, all 18 outfits | 12.0 ms | 0.7 ms |
| Icopolis, all but the everyday ones (17) | 10.9 ms | 0.7 ms |

No answer differed from EA's rule. One walk takes 1.0 ms in both towns (222 and 231 Sims).

How often it happens: 11 of the 298 stops of 50 ms or more in a 26 minute run (Icopolis, ultra speed) were this walk, all from NRaas'
clean-up of Sims.
