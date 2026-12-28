# 12587. Less memory thrown away, second part (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LessGarbageMore.cs`, check in `LessGarbageMoreChecks.cs`; small changes in `Batch591Logic.cs` and `BridgeGuard.cs`. Builds on docs/12586. No tuning file changes, nothing new in a save, no collector setting.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lessgarbagemore` | on | 120727 would / 120728 sleepy checks / 120729 mood tables given the comparer / 120730 doors straight to EA / 120731 idles without the field / 120732 errors |
| `outfitwaitsavedcache` (docs/909) | on (was off) | 5490-5493 |

## Cause and fix

The next places of the `[GcWho]` list (docs/12585, 8 minutes of play, 1,523 MB in total) that can give the same answer without the memory:

| Place | MB | Cause | Now |
|---|---|---|---|
| `B12DpHook` (`doorprivacynull`, ours) | 28 | reads a private bool of each lot on each lot tick; reflection boxes it | a lot without a privacy handler goes straight to EA's method, which cannot fail there |
| `OutfitWaitSavedPass` (ours) | 21 | walks all script objects each Sim hour, two boxes an entry | `outfitwaitsavedcache`: one walk per load. It passed its check in docs/909 §9 and was never turned on |
| `CommodityData.Get` | 15 | a table keyed by the enum `CommodityTypes` compares through boxed values | a comparer that does not box, with EA's own hash (docs/625 does this for three other enums) |
| `Sim.HasBuffsToPreventSleepiness` | 14 | a new array of 11 moodlet names at each question | one kept array |
| `BgLoopIdle` (`bridgeguard`, ours) | 14 | reads a private bool of the Sim at each idle | read only when a link of the bridge can be a bad one |

The old body of `B12DpHook.UpdateHook` stays as `UpdateHook_v037` for saves made inside it.

## Looked at and left alone

- `ReactionBroadcaster.PulseSims` (14 MB, `Dictionary.Keys`) and the list of the lot search in `ScoreInteractionsForMetaAutonomy` (17 MB): in the middle of long EA methods.
- `PoolPortalComponent.GetNumLanes` (11 MB): a kept number could be wrong while a pool is rebuilt.
- Random pet coats (23 MB) and uniform outfits (22 MB): large blocks, own subject.
- `Lot.GetObjects` (96 MB): the callers are not known yet.
- `new List<...>(...)` and `ToArray()` appear about 1,500 times in EA's code; the others do not show up in the list.

## Test

`lessgarbagemore-force`: the sleepy check for every Sim and with each of the moodlets put in, every conversation mood with EA's comparer and with ours, the bytes a call of both. The number of long stops needs a long natural run with `[GcWho]` on.
