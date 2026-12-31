# 12629. An architect cannot hand in a renovation after the client had a birthday (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RenoClientBody.cs`, check in `RenoClientBodyChecks.cs`. No tuning file changes, nothing new in a save, no game method hooked.
Bug of the game. Mutation run: skipped.

| Switch | Default | Counters (left without / given the new body / errors) |
|---|---|---|
| `renoclientbody` | on | 121100-121102 |

## What happens

A townie who is not in view does not celebrate a birthday. `AgeUpNpcSituation` destroys the Sim and builds a new one from the same description. `InteriorDesigner.Renovation` keeps the client as a Sim (`mPrimaryClient`, set only when the job is made), so the job holds a destroyed Sim from then on:

- clicking the client: `TestHelper` compares the new Sim with the old one and refuses "Complete Renovation";
- clicking the lot: `TestHelper` reads `Client.InteractionQueue`, which is null on a destroyed Sim.

The listeners that end the job when the client dies or moves away are on the old Sim too.

## The fix

When a Sim gets a body (`kSimInstantiated`), the renovation at that home is looked up. If its client has no body any more, an adult of that household who just got one takes the place, and the listeners for death and moving are added. The same for the second client.

The old Sim no longer knows whose he was, so with two adults of one home rebuilt at the same time the wrong one of the two can become the client. The job can be handed in either way.

Not covered: a job whose client was already lost before the save was loaded.
