# 2028: EA chance-scale and weight-list fixes

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped tuning XML (a read-only dump of
`Game/Bin/Gameplay/GameplayData.package`). Built, not run in game.

Marks: **[verified]** = code read end to end and the shipped value read; **[inferred]** = follows from the code, not
checked in game.

Source: a scan of every `RandomChance` / `RandomChance01` / `InterpolatedChance` / weighted pick in the decompiled
code for a 0-1 value fed to a 0-100 roll (or the reverse) and for a weight list that does not match its pick list.
Each lead was checked against the value the game ships: a fix is right only for that value.

Switches (all default on), one pair per fix: `consignfeedbackscale`, `hecklefailscale`, `ufogemweights`,
`horsethoughtballoon`, each with an `...hh` switch. The base switch never acts when a household, selected or
unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path).
Code: `mods/ts3fixes/src/MathScan.cs`, rules in `MathScanCore.cs`, self-check `tools/selftest/mathscan` (38 rows), repro
`mathscan-check`, status op `MathScanCheck`. Counters 22520-22559 (end of this doc), nothing saved.

## Units [verified]

`Sims3.Gameplay.Core.RandomUtil`: `RandomChance(c)` is `GetFloat(0, 100) < c` (0-100); `RandomChance01(c)` is
`GetFloat(0, 1) < c` (0-1); `InterpolatedChance` is `MathHelpers.LinearInterpolate` (held at both ends) then
`RandomChance`; `GetInt(min, max)` includes max; `GetWeightedIndex` returns 0 for an all-zero list.

A class's tuning XML is the instance FNV-64 of its lower-case full name (checked on every class below, e.g.
`Sims3.Gameplay.ActiveCareer.ActiveCareers.PerformanceCareer` = `15B71F1242766F23`).

## 1. `consignfeedbackscale`: positive feedback on a consignment sale is 0.2% to 0.7% [verified]

- `ConsignmentRegister`, `PotionShopConsignmentRegister` and `BotShopRegister.OnDailyAlarm`: each sale rolls
  `InterpolatedChance(threshold, 1, minChance, maxChance, quality)` until one hits (at most one per owner and day). A
  hit gives the reputation bonus `kReputationBonusForPositiveFeedback` and a "PositiveFeedbackMention" line in the sales
  notification.
- Shipped: `kQualityMinimumChanceOfPositiveFeedback` 0.2 and `kQualityMaximumChanceOfPositiveFeedback` 0.6 in all three
  (`E61416151054659F`, `0BA9226BD7CB0BA0`, `0E4844A9B878866F`; code default 0.05 / 0.2), threshold 0.6.
  `TraitTuning.BornSalesmanQualityMinimum/MaximumChanceOfPositiveFeedback` 0.3 / 0.7 (`C4E3FD010A0B7DB0`), threshold 0.5.
  The tunable comments say "chance"; the sale chance in the same loop is 0-1 for `RandomChance01`.
- Seen in play: a perfect item gives positive feedback 0.6% of the time (0.7% for a Born Salesman). With the fix:
  20% at the threshold quality to 60% at perfect (30% to 70% for Born Salesman).
- Fix: a hook around each `OnDailyAlarm` sets the register's two values and Born Salesman's two to percent (x100) and
  puts them back after EA's method (also on an exception). One alarm at a time: the Born Salesman pair is shared. A value
  above 1 is taken as a percent already and left alone.
- Scope: EA rolls only for Sims of the active household, so the base switch alone changes nothing; both switches on
  (the default) apply it.

## 2. `hecklefailscale`: a heckled performer's fail chance rises 0.1 points instead of 10 [verified]

