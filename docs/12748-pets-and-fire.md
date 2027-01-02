# 12748. Pets beside a fire, the only toilet, and horses in a flat (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-19a, multi-19c). Source `mods/ts3fixes/src/PetsAndFire.cs`, check `PetsAndFireChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game and one gap in our own `bathroomwait`. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petfirecalm` | on | 124730-124732: calls that broke off a safe pet again (off) / left out (on) / errors |
| `horsefireyard` | on | 124740-124742: flights from a fire on another floor the game's way (off) / on the pet's own floor (on) / errors |
| `lasttoilet` | on | 124750-124752: clogged toilets passed over where nothing else works (off) / taken into account (on) / errors |
| `flathorse` | on | 124760-124762: horses allowed into a flat (off) / refused (on) / errors |

## What happens

**A fire calls safe pets again and again.** A fire calls everybody within 65 m every 3 minutes (`FireSource.FireReaction`). The only test for "has reacted" is whether the reaction is in the queue right now. A pet that is safe outside only turns to the fire and is done at once, so the next call reaches it again. Each call has the priority of a fire and cancels the meal, the nap or the order the pet was busy with. In a long run with a fire that burned for hours, two horses had about 85 and 93 of these calls at the first look and 129 and 134 at the second.

**A horse panics on the same spot.** After a startle the pet runs away (`Sim.PetStartle.Run`). The ring it may run to lies around the position of the fire, so on the floor of the fire. From the yard of a house with a foundation, or below a fire upstairs, there is often no way to that floor. In a long run one horse failed 10 times in a row from one unchanged spot 9 m from the fire. The game's other flight, `Fire.PetRunAwayFromFire`, asks first whether both are on the same floor. That the floor of the ring comes from the height of its centre is concluded from that run and from the engine, and is what the game check tests.

**The only toilet is clogged.** Our `bathroomwait` passes over every broken toilet. The game does not: a Sim may use a clogged one. In a home whose only toilet is clogged, our search found nothing. `bathroomwait` did not send a waiting Sim when it became free; she went only when the game's own choice took over, often later. That is no worse than the game without `bathroomwait`.

**A horse for a family in a flat.** Buying a horse, adopting one by phone and adopting one from a neighbour are refused for a home in an apartment building, because the lift takes no horses. The invitation of a unicorn and the adoption of a wild horse do not ask (`SocialTest.UnicornInviteTest`, `AdoptWildHorseProceduralTest`).

## The fix

- `petfirecalm`: a dog, cat or horse that is outside and at least 10 m from the nearest flame is called once per fire. 10 m is the game's own safe distance. Inside, nearer than that, or for a new fire it reacts as before. One exception: a dog with the trait Loyal barks people out of a burning room from any distance, and tries again with every call. While somebody is in the room of the nearest flame, it is called as before. Unicorns have their own reaction and are left alone. What is remembered is the pet and the fire, only until the fire is out. The first call still breaks off a meal or nap. After that the pet may not begin a new one on the burning lot, or follow another order there, until the fire is out: the game refuses nearly every order within 65 m of a fire on the lot, for pets and people alike, and this fix leaves that rule alone. (Text corrected 2 Jan 2027, no change in the code.)
- `horsefireyard`: when a pet outside is startled by a fire on another floor, its ring lies on its own floor. Size, direction and speed are the game's. Without a way there either, the game's own flight is tried. A pet tied to a post is untied first, as before.
- `lasttoilet`: where no toilet on the lot works, `bathroomwait` treats a clogged one like any other, if the game lets that Sim use it. A working toilet always goes first, also when it is busy or locked. The log line "sent to the toilet" then ends with "clogged, no other works". The counters count each Sim and toilet once.
- `flathorse`: both are refused with the game's own text, "CannotAdoptHorse", after all other tests have passed.

`firesafe` (docs/12150) leads pets out of a burning house. These two fixes begin where the pet is outside.

Not covered: a pet that gets hungry or tired while it burns. It has to wait until the fire is out. A horse that already belongs to a family in a flat. A home with a working toilet that the player has locked for that Sim: the clogged one is not considered then. `bathroomwait` does not send a Sim while a toilet is free, whether clogged or not; that is left to the Sim's own choice, as before.

## Test

`petfirecalm-force`, `horsefireyard-force`, `lasttoilet-force` and `flathorse-force`, Sunset Valley, with test Sims, pets and toilets on lots where neither people nor animals are. They are taken away again, also when the test stops early. No test fire is lit on a floor with a smoke detector, which would call the fire brigade.

- `petfirecalm`: one fire, one dog. The game's own call is made three times at 16 m, once at 6 m, once back at 16 m, and once by a new fire. Then the dog, which has the trait Loyal, stands outside an empty house with a fire in a room: two calls with nobody in that room, one with a test Sim in it. The fire's own broadcast is taken away, so that nobody else is called.
- `horsefireyard`: the step looks for a house nobody is in, with a floor above the yard, and a place from which the game's flight has no way while one on the horse's own floor has. Both are asked with the real route planner. Then the horse is startled and its new place is read.
- `lasttoilet`: two clogged toilets on a lot without any, the first at least 2 m nearer to the Sim. Both searches of `bathroomwait` are asked, then once more after the farther one has been repaired. The walk to the toilet is not part of it.
- `flathorse`: for one step a test family has the home of the played family as its own, first as a house, then marked as a flat. That a horse really cannot reach a flat is not tested.

## Result (2027-01-02, run multi-19a and multi-19c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `petfirecalm` | A dog 16 m from a fire is called three times out of three | Called once, then no more. It is called at 6 m, by a new fire, and as a loyal dog when somebody is in the burning room |
| `horsefireyard` | A horse in the yard below a fire does not move: 7.6 m before and after | It runs 9.9 m and ends 14.0 m from the fire |
| `lasttoilet` | Both toilets clogged: `bathroomwait` picks none | It picks the nearer clogged one. Once the other works, that one, in both arms |
| `flathorse` | A unicorn and a wild horse are allowed in a house and in a flat | Allowed in the house, refused in the flat with the game's own text |

Forced: the fires are quiet test flames, and the flat is a house with the mark of a flat set for the question. Not shown: a pet that finishes its meal during a long fire, a Sim who walks to the clogged toilet, a real apartment.
