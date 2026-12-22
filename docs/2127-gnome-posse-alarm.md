# 2127. Magic gnomes: one more "posse up" alarm chain per restart, and the chance used as the delay (gnomeposse, gnomepossedelay, 2026-12-22)

Status: built from code, NOT RUN in game. Switches `gnomeposse` (tuning `kGnomePosse`) and `gnomepossedelay`
(`kGnomePosseDelay`), both default ON because they restore EA's intended behavior. Source
`mods/ts3fixes/src/GnomePosse.cs`, checks `Fixes.GnomePosseCheck` and `Fixes.GnomePosseDelayCheck` (`run|result`).

## EA's defects

- [verified, decompiled `MagicGnome`] `OnStartup` arms the roll once: if `sPosseUpAlarm` is invalid, it adds a
  `PosseUp` alarm after `kPosseUpCooldown` + rnd(-0.5, 0.5) days, `AlwaysPersisted`. `PosseUp` always ends by arming
  itself again on the active household's home lot, also `AlwaysPersisted`. Nothing removes a chain.
- `sPosseUpAlarm` is a plain static; `sSpawnToddlerAlarm`, one line above it, is `[PersistableStatic]`. After a game
  restart the static is invalid while the saved chain lives, so the first gnome to start up adds another chain. The
  number of chains grows by one per play session on a save. (`gnomeposse`)
- `PosseUp` re-arms with `kChancePosseUp` (0.1, the chance of the roll) as the base delay in days. The tunable meant
  for it is `kPosseUpCooldown` (1, "Number of days until we should try to posse up again"), which `OnStartup` uses. The
  roll therefore runs every -0.4 to 0.6 days instead of 0.5 to 1.5. (`gnomepossedelay`)
- In game [inferred from the code]: gnome gatherings on the home lot get more frequent with every play session, and
  the saved alarm count grows.

## Fix

- `gnomeposse`: at world load finished, the alarms whose callback is `MagicGnome.PosseUp` are listed over the global
  and the lot alarm managers. One is kept and its handle stored in the static; the rest are removed with EA's
  `RemoveAlarm`. The static is reset at world quit, so a handle of another save cannot block the first arm.
- `gnomepossedelay`: swap of `PosseUp`. EA's body runs unchanged; then the alarm it armed is moved by
  (`kPosseUpCooldown` - `kChancePosseUp`) days with EA's `UpdateAlarmTime`. EA's random part stays; no tuning value is
  changed. Gameplay change, stated plainly: the gathering roll runs about once a day, as tuned, instead of several times.

Nothing new is saved. On a 4x or streamed world the load step is one pass over the alarm managers of loaded lots.

## Counters

| Slot | Meaning |
|------|---------|
| 47030 | gnomeposse would: switch off, extra or unlinked chain at load, or static set at quit |
| 47031 | load steps that put the chain in step |
| 47032 | extra chains removed |
| 47033 | static reset at quit |
| 47034 | gnomeposse errors |
| 47036 | gnomepossedelay would: switch off, re-armed with the chance as the delay |
| 47037 | re-arms moved to the cooldown |
| 47038 | gnomepossedelay errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, swap-stack-audit, queue dry-runs.

- `gnomeposse-force` (queue `force-gnomeposse-1222.json`): PosseUp alarms are added the way `OnStartup` adds them until
  two chains are live, the static is cleared, the load step runs. Off: 2 chains (BROKEN). On: 1 (FIXED).
- `gnomepossedelay-force` (queue `force-gnomepossedelay-1222.json`): EA's `PosseUp` is called once; the days left on the
  alarm it armed are read. Off: under 0.61 (BROKEN). On: 0.49 or more (FIXED).

Overlap: docs/587 lists "MagicGnome PosseUp ... chance" for the roll itself only. #1094 (stray gnome clouding) is
another thing.
