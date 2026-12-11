# 701: Late Night celebrity: impress, autographs and fans (`celebwaitreact`, `autographfan`, `celebimpress`)

2026-12-09, decompiled script code (ilspycmd output, grep / targeted reads) + a log scan of the player's logs and the
phase-* run logs. Managed ts3fixes switches `celebwaitreact` / `celebwaitreacthh`, `autographfan` / `autographfanhh`,
`celebimpress` / `celebimpresshh`, all default off, `CelebrityFans.cs`, `CelebrityImpress.cs`, pure rules `CelebrityFansCore.cs`, self-check `tools/selftest/celebrityfans`, harness
checks `CelebrityFansChecks.cs` (repros `celebrity-wait-stale`, `autograph-fan-test`, `celebrity-impress-seated`). Slots 8280-8299 (`kCounterSlots`
8300, docs/registry.md).

## 1. How EA's flow works [verified, decompiled]

- **Before impressing.** `CelebrityManager.CanSocialize(actor, celebrity)` is false for a non-household adult celebrity
  who is not a friend or romantic partner, not met online and has not been impressed. The pie menu then offers only
  `SocialsForImpressCelebrity` (Talk About Skill / Occupation / Wealth, Name Drop) plus the pre-socials of
  `sEp3CelebrityPreSocialInteractions` (Greet Celebrity, Gossip Celebrity, Ask for Autograph). Socials with
  `DoCelebrityImpressCheck` fail with `Social_CannotSocializeWithCelebrity`; autonomous socials between Sims more than
  `kCelebrityLevelsApartForAutonomousSocialization` (1) levels apart fail unless impressed or friends.
- **Impress.** Each impress social adds points on the pair's LTR (`Relationship.AddImpressCelebrityPoints`); at
  `kAbsoluteCelebrityImpressThreshold` (200) `AddImpressedBy` sets the `CelebrityImpressed` (0x8000) interaction bit on the
  pair's relationship (one bit for both Sims), gives both Sims `KnowsCelebrityLevel` and celebrity points to selectable
  Sims. Points decay after `kMinimumTimeToDecayImpressCelebrityPoints`. Five impress attempts within 2 sim-hours grey the
  impress menu (`IsImpressCooldownInProgress`, pruned by time).
- **After impressing.** The bit makes `CanSocialize` true: the full social menu returns. The bit is cleared only when the
  celebrity's level drops to 0 (`OnLevelDown`) or by the debug toggle. Becoming selectable, an autograph from a Sim within
  one level, and meeting online set it too.
- **Ask for Autograph (EP3 social).** Not autonomous; hidden for friends / romantic partners and household members; greyed
  for 1 sim-hour after a successful ask (`WhenLastTriedToAskAutograph`). Gives the fan Star Struck and counts the
  autograph.
- **Fans around a celebrity.** `Celebrity` (Sim.mCelebrity) runs a reaction broadcaster: a Sim entering it may react
  (star struck, ask for autograph, phone photo, "get a picture with"), once per 2 sim-hours per reactor
  (`ScoreReactionRecords`); while a reaction is pending the Sim is on `mWaitingToReact` and is skipped. Paparazzi follow
  through `RolePaparazzi.FollowCelebrity` (docs/648). The base-game career autograph (`Sim.AskForAutograph`) follows the
  autographer within 5 m for 30-150 sim-minutes and fails with an LTR penalty if not signed.

## 2. Bugs found, ranked by player effect

1. **Fans never ask a career celebrity for an individual autograph** (`autographfan`) [verified]. `Sim.AskForAutograph`'s
   `DefinitionIndividual.Test` calls `SignAutographTest(a, ...)` on the actor, the fan, while the push
   (`Celebrity.OnSimReactedPositive -> Sim.PushAskForAutograph`) tests the autographer first and the session definition and
   `SocialTest.TestSignAutograph` test the autographer. `InteractionQueue.Add` runs the test, so the ask is never queued
   (and the positive reaction then does nothing). Fix: the test reads the target. With the ask running, its loop re-routes
   to the autographer each pass with no exit but its timers; the fix ends an individual ask the EA way (CanceledByScript,
   EA's FailSequence) when the autographer is gone from the world or in a rabbit hole.
2. **A Sim can stop reacting to a celebrity for good** (`celebwaitreact`) [verified]. In `Celebrity.OnEntered /
   DoPositiveReaction` the boo and the base-game cheer ignore `PlayReaction`'s false (asleep, in a conversation, carrying a
   child: no callback), and the paired photo is skipped on a busy queue; the Sim stays on `mWaitingToReact` (saved with the
   Sim) and every later `OnEntered` skips it. EA removes the Sim on the same failure in the star-struck and pushed-
   interaction branches. Fix: when the Sim enters the broadcaster again with no reaction queued and no interaction on the
   celebrity, it leaves the list through EA's `RemoveSimFromWaitingToReactList`; EA's 2-hour memory still applies. Gone
   reactors were already handled (DeadRefs, docs/523).
