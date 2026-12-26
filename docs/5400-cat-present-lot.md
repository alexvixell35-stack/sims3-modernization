# 5400. Cat "Present To" picks from the lot the cat is on (catpresentlot, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `catpresentlot` (tuning `kCatPresentLot`), default ON (restores EA's
intent and removes a NullReference). Source `mods/ts3fixes/src/CatPresentLot.cs`, check `Fixes.CatPresentLotCheck run|result`
(`CatPresentLotChecks.cs`).

## Bug

- [verified, decompiled `CatHuntingComponent.PresentTo`] A cat with caught prey in its inventory may autonomously
  "Present To" a Sim. The Test passes when `GetValidSims(cat, cat.LotCurrent)` finds acquainted Sims on the lot the cat
  is on (or near it on the world lot). `SharedPresentTest` does not require the cat to be at home.
- [verified] `RunFromInventory` then picks the Sim from `Actor.LotHome.GetAllActors()`:
  - away from home the cat picks a Sim at its home lot (and routes across town to it) or nobody, while the Sims the Test
    found stand next to it;
  - a cat with no home lot (`LotHome` null: a stray or NPC cat) throws a NullReferenceException;
  - there is no `allActor != Actor` check, so the cat is in its own list; when the 70% `kChanceOfAutonomyChooseHighestLTR`
    roll fails it can pick itself.
- [verified] The other present paths (`Run`, the player's picker) use `GetValidSims` on the current lot, so the current
  lot is plainly the intent.

## Fix

A swap of `PresentTo.RunFromInventory`. When the autonomous pick runs (Autonomous and no Sim chosen yet), EA's own selection
rule (humans and cats; highest current liking; then `kChanceOfAutonomyChooseHighestLTR`, else a random other candidate)
runs over the actors of the lot the cat is on, without the cat. On the world lot the candidates are EA's own
`GetValidSims` list. The chosen Sim goes into `mSimToPresent`, so EA's body skips its loop and does the rest unchanged.
Nobody found: false, as EA.

- Player orders: untouched (a player-picked Sim skips the hook's pick). No EA tuning value changes.
- Scope: all Sims (EA bug fix). No teleport, fake or save change.
- Cost: one actor list walk per autonomous present (as EA). Unbounded worlds: per-lot work only.

## Counters

| Slot | Meaning |
|------|---------|
| 46000 | would: switch off, EA's pick ran from the home lot, with no home lot, or with the cat in the list |
| 46001 | fixed: our pick ran in such a case |
| 46002 | errors |
| 46003 | nobody on the cat's lot (false, as EA) |
| 46004 | the cat had no home lot (EA would have thrown; part of 46000 / 46001) |

## Siblings

`Actor.LotHome.GetSims()` / `GetAllActors()` was swept over the whole tree (leads-shapes1222 L7.x): the bonfire party
(`bonfirepartylot`, docs/5402) is the other live case. SocialCallback 2360/2852, SocialTest 204, RabbitHole 1264 and
TeenParty are guarded or home-only by design; TailgatingParty, MasqueradeBall, VictoryParty and VideoGameLANParty have the
same helper with no callers.

## Proof status

Forced repro `catpresentlot-force`, queue `tools/harness/queues/force-catpresentlot-1222.json`. The setup makes an adult
cat (it joins the active household), gives it liking 50 with the active Sim and teleports both to the farthest community
lot. Each arm makes a fish as prey, kept out of the cat's inventory so EA's body stops at its own `PickUpFromSimInventory`
check right after the pick (no route), and runs an autonomous `RunFromInventory` for the cat. Off: EA picks among the home
lot's actors (nobody or a Sim at home; `would` 46000). On: the active Sim on the cat's lot (`fixed` 46001). Errors 0.
Needs Pets. Built from code, not yet run in game.
