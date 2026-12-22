# 2145. A Plumbot without the RoboNanny chip is picked to scold (punisherbot, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `punisherbot` (tuning `kPunisherBot`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/PunisherBot.cs`, check `Fixes.PunisherBotCheck run|result`
(`PunisherBotChecks.cs`).

**Gameplay change, as EA intended:** when a child or teen misbehaves and the nearest adult of the household is a Plumbot
without the RoboNanny chip, a Sim who can scold now does it. Before, nobody scolded and no punishment followed.

## What EA's code does

[verified, decompiled `Sims3.Gameplay.ChildAndTeenUpdates.Punishment`, `SocialInteractionA`, `ActionData`, `OccultRobot`;
shipped social tuning, not committed]

- `GetValidPunisher` returns the first of the lot's Sims that pass `IsSimValidPunisher` (selectable, young adult or
  above, awake), sorted same room first, then nearest to the child.
- A household Plumbot passes: it is selectable, and EA makes bots as Adult (`OccultRobot.MakeRobot`).
- `TryToScold` adds the pending trouble points, pushes the social "Punishment Scold" on that Sim with `Sim.ForceSocial`,
  ignores the result, then clears its retry alarm and its lot listener.
- The social's tuning has `ATREQ RoboNannyChip`. `ActionData.Test` returns `Social_AD_MissingTrait` for a robot actor
  that has none of the listed bot traits, so the queue refuses the social.

In play: the trouble points rise, but `OnPunishmentScolded` never runs. No scold, no grounding or time-out, no "Got in
Trouble", and no retry until the next misbehaviour, even with a human parent on the lot. The same pick feeds the snitch
(`ShouldApplyDeviantBehaviorFromBroadcaster`), the forgive social (`ApplyAbsolvingAction`) and the time-out break check.

Pets are not part of this: `Lot.GetSims()` holds humans only (pets are in `Lot.mAnimals`), so a pet never reaches
`IsSimValidPunisher` through `GetValidPunisher`.

## Fix

A swap of `Punishment.GetValidPunisher` (method-body swap with an original stub), installed only when the switch is on
at load. When EA's pick is a bot without the chip, the hook returns the best other Sim that EA's own filter accepts and
that can run the scold, in EA's order (same room first, then nearest). With no such Sim it returns null: `TryToScold`
already handles that by keeping its 30-minute retry and its lot listener, so the scold happens when a parent is there.

- No EA tuning value changes. A bot with the RoboNanny chip still scolds.
- No player order is touched. Scope: the household's own scold flow.
- Not changed: `TryToScold` still ignores a refused social for other reasons.
- Unbounded worlds: one pass over the Sims of one lot, only when EA picked a bot.

## Overlap

None known. `IsSimValidPunisher` itself is not swapped (its broadcaster and social callers stay as EA wrote them).

## Counters

| Slot | Meaning |
|------|---------|
| 28410 | bots refused as punisher |
| 28411 | of those, no other punisher on the lot (EA's retry kept) |
| 28412 | would: a bot picked with the runtime switch off (EA's pick kept) |
| 28413 | errors |

## Proof status

Forced repro `punisherbot-force`, queue `tools/harness/queues/force-punisherbot-1222.json`. The agent step
`punisherbot_force` puts a Plumbot without the chip in the active household (EA's `OccultRobot.MakeRobot`; needs Into the
Future) and calls EA's `GetValidPunisher` with the bot nearest, off then on. Off must show `verdict: BROKEN` and `would`
28412 counting up; on `verdict: FIXED` and `fixed` 28410; errors 28413 at 0. Built from code, not yet run in game.
