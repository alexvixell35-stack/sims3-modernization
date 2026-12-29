# 12611. Saving blocked by a deleted Sim (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2281a). Source `mods/ts3fixes/src/SaveUnlock.cs`, check in `SaveUnlockChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `saveunlock` | on | 120948-120950 |

Births, birthdays, the time portal, the sculpting station and others call `Gameflow.DisableSave(this)` while they run. Many of them call `EnableSave` only at the end of `Run`, which a reset skips. EA is prepared for that: `Gameflow.IsSaveDisabled` drops a lock whose action is no longer in the queue of its Sim.

It asks `instanceActor.InteractionQueue` for that without a check. `Sim.Dispose` sets that queue to null, and the lock still names the Sim. So when a Sim is deleted in the middle of such an action, `IsSaveDisabled` throws a NullReferenceException, and does so on every call after it, because the lock stays in the list. `OptionsModel` (save, save as, quit) and `PassportModel` ask it. simler90's core has the same code.

Fix: before EA's method runs, locks whose Sim has no queue any more are dropped with EA's `EnableSave`. All other locks are EA's business as before.

How often a Sim is deleted in such a moment is not known; no player report was looked for. The `resetSim` command does it to every Sim without a home (docs/12610).

## Result (2026-12-29, run solo-2281a)

Sunset Valley, simler90's core in the game, switch off then on in one load, no error of the fix.

| | Off | On |
|---|---|---|
| save check after the Sim was deleted, asked twice | NullReferenceException both times | free both times |
| save check while the action of a Sim in the world holds a lock | blocked | blocked |

Real: EA's lock, EA's deletion of a townsperson, EA's `IsSaveDisabled`. Simulated: the locked action was made but did not run. No game was saved, and the save button was not pressed.
