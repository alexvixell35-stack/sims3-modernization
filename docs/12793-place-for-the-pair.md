# 12793. Another place for a pair with an animal (2027-01-02)

Status: proven in game on 2 January 2027 (run multi-29f, Sunset Valley), off and on, with two horses. Source `mods/ts3fixes/src/PairPlace.cs`, check in `PairPlaceChecks.cs`. No tuning file changes, no native code, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `pairplace` | on | 126170-126179, below |

| Counter | Meaning |
|---|---|
| 126170 | no way to the place, but another place would be tried (off) |
| 126171 | another place kept, both have a way (on) |
| 126172 | errors |
| 126173 | every failure of such a pair, both settings |
| 126174 | of 126171: at the end of the starter's way to the partner |
| 126175 | of 126171: near the starter |
| 126176 | the starter has no way to the partner's room either, and the partner is too far away to come to him |
| 126177 | other places tried, none worked |
| 126178 | left alone: ridden, led, tied, in a stall, on another lot, or a place of a special kind |
| 126179 | no other try, because none worked for this pair in the last 30 game minutes |

## What happens

For a social between two animals, or an animal and a Sim, the game puts an unseen marker (`SocialJigTwoPerson`) near the partner. `SocialInteraction.ReceiveSocialInteraction` then plans the walk of the starter and the walk of the partner to it, once. When one of them fails, the social ends.

`PlaceJig` plans the starter to a ring around the partner when the two stand apart, but uses the answer only for the direction of the place. Nothing asks whether he can get to his side of the place. `PlanRouteToJigA` has one second try, with the partner's body ignored.

In a run of 142 game hours two horses of the played family had 12 such failed plans. In 11 of them the log has no failure of the game's own question towards the partner, but pairs that stand close are not asked. In 8 of them the engine gave up without asking a door. The log does not say where the partner stood, so how many of the 12 another place would save is not known.

## The fix

A swap on `SocialJigTwoPerson.PlanRouteToJigA`, over the one of `pairsnap` (`WooHooSnap.cs`). It acts only on a failed plan that the partner's own task makes inside `ReceiveSocialInteraction`, for a pair with at least one animal.

1. The starter's way to a ring around the partner is planned. It has to end in the partner's room, as in the game's own walk to a partner (`SocialRouteA`), so a fence between them is walked around and not met from outside.
2. With such a way, the marker goes to its end, with the game's own search for room.
3. Without one, or when that place does not work, the marker goes near the starter if the partner is at most 10 m away. So a partner can come out to a starter who cannot get in, for example through a door that is locked for the dog only.
4. No way and a partner farther away: the social ends as before.

Each place is kept only when the walks of both can be planned to it. A place that the search moves more than 6 m, or that lies on both sides of a wall or fence, is not taken. When nothing works the marker goes back to where it was.

When no other place worked, the same pair waits 30 game minutes before the next try. An order of the player does not wait. Cost: nothing while the first plan works; after a failure one to five more plans and at most two searches for a place.

Every failure writes one line to the log (20 a minute and 300 a session at most; the counters have no limit). It holds positions, rooms, distance, the way to the partner, and what became of each place. A pair left alone or waiting gets a short line with the reason. With the switch off the walk to the partner is planned for the line, and nothing else happens.

On by default, because it works only after a failure and a place nobody can reach is never kept. No animal is moved, no lock is passed, and the order and the partner stay the same.

The bodies of `ReceiveSocialInteraction` and of our hook on it are not changed, because Sims asleep in them are in saves. The call is recognised by the partner's order instead.

Two open branches swap the same method. `PetManners.cs` calls the older body first and acts on the answer. `SnPairs.cs` (`pairjigspot`) may move the marker before the plan, so it may also move a place tried here; the plans of both are made after that. If it is merged, a place it has chosen should be left alone here.

Not covered: two humans; mounting, dismounting, the horse's kick, nursing a foal; a failed walk of the partner alone; animals in two closed yards; why the engine refuses a place.

## Test

`pairplace-force`. Two own horses get the game's own order to play, twice. The first is a control: both must meet on the place the game chose and no failure is counted. For the second the marker is put where no horse can go (in the air, under the ground or in the corner of the map) before the game plans.

- Off: the horses do not meet and the order ends, BROKEN.
- On: the marker is moved, both stand on it and the play begins, FIXED.

Not tested: a place blocked by objects, a pair in two closed yards, a starter with no way to the partner, the wait after a try, and the second place (near the starter) by itself.

## Run of 2 January 2027, multi-29f

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `pairplace` | Two horses want to play, the place for the pair cannot be reached, and the play ends | Another place is found at the end of the way the first horse does have, both meet there and play |
