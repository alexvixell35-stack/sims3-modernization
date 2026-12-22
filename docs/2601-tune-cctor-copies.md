# 2601. Tunables copied in a static constructor keep the code defaults (tunecctor, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `tunecctor` (tuning `kTuneCctor`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/TuneCctor.cs`, check `Fixes.TuneCctorCheck run|result`
(`TuneCctorChecks.cs`). Static finder: `tools/static/tune-cctor-copies/`.

**This switch makes EA's shipped tuning reach six places that still run on the C# defaults.** With it on, NPC party
and university protest start times, Bot Arena scout tribute payouts, distress idle frequency, the "finish the drink"
autonomy curve and the cat jungle gym activity weights follow EA's tuning.

## The mechanism

- [verified, decompiled `Sims3.Gameplay.Tuning.TuningControl`] the loader finds `[Tunable]` statics by reflection
  (`Type.FindMembers`, which runs no class constructor) and writes each one with `FieldInfo.SetValue(null, value)`
  (`TryMemberData` on a fresh load, `TuneObject` from the tuning cache). An array tunable gets a new array object.
- [verified, Mono's `FieldInfo.SetValue` icall] for a static field Mono initializes the class first
  (`mono_runtime_class_init`), so the type's `.cctor` runs, with the code defaults, before the first tuned value lands.
- [verified in game, docs/124 §B14 line 670] the same ordering made our own `kAutLive`, read in `Instantiator`'s `.cctor`,
  always the C# default.
- So every static a `.cctor` derives from a tunable (a jagged array holding the default arrays, a dictionary, a `Curve`,
  copied numbers) keeps the code values; the tuned value lands only in the k-field.
- [verified, whole-tree search of the decompiled assemblies] each derived static below is assigned only in its `.cctor`;
  no later EA code rebuilds it. EA's own tuning comment on `Glass.kAutonomyScoresXValues` says "[Doesn't Hotload!]",
  i.e. EA expected the startup value to be the tuned one.

## The six cases

Shipped values: [verified, extracted tuning, not committed; file = FNV64 of the type name].

| Derived static (read at) | Built from | Code default | Shipped tuning |
|---|---|---|---|
| `NpcParty.kPartyTimes` (`ScheduleTodaysParty`, `ScheduleUniversityWelcomeParty`) | `kPartyTimesSunday`..`Saturday` (min, max, preferred hour) | Sunday 16, 20, 18; Friday 17.5, 22, 21 | Sunday 12, 13.5, 15; Friday 17.5, 21, 22 |
| `ImprovedProtestSituation.kprotestTimes` (`ScheduleTodaysprotest`) | `kProtestTimesSunday`..`Saturday` | Sunday 16, 20, 18 | every day 14, 16, 15 |
| `BotArenaCareer.mTraitChipValues` (`CalculateScoutRobotTributeAward`) | `kScoutRobotTributeChips` + `kScoutRobotTributeChipValues` | ..., SolarPowered, ...; 10, 10, 12, 12, 15, 15, 20 | ..., FearOfHumans, ...; 65, 151, 63, -100, 15, 37, 87 |
| `IdleManager.sDistressIdleFrequency` (distress idle timers) | `kLow/kMedium/kHighPriorityDistressIdleFrequencyInMinutes` | 90, 75, 60 | 90, 60, 45 |
| `Glass.sAutonomyScore` (`CarryingGlassPosture.GetAutonomyScoreMultiplierForInteraction`) | `kAutonomyScoresXValues/YValues` | X 1, .5, .25; Y 0, .25, .8 | X 1, .75, .5, .25; Y 0, 0, .25, .75 |
| `CatJungleGym` `k*Activity` weights (activity pick) | `kActivityWeights` [LookOut, WalkAcross, SitBalcony, PlayWithToy] | 5, 5, 5, 5 | 4, 2, 4, 5 |

In play: NPC parties and protests start at the code-default hours (no weekend daytime parties), scout tribute payouts are
mostly far below the tuned ones (10 to 20 per chip where EA tuned 15 to 151) with FearOfHumans (-100) never penalised, high and medium distress idles play less often than tuned, the
glass sip curve is untuned, and cats pick jungle gym activities evenly where EA tuned fewer tube walks.

## Fix

No method swaps. Once per session, at the first `World.OnWorldLoadStarted` (every EA assembly is tuned at startup, long
before), each derived static is rebuilt from the loaded k-fields with the construction its `.cctor` uses:

- party and protest weeks: the seven day arrays joined in EA's order; a day with fewer than three values (EA reads
  [0], [1], [2]) leaves the static as EA built it;
- tribute chips: EA's loop, an entry per chip only when the two arrays have the same length (else empty, as EA's);
- distress idles: `{ low, medium, high }`;
- glass: `new Curve(kAutonomyScoresXValues, kAutonomyScoresYValues)` (EA's constructor);
- jungle gym: each static `ActivityWeightedData` gets `kActivityWeights[(int)Activity]`, the index EA's `.cctor` uses
  (set in place, so the objects keep their identity).

No EA tuning value changes. All Sims (tunables restored; not a teleport, a fake or a save change; CLAUDE.md, docs/1024).
Player orders are untouched. Cost: a few reflection reads once per session. Unbounded worlds: nothing world-sized.
The rebuild runs before the first party/protest scheduling alarm (4:00 and 6:00) and before any autonomy or idle use.

Overlap: simler90's core mod ships a replacement `Sims3GameplayObjects.dll`; its `CatJungleGym` has the same static
construction, and the rebuild works on whichever copy is loaded (same field names).

## Finding more

`dotnet run -c Release --project tools/static/tune-cctor-copies -- game-copy/assemblies <out.tsv> [<tuning-xml-dir>]`
lists every `.cctor` that copies a `[Tunable]` into another static (IL only, System.Reflection.Metadata, offline; keep
its output out of git). On the shipped assemblies it lists 47 copies; besides the six above it finds Shower dye colours
(cosmetic), CrystalPlant balloon icons (cosmetic), the casino stake singletons (Blackjack, Poker, Roulette, SlotMachine;
to check whether tuning differs from code), `AgingManager.mAgingStageLength*` (overwritten from the player's options, not a
bug), `SimRoutingComponent.WalkStyleComparer` priorities (docs/124 `kWalkStyleComparer`), the service job queues and
`MessageInABottle`. Each row needs a hand check before a fix.

## Counters

| Slot | Meaning |
|------|---------|
| 13710 | targets rebuilt |
| 13711 | of them, targets whose tuned value differs from what EA's `.cctor` built |
| 13712 | targets left as EA built them (field missing, tuned data of the wrong shape) |
| 13713 | errors |
| 14330 | would: the switch was off at run time when the pass ran; a target differed from the loaded k-fields and was left as EA built it |

The load line `tunecctor: ...` (ts3native.log) names each target and its outcome.

## Proof status

Built 2026-12-21 from code, not yet run in game. Forced repro `tunecctor-force`, queue
`tools/harness/queues/force-tunecctor-1221.json`. The agent step `tunecctor_force` runs NpcParty's own type initializer
again, so `kPartyTimes` holds EA's code values while the k-fields stay tuned, then reruns the fix's world-load pass.
Off: the old Sunday times stay, would 14330 counts. On: they become the tuned ones, fixed 13710 and changed 13711 count.
Errors 13713 stay 0.

