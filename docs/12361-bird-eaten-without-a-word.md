# 12361. A caged bird eaten by a cat, without a word

2026-12-23. Built from code, NOT RUN in game. Read in the decompiled C# and the shipped XML. Code: `mods/ts3fixes/src/PetLifeB.cs`. The switch is ON by default and read per call. Counters are would / fixed / errors. No tuning value changes, no save data is added.

## birdeatennotice (118341-118343, Pets)

- What the player sees: a cat attacks a bird in a bird tree or an open cage, catches it and eats it. The bird is gone and the game says nothing. A bird that dies of fright in a closed cage, of hunger or of age gets the message that it has died.
- Cause: `BirdCage.Attack.CatSwipesAtBirdCallback` notes the time of death and fades the bird out. It does not go through `Bird.FinalizeDeath`, where the game shows the message and, for a large bird, sends `kLargeBirdDied` to every Sim of the family. That event leads to the memory "Large Bird Died".
- Fix: after EA's method, when the bird was alive before and is dead now, the game's own message is shown with its own sound. For a large bird the same event goes to the same Sims.
- Left out on purpose: the mourning and the dirty cage of `FinalizeDeath`. A Sim mourns at a cage with the dead bird in it, and this bird is gone half a second later.
- The household comes from the bird's owner lot, as in EA's method. If the bird has none, the cage's owner lot is used, then the lot the cage stands on; that fallback is ours.
- A click on the picture in the message after the bird is gone does nothing (read in code).
- Downside: none known. The message goes to the played Sim whoever owns the cage, as EA's does.

## Looked at and not built

"Watch and laugh" at a playing cat or a singing pet is pushed at the level of a player's order. The lead said that it breaks off meals, showers and sleep. EA raises these orders to the same level itself once they run, and the toilet loop ignores this kind of interruption, so they are not broken off. What is left is the walk to them and a few short actions, for example washing hands.

## Repro

Queue `petlifeb-1223`, repro `birdeatennotice-force`, off then on.

- Real objects: EA's bird tree (OBJD 0x98ABF3) and bird cage (OBJD 0x98AB52), group 0x48000000, both read from the Pets package on disk.
- Case: a parrot in the tree and a small bird in the open cage. EA's catch chance is set to 1, EA's Attack order is made and its catch step is called. Off: both birds are eaten with no message and no event. On: one message each; one event per family Sim for the parrot, none for the small bird.
- Controls in every run: with chance 0 the parrot lives and nothing is said. A parrot that dies in the closed cage by EA's own `FinalizeDeath` shows its message once and sends its events once, and no counter moves.
- What it does not show: the cat's walk and animation (the test calls the step that the animation calls), the fright roll in the closed cage, and whether the memory appears.
- Numbers of ours, for the test only: chance 0 and 1, and four looks one second apart at the notices.
