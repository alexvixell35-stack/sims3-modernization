# 12227. Lists a later pack did not extend: baby draw, Pets job lots, bikes for groups, swimwear by the water (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CrossPack.cs`, checks in `CrossPackChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What the draw does today.** In EA's own game no human baby ever gets to it: the raised chance is read only in the pregnancy of pets, and only a human can get the moodlet. #1131 (`magicairoccult`, on by default there) rolls the chance for human babies and uses EA's draw as it is. `occultbabypool` therefore changes nothing a player can see until #1131 is in. The test runs written down in #1131 have two births where the roll succeeded and the baby stayed without an occult, so the empty draws are seen in game; that a time traveler baby loses its traits and never ages is read from the code, not seen.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `occultbabypool` | on | 114350 / 114351 / 114352 | the "Magic in the Air" draw holds only life states a baby can have |
| `joblotep5` | on | 114353 / 114354 / 114355 | the Pets copies of the fire station and the salon are known as job lots |
| `prefbikegroup` | on | 114356 / 114357 / 114358 | a preferred bike or broom is not handed out when the caller said no bikes |
| `swimwearplaces` | on | 114359 / 114360 / 114361 | swimwear is fine on diving lots, at ports and on houseboats |

114362-114399 are spare.

## occultbabypool

- Cause: the draw takes every value of the occult list except the four that the tuning names. Left in are "None", "Ghost", "Robot" and "TimeTraveler". For None and Ghost EA has nothing to add, and a robot has to be an adult, so these three leave an ordinary baby. The time traveler has no such test: the baby loses its traits, gets those of the time traveler and has aging switched off.
- When: A baby whose parent has the "Magic in the Air" moodlet, once the chance is rolled for babies at all (see Overlap: only with #1131). With all packs 4 of the 11 possible draws are of this kind.
- Fix: "None", "Ghost", "Robot" and "TimeTraveler" are taken out of the list after EA has built it. Everything else stays as EA has it, PlantSim too. The chance (0.5 in the shipped tuning) and the tuned list of forbidden kinds are not touched. A kind whose pack is not installed is still in the draw, and EA then refuses it, as before.

## joblotep5

- Cause: the test for lots of the active careers names only the two Ambitions types. Pets has its own type for both, and everywhere else EA treats them as the same place.
- When: A town built with the Pets lot types: the fire station and the salon have no Work filter in map view, and an opportunity may choose them as the community lot to go to.
- Fix: when EA's test says no and the lot has one of the two Pets types, the answer is yes. All five places that ask (the map filter and four opportunity searches) go through this one test.

## prefbikegroup

- Cause: the search tests the reserved vehicle for "is it a bike or broom" and, ten lines on, for the preferred vehicle tests the reserved one again.
- When: A Sim whose preferred vehicle is a bicycle or broom leads a group somewhere: the leader gets the bicycle although a vehicle for the group was asked for.
- Fix: when EA's answer is the preferred bike or broom and the caller asked for no bikes, EA's own search runs once more, for this call without the preference. All its later choices test for bikes themselves, so the result is a car of the household or, as for everybody without a car, none (the caller then calls a taxi). The preference is put back at once. A bike the player picked for this trip, or a reserved one, is not touched.

## swimwearplaces

- Cause: swimwear is fine only where there is a pool or on a beach lot. The places by the water that came with Island Paradise were not added.
- When: A Sim in swimwear on a diving lot, at a port or on a houseboat without a pool: others point, laugh and boo.
- Fix: for a Sim in swimwear on a diving lot, a port or a houseboat, EA's own end of the method for a well-dressed Sim runs. A Sim at a party with another dress code is left to EA's method and still counts as badly dressed.

## Overlap

- `occultbabypool` and #1131: different methods, merge in any order. Without #1131 there is nothing to see in game.
- `prefbikegroup` was expected to belong into #1291 (`broompickusable`) or #1422 (`vehrespectowner`). It belongs in neither: both swap `Sim.GetBroomOrMostExpensiveUsableVehicle`, which EA asks only after the preferred vehicle, so the fault is over before their code runs. This branch swaps `Sim.GetOwnedAndUsableVehicle` and has no method in common with them. #922 (`vehpick`, off by default) swaps the same method; both can be on, because each calls the body it found.
- simler90's core mod already tests the right vehicle, so `prefbikegroup` finds nothing to do there. Its repro must run without that mod.
- simler90's core mod replaces the clothing test too. It covers hot tubs, sleepwear in a resort room and in a home of one's own, and parties elsewhere. Diving lots, ports and houseboats are open there as well, and `swimwearplaces` does only these three, with either body.
- `occultbabypool` and `joblotep5`: simler90's core mod does not change these methods.

## Looked at and left alone

- A pregnancy with a resident of the future: EA settles the birth early when the traveller leaves a vacation town or the university, and not in the future. No fault was found that a player would see. The mother stays pregnant in the saved future town, the father is stored by his id, and at the next visit the pregnancy goes on and the baby is born in the normal way with the right father. Nothing changed. Read from the code only.
- The preferred car is skipped for a group when the reserved vehicle is a bike (the same wrong test, the other way round). EA then takes another car of the household. Left alone.
- Hot tubs without a pool, and sleepwear in a resort room: covered by simler90's core mod, left alone here. The ruined beach of the future is not on the list either.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
