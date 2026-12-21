# 2026: seven EA social and relationship defects

2026-12-14. Static: decompiled game code (the same in simler90's core). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (all default on except `dislikeschildrenvisit`, section 7), one pair per fix: `ltrgainloss`, `kissmakeupliking`, `petbffactor`, `stcdecayoffender`,
`contextswitchfun`, `petbonushuman`, `dislikeschildrenvisit`, each with an `...hh` switch. The base switch never acts
when a household, selected or unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and
the fix keeps EA's own path). Code: `mods/ts3fixes/src/SocialRel.cs`, rules in `SocialRelCore.cs`, self-check
`tools/selftest/socialrel` (61 rows), repro `socialrel-check`, status op `SocialRelCheck`. No counters, nothing saved.

Tunable values below are the C# defaults; a shipped tuning XML may differ **[inferred wherever a number matters]**.

## 1. `ltrgainloss`: gain multipliers scale losses and the midnight decay [verified]

- `LongTermRelationship.UpdateLiking(float change)` takes `flag = change > 0`. Office Hero, Shy and Diva pick a gain
  or a loss multiplier by `flag`. Three later factors have no sign test:
  - `TraitTuning.kNurturingTraitLtrGainMultiplier` (1.5) when either Sim is Nurturing and the other is a teen or
    younger (`CheckForTraitSpecificMultiplers`, both directions);
  - `Daycare.kSuperNannyLikingMultipler` (1.1), same test with Super Nanny;
  - `SetObjectHelper.TryGetLTRBonusForSets` for Sim A's room (Store room sets).
- `Relationship.DecayAll` sends the midnight decay through the same method, household members included.
- Seen in play: a Nurturing Sim loses 50% more with a child on every negative social, and that relationship decays 50%
  faster every night.
- Fix: a hook before EA's method. For a negative change it divides the change by the product of the three factors that
  will apply, so EA's multiplication gives the change back. Gains are untouched. A factor of 0, a negative, NaN or
  infinite factor is left to EA.
- The room-set answer is kept per lot, room and tick, so the midnight walk asks once per Sim and room, not twice per
  relationship.
- Scope: either Sim of the relationship.
- Not changed: recovery from negative liking is a positive change, so it keeps every gain multiplier (design unclear).

## 2. `kissmakeupliking`: Kiss And Make Up and Rebound Kiss roll the liking anew [verified]

- `SocialCallback.OnKissMakeup` and `OnReboundKiss`: unless the pair has Propose, Marry or MakeCommitment, they call
  `relationship.ForceChangeState(RomanticInterest)`.
- `ForceChangeState` sets `mLiking = RandomUtil.GetFloat(MinDefaultLikingFromCAS, MaxDefaultLikingFromCAS)` (the
  state's CAS default range, 30 to 100 for Romantic Interest) and cuts the interaction bits to HasMet and Kissed.
- Seen in play: a pair at 95 can land at 31, a pair at 50 at 100.
- Fix: the hook notes the liking before EA's callback. After it, when the state is Romantic Interest and the liking
  moved, EA's `SetLiking` puts the old liking back, held inside the state's range. A relationship the callback creates
  keeps EA's roll.
- Not changed: the bits. The cut is also what removes BreakUp and Divorce, and the pair needs that to leave the Ex
  state; `ltrhistorybits` (docs/589) already keeps the three history bits. WooHoo, Date and BFF bits are still lost.
- Scope: actor or target.

## 3. `petbffactor`: a pet's autonomous BFF removes the wrong Sim's BFF [verified; loop inferred]

- `LongTermRelationship.FindAndRemoveBFF(actor, newBFF, isPetBFF)` removes the BFF bit from one other pet relationship
  of `actor`. The player's "Best Friends Forever" pet interaction passes the pet as `actor`.
- `ShouldChangeStateToBFF` (every `UpdateLTR` of a pet and a human) passes Sim A and Sim B in relationship order. When
  Sim A is the human, the human's other pet loses its BFF, and the new pet keeps the BFF it had with another human.
- Fix: a hook before the method: for `isPetBFF` with a human first and a pet second the two are swapped.
- Scope: either Sim. Household pets are the usual case, so the `hh` switch does most of the work here.
- **[inferred]** The pet that lost the bit rolls 25% on each liking change and takes it back, with the notification.

## 4. `stcdecayoffender`: the context decay changes who the offender is [verified]

- `ShortTermContext.DecayCurrentCommodityValue` (every `Conversation.RemoveSim` and every midnight) halves the value.
  At 100 or more it sets `mPerceivedSim = SimA` (Sim B when B is the active Sim) and calls `Set` with that Sim.
- `Set` stores the value under the new Sim and `OnUpdate` zeroes the entry of the Sim who really was the offender.
- Only asymmetric commodities (Insulting, Boring, Creepy, Awkward and so on) have an offender, and only values of 200
  or more survive the halving.
- Seen in play: an NPC insults the active Sim; when the conversation ends the active Sim is the insulting one. The
  relationship panel, the idle stance and who may Apologize all follow the wrong Sim.
- Fix: for an asymmetric commodity with a perceived Sim whose decayed value is 100 or more, the hook calls EA's `Set`
  with the perceived Sim the context had. `Set` recomputes the current value from the stored one, as in EA's branch.
  Every other case (symmetric commodity, reset below 100) runs EA's method.
- Scope: either Sim.

## 5. `contextswitchfun`: the Fun for a context switch never fires [verified]

- `Conversation.UpdateSimBeforeInteraction` copies the context's commodity, level and value, then compares them with
  the same live fields. Nothing in between moves the context: that happens later, in `UpdateSimAfterInteraction`.
- So "the context turned positive", "the context went one level up" and the negative twins are never true.
  `Motive.PositiveContextSwitchFunGain` (10) and `NegativeContextSwitchFunLoss` (-10) are never given.
- Fix: after EA's `UpdateSimBeforeInteraction` the three values are kept per actor and target (runtime table of object
  ids, dropped after one sim hour). After EA's `UpdateSimAfterInteraction` of the same pair EA's three tests run with
  the kept values against the new context, and Fun is written the way EA writes it:
  - a positive social that worked: +10 for both Sims;
  - a positive social that went wrong: -10 for the actor;
  - a negative social: -10 for the target.
- EA's second branch (top level of a context, about 0.05 Fun) still runs where EA has it.
- A social that ends through `FinishSocial` without a conversation has no kept values and gets nothing, as in EA.
- Scope: actor or target.

## 6. `petbonushuman`: pet acceptance bonuses on human targets [verified]

- `Conversation.GetAdjustedRelationshipValues` gives the liking and target mood every reply rule is matched against.
  The species `switch` is for pet targets. Two tests after it are not inside it: actor Animal Lover or Beloved Pet
  (+10 liking, +10 mood) and actor Raised By Wolves (+20, +20). The tunables are `kGenericPetReject*`.
- Seen in play: every human treats an Animal Lover as liked 10 more than is true.
- Fix: for a human target and an actor with one of those traits, EA's method runs with the four bonus tunables at 0,
  then they are put back (`finally`). No other line of the method reads them for a human target: the species cases
  and the target's pet traits need a pet. The clamp at the end then works on the right sum.
- Scope: actor or target.

## 7. `dislikeschildrenvisit`: the Dislikes Children zero is overwritten [verified; intent inferred]

- `SocialComponent.SocializeWithMultiplier` sets 0 for a Dislikes Children Sim and a child of another home with
  liking under 20. The next lines overwrite it: a party guest gets `Math.Max(num, 2.2)`, a visit assigns 1.5.
- Effect [inferred, not seen in game]: a Dislikes Children Sim walks up to the neighbours' children on every visit and at every party.
- Fix: after EA's method, when EA's own condition holds, the result is EA's tail run from 0: Social Butterfly lifts
  it to its own multiplier (as EA does on a community lot), Inner Beauty keeps EA's value, otherwise 0.
- Scope: either Sim.
- **[inferred]** That EA meant the zero to hold on visits. The Shy and Loner zero sits inside the `else` chain and so
  yields to parties and visits by design; the Dislikes Children zero sits before the chain.
- **Default OFF** (`dislikeschildrenvisit` and `...hh`): EA's intent is not clear enough for an ON default.

## 8. Looked at, not built

- **A used-up social keeps its score** (`SocialComponent.SocialScore`: chances left only gate the 1.2 trait boost).
  Scoring it 0 is a design change, not a repair: EA's own recharge test (`UpdateChancesLeft`, `HowRecently >= 0`) is
  always true, so what EA meant by "used up" is unknown.
- **The creation bonus marks strangers as met** (`Relationship.GetInternal`: Attractive, Casanova and Slimeball call
  `UpdateLiking`, which starts with `UpdateKnown`). The path is verified, the effect on the panel is not, and
  `kMetSim` has been sent by then. Needs a look in game first.
- **Teen Insult's bystander context** (`SocialCallback.OnTeenInsulted`: `STC.Update(target, sim, Insulting)` makes the
  victim the insulting one toward each laughing teen). It reads like swapped arguments, but EA may mean "the teens
  think less of the victim". Low value.

