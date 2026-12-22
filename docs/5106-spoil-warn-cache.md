# 5106. Spoil hint flag read once (spoilwarncache)

2026-12-22. Built from code; offline checks pass; not yet run in game.

## Cost [verified, decompiled Sim.InventoryEventCallback; script-wide grep]
- For each spoilable added to a selectable Sim's inventory, `Sim.InventoryEventCallback` calls `DeviceConfig.GetProperty("spoilwarning", 0)` (a native options lookup).
- When it reads 0, EA shows the one-time hint, sets the property to 1 and saves the options.
- Nothing else in the scripts reads, writes or clears "spoilwarning", so once it reads non-zero it stays so for the session.

## Fix (spoilwarncache, ON: performance, user rule 12-22)
- Remember a non-zero read (or EA's own write) and skip the lookup afterwards.
- The hint still shows exactly once, from EA's code.
- All Sims (only selectable ones reach the lookup). The hook goes in only when the switch is on at load.

## Counters 44260-44262
| Slot | Meaning |
|---|---|
| 44260 | lookups skipped (flag known set) |
| 44261 | lookups that read non-zero again (switch off) |
| 44262 | errors |

## Proof
- Forced repro `spoilwarncache-force`, queue `force-spoilwarncache-1222.json`.
- Runs only when the hint was already shown on the install (else NOBUG; the options are left alone). EA's callback is called twice on the active Sim with a single serving made for the check (never put in an inventory, destroyed after).
- Not yet run in game.