- `PerformanceCareer.ChanceOfHeckleFail` is `kChangeOfHeckleFail` (shipped 0.1 in `15B71F1242766F23`, "Chance that being
  Heckled leads to failure on next interaction") while `FeelingHeckled`, else 0.
- Read as 0-1 (+10 points): `FrontStageKit` x3 and `GiantRingOfFire` (`RandomChance01(fail + heckle)`), `BalancingBall`
  (`(int)(heckle * 100)` into a 0-100 sum).
- Read as 0-100 (+0.1 points), the five sites fixed here:
  - `SingerCareer.SingAGram.Run`: fail `RandomChance(kChanceToFail * elvish + heckle)` and epic fail
    `RandomChance(kChanceToEpicFail + heckle)` (shipped 25 and 35, "0-100", `1BF7551DE981EDC3`).
  - `BoxOfDanger.DoTrick.Run`: fail (per-level arrays, "0-100" boosts) and epic fail `kChanceToEpicFail + heckle`
    (shipped 3, `CFC995FA7466B025`).
  - `BoxOfMystery.PerformTrick` (`PerformBoxOfMysteryTrick`): fail (per-level arrays, shipped 50 ... 10).
- Effect: heckled Sing-a-Gram fail 25.1% becomes 35%; heckled Box of Danger epic fail on the performer's own box
  3.1% becomes 13%.
- **Box of Danger's epic fail kills the performer** (`DoTrick.Run`: `SetDeathStyle(WateryGrave / HumanStatue)`, on stage
  after the show). The fix gives a heckled magician EA's +10 points there too, so death on a failed trick goes from
  3.1% to 13% (Hydrophobic adds `kHydrophobicDeathChanceBoost` on top either way). That is what the other three heckle
  sites do, but it is the most visible change of this doc; `hecklefailscalehh` off keeps household magicians at EA's
  number.
- Fix: a hook on the getter. It returns the value x100 when the career's Sim is running `SingerCareer.SingAGram`,
  `BoxOfDanger.DoTrick` or `BoxOfMystery.PerformTrick` (the only interactions with a 0-100 read; no 0-1 site runs in
  them). The getter is not an inlined shape (docs/293).
- Scope: the performer.

## 3. `ufogemweights`: the UFO space gem reward uses the metal weights [verified]

- `CarUFO.TravelTo.GiveReward`, case `Gem`: `GetWeightedIndex(kTravelToSpaceMetalRewardWeights)` indexes
  `kTravelToSpaceGemRewardGuids`. `kTravelToSpaceGemRewardWeights` has no reader.
- Shipped (`756697E1AF3932E7`): gems Aqua, Smoky, Emerald, Ruby, Yellow, Tanzanite, Diamond, Rainbow, Crazy, Pink with
  weights 5, 5, 7, 7, 10, 20, 20, 5, 20, 1; metal weights 4, 15, 35, 45, 1.
- Seen in play: a gem from space is Ruby 45%, Emerald 35%, Smoky 15%, Aqua 4%, Yellow 1%; Tanzanite, Diamond, Rainbow,
  Crazy and Pink never come. With the fix: the gem weights (Diamond, Tanzanite and Crazy 20% each, ...).
- Fix: before EA's method a gem is drawn with the gem weights and the gem list EA indexes holds that gem in every slot;
  the list is put back after it. The reward type, metal and rock picks are EA's. One extra random draw per reward.
  Skipped when the gem weights do not fit the list (length, negative, NaN, zero sum).
- Scope: the traveller.

## 4. `horsethoughtballoon`: the horse's "about to eat" balloon always shows [verified]

- `Sim.FeedHarvestable.StartFeedHarvestable` (Feed social and `BoxStall`): `RandomChance01(kThoughtBalloonChance)`.
  Shipped 75 (`A172E89E3D39F43B`, "The chance of the horse displaying a thought balloon"; code default 50): always true.
- Fix: around EA's method the value is the fraction 0.75. A value of 1 or less is left alone. Display only.
- Scope: the feeder or the horse.

## 5. Dropped after the XML check

- **Showtime performance meter** (`kNaturalPerformancePercentModifier`): ships 0.15, right for its use.
- **Rare trick success** (`kRareSuccessChance`, `RandomChance`): one `protected static` in `PerformanceCareer`;
  `PerformanceArtistCareer.RandomRareSuccess` reads the same field. Ships 5 ("Range 0 - 100 percent"): 5% as meant.
  `PerformanceArtistCareer`'s own XML (`4780D4A2BD1B38CE`) has no such entry and needs none.
- **Failed-dive watcher reaction** (`DivingBoard.FailedDiveReaction`, `RandomChance(kNegativeReactionChance)`): code
  default 0.6, ships 50 (`F4B516136ECAFBAE`): 50% as meant.