## 9. Checks

- `node tools/selftest/socialrel/run.ts`: 61 rows (household gate, each rule, EA's formulas as mutants).
- Repro `socialrel-check`: switches off, `SocialRelCheck status`, switches on, `status`. Expected: `hooks=9/9
  errors=0 not-found=none`.
- `SocialRelCheck status`: per fix, how often it acted this session.
- Forced repros, one per fix: `<switch>-force` (ltrgainloss, kissmakeupliking, petbffactor, stcdecayoffender,
  contextswitchfun, petbonushuman, dislikeschildrenvisit), queue `tools/harness/queues/force-pr1101-1221.json`. Each
  agent step `<switch>_force` builds the case with NPCs (petbffactor: a dog the repro adopts into the household) and calls
  EA's method once with the switch off, then on. Counters 22440-22461 (would / fixed / errors per fix, 22455 context
  snapshots); `SocialRelCheck result <switch>` logs one line per fix. Built from code, not yet run in game.

## 10. Still inferred

- The in-game effect of all seven fixes: nothing was run in game.
- That each hook goes in (`hooks=9/9`): the targets resolve at build time, the swap itself runs in game.
- The tunable values (C# defaults).
- §3's take-back loop, §7's intent.
- §6 relies on the method running on the sim thread only (no worker list names it).
- §5: a second social of the same pair that starts before the first one ends reads the newer values.