3. **A seated celebrity can never be impressed** (`celebimpress`) [verified, decompiled]. The impress socials show the
   impress meter over the celebrity through the celebrity's `Sim.SocializingPosture`:
   `SocialCallback.ImpressCelebrityCallbackBeforeAnimation` (the social rule's before-update callback, run from
   `Conversation.UpdateOnSelectingInteraction -> UpdateConversation`) and `UpdateCelebrityImpressProgress` (from the
   success / failure callbacks) cast `target.Posture` to `SocializingPosture` and call it with no null check. Only the
   standing paired social puts the celebrity in that posture (`SocialInteractionB.Run -> EnterSocializingPosture`).
   `SocialComponent.AddSocials` builds every Friendly social that allows a carried child (the four impress socials do:
   data bits 0 / 0x100) as a `SeatedSocialInteractionA` when either Sim is in an `ISeatedSocialPosture` (sofa, bar stool,
   dining chair), and that class never enters `SocializingPosture`. Its `StartSocial` then throws a
   NullReferenceException in the before callback, before any impress points are added: impressing a celebrity at a
   bar or on a sofa always fails with a script error. `EnterSocializingPosture` also returns early for scuba, jetpack and
   pets (the lead of the first pass), but those do not reach the callbacks: `SocialInteraction`'s start paths pop the jetpack
   posture before a non-jetpack social [inferred: three `PopJetpackPostureIfNecessary` sites], the impress socials lack `IsAllowedWhileScubaDiving` in the EP3 social data
   (`SocialInteractionA.CanSocializeWith` refuses them under water), and pets are never celebrities. Fix: with no
   `SocializingPosture` on the celebrity, the meter is skipped; EA's points, impress attempt and "impressed" notice run as
   written (in the update callback EA's whole body runs and only the NullReferenceException of its last statement, the
   meter on the missing posture, is taken, when the celebrity is still out of that posture). The meter is not shown in
   that case: only `SocializingPosture`'s exit hides it, so showing it there would leave it up. Posture-agnostic, so a
   scuba or jetpack case from later social data is covered too.

Checked and left alone (EA design, working): the impress cooldown, the 1-hour autograph cooldown, the friend / household
gates, the impressed bit never clearing except at level 0, the mean-trait fight after a refused photo, the paparazzi
follow (docs/648 has its fix), the VIP rope checks (bribeguard, docs/561 §7, and Batch590's bouncer guards).

## 3. Logs

Script `celebscan.sh` (grep of the player's ts3native.log / ApexRadiance logs / ScriptError file and 1434 phase-* run
directories): no celebrity, impress or autograph script errors; the celebrity lines are actdelay route delays of
`RolePaparazzi+FollowCelebrity` (903, docs/648's case), `AskForAutograph` (49) and `TakeCellPhonePhotoPaired` (27) and
sync waits of the photo / autograph socials that all ended ok.

## 4. Scope and switches

`celebwaitreact` and `autographfan` use `HhSharedCore.Scope`: the base switch covers pairs of Sims the player does not control, the `hh` switch a
pair with a household or selected Sim, only with its base switch on (`on && hh`). Each switch's hooks are swapped from
`ApplyTuned` only when its base switch is on at load (the "would" counters then count only with the hooks in). Hooks: `Celebrity.OnEntered`, `Sim.AskForAutograph+DefinitionIndividual.Test`,
`Sim.AskForAutograph.SingleAskForAutographLoop` (stubs for saved stacks). Counters: 8280 stale waits cleared, 8281 exempt,
8282 would, 8283 errors; 8284 asks passed by the fixed test, 8285 exempt, 8286 would, 8287 individual asks ended, 8288
errors.

`celebimpress` is the base switch (pairs of Sims the player does not control); `celebimpresshh` adds a pair with a
household or selected Sim and works only with `celebimpress` on (`CelebrityFansCore.ImpressScope`). The impress socials
are player-directed in practice, so the `hh` switch is the one that matters to players. Hooks (stubs for saved stacks; swapped from `ApplyTuned` only
with `celebimpress` on at load):
`SocialCallback.ImpressCelebrityCallbackBeforeAnimation`, `SocialCallback.UpdateCelebrityImpressProgress`. Counters: 8289
meter skipped in the before callback, 8290 meter skipped after EA's points, 8291 exempt, 8292 would, 8293 errors.

Siblings: a scan of every `Test(Sim a, Sim target, ...)` that returns a call on `a` alone found only this one wrong read
(BeExtinguished, TellGhostStory, the ghost and soaked-pet tests read the actor on purpose; AskForVaccination and
AskForDiagnosis read the target). A scan for reactor lists with an ignored `PlayReaction` result found only `Celebrity`. `celebimpress`: every
`as SocializingPosture` cast in the decompiled code (3) and in our mods (1): only the two impress callbacks deref it
unchecked (`Sim`'s bridge-origin reset and `BridgeGuard.cs` check it). A wider scan of `x.Posture as T` followed by an
unchecked use within three lines found 26 more sites, all on the interaction's own actor in a posture the interaction put
it in, except two social-shaped leads not changed here: `JoinSkinnyDipping` (`Target.Posture as SwimmingInPool`) and
`AskToJoinSkinnyDipping` (`Actor.Posture as SwimmingInPool`).

## 5. Proof status

- `celebwaitreact`: **proven in game** (2026-12-09, Sunset Valley, job s2621 packed into load s2630, checks off then on in
  one load through the live hook): off `cleared 8280+0, entry after OnEntered True, verdict: BROKEN`; on `cleared 8280+1,
  verdict: FIXED` (EA then rolled a fresh reaction for the Sim, as intended).
- `autographfan` test: **proven in game** (same load): no NPC of Sunset Valley reaches athlete level 8, so the check lowered
  `ProSports.kWorshipInteractionLevel` to 1 for its own test (put back at once). Off: the queue's test `Def_TestFailed`;
  on: queue test `Pass`, definition test `True`. The job's must lines missed only because the firing output cut the line
  before `verdict:`; the checks now print the verdict first.
- `autographfan` follow end (8287) and both `hh` variants: **NOT PROVEN** in game (built from code, selftest ok).
- `celebimpress` / `celebimpresshh`: **NOT PROVEN** in game (built from code 2026-12-09; selftest ok; repro
  `celebrity-impress-seated` calls EA's two callbacks through the hooks for a standing NPC target, off then on).
- s2620 (first try) was void: `MethodInfo.Invoke` of a swapped instance method throws TargetException (known, Batch593Logic
  HeJournal); the checks now call through bound delegates.
