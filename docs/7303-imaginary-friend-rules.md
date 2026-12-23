# 7303. Imaginary friends: growing up, lost owners, food and the nightly walk (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ImaginaryRules.cs`, checks in `ImaginaryRulesChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled] unless marked otherwise. Stuck and lost friends: docs/7302.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `imfrmissedage` | `kImfrMissedAge` | on | 62060 / 62061 / 62062 |
| `imfrorphan` | `kImfrOrphan` | **off** | 62063 / 62064 / 62065 |
| `imfrrareplants` | `kImfrRarePlants` | on | 62066 / 62067 / 62068 |
| `imfrwarproom` | `kImfrWarpRoom` | on | 62069 / 62070 / 62071 |

62072-62079 are spare.

## imfrmissedage

A doll with a bond of 30 or more becomes a living friend when its toddler turns into a child. This happens only inside the birthday event.
`OnOwnerBecameUnselectable` removes the listener, so a birthday while another household is played (or on a trip) is missed. Later
`OnOwnerBecameSelectable` sets the old state again. The next birthday disables the doll.

Fix: when the household is played again and the owner is no toddler any more, the missed step is made up with EA's rules.

| Owner now | Bond | Doll |
|---|---|---|
| toddler | any | unchanged |
| child | 30 or more | living friend |
| child | below 30 | plain toy (as after EA's event) |
| teen or older | any | plain toy |

Siblings: the other listeners for `kSimAgeTransition` end with the household or are global. `SingerCareer` was not read.

## imfrorphan (off)

The living friend's description sits in the NPC household with aging off. `ResetOwnership` forgets it when the owner dies or is deleted, and
when the doll is given away. Nothing removes the description, so every such friend stays in the save with all outfits, and every loop over
all descriptions walks it.

Fix: an hour after a doll has lost its friend, and when a household with a doll is played again, one look goes over the NPC household. A friend is
removed only when all of this holds:

- he has not become real, and he is not in the world;
- no doll points to him;
- his owner is gone or dead, or the doll was given away in this session.

A friend whose owner is alive but away (boarding school) is kept. The look does not run in travel worlds. A Sim who is dying counts as alive. A
doll whose owner died or was deleted while not played is freed with EA's `ResetOwnership`.

**Off by default:** it deletes Sims from the save for a small gain (fewer saved descriptions). A dead owner can be brought back later and would
then have lost the friend.

Not covered: a doll given away in an earlier session. Its friend cannot be told from one who is waiting for his doll.

## imfrrareplants

`EatIngredientTest` and `EatNonIngredientTest` keep plants of special rarity (life fruit, death flower, flame fruit) for Sims who are starving,
when the Sim chooses by himself. For an imaginary friend both return true before that test, also for one who has become real and lives in the
household for good. Fix: the same rule holds for him. The snacks EA makes for him are no plants and stay allowed. A player's order to eat such
a fruit works as before.

## imfrwarproom

At night the doll moves next to something in its owner's room. `GetObjectToWarpTo` takes the owner's room number and looks for it on the doll's
lot. When the owner is out, that is a random room at home. Fix: the doll stays when the two are on different lots.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back: the doll has the state EA's birthday would have set, the doll has no
owner, the friend's description is gone. When it is not there, `errors` goes up instead, also when EA makes no friend for a missed
birthday. `imfrrareplants` and `imfrwarproom` change an answer only.

## Repros

**The blocked load of 2026-12-22.** The set-up of `imfrrareplants_force` got no reply, and every later step of that load failed. Neither
the hook nor the step did it. [verified, stall watch log] the sim thread was inside EA's native `World_SetLightingValuesImpl`, waiting for
the game's memory allocator, while the main thread stayed inside that allocator, called from the same lighting code
(`TS3W+0x2C4BA9`, `WorldManager_Update`). An unrelated load of 2026-12-21 stopped at a `clock_hour` step with the same two
stacks, there with the sim thread inside the allocator and the main thread waiting.
EA's `LunarCycleManager` makes that call at full moon and at sunrise. The repro's first step, `clock_hour` 10, came a few minutes past ten and
so jumped 23 hours: night, full moon and sunrise fell due at once. [inferred] both threads changed the lighting's memory at the same time. None of the four tests needs an hour, so the jump
is gone. The switch stays on: its hook is one test without a loop, a lock or a wait, and only
`LunarCycleManager` and Create a Sim make that lighting call.


`<switch>-force` (steps `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. `imfrorphan-force` needs a package built with `--on kImfrOrphan`.

## Another save in the same session

The list of friends whose doll was given away is emptied when the world is left. Before, an earlier save loaded afterwards, in which the doll was never given away, could count its friend as left over when no doll in the world knew him. A friend whose doll was given away right before a trip or a quit may stay behind, as in the game without the fix. Read in the code, not tried in the game.
