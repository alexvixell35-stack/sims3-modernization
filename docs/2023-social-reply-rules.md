# 2023: how a Sim's reply to a social is picked, and two EA defects in it

2026-12-13. Static: decompiled game code (the same in simler90's core), the game's own `mscorlib`, and the shipped rule
data. Built, not run in game.

Marks: **[verified]** = code read end to end; **[measured]** = counted from the shipped data or simulated over it;
**[inferred]** = follows from the code or data, not checked in game.

Switches (all default on): `socialruleties` / `socialruletieshh`, `socialdesiretarget` / `socialdesiretargethh`.
Code: `mods/ts3fixes/src/SocialRules.cs`, rules in `SocialRulesCore.cs`, self-check `tools/selftest/socialrules`
(29 rows), repro `socialrules-check`, status op `SocialRulesCheck`. No counters.

## 1. How the reply is picked [verified]

- `Conversation.FindMostSuitableRule(actor, target, accordingTo, interaction, topic)` is the only picker. Its callers
  are `SocialInteractionA`, `Conversation`, `Sim` and `LoveLetter`.
- It merges two lists of `SocialRuleLHS`: the interaction's own rules (`SocialRuleLHS.Get(key)`) and the general rules
  of the interaction's intended commodity (`SocialRuleLHS.GeneralRules(commodity)`). A general rule counts only when
  the interaction has a result for the rule's commodity.
- Both lists are read in descending `SpecificityOverride`. The first rule that `IsSuitable` wins. On equal values
  between the two lists the interaction's rule goes first. There is no random choice in the picker.
- `IsSocialAccepted` then reads the rule's result commodity: for a positive intent, a positive result other than
  Neutral is an accept.
- Random outcomes exist only inside procedural tests of rules (`ProcTest`, for example `RandomFiftyPercentChance`):
  73 rules use a chance test **[measured]**.
- `SpecificityOverride` is the XML value (`val` on `LHS`, `Spec` in the `GR` table). Only when that is 0 does the
  constructor store `Specificity()`, EA's formula (+8 per target trait, +4 per actor trait, +3 relationship, +2
  context, +25 procedural test and so on).
- Both lists are sorted once, at the end of `SocialRuleLHS.ParseXML`, with `List.Sort(SortSocialRules)`.

## 2. The rule data [measured]

Source: resource `Socializing` (table `GR`) and `SocialData_BaseGame`, `SocialData_EP1` to `SocialData_EP11`, all in
`Game\Bin\Gameplay\GameplayData.package`. No expansion or stuff pack folder has its own copy. Read with a read-only
package reader; the data is not in the repo.

| | count |
|---|---|
| interactions (`Action`) | 1001 |
| interaction rules | 3499 |
| general rules | 478 (Friendly 331, Amorous 79, Funny 57, Neutral 4, Insulting 3, four others 1 each) |
| rules with an XML priority | 3772 of 3977 (interaction 3305, general 467) |
| rules with EA's computed priority | 205 |
| XML priorities equal to EA's formula | 3 of 3772: the XML values are hand-set priorities, not formula output |

Rules per interaction: 317 interactions have none (general rules only), 163 have one, 327 have 2 to 5, 174 have 6 to
20, 20 have more than 20 (largest 68). Mean 3.5.

Trait gates:

| | interaction rules | general rules |
|---|---|---|
| with a trait condition | 1654 | 67 |
| gated by traits alone (no other condition) | 603 | 1 |
| with no condition at all | 375 | 19 |
| with a negated trait entry (`~Trait`) | 136 | 8 |
| with a procedural test | 282 (106 different tests) | 19 |

- 434 interactions have at least one trait-gated rule of their own; 125 different traits are named.
- In 92 interactions every own rule is either gated by traits alone or has no condition: there the reply depends on
  traits and on the general rules only.

Simulation (300 random states per interaction, 300,300 picks; traits 5 of 100 per Sim, relationship, context, mood,
skills, flags sampled; procedural tests false). The states are synthetic, so the shares size the problem and are not
game frequencies:

- 58% of picks end on a general rule; 6.2% on a trait-gated rule; 3.2% on a rule gated by traits alone.
- 3.5 rules are suitable per pick on average. In 62% of picks both an accepting and a rejecting rule are suitable, and
  the priority order alone decides. This is the room a weighted reply would have (out of scope here).

## 3. `socialruleties`: rules of equal priority are read in sort-accident order

- **Defect [verified].** `SortSocialRules` answers 0 for equal values. `List.Sort(Comparison)` is `Array.qsort` in the
  game's `mscorlib`: a middle-pivot quicksort that swaps equal elements, so a group of two or three equal rules comes
  out reversed, and larger groups come out in an order that depends on the whole list.
- **Size [measured].** 189 of the 1010 lists (1001 interactions, 9 general) have ties, 1590 rules in all. In 182 lists
  EA's order differs from the data order.
- **Player effect.** Seven interactions have rules with the same priority and the same conditions but different
  results, so the first one read always wins **[measured]**. EA's sort makes the last one in the data win:

  | interaction | EA's fallback reply | first in the data |
  |---|---|---|
  | Hunt Collectable, Hunt Collectable By Type, HandOutFlyer, Brag About Cheating, Show Off Features | Boring | Friendly |
  | ImaginaryFriend Talk About (fallback pair) | Boring | Friendly |
  | Confess Cheating | Neutral | Steamed |

  That the first entry is the reply the designers meant is **[inferred]**.
- Data order alone is not the answer **[measured]**: in `Ask for a Raise` a rule with no condition (index 17,
  Insulting) has the same priority as two rules with conditions (18, 19). Read in data order it would hide both. So
  would 13 rules in 11 lists, against 11 rules in 9 lists in EA's order.
