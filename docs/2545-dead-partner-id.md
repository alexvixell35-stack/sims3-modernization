# 2545. A steady partner's or fiance(e)'s death leaves a stale partner id and LTR (deadpartnerid, 2026-12-21)

Status: built from code, NOT RUN in game. Switches `deadpartnerid` (tuning `kDeadPartnerId`) and its household twin
`deadpartneridhh` (`kDeadPartnerIdHousehold`), both default off. Source `mods/ts3fixes/src/DeadPartnerId.cs`, check
`Fixes.DeadPartnerIdCheck run|result` (`DeadPartnerIdChecks.cs`).

## Cause

- [verified, decompiled `Urnstone.FinalizeSimDeathRelationships`] for the dead Sim's partner, EA branches on the LTR bits.
  Married (`Marry`): Divorce bit, anniversary alarm removed and `SocialCallback.BreakUpDescriptionsShared`, whose
  `BreakUpCleanUp` clears `Partner`, removes the survivor's NewlyEngaged / FirstKiss / FirstRomance / JustMarried /
  WeddingDay / ParentsBlessing buffs and romance topic, and zeroes both Sims' `MiniSimDescription.PartnerSimDescriptionId`.
  Engaged (`Propose`) or steady (`MakeCommitment`): only the bit becomes `BreakUp`, then `ClearPartner()`.
- [verified] the mini partner id is written only as `PartnerSimDescriptionId = other.Id` when `desc.Partner == other`
  (`MiniSimDescription.SetMemberFields` / `AddMiniRelationship`, refreshed on every trip) and zeroed only by
  `BreakUpCleanUp` and the mini ask-to-break-up path.
- [verified] `SocialTest.TestProposeGoingSteady` refuses when either Sim's mini `HasPartner`, and `CanGetMarried` needs the
  target to be the actor's `Partner`. So once the survivor has a mini (any vacation, university, future trip or a move
  between worlds), they can never go steady again, and so never get engaged.
- [verified] states are bit-gated and recomputed only in `LongTermRelationship.UpdateLTR` (on a liking change). EA never
  calls it after the bit swap, so the panel keeps "Fiance(e)" / "Going Steady" with the dead Sim and `AreRomantic` stays
  true for that pair.

## Fix (our own code)

1. Death: a swap of `Urnstone.FinalizeSimDeathRelationships` notes, before EA's body, a partner with `Propose` or
   `MakeCommitment` and no `Marry`. After EA's body, if EA cleared that partnership, it runs EA's own
   `SocialCallback.BreakUpCleanUp` on the survivor and on the dead Sim (what EA does for a spouse) and
   `rel.LTR.UpdateLTR()` for that pair only, so the state becomes EA's own result for the `BreakUp` bit.
2. Load census (1 sim-minute after each world load): for every mini with a partner id, the id is zeroed only when both
   the mini's own Sim and the named partner have a `SimDescription` in this world (`SimDescription.Find`) and the Sim's
   `Partner` is not that partner. **A Sim or partner living in another world (`Find == null`) is never touched**, so real
   cross-world partners keep their id.

Scope: NPC survivors with `deadpartnerid`; household or selected Sims (as the survivor or the mini's Sim) also need
`deadpartneridhh`, because the fix changes their buffs and relationship state. No player order is involved.

Cost: the death hook runs once per death; the census is one pass over the minis with a partner id (a `Find` each).
Unbounded worlds: per-world SimDescriptions only; nothing tied to world size.

## Overlap

- NRaas Overwatch (genealogy cleanup) re-syncs the mini partner id to `SimDescription.Partner` in its own way and also
  clears ids of partners in other worlds; this fix is written from EA's code only and never clears a cross-world partner.
- simler90 core UPDATE242 adds a call into `FinalizeSimDeathRelationships` (`docs/data/mod-method-diff.csv`). Our swap
  wraps whatever body is installed, so with that core mod our steps run after theirs.
- romancestate, affairaccuse and spouseunlink do not touch the mini id.

## Counters

| Slot | Meaning |
|------|---------|
| 13443 | death cleanups, NPC survivor |
| 13444 | death cleanups, household survivor |
| 13445 | census mini ids zeroed, NPC |
| 13446 | census mini ids zeroed, household |
| 13447 | household cases left as EA has them (`deadpartneridhh` off) |
| 13448 | errors |
| 14190 | would: a steady / fiance(e) death EA ended without the cleanup (switch off) |
| 14191 | census would: stale mini ids seen at load (switch off) |

## Proof status

Forced repro `deadpartnerid-force`, queue `tools/harness/queues/force-deadpartnerid-1221.json` (agent step
`deadpartnerid_force`). It makes a steady pair with EA's own methods and calls EA's `FinalizeSimDeathRelationships` on
one of them, in three arms: switch off, on for NPCs, and `deadpartneridhh` on for a household survivor. Counters:
`deadpartnerid_would` (14190), `_fixed` (13443), `_fixed_hh` (13444), `_errors` (13448), in one `deadpartnerid result` log
line per arm. Built from code, not yet run in game. The mini id and census arms below are not in the queue yet.

Earlier plan: Sims A and B plus C in this world.
Make A-B Partner (`modify_relationship`, as the clumsypropose-force repro does), then `MiniSimDescription.AddMiniSim(A)`
and `AddMiniSim(B)` to stand in for a trip. Kill B through `Urnstone.FinalizeSimDeath`. Assert: A's mini
`PartnerSimDescriptionId` non-zero off / 0 on; `SocialTest.TestProposeGoingSteady(A, C)` false off / true on; the A-B
`CurrentLTR` Fiancee or Partner off / EA's BreakUp state on. Census arm: set a mini id by reflection on one Sim, reload,
read `DeadPartnerIdCheck run` (stale count 1 off, 0 on after a minute).
