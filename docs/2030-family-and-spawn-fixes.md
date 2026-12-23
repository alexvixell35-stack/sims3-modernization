# 2030: EA family-tie, moving-money and spawning defects

2026-12-14. Static: decompiled game code (simler90's core; the code is the same as EA's in every place below). Built;
in game only the read-only funds probe has run (section 1's numbers).

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game. Line numbers
are those of the decompile of the game's Sims3GameplaySystems / Sims3GameplayObjects.

Switches, one pair per fix: `marrymovefunds`, `movesharegiver`, `inlawmarriedonly`, `newbornparentltr`,
`paparazzizeroweight`, each with an `...hh` switch. All default on. The base switch
never acts when a household, selected or unknown-scope Sim, or the active household's money, is involved; the `hh`
switch widens it. Code: `mods/ts3fixes/src/FamilyFix.cs`, rules in `FamilyFixCore.cs`, the two side-uncle hooks of
uncleguard in `RelAlarmGuard.cs` call it. Self-check `tools/selftest/familyfix` (45 rows), repro `familyfix-check`,
status op `FamilyFixCheck` (`status`, `result`, and the read-only `funds` probe, section 8). Counters 22760-22770
(would / fixed per fix, errors), nothing saved, no save format change.

Shipped tuning (base game XML): `kMaxMoneyTransferredNormal` 5000, `kMaxMoneyTransferredRich` 20000 (C# 50000 /
100000), `GameEntryMovingModel.kMovePerPersonPrecentage` 0.3 (C# 0.1), `kMinMoneyTransferred` 0 (C# 1000),
`PetPregnancy.kInitialChildParentRelLikingRange` 35-50, `RolePaparazzi.kRegularSimCelebrityLevel` 0.1,
`kCommunityLotCelebrityLevelModifier` 2, `kPaparazziExclusionChance` 80, `kStayOnLotTime` 2.

## 1. `marrymovefunds`: a marriage move zeroes the NPC family's funds [verified]

- `GameplayMovingModel(Sim, Sim)` (marriage, :214): the source is the NPC's household, the target the player's.
  :254-256 store `mSourceHouseholdFunds = Math.Min(FamilyFunds, IsRich ? kMaxMoneyTransferredRich : Normal)` (0 when
  the family has no home lot).
- `GetHouseholdFunds(true)` (:1372), branch "the target gains Sims" (:1428-1433): the transfer is computed from the
  real `FamilyFunds`, capped at 5000 / 20000, then `mNewSourceFunds = Math.Max(mSourceHouseholdFunds - transfer, 0)`
  takes it from the capped base. `DoMarriageMove` (:717) writes that into the family.
- `GetHouseholdFunds(false)`, branch "the source gives" (:1484-1489): the target gains a share of
  `mSourceHouseholdFunds`, the capped base, with the receiving household's share (section 2). EA's tunables are named
  `kMaxMoneyTransferred*`: the cap limits the transfer. Taking a share of the capped base a second time is the second
  defect: the household gains much less than the family loses.
- Seen in play: an NPC family with 30000 and three members marries one member into the player's household and keeps 0;
  the player's household gains only its capped share. A homeless family always ends at 0.
- Measured in game (funds probe, section 8; ball-1214e, Baseline-BP): an NPC family of 4 with 66128 (rich, cap 20000),
  one member marrying into a player household of 2 with 25919.
  - EA: the family ends with 3468, the household with 31919. The family loses 62660, the household gains 6000.
  - 0050d1e54 (source side fixed, target with the giver's share of the capped base): 49596 and 30919. The family
    loses 16532, the household gains 5000: 11532 still destroyed.
  - Ask to Move In, same pair: 49596 and 42451, conserved (`ok=true`).
- Fix: a hook on `GetHouseholdFunds`. For the source side of a marriage that `DoMarriageMove` applies (not a tourist
  family, not the NPC service household) it puts the family's real funds into `mSourceHouseholdFunds`, runs EA's
  method, and puts EA's base back. The transfer is EA's to the coin (it never reads that field); every source branch
  (the family keeps, gives or gets money) now starts from its real funds.
- Fix, target side (`marrymovefunds` + `marrymovefundshh`): after EA's method, in the branch "the source gives" of the
  same marriages, the household gains EA's source-side transfer: `Transfer(moved, giver's share, real FamilyFunds,
  GetMaxMoneyTransferred(source), kMinMoneyTransferred)`, that is min(share x real funds, cap), floored as EA does.
  That is exactly what the family loses. The other target branches keep EA's result (and section 2's fix). In the
  measured case: family 49596, household 42451, both lines of the probe `ok=true`.
- Scope: the money of the source family. The base switch acts only when that family is not and does not become the
  player's household (`mSourceHouseholdActive`, the active household, a player Sim moved to its side).
- `marrymovefundshh`, default **on** (EA-bug fixes ship with `hh` on).
  - Before (9e26e1594, 0050d1e54; default off): only the source side when the player's Sims join the NPC family (the
    "active household" button of the marriage dialog, or player Sims moved to its side).
  - Now: that, plus the target side of every marriage. The player's household is the target of every marriage, so
    the base switch never acts there.
  - Balance: the player's household now inherits up to the cap (5000 normal / 20000 rich; below it the giver's share
    of the real funds), where EA gave the share of the cap (at most 0.3 x 5000 = 1500 / 0.3 x 20000 = 6000). When
    the player's Sims join the NPC family, that family keeps all its funds instead of the capped base (EA carries the
    player household's own funds over uncapped in that move).
- Not changed: Ask to Move In from a homeless NPC family also leaves it at 0 (`GameplayMovingModel(Sim, Household)`
  :178 stores 0 for a homeless source); not a marriage, not built. The target branch where the whole family moves in
  (:1457-1468) clamps the capped base plus the lot value to the cap: a cap on one transfer, as the tunable says; kept.

## 2. `movesharegiver`: the two sides of a move use different per-person shares [verified]

- `GetHouseholdFunds` caps the share at `1 / members`: the source side counts the source household (:1405), the target
  side the target household (:1451), whoever gives. With 0.3 shipped, they differ once either household has 4+ members.
- The two branches that count the receiving household: source side, "the target gives" (:1436-1440); target side,
  "the source gives" (:1484-1489). The two others are right.
- Seen in play: a family of two gives one member to a household of five: the family loses 0.3 of its money, the
  household gains 0.2 of it. Reached through every marriage and Ask to Move In (`SocialCallback.cs:3029`,
  `NPCAskToMoveIn.cs:60`).
- Fix: after EA's method, in those two branches only, EA's transfer arithmetic (`Transfer`, its cap
  `GetMaxMoneyTransferred` and floor `kMinMoneyTransferred`) runs again with the giving household's share, and
  `mNewSourceFunds` / `mNewTargetFunds` and the result take that value. Every other branch keeps EA's result.
- Scope: the player's household is in every marriage and Ask to Move In, so the base switch (never with the player's
  household in the move) almost never acts; `movesharegiverhh` (on) does the work. The player's household gains or
  loses the giver's share.
- In a marriage the target branch "the source gives" is section 1's (`marrymovefunds` + `hh`): the giver's share of
  the real funds. With `marrymovefundshh` off, this fix alone gives the giver's share of the capped base (30919 in
  section 1's case).
- Not changed: `GameEntryMovingModel.GetHouseholdFunds` (Edit Town, :206 / :249) has the same share pattern; Edit Town
  only, not built.

## 3. `inlawmarriedonly`: steady and engaged partners are labelled uncle, aunt or sibling-in-law [verified]

- `LongTermRelationship` (:1036-1049) calls `Genealogy.Marry` for engaged pairs (`PartnerType.Fiance`) and for steady
  young adults (`PartnerType.BGFriend`), so `Genealogy.Spouse` is also the steady and the engaged partner.
- `IsFatherSideUncle` (:660), `IsMotherSideUncle` (:679) and `IsUncle` (:698) accept `sibling.Spouse == uncle`;
  `IsSiblingInLaw` (:776) accepts `sibling.Spouse == other`, with no partner type. `IsParentInLaw` (:620),
  `IsStepParent` (:639) and `IsStepSibling` (:740) require `PartnerType.Marriage`.
- Seen in play: the boyfriend of a child's aunt is "Uncle" in the relationship panel.
- Fix: after EA's answer, only when it is true, the same walk runs again with `PartnerType.Marriage` on the sibling's
  partner. `IsUncle` and `IsSiblingInLaw` get their own hooks; the two side-uncle methods are already hooked by
  uncleguard (`RelAlarmGuard.cs`, docs/191), whose answer now goes through the same test.
- Scope: either Sim. The panel shows household Sims, so `inlawmarriedonlyhh` (on) does most of the work.
- Every caller (game DLLs, simler90's core and Extras, ts3fixes); no romance or incest guard uses these methods (those
  use `IsBloodRelated` / `IsSufficientlyRelatedToRuleOutRomance`):
  - `SimDescription.GetMyFamilialDescriptionFor` (:7055, label only): the HUD relationship panel (`HudModel.cs:138`,
    :3783), `MiniSimDescription.cs:971` (the stored `FamilialString`), `LTRData.GetRelationshipText`, and the
    `Genealogy` debug cheats. Change: the label falls back to the relationship's name.
  - `IsSiblingInLaw` in the "Become an Aunt or Uncle" wish (`DreamsAndPromisesDelegateFunctions.cs:22067`) and
    challenge (`ChallengeDelegateFunctions.cs:5308`). The owner must already be married in EA's test; what changes is
    the partner of the spouse's sibling (or of the baby's parent's spouse's sibling): a steady or engaged partner no
    longer counts, so a baby of that partner no longer fulfils the wish.
  - ts3fixes `SaveCleanup.NoTiesPair` (docs/14 opt-in save cleanup, never a household pair): keeps in-law pairs. Such a pair
    linked through a steady or engaged partner is no longer kept by this test; it is kept anyway when it is romantic,
    partners, family, in one household or working together, and pruned only as a weak, quiet Stranger / Acquaintance.

## 4. `newbornparentltr`: parents get no relationship with their newborn [verified]

- `Pregnancy.HaveBabyHome` (:729-733) forces the mother to Friend with each baby. `HaveBabyHospital` (:427, :434
  `CreateNewborns(..., homeBirth: false)`) sets nothing; neither path ever sets the father. `Household.Add`
  (`Household.cs:2978-2985`) only makes household members Acquaintances.
- Pets (`Pregnancy.cs:1144-1151`) give both parents 35-50 liking with each newborn.
- simler90's core: `Pregnancy.CreateNewborns` calls `MakeSimStuff.MakeBabyIdenticalTwin`, which calls
  `Genetics.MakeDescendant` or `MakeDescendantIdenticalTwin`; none sets a relationship [verified, simler90Extras.dll].
- Fix: after EA's `CreateNewborns` (:2188; home and hospital births), the Sim who gives birth (`Pregnancy.Mom`, any gender) goes through EA's own `LongTermRelationship.ForceIncreaseState(parent,
  baby, Friend)` (:627): raised when the state is below Friend (no relationship, Stranger, Acquaintance, Disliked,
  Distant Friend), never lowered. The liking is rolled in Friend's CAS default range, as EA's home birth does; the home
  birth's own mother line then runs as before.
- Scope: mother, father or baby. Household births are the main case, so `newbornparentltrhh` (on) does most of the work.
- Mother only, both switches on by default (Rodney 2026-12-19): EA makes the mother a Friend at a home birth (:903-904), so the hospital birth does the same. No human-birth code sets a father relationship (only pet litters, :1144-1151), and it would also make an estranged father a Friend, so the father is never touched. The male alien pregnancy is `AlienUtils.cs` `MaleHaveBabyHome.GetNewBorns`, not `CreateNewborns`: unchanged.
- Not changed: `CreateNewbornsBeforePacking` (:2332, a birth while the family is away), the hospital's `MakeBaby`
  (`Hospital.cs:461`), the alien male pregnancy (`AlienUtils.cs:783`, its own `GetNewBorns`), adoption.
  `PetPregnancy` overrides `CreateNewborns` and is not touched.

## 5. `paparazzizeroweight`: with no celebrity around every paparazzo goes to the same lot [verified code; frequency inferred]

- `RolePaparazzi.SimulateRole` (:300-321) picks a lot every `kStayOnLotTime` (2 h) with
  `GetRandomHighCelebrityLevelLot` (:419-431): one weight per lot of `LotManager.AllLots` from
  `CalculateLotCelebrityLevel` (:433-457), then `RandomUtil.GetWeightedRandomObjectFromList`.
- A lot's weight is 0 when no celebrity is on it and, for a community lot, no Sim at all; or when a paparazzo on it
  wins the 80% exclusion roll. With a total of 0 the weighted pick rolls `GetFloat(0)` and returns the first lot:
  every paparazzo goes to the same lot (`AllLots` is a dictionary's values; which lot is first is not known
  **[inferred]**).
- Fix: a hook on `CalculateLotCelebrityLevel` sums the weights EA gets, in EA's order; a hook on
  `GetRandomHighCelebrityLevelLot` runs EA's pick and, when the total is not above 0, returns the paparazzo's own lot,
  or a random community lot (EA's `LotManager.GetAllCommunityLots`, the world lot left out) when it is on the street.
  EA's lot when there is no community lot. EA's random rolls are unchanged.
- Scope: the paparazzo (an NPC role Sim; `hh` on for the case it is not).

## 6. `unicornspawnfade`: not built, already fixed

- `OccultUnicorn.UnicornSpawn.Run` fades the unicorn out and returns false when `FindGoodLocation` finds no spot; it
  stays invisible until the 05:00 despawn [verified].
- `unicornspawnfail` (docs/614 §4, `Scan84.cs`, default on) already ends that unicorn like EA's `UnicornDespawn`
  (`FadeOut(destroyObject: true)`); its description stays in the pool. A second hook on the same `Run` would only
  compete with it.

## 7. `unicornvalidatelots`: not built

- `UnicornPool.ValidateLots` removes only the last non-home residential lot per call, and adds the home lot again when
  it is already in the list together with another residential lot [verified].
- The list is static and not saved; residential entries come only from the active household's home, and a call drops
  the old home and adds the new one together, so two residential entries at once do not arise in play **[inferred]**.
  A fix needs a body copy or a post-pass for a weighting effect: not small, low value.

## 8. Checks

- `node tools/selftest/familyfix/run.ts`: 49 rows (household gate, each rule, EA's formulas as mutants with the shipped
  tuning, the funds probe's test).
- Repro `familyfix-check`: switches off, `FamilyFixCheck status`, switches on, `status`. Expected: `hooks=8/8
  errors=0 not-found=none`.
- `FamilyFixCheck status`: per fix, how often it acted this session (`marrymovefunds` counts source-funds calls on the
  real funds and target-side results it changed; the dialog asks more than once per move).
- `FamilyFixCheck funds` (read only, in the repro with `"max": 6000`): proves sections 1 and 2 without a wedding.
  - Picks a selectable young adult or older of the active household and an NPC young adult or older of another
    household with a home lot, 2+ members and more than `kMaxMoneyTransferredNormal` (`pick=qualified`; else the
    richest such household, `pick=richest`, funds as they are). No funds are changed.
  - Builds EA's models as EA's callers do: `new GameplayMovingModel(actor, npc)` as `SocialCallback.OnMoveInWith`
    (:1708, called by `OnMarried` :1429) and `new GameplayMovingModel(npc, activeHousehold)` as
    `OnAskToMoveInAccepted` (:3024). Both callers first run simler's `Other.AskToMoveInAgeUpFix`, which the probe leaves
    out (it can age a Sim up).
  - Read only [verified]: the two constructor branches that change the world are `BuildTravelHousehold` (an active
    travel household: unpacks MiniSims into it) and `BuildForeignHousehold` (a tourist family: creates a household and
    moves the tourists); the probe skips on vacation, while travelling, in a travel world and for a tourist family. The
    rest of both constructors only reads the households and fills the model's own lists. `GetHouseholdFunds` (and
    `GetTargetLotCost`, `GetMaxMoneyTransferred`, `CountSimsIncludingPregnancy`, `NumActorMembersCountingPregnancy`)
    only read and set the model's `mNewSourceFunds` / `mNewTargetFunds`. `CalculatePlayerFunds` is not reached (the
    source is never the active household).
  - Asks `GetHouseholdFunds(true)` and `(false)`, as `MoveDialogBase` (:382-383) does, with `marrymovefunds`,
    `movesharegiver` and their `hh` switches forced off, then on; the switch table is put back in `finally`. The
    models are dropped with `OnDialogCancelled` (MoveDialog's Cancel) and `OnCanceled` (its declined confirm), both
    no-ops on these models.
  - One line, no names: `npc=<household name length> pick= members= funds= cap= tgt-members= tgt-funds= ea-src= ea-tgt=
    fix-src= fix-tgt= ok= | move ea-src= ea-tgt= fix-src= fix-tgt= ok=`. `ok`: what the NPC family loses
    (`funds - src`) is what the active household gains (`tgt - tgt-funds`).
  - Expected: both `ok=true` with the fixes on. Section 1's case: `ea-src=3468 ea-tgt=31919 fix-src=49596
    fix-tgt=42451 ok=true | move ... fix-src=49596 fix-tgt=42451 ok=true`. EA's marriage line never conserves above
    the cap.

- Forced repros (queue `tools/harness/queues/force-pr1109-1221.json`, one job each, switch off then on with its `hh`
  twin): `marrymovefunds-force` and `movesharegiver-force` (agent steps build EA's marriage / ask-to-move-in model and
  compare what the family loses with what the household gains), `inlawmarriedonly-force` (EA's `IsSiblingInLaw` on a
  stand-alone tree where the sibling is only engaged), `newbornparentltr-force` (EA's `CreateNewborns`, a hospital
  birth of two NPC parents; the babies are removed after). Counters: would 22760 / 22762 / 22764 / 22766, fixed 22761 /
  22763 / 22765 / 22767, errors 22770; `FamilyFixCheck "result <switch>"` writes one line per fix to ts3native.log.
  `paparazzizeroweight` has no forced repro: it needs every lot's celebrity weight at 0 at once (no celebrity and no
  Sim on any community lot), which no short job can make; read `paparazzizeroweight_would` 22768 / `_fixed` 22769 in
  normal play. Built from code, not yet run in game.

## 9. Still inferred

- The in-game effect of all five fixes: only the funds probe ran in game (before section 1's target-side fix); no
  wedding, birth, in-law label or paparazzi pick was watched. The new target-side numbers are the selftest's.
- That each hook goes in (`hooks=8/8`): the targets resolve at build time, the swap itself runs in game.
- §2: the size of the change in play (needs a household of 4+ on one side).
- §5: how often the total is 0, and which lot is first in `AllLots`.
- §7: that two residential entries never coexist.
