# 8705. The bonus of the Eternally Faithful reputation (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FaithfulLiking.cs`, checks in `FaithfulLikingChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `faithfulliking` | on | 74150 / 74151 / 74152 | Sims with a fitting trait grow to like an Eternally Faithful Sim faster, as tuned |

74153-74179 are spare.

## faithfulliking

- Cause: EA tuned a bonus of 1.5 on the liking gained with an Eternally Faithful Sim and a list of seven traits for it, but no code reads either of the two.
- When: A Sim keeps to one partner until the reputation Eternally Faithful. Family-Oriented, Good, Easily Impressed, Flirty, Friendly, Hopeless Romantic and Neurotic Sims should warm to him faster; nothing happens.
- Fix: where a conversation changes the liking, the tuned multiplier counts as one more of EA's multipliers there. Conversation takes the best of them (Charismatic, Just Married, small talk) and not their product, so this does too. Losses are not made bigger. Presents, decay and other changes outside a talk are as before.

## Overlap

- `ltrtraitmult` (open PR) corrects trait multipliers one level deeper, in `UpdateLiking`; the two add up as EA's own do. `repsocialeff` restores another part of the reputations, the effect of romantic socials.
- docs/data/mod-method-diff.csv lists no change to `UpdateLikingFromSTC` for simler90's core mod.

## Looked at and left alone

- All tunables of the Generations classes were checked for values that no code reads. Three more turned up: a second broadcaster for the seesaw, the time to make an Imaginary Friend's offspring in the lab, and a learning multiplier for Natural Born Performers. None of them says clearly enough what it was for.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
