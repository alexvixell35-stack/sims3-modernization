# 2068: the werewolf bite's once-bitten buff turns ghosts and pregnant Sims

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same code). In game: forced probe PASS (ball-1214l18, 2026-12-15).

Switches (default on): `werewolfbiteelig` + `werewolfbiteelighh` (EA bug, so a household Sim too). Code: `mods/ts3fixes/src/WerewolfFix1215.cs`, rules in `WerewolfFix1215Core.cs`,
self-check `tools/selftest/wwffix1215`, status op `WerewolfFix1215Check` (`status`, `result`). Counters 24240-24245 (would, refused npc / hh, errors, turn skipped, would turn); nothing saved. Checked against the mod first: nothing hooks `BuffOnceBittenTwiceShy`
or `OccultWerewolf.CanBecomeWerewolf`.

1. **werewolfbiteelig** [verified]. A werewolf bite (`SocialCallback`, ~6946) runs `BuffManager.AddElement(OnceBittenTwiceShy)`; `AddBuff` asks `Buff.ShouldAdd` (BuffManager 1105). When the buff ends,
   `BuffOnceBittenTwiceShy.OnRemoval` runs `AddOccultType(Werewolf)` + `OccultWerewolf.ForceTransformation`. `ShouldAdd` and `OnRemoval` test only `CurrentOccultTypes == None`
   (and no Grim Reaper). EA's own `OccultWerewolf.CanBecomeWerewolf(desc, forImmediateChange: false)` (used only by StoryProgression `AddWerewolves`) refuses more than the description of this
   fix said: ghost, pregnant, mummy, genie, robot, imaginary friend, witch, fairy, vampire, werewolf (the occult ones are already covered by `None`; the ghost, pregnant, robot and imaginary
   friend cases are what the buff lets through). The `forImmediateChange` flag (teens and younger) is false here, so children stay allowed, as EA's buff did.
   Hooks: `ShouldAdd` returns false when `CanBecomeWerewolf(desc, false)` is false (no buff, so no curse); `OnRemoval` runs EA's `Buff.OnRemoval` only (buff removed as usual) when it is false at
   that moment (a pregnancy that began after the bite). The bite social test `SocialTest.TestSimIsAWerewolfAndCanBite` (5486) tests the target's occult types, alien, the buff and the actor's
   Lycanthropy level only: a ghost or pregnant target is still offered the bite; report only, the social is not changed, the buff just refuses. Switch off: EA's bodies.

## Forced repro

Repro `werewolfbiteelig-force`, queue `tools/harness/queues/force-pr1146-1221.json`. The agent step `werewolfbiteelig_force` flags a plain
NPC a ghost for one call of EA's `BuffOnceBittenTwiceShy.ShouldAdd` and puts the flag back, off then on (no buff, no occult added).
Off must count `would` 24240, on `fixed` 24241, errors 24243 stay 0; `WerewolfFix1215Check result` logs that line.
The pregnancy-after-bite case at the buff's end is counted (24244 / 24245) but not forced. Built from code, not yet run in game.
