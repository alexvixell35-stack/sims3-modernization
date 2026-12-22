# 2545. After a death the survivor is still a couple with the dead (deadpartnerid, 2026-12-22)

Status: built from code, NOT RUN in game in this form. Switches, all default on: `deadpartnerid` (tuning `kDeadPartnerId`), its
household twin `deadpartneridhh` (`kDeadPartnerIdHousehold`) and `deadpartneridload` (`kDeadPartnerIdLoad`) for what older deaths
left in the save. Source `mods/ts3fixes/src/DeadPartnerId.cs`, check `Fixes.DeadPartnerIdCheck run|result`.

## Cause [verified, decompiled]

`Urnstone.FinalizeSimDeathRelationships` ends the partnership of the dead Sim by one interaction bit: married, `Marry` goes and
`Divorce` comes; engaged, `Propose` goes and `BreakUp` comes; steady, `MakeCommitment` goes and `BreakUp` comes.

1. **The bits of the earlier steps stay.** Going steady sets `MakeCommitment`, a proposal `Propose`; the wedding
   (`SocialCallback.OnMarried`) adds `Marry` and removes neither. Every bit change works out the state anew
   (`RemoveInteractionBit` and `AddInteractionBit` call `UpdateLTR`), and "Fiance(e)" is asked before "Ex Spouse". So the widow
   becomes the fiance(e) of the dead spouse, with the "engaged" event, the topics "Announce Engagement" and "Getting Married" and
   tears of joy for a Dramatic Sim. An engaged survivor who was steady before becomes "Partner". The romance still counts as
   active (`GetActiveRomanceCount` does not ask who is dead), so the next one starts as cheating and the new partner can accuse
   her; a revived spouse can never be proposed to again. EA's break-up socials take all three bits away; only death does not.
2. **No clean-up for engaged and steady couples.** Only the married branch runs `SocialCallback.BreakUpDescriptionsShared`, whose
   `BreakUpCleanUp` removes the couple's moodlets and romance topic and zeroes both Sims'
   `MiniSimDescription.PartnerSimDescriptionId`. That id is refreshed on every trip and zeroed nowhere else, and
   `SocialTest.TestProposeGoingSteady` refuses when either Sim's mini `HasPartner`: the survivor can never go steady again.

An earlier version of this page said the state is not worked out anew at a death. That was wrong: a couple with one bit only
ends as "Ex", which is what the forced run of 2026-12-21 showed.

## Fix (our own code)

- **Death:** before EA's body the bits of the earlier steps go. The state does not change by that (Spouse or Fiance(e) is still
  there), so EA's own steps then lead straight to Ex Spouse or Ex. After it, EA's `BreakUpCleanUp` runs for both.
- **Load** (`deadpartneridload`, once, one sim-minute after a world load):
  - couples: `Divorce` or `BreakUp` is set, `Propose` or `MakeCommitment` too, `Marry` is not, one of the two is dead and no
    playable ghost, and neither is the partner of the other. Only an unfinished death step leaves that, so nothing is guessed. The
    two bits go; EA works out the state. Nothing that still exists is ended: the death did that.
  - a mini partner id is zeroed only when both Sims have a `SimDescription` in this world and are not partners. **A Sim or partner
    living in another world is never touched**, so real cross-world partners keep their id.

NPC survivors need `deadpartnerid` or `deadpartneridload`; household and selected Sims `deadpartneridhh` as well. No player order is
involved. Cost: once per death; at load one pass over the graves and one over the minis with a partner id.

## Overlap

- **simler90's core** replaces the death method and takes all couple bits away itself. The death step is not patched beside it
  (`DpiCoreMod`, one line in the applied log); the load step runs and finds nothing in saves played with it.
- `affairaccuse` (docs/2084) lets an accusation through while the betrayer has more than one active romance and counts the living
  only; the two fixes do not need each other.
- A partner who left town or died abroad is not handled here: his Sim is not in this world.
- NRaas Overwatch re-syncs the mini partner id in its own way and also clears ids of partners in other worlds.

## Counters

| Slot | Meaning |
|------|---------|
| 13443 | death cleanups, NPC survivor |
| 13444 | death cleanups, household survivor |
| 13445 | census mini ids zeroed, NPC |
| 13446 | census mini ids zeroed, household |
| 13447 | household cases left as EA has them (`deadpartneridhh` off) |
| 13448 | errors |
| 14190 | would: a death EA ended with bits left or without the clean-up (switch off) |
| 14191 | census would: stale mini ids seen at load (switch off) |
| 14192 | couples an older death left in the save, seen at load (switch off) |
| 14193 | of these repaired |

## Proof status

Forced repro `deadpartnerid-force`, queue `tools/harness/queues/force-deadpartnerid-1221.json` (agent step `deadpartnerid_force`):
a couple with the bits of its whole history is made with EA's methods and EA's `FinalizeSimDeathRelationships` runs on one of
them. Three arms: switch off (NPC couple, married), on (the same), household survivor (engaged). EA's core: off Fiancee, romance
active, `BROKEN`; on ExSpouse, no romance, `FIXED`; household Ex. With simler90's core both arms read ExSpouse with would 0 and
fixed 0, so the repro does not apply there. `deadpartneridload-force` (same queue) lets the load step look at a couple EA's death step
left: off still Fiancee, on ExSpouse. Built from code, not yet run in game.
