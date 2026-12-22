# 2032: EA social availability defects

2026-12-14. Static: decompiled game code (the decompile is of simler90's core, which has the same code here) and the
shipped social data. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code or data, not checked in game.

Switches (all default on), one pair per fix: `saaallgroups`, `akttfix`, `juicedromance`, `frankentopicbot`, each with an
`...hh` switch. The base switch never acts when a household, selected or unknown-scope Sim is involved; the `hh` switch
widens it to them (each is an EA bug and the fix keeps EA's own path). Code: `mods/ts3fixes/src/SocialAvail.cs`, rules
in `SocialAvailCore.cs`, self-check `tools/selftest/socialavail` (36 rows), repro `socialavail-check`, status op
`SocialAvailCheck`. Counters 22600-22611 (would / fixed / errors per fix, section 6), nothing saved.

`ActionData.Test` is already swapped by `CallCensus.cs` (`CcActionData`). Fixes 2 and 4 run after EA's method inside
that hook (one swap per method); its count and timing are unchanged.

## 1. `saaallgroups`: "Gr All" rows hide Default's socials [code verified, measured in game]

Measured 2026-12-14 (Baseline-BP, all packs installed; `SocialAvailCheck status` reads EA's live table): 15 relationship
groups exist only because of "Gr All" rows. Socials in EA's table for that group / in Default:

| STC | Relationship groups | EA group / Default |
|---|---|---|
| OK | Disliked, Distant Friend, Ex, Ex Spouse, Enemy, Old Enemies | 9 / 48 |
| Friendly | Disliked, Distant Friend | 9 / 52 |
| Very Friendly | Disliked, Distant Friend | 8 / 41 |
| Flirty | Stranger, Disliked, Distant Friend, Enemy, Old Enemies | 1 / 13 |

In a 20-minute ultra soak (Baseline-BP-Spring) the fix merged Default into a lookup 1120 times.


- `ActionAvailabilityData.ProcessRowInternal`: a row whose `Gr` cell is `All` adds the groups 1 to 17 (every
  relationship state) and `All` to the grouping. Every action of that row, and of the rows after it without a `Gr`
  cell, goes into all 17 groups, so all 17 keys exist in the STC's table.
- `GetInternal` falls back to `Default` only when the pair's group key is missing. A group that only All rows made
  therefore returns the All rows' socials alone. Menus and autonomy read one group (`Conversation.GetSocialsForSTC`,
  `SocialComponent`).
- Data (`SocializingActionAvailability`, `SAA` table): four EP10 All rows (Boast About Being Resort Owner, then Shaka Bra
  or Ask To Change Port) in Ok, Friendly, Very Friendly and Flirty. A run of EA's grouping over the shipped table (the same
  `SocialAvailCore.Grouping` the mod uses) finds 15 such groups: Ok Disliked, Distant Friend, Ex Spouse, Ex, Enemy, Old
  Enemies; Friendly and Very Friendly Disliked, Distant Friend; Flirty Stranger, Disliked, Distant Friend, Enemy, Old
  Enemies. The scan's counts (active side): Ok 3 socials instead of Default's 45, Friendly 3 / 48, Very Friendly 2 / 37,
  Flirty 1 / 14 **[inferred: a model of EA's parser, not read from the game]**.
- Fix: on the first world load the mod reads `SocializingActionAvailability` again (`XmlDbData.ReadData`, the data EA
  read) and runs EA's grouping rules on it, keeping per STC (and per active topic, `TAA`) which groups a row named and
  which groups only All rows reached. Only actions EA added count (`ActionData`, LHS and RHS rules present). A hook on
  `GetInternal` runs EA's method; for a group that only All rows made it runs EA's method again for `Default` and
  appends Default's candidates that are not in the list yet (EA's order: the group's own first).
- A group a mod's code adds outside the data is not touched (only groups All rows reached count).
- Scope: either Sim. The pie menu (selected actor) needs `saaallgroupshh`.
- Cost: one dictionary lookup per `GetInternal`; the affected pairs pay a second EA lookup, as a pair without the key does.
- `SocialAvailCheck status`, first call: `allonly=` (groups found) and `table=` with EA's live counts per STC, for example
  `ok:DistantFriend=3/45` (group socials / Default socials, active side). This is the in-game proof: `allonly=0` or
  other counts disprove the scan.

## 2. `akttfix`: actor who has the trait skips the target test [verified]

- `ActionData.Test`, the `ActorKnowsTargetHasTraitList` loop: "the target has the trait" and "the actor knows it" are
  both inside `if (!actor.TraitManager.HasElement(trait))`. An actor who has the trait may use the social on any target.
- Data: 24 socials use the list; Applaud Hard Work, Applaud Vegetarianism, Compliment Cleverness, Ask How Late Sim
  Stayed Up and Accuse of Being Insane have no other guard; the Accuse of Being X socials restrict X actors only when
  autonomous **[inferred, from the scan]**.
- Fix: after EA's pass, for an actor who has a listed trait and a target who lacks it, the result is EA's own
  `Social_AD_TargetMissingTrait`. The knows-it test stays skipped for an actor who has the trait. Callers that skip
  `ActorKnowTargetTrait` are left alone.
- Scope: either Sim.

## 3. `juicedromance`: Juiced Kiss and Juiced Make Out without a romance gate [verified]

- `ActionData.IsRomantic` is true for Amorous socials only, and only then does `Test` call `CanHaveRomanceWith`.
  Juiced Kiss and Juiced Make Out are Friendly (ages T, Y, A, E on both sides). `SocialTest.TestJuicedKiss` and
  `TestJuicedMakeOut` test relatedness and the Juiced buffs only, so a pair `CanHaveRomanceWith` refuses can kiss.
  Correction (2026-12-22): `BuffABitJuiced`/`BuffSuperJuiced.ShouldAdd` refuse `TeenOrBelow`, so a teen never has a
  Juiced buff and a teen-adult pair cannot reach this. The reachable pairs are young adults or older whom
  `CanHaveRomanceWith` refuses: a Time Traveler (EP11) or a future-descendant ancestor (`FutureDescendantService`).
- Fix: hooks on the two tests; EA's test runs, then EA's `Sim.CanHaveRomanceWith` must hold.
- Juiced Leap Into Arms (Y, A, E) and Juiced WooHoo are left alone.
- Scope: either Sim.

## 4. `frankentopicbot`: three plumbot socials behind the Frankenstein test [verified]

- Show Off Features and Talk About Oil Brands require `FriendlyChip`, Boast About Computing Power `FriendlyChip,
  BotHappyModeHiddenTrait` (bot chips), and all three keep `TestFrankensteinTopic`, which is
  `actor.SimDescription.IsFrankenstein`. A plumbot is not one (`IsEP11Bot`), so no plumbot passes; a Simbot passes
  (non-robots skip bot-chip requirements).
- Fix: when EA's result is `Social_AD_ProceduralTestFailed` for one of these three socials, the test is
  `TestFrankensteinTopic` and the actor is a plumbot, EA's tail after the procedural test runs (the target's
  user-directed role test, then `Pass`).
- Complain About Rusty Joints, Enthuse About Tasty Scrap and the other Frankenstein topics are left alone.
- Scope: either Sim.

## 5. Looked at, not built

- **`forcedsocialbot`**: `ActionData.Test` returns `Social_AD_MissingTrait` for a plumbot actor whenever the actor
  trait checks are skipped (`else if (flag2)`), so forced socials that skip them (Imminent Nemesis' Fight!,
  `YouShould`, `Sim.cs`) always fail for a plumbot. A fix has to run EA's later tests (romance, known trait, the
  procedural test with its private delegate cache, the role test) after that point; a hook after EA's method cannot,
  and a copy of the method is not a small hook. Not built.
