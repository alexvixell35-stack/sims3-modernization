# 7903. Pinball after a reset, and a search loop without a pause (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RestFixes.cs`, checks in `RestFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `pinballreset` | on | 67150 / 67151 / 67152 | a reset at a pinball machine leaves no music and no old player behind |
| `panicswimyield` | on | 67153 / 67154 / 67155 | a swimmer of the lifeguard survey lets time pass while it looks for a place |

67156-67169 are spare.

## pinballreset

- Cause: PinballMachine.Play stops its sound and clears the players only at the end of Run.
- When: A reset skips that. The next single player is added at the end of the list and EA takes the first entry, the old one. EA compares the balls of that record with zero after taking one off, so a used-up record goes below zero and the game never ends by itself.
- Fix: the clean-up stops the music. A single player who has just sat down gets a fresh record; older ones are dropped. A game for two is left alone. Both store machines have the same code and the same fix.

## panicswimyield

- Cause: Lifeguard.PanicAttack.Run loops until a time is up, and a failed plan does not take any time.
- When: No clock tick, no end: the game hangs. This is the same shape as Shoot B-roll (docs/7900).
- Fix: a second search by the same Sim in the same tick sleeps one tick first. The loop then ends when EA's own time is up.

## Overlap

- The pinball fixes on master (`Dispose` of both machines) hook another method.
- simler90's core mod (version 242) changes none of the methods hooked here.

## Looked at and left alone

- The sweep went over every loop in EA's code that waits for an exit reason, plans a route or searches for a place, and yields only inside a branch: 11 hits. Sandbox, horse jumping, training posts, run around, egg hunt, bathtub, phone and the two routing classes end or yield on every path. Shoot B-roll is fixed in docs/7900, this one here.
- Bar stools: read, no new fault. The open points of the class are on master (`doorseat` and others).
- Story progression's celebrity levels (demographic and action): read, no fault found.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