- **Fix.** The order inside a tie is defined: EA's own `Specificity()` formula without the override, descending (the
  rule with more conditions first), then the data index. Priorities are never crossed, so every XML override keeps
  its meaning. This leaves 9 hidden rules, all of them same-condition duplicates **[measured]**.
- **How.** A hook before `FindMostSuitableRule` works out the order of the call's two lists at their first pick and
  writes it into the list. Each list keeps EA's order as well; a pick whose actor or target is a household Sim gets
  EA's order unless `socialruletieshh` is on. With both switches on a list is written once. Nothing is saved.
- **Expected change [measured].** The fix reorders 161 lists. In the simulation 0.39% of picks take another rule and
  0.21% get another result (236 interactions; accept to reject 333, reject to accept 284 of 300,300). With procedural
  tests sampled as random the figures are 0.46% and 0.33%; many of those tests exclude each other in the real code,
  so the true share is nearer the lower figure **[inferred]**.
- Not handled: a mod that adds a rule to a list after the list's first pick. The list as found then counts as EA's
  order.

## 4. `socialdesiretarget`: the desired social commodity is computed for one Sim and used for all

- **Defect [verified].** `SocialComponent.mDesiredSocialCommodityType` is one saved field per Sim.
  `CalculateDesiredSocialCommodity(target)` fills it from the target (the player's intention for that Sim, a Seductive
  or Hot context, betrayal, the relationship's two commodities) plus the actor's trait commodities.
  `GetDesiredSocialCommodity(target)` computes only while the field is `Undefined`, and nothing sets it back.
- **Frequency [verified].** Only `ScoreSocialsOnSims(other)` recomputes: a Sim on its turn in a conversation, and
  `FindBestSocial`. Every other autonomous social goes through `Autonomy.CalculateScoreForSocial` to `SocialScore`,
  which reads the field: each social a Sim scores on a Sim it is not talking to uses the commodity of its last
  conversation partner. docs/665 §1.1 counted 28,222 `CalculateScoreForSocial` calls in 29 runs.
- **Fix.** The target of the last computation is kept per actor (a runtime table of object ids). A read for another
  target, or the first read of a session, runs EA's `CalculateDesiredSocialCommodity` for that target first. Scope:
  the scoring Sim. The method draws one random number, so the fix changes random-number use.
- Effect in game is **[inferred]**: which socials Sims start with Sims they were not just talking to.

## 5. Looked at, not built

- **Negated trait entries count like positive ones** (`Specificity()`: +8 per target trait, +4 per actor trait)
  **[verified]**. It matters only where EA's formula is used: 4 of the 144 rules with a negated entry have no XML
  priority **[measured]**. With negated entries at half or zero weight one interaction changes (`Make Fun Of Degree`,
  12% to 16% of its simulated picks; under 0.02% of all picks). The other 140 have hand-set priorities, which a
  formula change must not touch. Not worth a switch.
- **`GetSimSpecificSpecificity` is dead code** [verified]: only `CalculateSuitability` calls it, and that has no
  caller.
  - Feeling Festive adds 10 to every rule, so it cannot change an order.
  - Loins Burning adds 10, Loins Freezing takes 10, on general Amorous rules only. Applied to the picker as written
    (77 Amorous interactions, 30,800 simulated picks) Loins Burning turns 160 accepts into rejects and 7 rejects into
    accepts; Loins Freezing turns 114 rejects into accepts **[measured]**. The general Amorous rules are mostly
    refusals (wrong gender, partner, betrayal, repetition), so raising them makes a Sim with Loins Burning refuse
    more. That is the opposite of the buff, so wiring it would add a bug. What EA meant it for is unknown; an older
    picker that scored rules by this value is the likely origin **[inferred]**.
  - The holiday bonus inside `Specificity()` (+10 for general Friendly rules on the winter holiday, general Amorous
    rules on the spring holiday) is dead as well: all 410 such rules have an XML priority, and `Specificity()` answers
    the override before it reaches the bonus **[verified, measured]**.
- **A random or weighted reply** is a design change, not a bug fix. §2 has the numbers for it.

## 6. Checks

- `node tools/selftest/socialrules/run.ts`: 29 rows (household gate, tie weight against rules of the shipped data,
  order, desired-commodity rule).
- Repro `socialrules-check`: `SocialRulesCheck run` with `socialruleties` off prints `verdict: BROKEN` (lists in EA's
  order), on prints `verdict: FIXED`. Expected on a full install: `lists=1010 tied=189 reorderable=161` **[inferred
  from the offline count; a mod that replaces the rule data changes it]**.
- `SocialRulesCheck status`: lists seen, picks in each order, list rewrites, desired-commodity reads and
  recomputations, `hooks=3/3`.
- Forced repros `socialruleties-force` and `socialdesiretarget-force`, queue `tools/harness/queues/force-pr1087-1221.json`.
  Agent steps `socialruleties_force` (EA's FindMostSuitableRule for two NPCs on a tied list) and `socialdesiretarget_force`
  (EA's Calculate for one NPC, then Get for another). Off must count `would` (21880 / 21884), on `fixed` (21881 / 21885),
  errors (21883 / 21887) 0. `SocialRulesCheck result` / `result-desire` log those lines. Counters 21880-21893 (the
  old statics moved there). Built from code, not yet run in game.

## 7. Still inferred

- The in-game effect of both fixes: nothing was run in game.
- That the data order is the designers' intent for same-condition ties (§3).
- The simulated shares: synthetic Sims, not a save.
- That the offline parser matches the game's for every rule (it mirrors `SocialRuleLHSBase` and `ParseXML`; the
  in-game `run` line is the check).
