# docs/2299: A Sim who turned on a trip loses the human favourite food (`tripfavfood`)

ts3fixes `TripFavFood.cs`, switch `tripfavfood` / `kTripFavFood`, on by default.

## What happens

A vampire's favourite food is vampire food, a mermaid's is kelp. `OccultManager.PreviousFavoriteFood` keeps the human one, and the cure puts it
back. At the end of a trip EA copies the favourite food (`CopyCoreFileds`) and the occult types (`MergeOccults`), but not that field. The occult
object made at home then finds it empty and stores the vampire food or the kelp as the human favourite. [verified, decompiled 1.67]

It needs a Sim who turned during the trip and is cured later.

## The fix

Before EA merges the occult types, `PreviousFavoriteFood` of the travelling copy is taken over when the Sim at home is not yet a vampire or
mermaid. It is a field EA saves anyway; nothing new is written to the save.

A save in which the favourite is already lost is not repaired: the old value is nowhere.

## Test

Repro `tripfavfood-force`: for vampire and mermaid one test Sim turns, EA's `MergeOccults` brings it home to a second one, and EA's
`AddOccultType` makes the occult object there. Switch off: `verdict: BROKEN`. Switch on: `verdict: FIXED`. Passed in game on 2027-01-01 (Steam 1.67, Isla Paradiso).

Not covered: a real trip. For the vampire the field is read instead of a cure, because EA's cure needs a body in the world.
