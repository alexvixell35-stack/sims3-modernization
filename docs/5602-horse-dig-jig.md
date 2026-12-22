# 5602: horsedigjig, a failed horse dig no longer leaks a jig (2026-12-22)

Built from decompiled code, not yet run in game. Switch `horsedigjig` (tuning `kHorseDigJig`), default ON: it restores EA's intended behavior. Counters 47220-47222.

## 1. Cause [verified, decompiled]

`HorseDigAutonomy` pushes `Sim+HorseDig` on `Terrain.Singleton` with no hit point, so `MountedTerrainInteraction.Destination` is unset (`Hit.mPoint`, zero). `HorseDig.Run` then:

1. `SocialJigOnePerson.CreateOutOfWorld()`;
2. `GlobalFunctions.FindGoodLocationNearby(jig, ref pos, ref fwd, 0, All, PreferEmptyTiles | Routable | LocatorMustBeOnGrass)` from the horse's position;
3. `if (!found) return false;` and only then `jig.Destroy()`.

So every failed autonomous dig (no free routable grass near the horse: paved or built-up lots, cramped yards) leaves one object out of world. Nothing references it, nothing removes it, and it stays for the session (and in the save if objects out of world are saved). A player-directed dig has a hit point and skips the search.

## 2. Fix

`HdjHook.RunHook` swaps `HorseDig.Run`, only when the switch is on at load (`ApplyTuned`). When the destination is unset, it runs EA's search first with its own jig, destroyed in `finally`:

- found: the spot is handed to EA with `MountedTerrainInteraction.SetDestination(pos)` (public, EA's own setter), so EA's `Run` skips its search and digs there, as it would have;
- not found: `return false`, EA's own result, before EA makes its jig.

The rest of `Run` (mounted sync, route, dig loop, harvestable) is EA's. The search is the same call with the same flags from the same position; it now runs before `StartMountedSync` instead of after it (the horse does not move in between). No tuning value changes. All horses.

## 3. Counters and check

- 47220 fixed: a failed search ended the dig with no jig left (switch on).
- 47221 would: switch off (hook in, switch flipped at runtime), EA's search would fail and leak a jig.
- 47222 errors (the call then goes to EA unchanged).

`Fixes.HorseDigJigCheck run|result` (pure rows: an unset destination searches, a set one does not; `result` writes `horsedigjig result (switch on|off): would 47221=, fixed 47220=, errors 47222=`).

## 4. Forced repro: exempt

Exempt in `tools/harness/fix-repro-check.ts`: the case needs a horse whose search finds no routable grass anywhere near it, and no agent step builds that without a lot layout; calling `HorseDig.Run` from the agent instead of the horse's queue would run EA's mounted state machine off its task. In normal play each failed autonomous dig counts 47221 (off) or 47220 (on), so a horse household on a paved lot shows it within a sim day.

## 5. Siblings (`jigleak.py` plus hand check)

- `Sims3StoreObjects` `MagicCauldronRegency` (teleport potion's terrain `Test`): makes a `SocialJigOnePerson` out of world on every test while a teleport potion is aimed and never destroys it. Not fixed here: the `Test` override calls `base.Test` first, which a swapped body cannot call, so a fix needs another shape (follow-up). It leaks only during that targeting.
- `Aromainator` meditate `Run`: leaks only when `CreateRouteToObject` returns null, which happens only for an aromainator with no lot (`LotCurrent == null`); every other failure destroys the jig. Not reachable in play; not fixed.
- Drums, keyboard, martial arts, mascot, performance career, umbrella, box stall and `Sim.cs` jig users pass the jig to a field or out parameter that `Cleanup` destroys: fine.

## 6. Overlap

simler90's core mod patches the same method (docs/data/ilpatch-convert.csv entry `s2-horse-dig-failed-spot-search-destroys-jig`, converted, not shipped by us). With that core installed EA's `Run` already destroys the jig; this hook still finds the spot first and hands it over, so the two do not conflict.
