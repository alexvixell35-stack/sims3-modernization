# 2030: EA family-tie, moving-money and spawning defects

2026-12-14. Static: decompiled game code (simler90's core; the code is the same as EA's in every place below). Built, not
run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game. Line numbers
are those of the decompile of the game's Sims3GameplaySystems / Sims3GameplayObjects.

Switches, one pair per fix: `marrymovefunds`, `movesharegiver`, `inlawmarriedonly`, `newbornparentltr`,
`paparazzizeroweight`, each with an `...hh` switch. All default on except `marrymovefundshh` (section 1). The base switch
never acts when a household, selected or unknown-scope Sim, or the active household's money, is involved; the `hh`
switch widens it. Code: `mods/ts3fixes/src/FamilyFix.cs`, rules in `FamilyFixCore.cs`, the two side-uncle hooks of
uncleguard in `RelAlarmGuard.cs` call it. Self-check `tools/selftest/familyfix` (45 rows), repro `familyfix-check`,
status op `FamilyFixCheck` (`status`, and the read-only `funds` probe, section 8). No counters, nothing saved, no save format change.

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
- Seen in play: an NPC family with 30000 and three members marries one member into the player's household and keeps 0;
  the player's household gains only its capped share. A homeless family always ends at 0.
- Fix: a hook on `GetHouseholdFunds`. For the source side of a marriage that `DoMarriageMove` applies (not a tourist
  family, not the NPC service household) it puts the family's real funds into `mSourceHouseholdFunds`, runs EA's
  method, and puts EA's base back. The transfer is EA's to the coin (it never reads that field); every source branch
  (the family keeps, gives or gets money) now starts from its real funds. The target side is not touched.
- Scope: the money of the source family. The base switch acts only when that family is not and does not become the
  player's household (`mSourceHouseholdActive`, the active household, a player Sim moved to its side).
- `marrymovefundshh`, default **off**: the same when the player's Sims join the NPC family (the "active household"
  button of the marriage dialog, or player Sims moved to its side). There the cap is what limits the money the player's
  household inherits from a rich family, so lifting it is a balance change, not only a repair.
- Not changed: Ask to Move In from a homeless NPC family also leaves it at 0 (`GameplayMovingModel(Sim, Household)`
  :178 stores 0 for a homeless source); not a marriage, not built.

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
- Not changed: in a marriage the target side still takes its share of the capped base and the source side of the real
  funds (section 1's cap, EA's limit on what the player gets). `GameEntryMovingModel.GetHouseholdFunds` (Edit Town,
  :206 / :249) has the same share pattern; Edit Town only, not built.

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
- Fix: after EA's `CreateNewborns` (:2188; home and hospital births), the mother and the father (a Sim in the world, or
  a description that still has a household) go through EA's own `LongTermRelationship.ForceIncreaseState(parent,
  baby, Friend)` (:627): raised when the state is below Friend (no relationship, Stranger, Acquaintance, Disliked,
  Distant Friend), never lowered. The liking is rolled in Friend's CAS default range, as EA's home birth does; the home
  birth's own mother line then runs as before.
- Scope: mother, father or baby. Household births are the main case, so `newbornparentltrhh` (on) does most of the work.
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

- `node tools/selftest/familyfix/run.ts`: 45 rows (household gate, each rule, EA's formulas as mutants with the shipped
  tuning, the funds probe's test).
- Repro `familyfix-check`: switches off, `FamilyFixCheck status`, switches on, `status`. Expected: `hooks=8/8
  errors=0 not-found=none`.
- `FamilyFixCheck status`: per fix, how often it acted this session (`marrymovefunds` counts source-funds calls on the
  real funds, the dialog asks more than once per move).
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
  - Expected: `move ok=true` with the fixes. The marriage line reads `ok=false` while `funds` is above `cap`, with or
    without the fixes: the family loses EA's source-side transfer (capped at 5000 / 20000), the household gains its
    share of the capped base (for a family of 2 or 3: 0.3 x 5000 = 1500). Section 2, Not changed.

## 9. Still inferred

- The in-game effect of all five fixes: nothing was run in game.
- That each hook goes in (`hooks=8/8`): the targets resolve at build time, the swap itself runs in game.
- §2: the size of the change in play (needs a household of 4+ on one side).
- §5: how often the total is 0, and which lot is first in `AllLots`.
- §7: that two residential entries never coexist.
