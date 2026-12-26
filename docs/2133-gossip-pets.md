# 2133. Made-up gossip can be about an animal (gossippets, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `gossippets` (tuning `kGossipPets`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/GossipPets.cs`, check `Fixes.GossipPetsCheck run|result`
(`GossipPetsChecks.cs`), forced repro `gossippets-force` (queue `tools/harness/queues/force-gossippets-1222.json`).

**Gameplay change, stated plainly:** with the switch on, the made-up ("untrue") gossip a Sim tells is about human Sims
only, never about a dog, a cat, a horse or a wild animal.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Socializing.Gossip`] `GetBestGossipTextFor` and `GetGossipAbout` first look for
  a real gossip. When none fits they make an `Untrue` one about Sims from `FindRandomSimToTalkAbout`.
- [verified, same class] `FindRandomSimToTalkAbout` draws up to ten times from `LotManager.Actors` and returns the first
  draw that is not one of the excepted Sims, is teen or above and is in none of their households. No species test.
- [verified, decompiled `LotManager.Actors`] the list holds every Sim object in the world: pets, strays, wild horses,
  deer and raccoons too. A grown animal is "teen or above".
- [verified] both callers return no text when the draw is null.
- [not checked] how the gossip text reads with an animal's name in it; the strings are written about people.

In play: with Pets installed, a share of the made-up gossip names an animal ("did you hear, X and Y ..." with a stray
dog as X).

## Fix

A swap of `FindRandomSimToTalkAbout` (static, no yield). EA's body runs; when its pick is an animal, EA's own draw is
repeated up to ten times and the first human is returned, else null, which both callers already treat as "nobody to
gossip about". Text only, all Sims, no player order involved. The hook goes in only when the switch is on at load;
flipped off at run time it keeps EA's pick and counts the case as "would".

## Counters

| slot | meaning |
|---|---|
| 28616 | would: an animal drawn, runtime switch off, EA's pick kept |
| 28617 | fixed: an animal pick replaced by a human or by nobody |
| 28618 | errors |
| 28619 | spare |

## Forced repro

`gossippets-force` (agent step `gossippets_force`, `ForceGossipPetsHandlers.cs`): setup picks two human Sims of
different households and makes sure a grown animal outside both is in the world (an adult dog from EA's
`GeneticsPet.MakeRandomPet` in a townie household when there is none; removed by undo); trigger calls EA's
`FindRandomSimToTalkAbout` 3000 times and counts the animals returned. The draw is random, hence the many calls. Off
arm: animals returned, would 28616 up, verdict BROKEN. On arm: none returned, fixed 28617 up, verdict FIXED. Errors 0.
Not run yet.
