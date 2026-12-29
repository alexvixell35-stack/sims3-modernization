# 12610. Workers after a reset (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ServiceReset.cs`, checks in `ServiceResetChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. Reported by a player: "resetting service Sims makes them stop working", bouncers and bartenders too.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `resetjobdrive` | on | 120940-120942 |
| `resetworker` | on | 120944-120946 |

## The drive to work is a motive

A maid cleans because `MaidSituation.Cleaning.Init` creates the motive `BeMaid`. Repairman, butler, babysitter, hired bartender, dancer, resort staff and time traveler work the same way. A role Sim (bartender, bouncer, merchant) gets the motives of its role from `Role.StartRole`, and its needs are frozen for the shift.

`Motives.RecreateMotives` removes every motive and makes only the ordinary ones again. The job goes on, but nothing makes the worker do it. EA's `resetSim` command calls it for each Sim that has a home. Mods that reset a Sim can call it too: NRaas does it for the butler and then sets his motives again.

`resetjobdrive`: for a Sim who is at such a job, the work motives that were there before are created again, and needs that were frozen are frozen again at their value. Sims who are not at work are left to EA.

## The command deletes workers

`Commands.ResetSim` destroys every Sim whose `LotHome` is null. That is every service Sim and every role Sim without a house. The service situation then ends. For a role, `RoleManager` drops the Sim from the role on a later round and looks for another. A role Sim who has a house is put at home in the middle of the shift.

`resetworker`: a Sim at work is reset where she stands, with `RecreateMotives` and `SetObjectToReset`, as the command does for a Sim with a home. All other Sims of the same command go EA's way, homeless ones who are not at work included.

After any reset of a role Sim at work her queue is empty. EA gives a bartender the start of her role again only when she is on another lot (`Bartending.Bartender.SimulateRole`). With `resetworker` she gets `PushRoleStartingInteraction` a Sim minute later, the call EA makes at the start of the shift. At once does not work: during the reset the bar still names her as its bartender, and `Tend` refuses anybody while it has one (seen in the first game run).

The timers of service jobs that a reset on the street deletes are `serviceleave` (docs/564).

Hooks: `Commands.ResetSim` is new. `RecreateMotives` and `SituationComponent.OnReset` are shared with `seasonlistener` and `serviceleave`; their released bodies are kept as `RecreateHook_v037` and `ResetHook_v037`.

Left open: a service Sim who is reset while still on the way to the house ends the visit (`RouteToLot.OnRouteFailed` exits when it may not wait). She can be called again.
