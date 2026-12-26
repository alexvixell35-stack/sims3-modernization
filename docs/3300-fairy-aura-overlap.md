# 3300: A fairy aura's exit strips the effect another fairy's aura still gives (`fairyauraoverlap`)

Status: decompiled and tuning read, built, NOT RUN in game. Branch `fix/fairyauraoverlap`. Counters 33400-33402 (block 33400-33409).

## Bug (verified in code and tuning)
- `BuffFairyAuraProjecting.BuffAuraInstanceBase.OnAddition` makes a `ReactionBroadcaster` with `kFairyAuraParams` (radius 7 m,
  `PulseRepeatTime` 20 sim minutes, `ReactOnRepeatedEntry` True). Its enter callback gives Sims in range the matching effect buff
  (`FairyAuraEffectCreative` / `Mind` / `Soothe`); its exit callback does `sim.BuffManager.RemoveElement(BroadcastedBuff)` with no test.
- `ReactionBroadcaster.PulseSims` calls the exit callback for a Sim that left the range, and `Dispose` (the fairy's aura ends) calls it
  for every Sim it holds.
- Two fairies projecting the same aura with a Sim in both: when the Sim leaves one of them, or one aura ends, the buff goes although the
  other aura still covers the Sim. The other broadcaster gives it back only on its next repeat pulse, up to 20 sim minutes later, so the
  moodlet and its skill-gain or mood effect drop out for that time.

## Fix
`fairyauraoverlap` (tuning `kFairyAuraOverlap`, default ON: EA logic fix). Hook on `BuffAuraInstanceBase.OnExitBroadcastCallback`,
installed only when the switch is on at load. Before EA's removal: when the Sim holds the effect buff and another projecting instance
of the same aura (not this one, not on the Sim itself) currently holds the Sim (its broadcaster's `SimsAlreadyConsidered`, which with
`ReactOnRepeatedEntry` True holds exactly the Sims inside), the buff stays. That other aura's own exit removes it later as EA does.
Every other case runs EA's body. All Sims (no fake, no save data, no tuning change).

Not changed: the enter callback's null test (`sim == null || ...` then `sim.BuffManager`) is reached only with a non-null Sim from
the broadcaster, so it never throws in practice.

Counters: 33400 kept, 33401 would (switch off: EA removed it), 33402 errors.

## Efficiency
No efficiency change. The hook adds one pass over the world's Sims (three buff lookups each) per aura exit of a Sim that holds the
buff; exits happen once per Sim leaving a fairy's range.

## Proof
- Self-check `Ts3Fixes.Fixes.FairyAuraOverlapCheck("run")`: pure rows and the live auras.
- Forced repro `fairyauraoverlap-force` (queue `force-fairyauraoverlap-1222.json`): two NPCs get EA's Creative aura through
  `BuffManager.AddElement`; a third NPC gets EA's effect buff and is put into the second aura's held set; then the first aura's own
  exit callback runs for it. Off: the buff is removed (would 33401). On: it stays (33400). Everything is undone after the read.

## Pre-mortem
- A stale held set (the other aura's Sim also left but that broadcaster has not rescanned yet): its own exit runs on its next scan
  and removes the buff then.
- Overlap: `fairyauratimer` is a different bug; `skillgainmult` (docs/2950) changes the aura's skill multiplier, not its presence.
  No NRaas or other third-party code used.