## 6. Documented, not built

- **`{DnPSubjectFullName}`** (`ActiveDreamNode.GetLocalizedSubjectName(getFullName: true)`): the test
  `type != Sim || type != Pet || type != SimOrPet` is always true, so the token is always empty (`{DnPSubject}`, the
  first name, works). Meant: `&&`. Not built: no cheap string-table dump was at hand to show a shipped wish text uses
  the full-name token. If one does, a hook that returns the full name for Sim / Pet / SimOrPet subjects is small.
- Dead tunables (no reader in `sys` or `obj`), each read for a few minutes:
  - `SnubManager.kChanceOfSnubApologySuccess` (50): the Apologize social has only an accept outcome and
    `OnSnubApologize` always ends the snub. A 50% failure would play the accept animation and keep the snub: a design
    change, not a wiring fix.
  - `RomanceVisibilityState.kLtrLikingMultiplerForEternallyFaithfulReputation` (1.4) and
    `kTraitsThatLikeEternallyFaithFulSims`: the two comments disagree (liking multiplier vs. accusing chance) and no
    site says which liking change it would scale. Intent unclear.
  - `PetManager.kPuppyKittenChanceToStumbleWhileWalking` (0.4, "0 - 100"): only the running stumble exists
    (`SimWalkStyleRules`, `PetRun` and `kPuppyKittenChanceToStumbleWhileRunning`); the walking one would add a behaviour
    EA never shipped, with an animation nobody has seen in game.
  - `StreetArtSkill.kChanceToProduceMasterPiece` (per level): superseded. `GetMuralData` picks quality from the
    street-art data weights per level and a "Master" quality is the masterpiece.
  - `MagicGnomeSpring.kChanceForGnomeFromEgghunt` (0.1): superseded by `EasterEgg.kChanceForSpringGnome` (0-100), which
    the egg pickup reads.

## 7. Checks

- `node tools/selftest/mathscan/run.ts`: 38 rows (household gate, the percent / fraction rules, the gem-list test, and
  EA's rolls with the shipped values as mutants).
- Repro `mathscan-check`: base switches off, `MathScanCheck status`, all on, `status`. Expected: `hooks=6/6 errors=0
  not-found=none consign=0.2/0.6,0.2/0.6,0.2/0.6 bornsalesman=0.3/0.7 heckle=0.1 ufo-gems=10/10 balloon=75`.
- `MathScanCheck status`: per fix, how often it acted this session, then the tuning values the game loaded.

## 8. Still inferred

- The in-game effect of all four fixes: nothing was run in game.
- That each hook goes in (`hooks=6/6`): the targets resolve at build time (refs-resolve-check), the swap runs in game.
- §2 assumes the performer's running interaction is the trick when the getter is read (EA runs the reads in the
  interaction's own `Run` and in an animation event of `PerformTrick`).
- §1 and §4 change a static for the length of EA's method; neither method sleeps [read, not traced through every
  event listener]. A guard skips the fix if a second call starts inside the first.
- Other packages (EP, store) could ship their own tuning for these classes; only the base `GameplayData.package` was
  read. The status line prints what the game loaded.

## Counters and forced repros

Counters (block 22520-22559): 22520 errors for all four; per fix `fixed` / `would` (the case seen with the switch off or
the Sim out of scope, EA's value kept): consignfeedbackscale 22521 / 22522, hecklefailscale 22523 / 22524, ufogemweights
22525 / 22526, horsethoughtballoon 22527 / 22528. `MathScanCheck "result <switch>"` writes
`<switch> result (switch on|off): would .., fixed .., errors ..` to ts3native.log. Forced repros `<switch>-force` (agent
steps `<switch>_force`, ForceMathScanHandlers.cs) call EA's own methods: the daily consignment alarm with the
consignments swapped out, the heckle getter during a SingAGram, the UFO gem reward 40 times, the feed balloon roll 40
times. One job each in `tools/harness/queues/force-pr1103-1221.json`: off must say BROKEN with `would` up, on FIXED with
`fixed` up and errors 0. Built from code, not yet run in game.
