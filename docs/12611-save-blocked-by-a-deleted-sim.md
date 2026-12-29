# 12611. Saving blocked by a deleted Sim (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SaveUnlock.cs`, check in `SaveUnlockChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `saveunlock` | on | 120948-120950 |

Births, birthdays, the time portal, the sculpting station and others call `Gameflow.DisableSave(this)` while they run. Many of them call `EnableSave` only at the end of `Run`, which a reset skips. EA is prepared for that: `Gameflow.IsSaveDisabled` drops a lock whose action is no longer in the queue of its Sim.

It asks `instanceActor.InteractionQueue` for that without a check. `Sim.Dispose` sets that queue to null, and the lock still names the Sim. So when a Sim is deleted in the middle of such an action, `IsSaveDisabled` throws a NullReferenceException, and does so on every call after it, because the lock stays in the list. `OptionsModel` (save, save as, quit) and `PassportModel` ask it. simler90's core has the same code.

Fix: before EA's method runs, locks whose Sim has no queue any more are dropped with EA's `EnableSave`. All other locks are EA's business as before.

How often a Sim is deleted in such a moment is not known; no player report was looked for. The `resetSim` command does it to every Sim without a home (docs/12610).
