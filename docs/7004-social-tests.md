# 7004. Social tests that only ask (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SocialTestPure.cs`, checks in `SocialTestPureChecks.cs`. A swap is
installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified,
decompiled].

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `socialtestpure` | `kSocialTestPure` | on | 59080 / 59081 / 59082 |
| `mermaidtestfirst` | `kMermaidTestFirst` | on | 59083 / 59084 / 59085 |

59086-59099 are spare.

## socialtestpure

`Relationship.Get(a, b, createIfNone: true)` makes a relationship when the two Sims have none, puts it in both Sims' lists and rolls their
attraction. Five tests in `SocialTest` call it, so building a social menu or scoring a social is enough to make strangers know each other:

| Test | EA's answer for strangers | With the fix |
|---|---|---|
| `IsTargetSelectableWithPartnerAndNotRomanticInterestOfActor` | yes (not romantic) | yes |
| `TestInkBlot` (Science skill) | yes (no enemies) | yes |
| `SimsAreNotEnemies` | yes | yes |
| `TestPoisonKiss` (PlantSim) | no | no |
| `MermaidShowHiddenIslandProcCommonTest` | no, liking 0 is under EA's 10 | no |

No relationship is made. When the two already know each other, EA's code runs unchanged. The first real social still makes the relationship.

**One small difference.** The Attractive trait and the Casanova reputation give a new relationship some liking. In EA's version a mermaid could
show such a stranger the way to the hidden island before they ever talked. Now they have to meet first.

`TestOpportunityDeliver` has the same call, but there the two Sims are already meeting. Not changed. No other class has a test method with
this call.

## mermaidtestfirst

`MermaidLandBeAskedAboutSecretSocialProcTest` and `MermaidShowHiddenIslandProcCommonTest` search the whole world for `UnchartedIslandMarker`
objects and then ask whether one of the two Sims is a mermaid. For two humans the search is wasted. The mermaid question now comes first. Both
parts must be true and neither changes anything, so the answer is the same.

`TestHasNewCar` and `TestHasExpensiveNewCar` have the same shape. docs/598 already covers them.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `socialtestpure-force` | `SimsAreNotEnemies` for two strangers | they know each other | still strangers |
| `mermaidtestfirst-force` | The secret test 200 times for two humans; shows the time | world searched | not searched |
