# 2305: an effect with a broken particle count fills the memory (`[EffectCount]`)

2027-01-01, Steam 1.67. Switch `[EffectCount] Enabled=1` in `ts3native.ini`. EA app and disc builds: no address yet, off there.

## 1. The fault [verified: disassembly, two crash stacks, live emitter dumps]
- The effect update `0x8FEF10` sends effects that keep a fixed number of particles alive to `0x8FE010`. It creates
  `round(rate * strength) - alive` new particles in one loop. Rate is `*[desc+0x64]`, strength is emitter `+0x190`.
- When the strength is NaN, the rounding at `0x8FE04D` gives `0x80000000`.
- `0x8FE06A  sub eax, [esi+0x24]` overflows once at least one particle lives. `0x8FE06D  mov ebp, eax` keeps the flags.
  `0x8FE06F  test ebp, ebp` clears the overflow flag, and `0x8FE071  jle` then reads about +2,147,483,647.
- The game creates particles (blocks of 0x34DC bytes) until the address space is full. `0x8FC540` writes to the null block: crash at `0x8FC556`.
- With no particle alive nothing overflows and the loop is skipped. So EA's own code treats a NaN count as "create nothing" in that case.

## 2. The fix
`test ebp, ebp` (2 bytes at `0x8FE06F`) becomes a no-op. The `jle` uses the flags of the subtraction. Every count that does not overflow
gives the same answer as before. The sister loop `0x8FEAB0` compares the count itself and is not affected.

## 3. Proof
- Self-test `TestEffectCount` runs the game's instructions: before the change the count `0x80000000` with one living particle starts the
  loop, after it does not; normal counts answer the same.
- In game, new game in Sunset Valley, camera set high over the town, which opens the map view:

| run | result |
|---|---|
| without the fix, 2 runs | memory 1.7 GB, then about 800 MB more per second, dead after 2 to 3 seconds; both at `0x8FC556` |
| with the fix, 1 run | 30 minutes, memory flat at about 1.6 GB |
| test variant that also logs each broken count, 2 runs | at least 5 broken counts per run, strength NaN, no memory growth, game goes on |

These runs used the clouding development build. With the normal mod build the same steps showed no crash with the switch off or on, so
the broken effect did not appear there.

## 4. Open
- Where the NaN comes from. The emitter's input `+0x170` is NaN already. Our mods set no effect values. [inferred: EA's map view effect]
- How often players meet it. The crash address is not in the reports collected so far.
