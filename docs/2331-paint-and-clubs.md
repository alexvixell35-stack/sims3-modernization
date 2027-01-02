# 2331. A Sim's own makeup after a face paint, and after-school clubs with aging off

Code: `mods/ts3fixes/src/PaintAndClubs.cs`. Two switches, on by default.

## `ownmakeup`: the face paint booth wipes the Sim's own costume makeup (Seasons)

The booth of a festival paints every outfit except the special and the supernatural ones. Face paint and costume makeup are the same kind of part, so
`SimDescription.ApplyFacePaintToOutfits` first takes off the costume makeup. Nothing notes what was there. After 9 hours, or after a shower or bath,
`RemoveFacePaint` takes off the paint and adds nothing. The Sim's own makeup is gone from every outfit for good. Custom content that is built as costume
makeup (scars, freckles, some tattoos) goes the same way.

Before the first paint the fix keeps each outfit that has costume makeup as a special outfit. That is the game's own kind: it is saved, and it goes along on
a trip. When the paint goes, the makeup and its colours are put on the outfit as it is by then, and the kept ones are removed. An outfit whose clothes are
others by then is left alone. A Sim without costume makeup costs nothing more.

Not covered: a Sim whose belly shows when the paint goes on or off. The game works on another set of outfits then.

## `clubnoaging`: no after-school club when aging is off (Generations)

A child or teen with 3 days or less to the birthday cannot join ballet, the scouts or a club: "about to age up". The test does not ask whether aging is
on. With aging off the birthday never comes, and the refusal never ends. The same class does ask it before it offers a recital.

With the fix the age alone no longer refuses while aging is off. With aging on nothing changes. On a short lifespan a child has only 2 days and can still
not join; that is the game's own limit for a stage that is too short for a recital.

## Test

`paintclubs-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | off | on |
|---|---|---|
| three outfits, each with a costume makeup of its own, painted and washed | none left on any | each has its own again, the first in its changed colour |
| painted twice, then washed | not run | the same |
| painted, saved, loaded, washed | not run | the same |
| special outfits left behind | 0 | 0 |
| a child with 1 day to the birthday joins ballet, aging off | refused | allowed |
| the same with aging on (control) | refused | refused |
| 6 days to the birthday, aging on (control) | allowed | allowed |

The booth's order itself is not played: the test makes the two calls that it makes. Not run: a festival, a trip with the paint on, EA 1.69.
