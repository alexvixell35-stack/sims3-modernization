# 12415: friends talk on the street and join a talk

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/StreetTalk.cs`. No tuning value changes. Both are beyond EA: no broken line, and both on by default.

| Switch | EA | Now |
|---|---|---|
| `streettalk` | A Sim on the world lot (street, open beach) scores only the Sims on the closest lot. The friend beside him is never a candidate. | Up to three friends within EA's `Sim.MaxDistanceForSocials` (25 m) are scored too, with EA's own "socialize with". EA's draw still chooses. |
| `talkjoin` | The wish to talk to a Sim who is in a talk is halved, for friends too. Only Social Butterflies are exempt. | Not halved when that Sim is a friend. The third Sim comes in through EA's own join. |

## Rules

- Friend, Good Friend, Best Friend, BFF, Romantic Interest, Partner, Fiancee, Spouse. Humans above toddler age, nobody on service or in a role.
- Townspeople and played Sims alike: only free will reaches this code, so the player's free will setting decides.
- An order stays: a Sim with something above free will in the queue (player's order, trip, job) neither starts nor is asked, and a talk with such a member is not joined.
- Not joined: a date, a private situation, a pair whose mood is flirty, seductive or hot, a romantic social that is running.
- Size of a talk: EA has no number in its scripts; the game's placement (`Route.PlaceGroupSocial`) decides if there is room. Ours: from four members on EA's half stays.
- On the street only on foot or seated; not in a car, in the water or on a boat, and not a Sim on the way into a building (rabbit hole).
- Nothing is put into a queue by us; EA's choice adds at most one interaction, as always.

## Why not EA's invitation

`InviteToJoinConversation` has a tuning for free will, but its test refuses free will in the first line. That is EA's plain intention, so the call-over stays a player's order. `talkjoin` works from the side of the Sim who joins.

## `SocializeWith` on the world lot

`AllowOnAllLots` is False in its tuning, but EA's availability test skips the lot rules for the world lot, so the interaction is allowed there.

## Cost

- `streettalk`: once per decision of an on-screen Sim on foot on the world lot, one pass over the live Sims: a lot test for each, a position for those on the world lot, a relationship for those within 25 m; at most three scorings and one small array. On a lot: one test.
- `talkjoin`: one field test unless the other Sim is in a talk; then the relationship and a look at two or three members.

## Who else works here

- #2108 (`friendstalk`) raises the weight inside `SocializeWithMultiplier` on community lots; #1101 has the same hook. `talkjoin` works on the result of `DesireToSocializeWith`, which contains that weight, so they add up. `friendstalk` leaves the world lot out: on the street a friend keeps EA's weight (0.8).
- The autonomy worker runs neither method for these Sims; the street part also stops on a worker.

## Proof

Queue `streettalk-1225`: `streettalk-force`, `talkjoin-force`. Simulated: prepared test Sims, EA's own method called directly.