- **`tuneupgate`**: `SocialTest.TestCanAskForTuneUp`'s maintenance gate has no effect (both branches return
  `IsEP11Bot`). But Ask for Tune Up ships with `auto="False" udo="True"`, and `ActionData.Test` returns
  `Social_AD_Autonomous` / `Social_AD_UserDirectedOnly` for every autonomous call before the procedural test runs. NPC
  bots never ask on their own; the gate is dead code. Nothing to fix.
- **Trivia Challenge**: the data names `TestBothAreNerds`, which does not exist (no procedural test then), and
  `Sim.TriviaChallenge.Definition.Test` checks the actor's Nerd influence only. What "both are nerds" should test for
  the target (skill, social group, influence) is not clear from EA's code. Documented only.
- Not judged: `simler90Extras.Other.SocialLHSPartnerCheck` replaces EA's `Conversation` LHS partner check (source not
  decompiled).

## 6. Checks

- `node tools/selftest/socialavail/run.ts`: 36 rows (household gate, EA's grouping, All-only groups, the merge, each
  rule, EA's rules as mutants).
- The same grouping code run over the shipped `SAA` table (offline, not committed) gives the 15 groups of section 1.
- Repro `socialavail-check`: switches off, `SocialAvailCheck status`, switches on, `status`. Expected: `hooks=4/4
  build=ok errors=0`; `allonly=` and `table=` show the in-game answer for section 1.

- Counters (PatchCounters, block 22600-22639): `<sw>_would` (the case seen with the switch off at runtime, EA's answer
  kept), `<sw>_fixed`, `<sw>_errors` for each fix, in this order from 22600: saaallgroups, akttfix, juicedromance,
  frankentopicbot. `SocialAvailCheck result [sw]` writes one `<sw> result (switch on|off)` line per fix to ts3native.log.
- Forced repros `saaallgroups-force`, `akttfix-force`, `juicedromance-force` (queue `force-pr1105-1221`): each calls EA's
  hooked method (GetInternal for an All-only group, ActionData.Test, TestJuicedKiss) with the switch off, then on.
  frankentopicbot needs a plumbot, so it has no forced repro; judge it by `frankentopicbot_would` / `_fixed` in play.
  Built from code, not yet run in game.

## 7. Still inferred

- The in-game effect of all four fixes: nothing was run in game.
- Section 1's counts: they come from a model of EA's parser; the status line reads EA's live table.
- That each hook goes in (`hooks=4/4`): the targets resolve at build time, the swap itself runs in game.
- Section 2's list of unguarded socials (from the scan).
