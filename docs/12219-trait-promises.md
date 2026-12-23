# 12219. Effects that a trait's own text promises and no code gives (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TraitPromises.cs`, checks in `TraitPromisesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What the texts say, in our words:

- Avant Garde: pictures and sculptures made by this Sim bring more money.
- Sailor: this Sim has more luck with fish when the rod is held from a boat.
- Equestrian: horses learn faster when this Sim trains them (a tooltip line of the trait; checked in the game's English text).
- Supernatural Fan: this Sim is a bit better at Alchemy.

**Whose code runs.** simler90's core changes none of the hooked methods (docs/data/mod-method-diff.csv).

**Numbers that we chose.** None of the four has a number that EA made for exactly this effect, except the tip for a mural. The 15% (Avant Garde) and the 1.25 (Equestrian) are EA's for another effect of the same trait and are carried over by us. The 0.85 (Sailor) belongs to another trait, the Angler. The 0.1 (Supernatural Fan) is ours.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `avantgardevalue` | on | 114100 / 114101 / 114102 | paintings, sculptures and street art of an Avant Garde Sim bring 15% more |
| `sailorboatfish` | off | 114103 / 114104 / 114105 | a Sailor who fishes from a boat waits less for a fish |
| `equestriantrain` | on | 114106 / 114107 / 114108 | a horse learns racing and jumping faster with an Equestrian in the saddle |
| `supernaturalfanalchemy` | off | 114109 / 114110 / 114111 | a Supernatural Fan learns Alchemy 10% faster (our number) |

114112-114199 are spare.

## avantgardevalue

- Cause: the trait says that the paintings and sculptures of the Sim are worth more. The code of both prices asks for other traits and not for this one. EA ships a value of 15 percent for street art of an Avant Garde Sim, and nothing reads it.
- When: Every painting, sketch and sculpture made by an Avant Garde Sim, and every tip for a mural.
- Fix: the price of a painting or sketch gets 15% after EA's own bonuses, once, when it is made. A sculpture gets it at the sculpting station only: Midas' touch and frozen Sims use the same method and are no sculptures of the Sim. For a mural the painter gets 15% of the tip on top; the Sim who tips pays no more than before. Works that exist already keep their price. Photographs are left out.

## sailorboatfish

- Cause: the trait says that the Sim has better luck when fishing from a boat. The fishing code knows whether the Sim sits in a boat and asks only for the Angler.
- When: Every Sailor who fishes from a boat (Island Paradise).
- Fix: in a boat each wait for the next fish is multiplied by 0.85. A Sailor who is also an Angler gets both, as EA does for Angler and Fisherman. The wait that comes with the message "no fish here" stays. Fishing from land stays.

## equestriantrain

- Cause: the trait says that horses train faster with this Sim. The bonus exists only for the Sim's own Riding skill. The gain of the horse asks for the horse's traits and for nothing about the rider's.
- When: Every ride and every training at the posts or jumps with an Equestrian rider (Pets).
- Fix: while an Equestrian Sim is in the saddle, 0.25 is added to the horse's gain for Racing and Jumping, in the way EA adds its own trait bonuses. It is worked out at each gain and not stored, so nothing stays in the save when the switch goes off.

## supernaturalfanalchemy

- Cause: the trait says that the Sim gets a bonus to Alchemy. The Alchemy skill asks only for the opposite trait, the Supernatural Skeptic, who learns it more slowly.
- When: Every Supernatural Fan who learns Alchemy (Supernatural).
- Fix: 0.1 is added to the gain of the Alchemy skill, the mirror of what the Skeptic loses. It is worked out at each gain and not stored: it cannot be counted twice, and nothing stays in the save when the switch goes off.

## Overlap

- `awkwardscience` hooks the same `Skill.ComputeSkillGainMod`. It takes a science bonus off other skills; the hooks stack in any order.

## Looked at and left alone

- **Fireproof Homestead** (the home of the owner will not burn any more): this was a wrong lead of ours, that only the spreading is stopped and the first fire still starts. There is nothing to repair. Every fire, the first one too, is made by `Fire.CreateFire`, and that calls `Fire.SpreadFire`, which makes no fire where `SpreadChanceForTile` is 0. That method returns 0 on the home lot of a household with the reward. Only leaf piles burn there. So a stove or a fireplace starts no fire at that home already, and a fire on purpose does not start either, as today.
- **Loves the Outdoors** (list only): the text can be read as "better at Fishing and Gardening" or as "happier while doing it". EA has no number for these two skills.
- **Untrained horse, lower price when sold**: this effect exists. `HorseManager.GetHorseCost` takes `kCostBadTraitPenalty` (shipped 100) off for every trait with a negative score, and this trait has -10.
- **Independent pet, more likely to run away** (list only): no code found by which a cat or a dog of the household runs away. There is no chance that the trait could raise.
- **Supernatural Fan and toads**: not settled; it would be in the tuning of the toad.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

What the repros do not cover:

- `avantgardevalue`: only the price of a painting is read. Sculptures and the tip for a mural are not covered.
- `sailorboatfish`: only the first pass of the fishing loop is run. The later waits of the same fishing trip are not covered.
- `equestriantrain`: the rider is a stand-in posture that is set for the reading. A real ride, and training at the posts or jumps, are not covered.
- `supernaturalfanalchemy`: the gain is read, no potion is brewed.

First run in game (2026-12-23): the active Sim refused the Avant Garde and Equestrian traits. The repros now make room (traits that exclude the new one go, then one more when all places are taken), name the reason if it is refused all the same, and put the traits back. For `avantgardevalue` and `supernaturalfanalchemy` that happens before the control. No result yet.
