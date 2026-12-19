# 2184: trait multipliers on liking changes (ltrtraitmult / ltrtraitmulthh)

Status: built 2026-12-19 from code (decompiled + ilspycmd), default off, not run in game. Branch `fix/ltrtraitmult`.

## Bug [verified, decompiled + ilspycmd]

`LongTermRelationship.UpdateLiking(float change)` multiplies every liking change (socials, `UpdateLikingFromSTC`, group
talk, `Relationship.DecayAll`'s nightly decay, object interactions) by trait multipliers before it clamps and recomputes
the relationship state. Relationship Sim A / Sim B are whichever Sim came first in `Relationship.Get(x, y, createIfNone)`,
so a test made on one side only hits about half the pairs.

| Multiplier | EA's tuning text | What the code does |
|---|---|---|
| `TraitTuning.kOfficeHeroRelationshipMultiplier` (2) / `...Loss` (0.5) | "for Office Hero sims ... whenever relationship is changed with a coworker" | only when Sim A is the Office Hero and B is on A's coworker list |
| `TraitTuning.kBotFanRelationshipMultiplier` (1.5, code default) | "relationship gain for bot fan sims ... with a robot" | only when A is the Bot Fan and B the Plumbot, and on losses too |
| `TraitTuning.kNurturingTraitLtrGainMultiplier` (1.25) | "Percent increase of LTR value increase" | on losses too |
| `Daycare.kSuperNannyLikingMultipler` (1.2) | "Gains LTR faster with all nonAdult Age Groups" | on losses too |

Shy, Diva, Loyal Pet and the pet-trait multipliers in the same method test both Sims; Office Hero has its own loss
multiplier, so EA tells gains from losses where it means to. Values are the shipped `GameplayData.package` tuning
(read-only check); none is changed.

Player-visible: an Office Hero's coworker relationships grow at the normal rate for about half the coworkers; a Nurturing
or Super Nanny parent's relationship with their children falls 1.2-1.5x faster in the nightly decay and on mean socials;
a Bot Fan's Plumbot friendships fall 1.5x faster, and a Bot Fan who is Sim B gets no bonus at all.

## Fix

`LtrTraitMult.cs` swaps `LongTermRelationship.UpdateLiking(float)` (only when `kLtrTraitMult` or `kLtrTraitMultHh` is
True at load, from `ApplyTuned`). The hook repeats EA's trait tests for both sides, and `LtrTraitMultCore.Factor` gives the
ratio of the product EA's tuning describes to the product EA will apply. The hook scales the change by it and calls EA's
body: every EA multiplier is a plain product, so EA's sign test, clamps, events and state changes run as before. Relationships
with an active-household Sim need `ltrtraitmulthh` (liking is saved), all others `ltrtraitmult`. Any error, a missing Sim
or a non-positive tuning: EA's change.

Counters: [11500] liking changes corrected, [11501] of them with an active-household Sim, [11502] errors (EA's change
kept); block 11500-11549 (`fixes-11500`), `kCounterSlots` 11550.

Check: `node tools/selftest/ltrtraitmult/run.ts` (rule, wiring, 8 mutants).

## Overlap

- simler90's core mod ships its own `Sims3GameplaySystems.dll`; whatever its `UpdateLiking` is, this hook swaps that
  body. Not checked against it; with both installed, test that the trait bonuses are not applied twice.
- No overlap with romancestate, affairaccuse, relglowstale, moveinrejectonce, ltrhistorybits or romancecooldown (other
  methods).

## Leads not built (docs only)

- `LongTermRelationship.ShouldChangeStateToBFF`: `kPetFriendlyLoyalDeltaLtr` ("if sim is friendly or loyal pet") is
  applied for Friendly pets only; Loyal pets keep the 50 threshold.
- `Relationship.CalculateAttractionScore`: the matching-occult test lists `IsMummy && IsMummy` twice; the second was
  probably another occult, which one is not knowable from the code.
- `ShortTermContext.Update`: the Wished-for-Beauty and Irresistible amorous multipliers scale negative amorous changes
  too, while the Don Juan one is gated on `amount > 0`.
