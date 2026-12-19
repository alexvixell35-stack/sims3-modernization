# 2107: story progression "Decrease <occult> Population" never runs

Date: 2026-12-19. Static (decompiled scripts, the story progression tuning); built, not run in game. Switch `spoccultremove` (off), counters 10150-10153.

## The bug [verified, decompiled]

Story progression scores every candidate action by applying its `UpdateDemographics` to clones of the demographics and reading how far the total error drops (`Demographics.ScoreAction`: gain × multipliers minus a small random friction; 0 unless above 0). The weighted pick then drops every action under 20% of the best score (docs/588 §1).

The five "Decrease <occult> Population" actions (`RemoveVampires`, `RemoveWerewolves`, `RemoveWitches`, `RemoveFairies`, `RemoveMermaids`) build the prediction with `SimCreationSpec.MakeFromSimDescription(sim)`, which copies the Sim's occult flag, and never clear it. `Modify(sim, spec)` takes the occult Sim out of the population demographic and puts it back as an occult, so the predicted error equals the current error and the action scores 0 (or a friction-sized crumb that the 20% cut drops).

- EA's own siblings show the intent: every `Add*` occult action sets the flag on its spec (`IsVampire = true` ...), and `RemoveRoommate` clears its flag (`IsRoommate = false`).
- The live tuning lists these actions as the `Decrease` answer of `Vampire_Population` and the other occult demographics, so an occult share above the tuned curve is never brought down.
- Same actions: `IsValid` only tests that a Sim was picked. The round yields (`Simulator.Sleep(0)`) about 50 times between the pick and `Execute`; a Sim that dies, leaves or is cured in that window reaches `UpdateDemographics` with a null spec (NullReferenceException in the demographic's `Remove`; the story task catches only `ResetException`) or `Execute` with a null Sim.

Player view **[inferred]**: in a long game with Late Night, Supernatural or Island Paradise, NPC vampires, werewolves, witches, fairies and mermaids only ever grow in number from story progression.

## The fix (`spoccultremove`, off)

- `UpdateDemographics` of the five actions predicts the Sim without the occult (one spec per demographic, as EA's `Add*` do); a Sim that is gone predicts nothing, as `RemoveRoommate` does.
- `IsValid` also requires the Sim to exist, to still have the occult and not to be a played Sim (`Fixes.IsPlayerDesc`); EA's picker already skips the active household, so this only catches a household switch inside the round.
- `Execute` stays EA's. Switch off: EA's bodies run, counted in [10151].
- No household or save-data path of its own: the actions only ever target NPC households, and the fix refuses played Sims, so no `hh` twin.

Results differ from EA on purpose: these actions now compete with the others on their real gain, so story progression can cure NPC occults when the share is above the curve. The off-world vampire cure this makes reachable leaves the vampire trait unless `occultoffworld` (docs/2094) is on.

## Mods

- simler90 UPDATE242 keeps EA's bodies of these methods (decompiled and compared).
- NRaas StoryProgression turns EA's story progression service off and uses its own scenarios, so these hooks never run with it installed.

## Counters

[10150] fixed predictions (on), [10151] EA predictions (off), [10152] actions refused by `IsValid` (Sim gone, cured or played), [10153] errors. Block 10150-10199 (`fixes-10150`), the rest spare.

## Proof

- Offline: `node tools/selftest/spoccultremove/run.ts` (prediction, flag, validity rules).
- In game (not run): repro `spoccultremove-check` reads the hooks (10/10) and counters back; live case in its note.
