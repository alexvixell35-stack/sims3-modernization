# 3207: Loner crowd penalty counts the object's room (lonerroom)

2026-12-22. Decompiled code only. Built, NOT RUN in game. Default ON. Counters 32872-32875 (block `fixes-32872`,
32876-32879 spare). Code: `mods/ts3fixes/src/LonerRoom.cs`, check `LonerRoomChecks.cs`, repro `lonerroom-force`, queue
`tools/harness/queues/force-lonerroom-1222.json`.

## Cause

`Autonomy.CalculateScoreForObjectInteraction(iop, out)` builds an advertising multiplier for Loner actors:
1. start at 1, plus the outdoor trait terms;
2. add `LonerTraitAdvertisingMultiplier` if the Loner's own bed is in the target's room;
3. subtract `min(n * LonerTraitAdvertisingMultiplierForSims, ...Max)` and floor the result at 0.

Here `n` counts the Sims on the **target's lot** whose room equals **`mActor.RoomId`** [verified]. The TunableComment of
`kLonerTraitAdvertisingMultiplierForSims` says "for each Sim in the same room as the object being considered". So every
object on a lot gets the same penalty, and a Loner is never steered away from a crowded room. For a target on another
lot, room ids of two different lots are compared.

## Fix (targeted)

EA's 200-line body is not rewritten. A post-swap takes EA's score and, only for Loner actors whose room differs from the
target's room, counts both numbers in one pass over the target lot's actors (the actor excluded, as in EA). It then
rescales the score by the ratio of the Loner term with the object's-room count to the Loner term EA used. The Loner
term is EA's: 1, the outdoor trait terms and the own-bed bonus, minus the capped penalty, floored at 0.

Every other factor is EA's and is multiplied in after this term, so the result equals EA's formula with the right room,
except in two rare cases that are left as EA computed them:
- the additive party, group and teen-BFF terms that EA adds after the Loner term;
- the check-score part (`ComputeCheckScore`), which EA does not multiply.

When EA's term is 0 there is no ratio, and EA's score stays. The swap runs on whichever thread scores, including the
AutShadow worker; it reads only what EA already reads here. The switch is re-read every 256 calls. No tuning value is
changed.

## Not built, with reasons

- **C3 Loner count memo:** the correction needs the same one-pass count that EA already does, only for Loner actors
  whose room differs from the target's. A per-(lot, room) memo would need a sim-thread test per call. That is not worth
  it for the few Loner Sims; skipped.
- **B3 loyal-dog favourite per search:** dogs only. The answer does not change within a search, and the lookup is one
  relationship scan per pair for LoyalPet dogs. Small gain, no bug; skipped.
- **C3 rain/hail `CreateInstance` per outdoor pair:** the allocation sits inline in EA's body (only in rain or hail,
  only for outdoor non-Sim targets). Removing it needs a rewrite of the method; skipped.
- **C3 snub list `SimDescription.Find` per pair:** a dictionary lookup per snub target; no measurable gain; skipped.

## Switch and counters

| switch | tuning | default |
|---|---|---|
| `lonerroom` | `kLonerRoom` | ON (EA intent per the TunableComment) |

| slot | counter |
|---|---|
| 32872 | scores corrected |
| 32873 | would (switch off) |
| 32874 | Loner pairs seen |
| 32875 | errors (EA's score kept) |

**Risk:** Loners now prefer objects in empty rooms over crowded ones on the same lot. This is the trait's intent, a
visible but small change: the shipped penalty is 0.05 per Sim, capped at 0.2.

## Proof plan

The forced check looks for a lot with an instantiated teen-or-older human (the actor) and an object in another room
whose Sim count differs from the actor's room, starting with the active lot. It gives the actor the Loner trait for the
call when missing (and removes it afterwards), then scores up to 40 of the object's pairs through the swap.

| arm | expected |
|---|---|
| off | `verdict: BROKEN` (would) |
| on | `verdict: FIXED` (corrected) |

`NOCASE` is a setup miss. Not run in game yet.
