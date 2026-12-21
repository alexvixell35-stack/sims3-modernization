# 2025: SimBot, water and forced-trait fixes

2026-12-13. Static audit of EA's life-form, water and trait-forcing code, then four fixes. Built, self-checked
offline, **not run in game**.

Marks: **[verified]** = the code path was read end to end in the decompiled game. **[inferred]** = needs a game check or
data that was not read. **[measured]** = a number from a run; this doc has none.

EA paths are in the decompiled `Sims3GameplaySystems` (`sys/`) and `Sims3GameplayObjects` (`obj/`). The `sys/` text
is simler90's core, the one the test game runs. Two methods were compared with ILSpy against the other DLL
(`SarcophagusOfTheKingsCursed.PostSleepBehavior` in EA's objects DLL, `BuffTraumatizedByTrash.OnAddition` in
simler90's core): identical. The other patched methods were not compared one by one [inferred]; every hook calls EA's
method and only adds a step before or after it, except the trash buff case below.

Source: `mods/ts3fixes/src/SimbotWater.cs`, rules in `SimbotWaterCore.cs`, self-check `tools/selftest/simbotwater`
(40 rows).

## Switches

Every fix changes what a Sim does or is, so each has two switches (household rule). All eight are on: each is an EA bug.

| Switch | Default | Acts on |
|---|---|---|
| `forcedtraitroom` | on | Sims that are not household, selected or of unknown scope |
| `forcedtraitroomhh` | on | household and selected Sims too (with `forcedtraitroom`) |
| `simbotwatergate` | on | as above |
| `simbotwatergatehh` | on | as above |
| `hydrophobicwaterplay` | on | as above |
| `hydrophobicwaterplayhh` | on | as above |
| `mermaidhydrophobic` | on | as above |
| `mermaidhydrophobichh` | on | as above |

Counters 21960-21980 (block 21960-21999): per switch would / fixed NPC / fixed household / errors, and the
forced-trait counts. `SimbotWaterCheck status` prints the numbers (repro `simbotwater-check`).

## 1. `forcedtraitroom`: a forced trait lands, by one fixed rule

Root [verified]: `TraitManager.AddElement(guid, hidden, doFail)` (`TraitManager.cs:892-930`) answers false, with no
message, in four cases:

- the hidden flag does not match the trait (`hidden ^ (CasGroup == None)`);
- the trait conflicts with one the Sim has (shared set number);
- the Sim has the trait;
- a human Sim's visible traits are at the cap, and the trait has ages and is not a reward.

EA's sites that force one trait ignore the answer. Several make room with `TraitManager.GetRandomElement()`
(`:741-759`), which picks from all traits: visible, hidden and reward. A hidden trait picked that way is lost and the
forced trait still does not fit; a reward trait refunds its price in `RemoveElement`.

The rule (`SimbotWaterCore.Room`, pure, self-checked):

1. The Sim has the trait: nothing.
2. Every conflicting trait is removed. A conflicting hidden or reward trait is kept: the trait cannot land.
3. If EA's cap test applies and the Sim is still at the cap, ONE more visible trait is removed: first a trait the
   site names, else the lowest guid. Never a hidden trait, a reward trait or a trait the site keeps.
4. The trait is added with the hidden flag its CAS group needs.

Fixed order: `TraitManager` keeps its traits in a `Dictionary`, whose order after a removal is not the order of
adding, so "the newest trait" is not known [verified]. The guid order is the same for every Sim and save. No random
number is used. If the trait cannot land (no plan, or EA's add still refuses), nothing is removed, or what was
removed is put back.

The traits move with `TraitManager.RemoveElement` / `AddElement`, EA's own calls at every one of these sites. That
keeps EA's known side effect: a trait changed this way does not move its trait effects (docs/2021 fix 5 is the same
class).

### Where the rule runs

| Site | Trait | EA's defect [verified] | How |
|---|---|---|---|
| `OccultFrankenstein.OnAddition` `:621-651` | Brave, Hydrophobic | Coward and Loser both conflict with Brave, EA removes one. Loves To Swim (EP10, set 2000) conflicts with Hydrophobic, EA removes a random trait. The random pick can be a reward trait (`IsHidden` is false for it). | before EA's method; EA's "has the trait" test then skips its block |
| `Urnstone.FinalizeSimDeath` `:3463-3497` | Evil (mummy-curse death); NoisyPet, AggressivePet (bad pet death) | With no Good, EA removes a random trait of any kind, also below the cap. | before EA's method |
| `BuffTraumatizedByTrash.OnAddition` `:55-79` | Neat, until the buff ends | At the cap EA removes a random trait of any kind; a hidden one cannot come back (the re-add asks for a visible trait). Slob blocks Neat. | in place of EA's method when a trait must go: one visible trait (Slob first) is stored in `TraitRemoved`, EA's `OnRemoval` swaps back. No plan: the Sim keeps its traits. |
| `MaidSituation.HangAroundBeforeLeaving.Init` `:239-242` | Inappropriate | `Service.SetRandomTraits` fills the maid to the cap, so the add always fails. | before EA's method; Neat and Brave are kept |
| `SarcophagusOfTheKingsCursed.PostSleepBehavior` | Evil | As `FinalizeSimDeath`. The code is in the middle of the method, after a mummy roll. | after EA's method: when EA's Evil branch ran (`EvilBranchRan`), the traits go back to a snapshot taken before, then the rule runs |
| `GhostHunterJob.CreateAngryGhost` `:296-303` | Hydrophobic (drowned), AntiTV (electrocuted) | `AddHiddenElement` of a visible trait: always false. Pyromaniac (burned) is a hidden trait and works. | after EA's method, as a visible trait; the ghost is at the cap, so one of its angry traits goes |
| `UnicornCreator.AddCharacteristics` `:33-34` | BravePet | 0-2 random traits are added first; NervousPet among them refuses BravePet. | after EA's method |

### Every site, classified

Source list: 117 `AddElement` / `AddHiddenElement(TraitNames.X)` calls whose answer is ignored, plus the two pet
lines of `Urnstone.cs`. Trait data: `Traits` XML (Category, SetNumbers).

| Class | Sites | Notes |
|---|---|---|
| Patched by the rule | 10 lines (+2 pet lines), 7 methods | table above |
| Fixed elsewhere | 1 | `BuffMummysCurse.cs:205`: switch `mummycursetrait` |
| Can fail, not patched | 5 | below |
| Debug interactions | 3 | `Sim.cs:42734` (DEBUGGardening), `DEBUGAddTraitToSim.cs:34`, `Sink.cs:908` |
| Cannot fail: visible trait on cleared or matching traits | 27 | below |
| Cannot fail: hidden trait, hidden add, no conflict partner | 71 | fails only when the Sim has it [inferred per line: the Category was read for each trait, the calls were not read one by one] |

Can fail, not patched:

- `OccultMermaid.cs:1200` (Evil for an NPC mermaid) [verified]: EA has its own room code, and it adds Evil only when
  it removed a trait: an NPC with a free slot never gets Evil. The chance roll is inside the method, so a hook cannot
  tell a lost roll from a failed add.
- `OccultMermaid.cs:1176` (MermaidHiddenTrait) [verified code, XML read]: the trait has set 1101, and so has Bot Fan
  (`102, 1101`). A Bot Fan Sim that becomes a mermaid gets no mermaid trait. The rule would remove a visible trait for
  a hidden marker; the set number looks like a data slip. Left for a decision.
- `TraitChip.cs:279, 282` (RoboNannyChip, SentienceChip) [inferred]: both rows have Category None in the XML read,
  and the call is the visible `AddElement`, which would always fail. That would break both chips for every bot, so
  the XML read may not be what the game loads. Needs `TraitManager.HasElement` on a chipped bot in game.
- `AcademicCourse.cs:463` (RecentlyGotUniversityOpportunity): no row in the XML read; docs/2021 "Not built".

Cannot fail, visible (27 lines) [verified]:

- Service NPCs: `Service.cs:617` clears the traits before `SetTraits` (`Babysitter:379`, `Butler:217-219`,
  `Maid:312-313`, `Repairman:145`, `ResortMaintenance:238-240`, `ScienceGeek:85`); the forced traits share no set.
  `InsectSwarmsSituation:45` adds Neat to that worker, which has it [inferred: the worker is the ScienceGeek NPC].
- After `RemoveAllElements`: `OccultFrankenstein:381-384`, `Proprietor:640-641`, `BonehildaCoffin:64-68`.
- The only conflict partner is removed on the line before: `Sarcophagus:1654`, `SarcophagusOfTheKingsCursed:121`.
- No set, no cap: `GeneticsPet:1815` (pet), `AgeFreezePotion:25` (reward trait).

`Autonomy.cs:3153` (`SetRandomTraitToDisplay`) picks a trait to show; it removes nothing.

## 2. `simbotwatergate`: SimBots are refused by life form

[verified] Seven autonomous tests refuse a Sim only by the Hydrophobic trait: `GetInPool.cs:59`,
`DivingBoard.cs:68`, `WaterSlide.cs:37`, `PoolLadder.cs:22`, `HotTubBase.cs:912`, `Sink.cs:220` (wash hands),
`SlippySlide.cs:39,218`. A SimBot loses the trait with no SimBot test in `BrainEnhancingMachine.cs:192`,
`RewardsManager.cs:3399,3410` and the randomizer `TraitManager.cs:1920-1947`. It then enters water on its own, gets
ShortOut (`SwimmingInPool.cs:261`, `HotTubBase.cs:180`), wakes and repeats. `SwimHere.cs:100`,
`PoolLounger.cs:43` and the bath and shower tests already test the life form.

Three later tests have no gate at all, though their Run code pushes ShortOut: `Sprinkler.cs:86-97`
(`PlayWithSprinkler`), `Sim.cs:17568-17579` (`AutonomousSplashInPuddle`), `SnowWaterFight.cs:171,532` (water
balloon fight: `PlayWith` and `JoinSnowWaterFight`).

Fix: a hook after each `Definition.Test` (12 hooks). When EA passes an autonomous test for a Sim whose
`SimDescription.IsFrankenstein` is true, the answer is false. A player's order is never refused. `SnowWaterFight`
is also the snowball and dew fight; only the water balloon type is gated.

## 3. `hydrophobicwaterplay`: the three later tests also know the trait

[verified C#; the ITUN trait rows were not read: an `ExcludingTraits` row there would make this a no-op]
The same three tests have no Hydrophobic test; the sibling `SlippySlide.cs:39,218` has one. Fix: the hooks of fix 2
also refuse an autonomous Hydrophobic Sim there.

Not built: the Hydrophobic moodlet inside the sprinkler and puddle Run loops (`SlippySlide.cs:369` has it). That is
a change inside a yielding Run method.

## 4. `mermaidhydrophobic`: a new mermaid loses Hydrophobic

[verified, XML read] Hydrophobic's `OccultsTypesValidForTrait` lists every occult but Mermaid.
`MermadicKelp.cs:109-125` and `OccultMermaid.OnAddition` (`:1166-1205`) do not test the trait, so a Hydrophobic Sim
becomes a mermaid that gets the Hydrophobic moodlet while swimming (`SwimmingInPool.cs:245`) and never enters a pool
on her own (`GetInPool.cs:59`).

Fix: after EA's `OnAddition`, when it is not a restore and the Sim had no mermaid trait before, Hydrophobic is
removed with `SimDescription.RemoveTrait`, the call EA's method uses for its Evil conflict. The slot stays free; no
trait is added. A Sim that is already a Hydrophobic mermaid in a save is not changed.

## Check

`SimbotWaterCheck status` (repro `simbotwater-check`, an arm check):

`simbotwater: status forced-landed=N forced-removed=N forced-blocked=N forced-failed=N cursed-undone=N gate-simbot=N
gate-hydrophobic=N mermaid-dropped=N errors=0 hooks=20/20 switches=11111111`

- `forced-landed` / `forced-removed`: forced traits the rule added, and traits removed for them.
- `forced-blocked`: no plan, nothing changed. `forced-failed`: EA's add still refused, the traits were put back.
- `cursed-undone`: traits put back after EA's cursed-sleep removal.
- `gate-simbot` / `gate-hydrophobic`: autonomous tests refused (one Sim tests many times).
- `mermaid-dropped`: new mermaids that lost Hydrophobic.

Forced repros `forcedtraitroom-force`, `simbotwatergate-force`, `hydrophobicwaterplay-force`, `mermaidhydrophobic-force`,
queue `tools/harness/queues/force-pr1089-1221.json`. Each runs EA's own path for an NPC with the switch off, then on:
Traumatized by Trash on a Slob, Sink.WashHands for a Sim marked SimBot, PlayWithSprinkler for a Hydrophobic Sim, and
AddOccultType(Mermaid) for a Hydrophobic Sim. Off must count `would` (21960 / 21964 / 21968 / 21972), on `fixed`
(21961 / 21965 / 21969 / 21973), errors 0. `SimbotWaterCheck result-<switch>` logs that line. Built from code, not yet
run in game.

## Still inferred

- Nothing was run in game. No SimBot, angry ghost, mermaid or cursed sleep was made.
- That the 12 `Definition` types and the 8 forcing methods are found and swapped at load (`hooks=20/20`).
- That EA's objects DLL and simler90's core match the decompile for the 18 methods not compared.
- That no hidden or reward trait shares a set with Brave, Hydrophobic, Evil, Neat, Inappropriate, AntiTV or
  BravePet (XML read: none does).
- ITUN rows for fix 3.

## Not built

- Audit items 6, 7 and 10-15 (puddle route retry, rain running, beach moodlet and the flavor notes).
- Item 9 (PlantSim water rate in the All-in-One Bathroom and the sprinkler): both are lines inside yielding Run
  loops, not a small hook.
- A repair pass for SimBots that already lack Hydrophobic: fix 2 makes the trait unnecessary for autonomy.
