# 4400. Stale greyed-out tooltip in the social menu builder (socialtipreset, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `socialtipreset` (tuning `kSocialTipReset`), default ON (EA bug fix, no
tuning change). Source `mods/ts3fixes/src/SocialTipReset.cs`, check `Fixes.SocialTipResetCheck run|result`.

## Bug

- [verified, decompiled `Sims3.Gameplay.Socializing.SocialComponent.AddSocials`] the builder declares one greyed-out
  tooltip callback before its candidate loop and passes it by ref to every candidate's Test. A candidate is listed when
  its Test passes or the callback is set, and each listed social (not top level, no topic override) counts towards the
  per-menu cap `maxNumSocials` (`STCData.GetNumSocials`, 24 for both the initial and the in-conversation menu in the
  shipped tuning).
- Once one social greys out, the callback stays set. Every later social that fails with no tooltip of its own (it should
  be hidden) is then listed and counted too. [verified] `PieMenu.TestAndBringUpPieMenu` tests every pair again with a
  fresh callback and drops the hidden ones, so the player never sees them, but they used up the cap: real socials later
  in the list are cut off at `num >= maxNumSocials`. [inferred] Most likely in big Friendly or Neutral lists with many
  packs installed. Autonomy builds its social lists with the same method.
- [verified] `SocialInteractionA.Definition.Test` clears the callback itself only on one path (a `CanSocializeWith`
  failure whose ActionData retest has no tooltip); failures in the base Test, the age checks or the posture checks keep it.
- Not fixed elsewhere: docs/589 lists "stale greyed-out tooltips in AddSocials" among its unfixed lower-impact items
  (also on its branch `post/batch589`); no ts3fixes code touches it.

## Fix

Two swaps, both installed only when the switch is on at load:

- `SocialComponent.AddSocials` is wrapped (original stub) to mark that the builder runs.
- `SocialInteractionA.Definition.Test(ref parameters, ref callback)` is wrapped: inside the builder it runs EA's Test
  with a fresh callback and hands back only that Test's own tooltip. The seated, mounted and long-range Chat variants
  inherit this Test, so every Test in the loop starts fresh, which is what the shared variable was evidently meant to do.

Same candidates, same order, same Tests. A social that greyed out still shows greyed out; only hidden socials stop taking
slots. Outside the builder the hook only passes through. With the runtime switch off the hook keeps EA's shared callback
and counts `would`.

Sibling sweep (`int1222/stale_tooltip.py` over all decompiled assemblies, from the lead): one other hit,
`SocialComponent.SocialsForImpressCelebrity`. It has no cap and the pie menu tests again, so it has no visible effect; not
changed.

Scope: all Sims (a menu list fix, not a teleport, fake or save change). Unbounded worlds: per-menu work only.

## Counters

| Slot | Meaning |
|------|---------|
| 40000 | stale tooltip dropped before a social that then failed with no tooltip of its own (NPC actor) |
| 40001 | the same for a household or selected actor (the pie menu) |
| 40002 | errors |
| 40003 | would: switch off, a social failed silently while an earlier social's tooltip was still set (EA lists and counts it) |

## Proof status

Forced repro `socialtipreset-force`, queue `tools/harness/queues/force-socialtipreset-1222.json`. The agent step
`socialtipreset_force` finds, for the active Sim, one target with a social that greys out and one that is hidden and keeps
a carried tooltip, then calls EA's `AddSocials` on just those two, off then on. Off: the hidden social is listed and
`would` 40003 rises (verdict BROKEN). On: it is not listed and `fixed` 40000/40001 rises (verdict FIXED). Errors 40002 at 0.
Built from code, not yet run in game.
