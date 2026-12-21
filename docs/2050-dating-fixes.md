# 2050: eight EA dating and break-up defects

2026-12-14. Static: decompiled game code (simler90's core, which the game runs, and vanilla: the same code), shipped tuning
and social data read from the game's XML. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code or is a reading of EA's intent, not
checked in game.

Switches, all default on. Pairs (base + `...hh`): `datenpcask`, `jiltbreakup`, `dateresult`, `groupmotiveraise`,
`ceremonylisten`. The base switch never acts when a household, selected or unknown-scope Sim is involved; the `hh` switch
widens it to them (user rule 12-14: each is an EA bug and the fix keeps EA's own path). Items 1 and 3 always involve a
selectable Sim, so they act only with both switches on. Single switches: `attractioncallgate` (a gate on an NPC's call),
`nemesispartner` and `phonedatecooldown` (menu tests; they change no Sim, so no `hh`). Code:
`mods/ts3fixes/src/DatingFix.cs`, rules in `DatingFixCore.cs`, self-check `tools/selftest/datingfix` (67 rows), repro
`datingfix-check`, status op `DatingFixCheck` (`status`, `result`). Counters 23440-23468 (would / fixed / errors per fix, section 11); nothing saved, no save format change.

Shipped values used below [verified, tuning XML]: `kMaxMotiveValue` = `kMaxDateMotiveValue` = 10 (commented "Range:
50-100"), `kMinimumTimeForSuccessfulDate` 3 h, `kBadDateCooldownTime` 4 h, `kAttractionPhoneCallChance` 5 %/day,
`kAttractionLTRThresholds` -10, 50.

Collisions checked (`Patch(` in origin/main, the local combo of tonight's branches and the move branch): none of the
seven targets below is swapped anywhere. docs/591 R4 (`ScoreDateParticipant` NRE) was never built (docs/590: an IL patch
candidate); simler90's version already reads the start time through `TryGetValue`. `WeddingCanceled.Init` is swapped by
`WcHook` (docs/563 `weddingcancel`): item 2 is one call in that hook, not a second swap. `attractionalarm` (RelAlarmGuard,
IsValidRelationship) and `nemesisnoromance` (Imminent Nemesis buff) are other defects.

## 1. `datenpcask`: a date an NPC asked for is never scored [verified]

- `AttractionDateCall` (an attracted NPC phones a selectable Sim) starts `InviteToLotSituation(npc, player, lot,
  isDate)`; its `HangingOut` state calls `GroupingSituation.StartGroupingSituation(npc, player, true)`. The NPC's
  accepted Ask on Date (`SocialCallback.OnLetsGoOnDateAccepted`) makes the same call. A new group's initiator is its
  leader.
- `ScoreDateParticipant` returns at once when the leader is not selectable. Every way such a date ends (End Date via
  `DisbandDateSituation`, the NPC leaving for mood / energy / work through `RemoveAndReplaceLeader`) goes through it, so
  there is no notice, no bad-date cooldown, no `FinishDateEvent` (the Great Date / Bad Date wishes), no +-liking and no
  Great / Bad Date moodlet. `SetGroupAsRomantic` still counts the date (`NumberOfDates`).
- Fix: `StartGroupingSituation` runs with the two Sims swapped, so the selectable Sim leads, only when EA's own call in
  that order builds the same new two-Sim date (`DatingFixCore.LeadSwap`): an NPC initiator, a selectable receiver,
  neither in a group, no other Sim of the receiver's household leading a group (EA refuses a second household group with
  a notice), and `CanStartGroupingSituation(receiver, initiator)` true. That test is stricter for an NPC receiver (its
  work, energy, ghost; the original order always passes the soft reject for a selectable receiver), so when it fails
  the date starts in EA's order, unscored as before. Hook: `DfStartHook` on `GroupingSituation.StartGroupingSituation`.
- Swap checked against every EA side effect [verified]:
  - Invite lot and situation parent: the group is a root situation with no lot (`base(null)`); the
    `InviteToLotSituation` keeps its own `SimA` / `SimB` / lot, pulse and time-outs. Nothing reads the group's leader
    there.
  - The NPC's arrival: `BothGoToLot` and `MeetUp` run before `HangingOut` starts the group; unchanged.
  - Who pays: `Restaurant.GetCostForGroup` and the show / theatre / stadium pre-loops charge the acting Sim for members
    of the acting Sim's household; the leader is not read.
  - Go-home and following: with a selectable leader EA's date flow applies: an NPC leaving unhappy (mood, work, energy,
    member conflict, too romantic, too many people) is sent home unless its visit allows a stay-over, and the NPC follows
    the leader to another lot (`OnSimMovedToLot`, only for a selectable leader). Before, the NPC-led date did neither.
  - The join-time motive refresh (`OnParticpantAdded`) goes to the NPC instead of the selectable Sim, the dating effect
    and skewer notice show, the group's autonomy scores with the leader's motives, and the date ends when the leader
    becomes unselectable (`LeaderHasBecomeUnselectable`). These are what a date the player asks for does.
  - `ShowJoinTns` keeps the caller's own order (the swap is inside the hook).
- Not built: the narrower alternative (score an NPC-led date in `ScoreDateParticipant` for its selectable member). The
  swap is safe under the conditions above and gives the whole player-led date, not only its score.

## 2. `jiltbreakup`: Cancel Wedding leaves the pair Fiance(e) [verified]

- The Cancel Wedding social row (SocialData_BaseGame; the Library_3 override is the same) has `AddHeartBroken` and
  `BreakUp` callbacks and no LTR bits; Break Up's row has `LTRBits val=0x20 rem=0x01000118`. `SocialCallback.BreakUp`
  clears the partners only. The engagement bit stays, so the LTR stays Fiancee with no partner: Propose is blocked, a
  Private Wedding is still offered, the jilter can get engaged to a third Sim.
- Fix: after EA's `WeddingCanceled.Init` with a jilter, while the pair still has the engagement or commitment bit and is
  not married, EA's `Relationship.SetInteractionBitsAfterBreakup()` (the Ask to Break Up and betrayer paths): the bits
  go, the break-up bit is set, `UpdateLTR` moves the state. In `WcHook` (WeddingCancel.cs), before the `weddingcancel`
  fast path, with its own switches.
- [inferred] The partners are already cleared by the social's callback when the state runs, so `ChangeState` does not
  count a break-up for the midlife crisis (EA's Break Up row does). Not added.

## 3. `dateresult`: dates between two household Sims get no result [verified code, inferred intent]

- `ScoreDateParticipant`'s tail: `if (participant.IsSelectable) return;` then `if (showGroupResult &&
  otherSim.IsSelectable) ShowDateGroupResult(...)`, then the go-home switch. When a selectable Sim leaves a date with
  another selectable Sim (End Date on a household couple, PDA with another), the result is skipped. [inferred] The
  return is there to keep the go-home switch off selectable Sims.
- Fix: before EA's method the level is read as EA computes it (`GetLeavingHappiness`, the early-date and 3+ rules, the
  reason overrides: `DatingFixCore.DateLevel`); after it, the same `ShowDateGroupResult` call is made. Only when EA
  skipped it: scored reason, selectable leader, selectable leaving Sim in the date with a selectable partner. An NPC
  leaving keeps EA's call (no double). Hook: `DfScoreHook` on `GroupingSituation.ScoreDateParticipant`.

## 4. `groupmotiveraise`: joining a group lowers Fun and Social [verified code, inferred tuning]

- `OnParticpantAdded` (from `AddParticpant`), for a member of an NPC-led group or of another household than the
  leader's: Bladder, Hunger, Energy, Hygiene are raised to `kMax(Date)MotiveValue` if below (`UpdateMotiveIfNecessary`);
  Fun and Social are set to it. With the shipped 10 a Sim at Fun 80 drops to 10 by joining.
- Fix: raise-only. Fun and Social are read before EA's method; a value it lowered is written back the way EA writes Fun
  (decay on, `Motive.SetValue(sim, v, 1)`), then the motive's UI delta and arrows from before. The tunables are not
  touched (no other code reads them; they are private). Hook: `DfAddHook` on `GroupingSituation.AddParticpant` (not
  inlined: a long body; not swapped elsewhere).
- shortcut: any Fun / Social drop during the join is taken as EA's. [inferred] Nothing else in the join lowers them: the
  join's own code does not, but the events it sends could reach a listener that does (none known).

## 5. `attractioncallgate`: attraction date calls ignore the relationship [verified code, inferred intent]

- `AttractionDateAlarm` (daily, 5 %) phones whenever `IsValidRelationship` passes: both alive, one selectable, not the
  same lot. The gift and love-letter alarms of the same controller scale with liking from `kAttractionLTRThresholds[0]`
  (-10); the player's own phone date checks `CanGoOnDate` and the bad-date cooldown.
- Fix: the call is skipped (EA's method runs with a 0 % chance for that call: its validity check and next alarm stay)
  when liking < the gift/letter floor, the two are enemies, the age pair fails `CanGoOnDate`'s age rule, or the bad-date
  cooldown is active for the calling NPC (exempt with Hopeless Romantic / Raspberry Romance, as in person). Gift and
  letter alarms are not touched. Hook: `DfCallHook` on `AttractionNPCBehaviorController.AttractionDateAlarm`.

## 6. `nemesispartner`: Declare Nemesis on a partner [verified bits, inferred availability]

- Declare Nemesis (GameplayData) sets `LTRBits val=0x800 rem=0x00100108`: MakeEnemy on, BFF / MakeCommitment / Propose
  off, Marry kept, no break-up callback. `TestDeclareNemesis` asks only "no MakeEnemy bit and liking below 0". On a
  steady or fiance(e) the state change clears the partner with no HeartBroken, no break-up bit, no ex, the romantic bit
  kept; on a spouse nothing visible changes.
- Fix: the test answers false while the LTR is Partner, Fiancee or Spouse (break up or divorce first). Hook:
  `DfNemesisHook` on `SocialTest.TestDeclareNemesis`; the AutShadow worker keeps EA's answer.

## 7. `phonedatecooldown`: the phone exempts the wrong Sim [verified code, inferred intent]

- Phone `CallInviteToLot.Definition.Test` (Ask on Date by phone): the bad-date cooldown applies unless the receiver is
  a Hopeless Romantic. In person (`SocialTest`, Ask on Date) it applies unless the asker is a Hopeless Romantic or has
  Raspberry Romance.
- Fix: the phone uses the in-person rule. When EA blocks a caller exempt in person, EA's test runs with the pair's
  bad-date time cleared for the call (restored after); when EA lets a non-exempt caller through only for the receiver's
  trait, the test answers false with EA's cooldown tooltip. Hook: `DfPhoneHook` on that `Test`.

## 8. `ceremonylisten`: a loaded wedding ceremony loses its listeners [verified]

- `WeddingCeremony.mListenerArchDisposed` and `mListenerSimDied` are `[Persistable(false)]`. `PostLoad` re-adds each only
  when it is set and not completed, so after a load neither exists: a ring Sim's death no longer ends the ceremony and a
  deleted arch stays referenced. `GroupingSituation` re-adds its own listener when null.
- Fix: after EA's `PostLoad`, a missing listener is added as the constructor adds it (the arch one only while
  `WeddingArch` is set). Hook: `DfCeremonyHook` on `WeddingCeremony.PostLoad`. With no selected Sim at load the ring
  Sims count as household scope, so the `hh` switch carries it then.

## 9. Not built

- Report item 9 (HeartBroken "sees ex" broadcaster rebuilt on the wrong Sim after travel): already `heartbrokentravel` /
  `heartbrokentravelhh` (docs/2029, branch fix/reactions-1214, `RxHbTravelHook` on `BuffHeartBroken.OnAddition`). A
  second swap would stack on it; dropped here.
- The narrower item-1 alternative (section 1).
- Jealousy, cheating, the break-up text and resort / prom weddings: simler90's core owns them.

## 10. Pre-mortem

- Item 1: a player who liked NPC-led dates (no notices, no follow) now gets the normal date flow; an NPC that leaves
  unhappy goes home. An NPC date on a lot where the player's Sim then travels: the NPC follows.
- Item 3: a household couple now gets Bad Date after a short or unhappy date (EA's numbers).
- Item 4: Sims joining groups keep high Fun / Social; groups may break up later for low mood less often (EA's validation
  reads mood, not these motives).
- Item 5: fewer attraction calls; an NPC in cooldown or disliked never calls that day (the alarm re-arms).
- Item 7: a caller with no exemption can no longer reach a Hopeless Romantic in the 4 h after a bad date. The lift writes
  `WhenLastHadBadDate` for the length of EA's test on the sim thread; the AutShadow worker (experimental, off) takes EA's
  test, but a worker reading that pair at that moment would see the cleared time (shadow answers only).
- Item 8: a ceremony whose ring Sim died while saved ends only on the next such event, not at load.

## 11. Checks

- `node tools/selftest/datingfix/run.ts`: 67 rows (household gate, each rule, EA's behaviour as mutants).
- Repro `datingfix-check`: switches off, `DatingFixCheck status`, switches on, `status`. Expected: `hooks=7/7
  missed=none wc-hook=1 errors=0 not-found=none`, `switches=0101010101000` then `1111111111111`.
- `DatingFixCheck status`: the 7 swaps in place, each refused one with Patch's reason (`missed=`), `wc-hook` (WcHook,
  which carries item 2), per fix how often it acted this session.
- Build, `refs-resolve-check` (0), `check-live-map --check`, `fix-repro-check`: green.

**Counters and forced repros** (2026-12-21), queue `tools/harness/queues/force-pr1126-1221.json`, built from code, not yet run in game.
- Counters (block 23440-23479): per fix `would` (the case seen with the switch off, EA's result kept), `fixed` (npc, plus `hh` for the five fixes with a household twin) and `errors`. `DatingFixCheck result` writes one `<sw> result (switch on|off): would ..., fixed ..., [fixed hh ...,] errors ...` line per fix to ts3native.log.
- `datenpcask-force`: an NPC asks a household Sim through EA's `StartGroupingSituation`. Off the NPC leads (would 23440), on the household Sim leads (fixed hh 23442).
- `groupmotiveraise-force`: an NPC with Fun 90 joins an NPC's group. Off Fun drops (would 23452), on it is kept (fixed 23453).
- `nemesispartner-force`: EA's `TestDeclareNemesis` on two NPC Partners at liking -100. Off offered (would 23463), on hidden (fixed 23464).
- `ceremonylisten-force`: EA's `PostLoad` on a ceremony made by the load constructor. Off no listener (would 23456), on re-added (fixed hh 23458).
- No forced repro yet for `jiltbreakup`, `dateresult`, `attractioncallgate`, `phonedatecooldown`; `datingfix-check` arms them, and their `_would` / `_fixed` counters show them in play.

## 12. Still inferred

- The in-game effect of all eight fixes: nothing was run in game.
- That each hook goes in (`hooks=7/7`): the targets resolve at build time against the game DLLs, the swap runs in game.
- The intent readings marked in sections 3-7.
