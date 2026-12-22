# 3802. Household cap tested in full on four add paths (hhcapadd, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hhcapadd` (tuning `kHhCapAdd`), default ON (EA intent; no cap raised or
lowered). Source `mods/ts3fixes/src/HhCapAdd.cs`, result line `Fixes.HhCapAddResult result`.

## What EA does

- [verified, decompiled] EA's household cap is `Household.CanAddSpeciesToHousehold(species, n, includePregnancy)`, built on
  `GetNumberOfSimsAndPets`: total + n <= 10, humans + n <= 8, pets + n <= 6; a pregnant member counts 2. Adoption, normal
  births, move-ins and pet adoption use it.
- These four paths read only `NumActorMembersCountingPregnancy` (humans, a pregnancy counting 2):
  - `PhilosopherStone.BindGhost.Definition.Test`: `< 8`. A household of 7 humans + 3 pets (10 in all) can bind a ghost (11).
  - `ForbiddenFruitTree.HarvestPlantSim.Run`: `< 8` before a plant-Sim baby is made: same gap.
  - `AlienUtils.MaleHaveBabyHome.GetNewBorns`: `< 8` with the pregnant male's baby already counted. A baby that makes
    exactly 8 humans goes to the alien household without asking (EA's full-household branch), while a baby that makes 11
    in all is offered to the player.
  - `Daycare.JoysOfChildrenSuccess.MakeChild`: `>= 10` humans before a daycare parent's (NPC) household adopts; humans never
    pass 8, so this lets a household with 8 humans adopt a 9th.

## Fix

- The getter `Household.NumActorMembersCountingPregnancy` is swapped. Its answer changes only when it is read for one of
  those four decisions and only when EA's full cap disagrees with EA's partial test:
  - adding one (ghost, plant baby, daycare child): allowed = `CanAddSpeciesToHousehold(Human, 1, true)` rule and EA's own
    test; when refused the getter answers EA's edge (8, or 10 for daycare);
  - male alien birth (baby already counted): allowed = humans <= 8 and humans + pets <= 10 (EA's counts); the getter
    answers 7 (allowed) or 8 (refused).
- Context: the Bind Ghost test and `MakeChild` are wrapped (no yield inside; the household is held for that call and used
  by its first read only). The alien birth and the plant baby are recognised by the reading Sim's running interaction
  (`MaleHaveBabyHome`, `HarvestPlantSim`), once per interaction, so no yielding EA method is swapped. All other readers
  (moving, roommates, phone, social worker, wishing well) get EA's value.
- No player order is overridden: the alien dialog still asks the player when the baby may stay; Bind Ghost greys out with
  EA's own "household full" tooltip. Mystery box tooltips (cosmetic) are not touched.
- Overlap: NRaas MasterController / Register / Overwatch can raise the caps through their own settings; with them the
  game's 8/6/10 still applies here (EA's literals are read, not tuned).

## Counters

| Slot | Meaning |
|------|---------|
| 36420 | would: EA's partial test disagreed with the full cap (switch off, EA's answer kept) |
| 36421 | fixed: refused over the cap |
| 36422 | errors |
| 36423 | fixed: allowed (male alien birth that makes exactly 8 humans) |

## Proof status

Forced repro `hhcapadd-force`, queue `tools/harness/queues/force-hhcapadd-1222.json`: a household made with EA's
`Household.Create` (6 humans and 3 cats, never instantiated) plus one NPC moved in (7 humans + 3 pets); EA's Bind Ghost
`Definition.Test` for that NPC. Off must allow it (would 36420), on refuse it (fixed 36421), errors 0. The other three paths
are not forced (random chance, a pregnancy, a daycare day). Built from code, not yet run in game.
