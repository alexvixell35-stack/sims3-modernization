# 11900: whose body does the game run in a hooked method (`BodyOwner.cs`)

2026-12-22. Built from code; the hashes are checked offline, not yet in the game. Code: `mods/ts3fixes/src/BodyOwner.cs`, table tool `tools/body-owner.ts`.

## Why

A widely used gameplay core mod (simler90's Gameplay Core Mod) ships its own copies of `Sims3GameplaySystems` and `Sims3GameplayObjects` with 468 changed methods (docs/218, `docs/data/mod-method-diff.csv`). 177 of our hooks sit on such a method or right beside one. Most stack. Two kinds do not:

- a hook that **replaces** the method with a corrected copy of EA's body loses what the mod's body does more;
- a hook that corrects EA's **result** corrects it twice when the mod has corrected it already.

Such a hook has to know whose body is installed, before our own swap goes in.

## The rule for a hook on a method the core mod changes

1. Best: call the installed body and change only what goes in or comes out. Then it does not matter whose it is.
2. Else ask `BodyOwner(type, method, args)`:
   - `Ea`: the fix as it was written;
   - `CoreMod`: only what that body leaves open, or nothing;
   - `Other` (another mod, another version): stand down. `BodyNote` has written the one line in the applied log.
3. Say it in the PR's document. `tools/static/coremod-check` (branch `fix/coremodcheck`) looks for that line.

No code of the mod is used or copied: the table holds a name and two hashes per method.

## How it works

- `Patch()` calls `BodyNote` with every method before it swaps it. For a method in `kBodies` the body is hashed once and the answer is kept, so the order of the `Apply...` calls does not matter.
- The hash is `AutShadowCore.IlHash` (docs/215) with names only: a generic or array token is `?`, a name the compiler made (it has a `<`) is `?`. No token numbers go in, so a second compile of the same source gives the same hash.
- **Both EA builds.** Steam 1.67 and the EA app 1.69 are two compiles of the same source: docs/235 compared every method on names and found 14 that differ, all constructors, none in the table. So one EA hash serves both, where the module id (MVID) would call the EA app foreign. [inferred for the hash itself: the 1.69 files are not on the machine this was built on. On one that has them: `node tools/body-owner.ts --ea game-copy/assemblies-ea169` must say PASS.] If a row ever differs there, the fix of that row stands down on the EA app and says so in the log; nothing breaks.

## Adding a method

Add a row with `0UL, 0UL`, sorted by key, then `node tools/body-owner.ts --write` (needs `game-copy/`). `node tools/body-owner.ts` compares, `--self-check` tests the table's shape without game files.

## Checks

- `node tools/body-owner.ts`: 11 methods, both builds, PASS.
- The C# side (`Fixes.BodyHash` over reflection) was run on a desktop .NET over both sets of assemblies: 11 of 11 `EA` on EA's, 11 of 11 `core mod` on the mod's.
- In the game: `Fixes.BodyOwnerCheck("run")` prints each row's answer and `verdict: OK` when none is `other`.
