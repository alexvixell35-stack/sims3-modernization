# 3005. Relationship decay: the boarding-school exemption on both sides of a pair (`decayboarding`)

Written 2026-12-22, built from the decompiled code, not yet run in game. Switch `decayboarding` (tuning `kDecayBoarding`), **default ON**. Counters 31640-31643. Repro `decayboarding-force`, queue `tools/harness/queues/force-decayboarding-1222.json`.

## 1. Cause [verified, decompiled]

`SocialComponent.RelationshipDecay` (daily alarm at 0:00) calls `Relationship.DecayAll`, its only caller. `DecayAll` walks `Relationship.sAllRelationships` and steps each pair once, under the Sim with the lower `SimDescriptionId` (the owner). Its exemptions:

| Exemption | Owner side | Partner side |
|---|---|---|
| Long Distance Friend trait | yes (the owner is skipped whole) | yes |
| Super-friendly charisma (friendly pairs held) | yes | yes |
| At boarding school (`IsEnrolledInBoardingSchool`) | **no** | yes |

The pair test reads only the partner's boarding-school state. A child at boarding school keeps its relationships with Sims of lower id and loses those with Sims of higher id: it comes back with part of its friends gone, and which ones depends on id order. The other two exemptions are tested on both sides, so the intent is "a Sim at boarding school is spared".

## 2. Fix

The pair is also skipped when its owner is at boarding school, at the same place as EA's partner test: after `LearnInfoAboutEachOther`, before the romance-visibility step and any liking or short-term context change. One switch covers both copies of the step:

- **EA's `DecayAll`** (the path when `easpreaddecay` is off): `DecayBoarding.cs` hooks `Relationship.DecayAll` (only when the switch is on at load). Before EA's body runs, the hook lists the pairs whose owner is at boarding school and that none of EA's own skips already spares, and sets EA's own skip flag `mIsGenieWishRelationship` on them for the call; every flag it set is cleared after the call (also on an exception). EA's body runs unchanged and skips them at the same `continue` as a partner at boarding school. Only `DecayAll` reads that flag (`CopyRelationship` copies it, and nothing in the decay step calls it), so nothing else sees it.
- **Our copy** (`EaSpread.cs`, `easpreaddecay`, ON since v0.2.0): `DecayPair` now gets the owner and makes the same test (`DbsStepSkips`), and the verify census `DropsDue` uses `DecayExcludedOwner`, so both paths' "drops due" numbers stay comparable.

No double application: our `DecayHook` on `SocialComponent.RelationshipDecay` runs either EA's original (which calls `DecayAll`, hooked) or our sliced pass, never both for one alarm. With `decayboarding` off, `easpreaddecay` does exactly what it did before (the extra test returns false and only counts).

Gameplay change: a Sim at boarding school keeps all its relationships through the stay, not only those with lower-id Sims. Nothing else changes.

## 3. Counters, check, repro

- 31640 would (an owner-at-boarding-school pair decayed, switch off at runtime; either path), 31641 fixed (pair skipped), 31642 errors, 31643 `DecayAll` calls through the hook. Agent dump `decayboarding_*`.
- `Fixes.DecayBoardingCheck("run")`: rule rows, and live: the owner-side pairs EA's path (the hook's list) and our copy would skip must be the same (`mismatches 0`). `"result"`: one counters line, also to `ts3native.log`.
- Repro `decayboarding-force`, four arms: `easpreaddecay` off and on, each with `decayboarding` off (verdict BROKEN: the pair's liking moves) and on (FIXED: it stays). The agent step `decayboarding_force` picks a pair EA's step decays (NPC owner of lower id, partner from the active household first, liking above 0, state older than `MinHoursToHoldRelationshipState`, no Long Distance Friend, no super-friendly charisma, no genie-wish pair), enrolls the owner for the test (a `BoardingSchoolInfo` with a school type, no pickup alarm) and puts it back after each arm. The decay is the real alarm callback through `Fixes.EaSpreadNow("decay")`.

## 4. Siblings

- `SaveCleanup.cs` rule (a) ("same exemptions as DecayAll") already tests boarding school and Long Distance Friend on both Sims (`NpcForCleanup`). No change.
- The same top-of-loop `continue` for a Long Distance Friend owner also skips `LearnInfoAboutEachOther` for all of that Sim's pairs; left alone (reads as an intended shortcut, low value).

## 5. Overlap

simler90's core mod: `docs/data/mod-method-diff.csv` lists no change to `Relationship.DecayAll` or `SocialComponent.RelationshipDecay`. NRaas StoryProgression does not replace the decay alarm (not read).
