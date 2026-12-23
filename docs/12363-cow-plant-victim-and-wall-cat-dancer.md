# 12363. A cow plant that waits for nobody, and room for a child at the wall cat dancer

2026-12-23. Built from code, NOT RUN in game. Read in the decompiled C#. Code: `mods/ts3fixes/src/Leftovers1223.cs`. Both switches are ON by default and read per call. Counters are would / fixed / errors. No tuning value changes, no save data is added.

## cowplantvictim (118411-118413, Store item)

- What the player sees: a hungry cow plant holds out its cake and lures a Sim. The player cancels the order, or the walk fails. From then on the plant lures nobody else, until somebody feeds or tends it, it is reset or it starves.
- Cause: `CowPlant.EnterLureCallback` notes the lured Sim and lures only while nobody is noted. Nothing clears the note when his order ends early. The plant also notes Sims whom EA's own test then refuses (occult Sims, ghosts, pregnant Sims).
- Fix: when ANOTHER Sim comes near, the cake is out, nobody uses the plant and the noted Sim has no order there, the note is cleared. EA's own method then lures the newcomer.
- A Sim who is really being eaten stays the victim: the cake is in and the plant is in use from the moment the meal begins.
- Downside: more Sims can be eaten than before, as EA's plant was meant to. The one who cancelled can be lured again after somebody else was.
- #2047 (`cowplantlure`, docs/12358) works on the same plant with other methods: it hooks `DoReset` and `OnLureAlarm`, this fix hooks `EnterLureCallback`. The merge order does not matter for the hooks. Not tested together.

## dancerchild (118414-118416, Pets)

- What the player sees: a child may not play with a cat at the wall cat dancer ("not enough room") although the children's places are free. The other way round the order is offered, and the child cannot get there.
- Cause: the test of the order `PlayWith` asks only for the two grown-ups' places. The walk sends a child to two other places.
- Fix: a child is asked for the children's places. A grown-up's order stays as EA decides it.
- A cat's order picks the human afterwards, so it is offered when at least one human EA's own list offers has room. It differs from EA's game in two cases: only children's places are free and a child is on the lot (now offered), or only grown-ups' places are free and nobody but children is there (now greyed out). In all other cases it is as in EA's game.
- Downside: a cat can still pick a child whose places are blocked while a grown-up's are free. That breaks off at the walk, as before.

## Looked at, not built

- Boat drop-outs (`boatdropout`): a passenger who drops out of a shared boat trip stays seated, but a boat is a posture EA lets Sims stay in (own idle, own cancel icon), so getting out at the trip's end as in a car would throw people out of a boat where EA leaves them. What may remain is one passenger who is carried along while the leader still sails; getting him out at sea needs a place on land and would be a teleport.
- The mark for still lifes begun before #1717 (`stilllifelater`): EA saves enough to recognise some old still lifes by their style, but a basic-style canvas of a painter who ever memorised a scene cannot be told from a painting from memory. A rule would therefore cover only part of them and could count a wrong canvas after a family was moved with its house, so old canvases stay as they are.

## Repro

Queue `leftovers-1223`, each off then on, with controls inside. The cow plant is last: it may need the Store item.

| Repro | What it does | What it does not show |
|---|---|---|
| `dancerchild-force` | EA's wall toy where one human place is blocked and one is free. The test enters these as the grown-ups' and the children's places and asks EA's test of the order for a child, a cat and a grown-up. Controls: grown-up with and without a place, cat with room for a grown-up, room for all, room for nobody. | Walk and play; a real room whose furniture blocks only one kind of place. |
| `cowplantvictim-force` | EA's cow plant class on a toy's body, hungry with the cake out. EA's callback lures one Sim, his order is cancelled, another Sim comes. Controls: the first still has his order; he comes back himself; a Sim is being eaten; the cake is in; somebody is at the plant. | Coming near (the test calls EA's callback itself), the plant's animation, a real meal: the control sets the state a meal leaves the plant in. Without the Store item the class may fail on the toy's body: then the run says "setup:" or has script errors. |

The tries for a free spot (60 times 20), for a place to stand (40) and for the toy in the catalogue (80) are numbers of ours, for the test only.
