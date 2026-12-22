# 7000. A mermaid's need for water (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MermaidWash.cs`, checks in `MermaidWashChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes and no player order is touched. All code
claims are [verified, decompiled and EA's interaction data] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `mermaidwash` | `kMermaidWash` | on | 59000 / 59001 / 59002 |
| `mermaidseaplay` | `kMermaidSeaPlay` | on | 59003 / 59004 / 59005 |

59006-59019 are spare.

A mermaid from teen on has the motive `MermaidDermalHydration`. `OccultMermaid.CreateMotives` sets her Hygiene to its maximum and
switches it off. EA's data gives hydration for showers, baths, the sponge bath, the outdoor shower and the all-in-one bathroom, and
`GetShowerTime`, `DuringShower` and `GetBathTime` have a mermaid branch. The places below were missed.

## mermaidwash

| Place | EA | With the fix |
|---|---|---|
| `Shower.TakeShower`, `ShowerOutdoor.TakeShower` (Store): autonomous test | Refused when Hygiene >= 100, so always | Allowed when hydration is not full |
| `Bathtub.TakeBath`, `TakeBubbleBath`: autonomous test | Refused when Hygiene is at its wanted level, so always | The same |
| `Sink.SpongeBath`: length and end | Computed from Hygiene; ends on the first tick | From hydration |
| `ShowerOutdoor.TakeShower`: length and end | The same | From hydration |
| `AllInOneBathroom`: length | Ends after the minimum toilet time | Lasts until she is wet |

When EA's autonomous test refuses a dry mermaid, its other tests (broken, a cat in the tub, bubble bath present) are asked again without
the autonomous branch. That branch holds only the Hygiene gate and "no robots", and a mermaid is no robot. A test asked for a player's
order never enters the new code.

In game [inferred]: a mermaid in a house with a shower no longer dries out with free will on.

## mermaidseaplay

`Terrain.PlayInOcean`, `PlayWithInOcean` and `PlayInOceanWToodler` give water to PlantSims. A mermaid gets none, although `BuffDryingUp`
counts the same interaction as being wet. She now gets `OccultMermaid.kSwimmingInPoolHydrationAmount` per hour while she plays, EA's rate
for a mermaid in a pool or the sea. In a pair both Sims are covered.

## Siblings checked

- `ShowerPublic_Dance` (Store) has the same autonomous gate, but its data has no hydration entry, so a shower there gives her nothing. Not changed.
- `RoutineMachine` (Store) skips its wash step for her. The step fills Hygiene only. Not changed.
- `Bathtub.ScubaAdventure` and the sonic shower: Hygiene only, by EA's data. Not changed.
- `SnowWaterFight` wets PlantSims with a water balloon through a number made for PlantSims. EA has none for mermaids. Not changed.
- Other occults with a swapped motive: vampires are covered by docs/6601. No shower, bed or food test of this shape was found for the others.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `mermaidwash-force` | An NPC mermaid with hydration -70 and a working shower: EA's free-will test for Take a Shower | refused | allowed |
| `mermaidseaplay-force` | One 30-minute pass of EA's Play in Ocean loop | hydration stays at -50 | it rises |

The sponge bath, outdoor shower and all-in-one bathroom are not forced. Their counter is the same one and shows them in normal play.
