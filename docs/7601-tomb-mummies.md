# 7601. Mummies, sarcophagi and the mummy's curse (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MummyFixes.cs`, checks in `MummyFixesChecks.cs`. Each swap goes in,
with an original stub, only when its switch is on at load. No tuning value changes. All Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `sarcwoohoobaby` | `kSarcWooHooBaby` | on (EA bug fix) | 65020 / 65021 / 65022 |
| `cursedvisibletrait` | `kCursedVisibleTrait` | on (EA bug fix) | 65023 / 65024 / 65025 |
| `pleadsound` | `kPleadSound` | on (EA bug fix) | 65026 / 65027 / 65028 |
| `cursestagetime` | `kCurseStageTime` | on (EA bug fix) | 65029 / 65030 / 65031 |
| `mummylosesaway` | `kMummyLosesAway` | on (EA bug fix) | 65032 / 65033 / 65034 |

65035-65039 are spare. All code claims below are [verified, decompiled].

## Causes and fixes

- **`sarcwoohoobaby`**: `Sarcophagus.WooHoo.Run` returns true on every path after the route, also when the partner was called off or never came.
  `TryForBaby.Run` then rolls EA's 20% chance: a pregnancy without WooHoo. Fix: the run counts only when EA's `RunPostWoohoo` was reached, as
  `boxofmysterywoohoo` (docs/587) does for the same code in the Box of Mystery.
- **`cursedvisibletrait`**: a Sim who cannot become a mummy (fairy, witch, werewolf) loses a random trait in the cursed sarcophagus, then becomes
  Evil. EA picks from all traits. The pick can be the hidden trait of the occult or a lifetime reward. Fix: EA's own `GetRandomVisibleElement`.
  `mummycursetrait` (docs/587) does the same for the end of the curse.
- **`pleadsound`**: the meditation loop starts on the Sim, and `Plead.Cleanup` stops it on the Sphinx. After a cancel or a reset it plays on. Every
  `StartObjectSound` in the tree was compared with its stop call: this is the only mismatch.
- **`cursestagetime`**: a plead adds four hours to the curse, but the alarm for the next screen effect stays where it was. After several pleads the
  last effect shows with days left. Fix: an alarm that comes more than ten minutes too early is set again for the time that is left. EA computes it
  that way after a trip. A curse that is already in a save corrects itself at its next alarm.
- **`mummylosesaway`**: after a fight EA looks for the mummy's sarcophagus in the mummy's room only. When the mummy has won, EA tests the result for
  null. When it has lost, EA does not: script error, and the mummy goes on wandering. Fix: the search covers the lot, as `Sim.DoInteraction` does for an
  idle tomb mummy. Mummies seldom leave their room, so this is rare.

## Read and not built

| Item | Reason |
|---|---|
| Other callers of `Pregnancy.ShouldImpregnate` (20) | Leaf pile, all-in-one bathroom, trailer, time machine and photo booth roll after `RunPostWoohoo`. Clean. |
| Waking, looking inside, hiding, sleeping, the blessed sarcophagus | Clean. |
| A mummy that has won outside its room | EA returns, and `DoInteraction` sends it on its way. Clean. |

## Works with

- `boxofmysterywoohoo` (docs/587) also swaps `SocialCallback.RunPostWoohoo`, and docs/2025 also swaps `SarcophagusOfTheKingsCursed.PostSleepBehavior`
  (a failed "add Evil"). Both chain: the later hook gets the earlier one's body.
- `buffpauseleak` (docs/2135) also swaps `Plead.Cleanup`, for the frozen timer of the curse. Its branch and this one chain.
- `sarcmummynpc` (docs/607) removes the descriptions of tomb mummies. No method is shared.

## Proof status

Forced repros `<switch>-force`, queues `force-<switch>-1222`, agent steps `<switch>_force` (World Adventures needed, Supernatural for `cursedvisibletrait`).

Repro built, not yet run in game.
