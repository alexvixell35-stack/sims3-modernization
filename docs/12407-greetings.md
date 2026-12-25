# 12407: greetings in passing

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/Greetings.cs`. No tuning value changes. All four ON, one switch each, for NPCs and played Sims alike: these are EA's own free reactions and replace no order.

Every 2 sim-minutes a Sim goes through the Sims in the room, or outdoors within 10 metres (`SimUpdate.DoSimEnvironmentUpdateInternal`). A greeting is played once per pair and day, if the other one stands roughly in front.

| Switch | EA | Now |
|---|---|---|
| `animalloverwave` | `CheckForPetReaction` has no test for people. An Animal Lover plays "Excited" at every person, and because one reaction ends the round, he never waves. | People are left out. Pets as before. |
| `couplewave` | `CheckForWave` asks `AreFriends()`, which is false for Romantic Interest, Partner, Fiancee and Spouse (shipped data). | They get EA's wave too, once a day, if they like each other. |
| `greetnext` | The wave, the pet reaction and the salute end the round even if nothing was played, because this pair already had its greeting today. | The round ends only if something was played at this moment. |
| `clothingkin` | `Sim.ConsiderReactingToClothing` lets anybody whose taste includes the gender be smitten by a revealing outfit, relatives and teenagers too. | Where `SimDescription.CanHaveRomanceWith` says no, EA's other branch runs: nothing if both are at home, else the normal reaction to wrong clothes. |

## Rules

- `couplewave`: liking above 0 (our own limit), both human, and not two of one household in their own home. An ex gets no wave. A wave only, nothing romantic.
- `greetnext` leaves EA's flag for Bonehilda (a Coward runs away), the enemy, the horse and newlyweds: those play by another way.
- `clothingkin`: `CanHaveRomanceWith` tests age group, species, blood, step family and descendants. Two teenagers are as before. If our branch fails, no reaction is played.

## Who else works here

- simler90's core has the same test in `ConsiderReactingToClothing` (its body read, 2026-12-25). With it, `clothingkin` ends in the same reaction as the core. The core changes none of the three `SimUpdate` methods.
- #1785 hooks `PlayClothingReaction` and `Relationship.AreFriends` (the latter only while its own places ask); `clothingkin` calls `PlayClothingReaction`, so its hook still runs. #1921 changes when the swimwear reaction starts.
- `AutOffload.cs` (#286, #569, #1159) hooks `CalculateSimEnvironmentScore` and calls EA's `DoSimEnvironmentUpdateInternal` on the main thread; the three checks inside it run as in EA's own path.
- Three small hooks and not one: the faults sit in three methods, and one hook on the caller would have to copy EA's whole body.
- Cost: no allocation of ours in the three wave hooks. A dictionary lookup only when the flag was just set. `clothingkin` works only while somebody is badly dressed.

## Proof

Queue `greetings-1225`: `animalloverwave-force`, `couplewave-force`, `greetnext-force`, `clothingkin-force`. All simulated: prepared test Sims, EA's own private methods called directly. The first two run with `greetnext` off in both arms, so that the flag is EA's.
