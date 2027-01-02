# 2184: trait multipliers on liking changes (ltrtraitmult / ltrtraitmulthh)

Status: built 2026-12-19 from code (decompiled + ilspycmd), default on. Office Hero proven in game 1 Jan 2027 (runs solo-1234s and
pairs-0101a); the Bot Fan part is from code only. Branch `fix/ltrtraitmult`.

## Bug [verified, decompiled + ilspycmd]

`LongTermRelationship.UpdateLiking(float change)` multiplies every liking change (socials, `UpdateLikingFromSTC`, group
talk, `Relationship.DecayAll`'s nightly decay, object interactions) by trait multipliers before it clamps and recomputes
the relationship state. Relationship Sim A / Sim B are whichever Sim came first in `Relationship.Get(x, y, createIfNone)`,
so a test made on one side only hits about half the pairs.

| Multiplier | EA's tuning text | What the code does |
|---|---|---|
| `TraitTuning.kOfficeHeroRelationshipMultiplier` (2) / `...Loss` (0.5) | "for Office Hero sims ... whenever relationship is changed with a coworker" | only when Sim A is the Office Hero and B is on A's coworker list |
| `TraitTuning.kBotFanRelationshipMultiplier` (1.5, code default) | "relationship gain for bot fan sims ... with a robot" | only when A is the Bot Fan and B the Plumbot, and on losses too |

Shy, Diva, Loyal Pet and the pet-trait multipliers in the same method test both Sims; Office Hero has its own loss
multiplier, so EA tells gains from losses where it means to. Values are the shipped `GameplayData.package` tuning
(read-only check); none is changed.

Player-visible: an Office Hero's coworker relationships grow at the normal rate for about half the coworkers; a Bot Fan's Plumbot friendships fall 1.5x faster, and a Bot Fan who is Sim B gets no bonus at all.

## Nurturing and Super Nanny are not corrected here

They are applied to losses too, and `ltrgainloss` (docs/2026, `SocialRel.cs`, on by default) corrects that in a hook on the same
method. The first version of this fix did it as well. With both fixes on, a loss was then divided twice: 0.80 of the change EA
means instead of 1.00, at the nightly fade too. Now each trait belongs to one fix, so the result is right in any order of the
hooks and with either switch off. The self-check fails when one of the two traits comes back into this file.

## The Office Hero and `officeheroboth`

`officeheroboth` (docs/2056) gives the Office Hero who is Sim B his multiplier too, in a hook on the same method. With both fixes
on, such a hero got it twice: x4 on gains and x0.25 on losses. Now this fix leaves the Office Hero to the other one where that is
in the build and on for the pair (`officeherobothhh` for a pair with a player's Sim), and corrects him itself everywhere else. So it is EA's 2 and 0.5 in
any order of the hooks and with any of the four switches. The Bot Fan part is not touched by this. Where the other fix does the work, 11500 does not count.
Proven in game 1 Jan 2027: run pairs-0101a with both fixes in the build, run solo-1234s with this fix alone. That the order of the
hooks does not matter is from code (plain products, switches read at each call); a run shows one order only.

## Fix

`LtrTraitMult.cs` swaps `LongTermRelationship.UpdateLiking(float)` (only when `kLtrTraitMult` or `kLtrTraitMultHh` is
True at load, from `ApplyTuned`). The hook repeats EA's trait tests for both sides, and `LtrTraitMultCore.Factor` gives the
ratio of the product EA's tuning describes to the product EA will apply. The hook scales the change by it and calls EA's
body: every EA multiplier is a plain product, so EA's sign test, clamps, events and state changes run as before. Relationships
with an active-household Sim need `ltrtraitmulthh` (liking is saved), all others `ltrtraitmult`. Any error, a missing Sim
or a non-positive tuning: EA's change.

Counters: [11500] liking changes corrected, [11501] of them with an active-household Sim, [11502] errors (EA's change
kept); block 11500-11549 (`fixes-11500`), `kCounterSlots` 11550.

Check: `node tools/selftest/ltrtraitmult/run.ts` (rule, wiring, 6 mutants). Forced repro: `ltrtraitmult-forced`, an Office Hero who is Sim B gains liking with a
coworker, once without and once with the trait. Its step `both` measures the same pair, an NPC pair and a pair with a played Sim,
with every useful setting of these two switches and the other fix's two, gains and losses, and the hero as Sim A.

- On this branch alone `officeheroboth` is missing, so step `both` only proves this fix by itself and that the other fix's switch
  names change nothing. The double bonus can only be tested in a build with both fixes: there its line must say
  `officeheroboth in this build yes`. Done in run pairs-0101a (1 Jan 2027): yes, 60 values measured, none wrong, none given twice.
- The Bot Fan part is not measured by this check: it gives only the trait Office Hero and takes no Plumbots.
- In a build with both fixes the code of `officeheroboth` needs no change, but its repro `officeheroboth-force` must be run with
  `ltrtraitmult` and `ltrtraitmulthh` off. With them on, this fix corrects the hero in the off arm, which then cannot say BROKEN.

## Overlap

- simler90's core mod leaves `UpdateLiking` as it is (not in docs/data/mod-method-diff.csv), so the result is the same with it.
- `ltrgainloss` (docs/2026) hooks the same method for Nurturing, Super Nanny and the Store room set. No trait is in both.
- No overlap with romancestate, affairaccuse, relglowstale, moveinrejectonce, ltrhistorybits or romancecooldown (other
  methods).
- `officeheroboth` (docs/2056): the Office Hero as Sim B is in both fixes; see above who does it.

## Leads not built (docs only)

- `LongTermRelationship.ShouldChangeStateToBFF`: `kPetFriendlyLoyalDeltaLtr` ("if sim is friendly or loyal pet") is
  applied for Friendly pets only; Loyal pets keep the 50 threshold.
- `Relationship.CalculateAttractionScore`: the matching-occult test lists `IsMummy && IsMummy` twice; the second was
  probably another occult, which one is not knowable from the code.
- `ShortTermContext.Update`: the Wished-for-Beauty and Irresistible amorous multipliers scale negative amorous changes
  too, while the Don Juan one is gated on `amount > 0`.
