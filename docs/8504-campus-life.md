# 8504. Campus life: mascot, kegger police, bike racks, study groups (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CampusFixes.cs`, checks in `CampusFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `welcomekitkeep` | on | 72120 / 72121 / 72122 | a welcome kit that fits nowhere goes to the family inventory instead of being destroyed |
| `kegcopjoin` | on | 72123 / 72124 / 72125 | a policeman who joins the kegger is off duty: his visit ends and his car goes |
| `nopolicestation` | on | 72126 / 72127 / 72128 | a town without a police station sends no half-made police visit |
| `bikerackgone` | on | 72129 / 72130 / 72131 | a rack does not keep a place for a bike that is gone or lives elsewhere |
| `groupstudyitem` | on | 72132 / 72133 / 72134 | a Sim in a study group without a smartphone studies with what he has |

72135-72149 are spare.

## welcomekitkeep

- Cause: PlaceWelcomeKit destroys the kit when it cannot be put down; the failure step of the visit then looks for that kit to put it into the family inventory with a notice, finds nothing, and counts it as delivered.
- When: On a tight front yard the mascot visits, and there is no kit and no word about it.
- Fix: the kit is not destroyed when the put-down fails. EA's failure step then finds it, puts it into the family inventory and shows its notice. A kit that fits is put down as before.

## kegcopjoin

- Cause: in both branches where the policeman joins, he becomes a guest and the police situation is never ended.
- When: He and the host keep the role of a police visit until he is deleted, and after a warning the police car stays on the street.
- Fix: after EA's step, when the policeman has joined and the visit has not gone on to the drive back, the police situation ends with EA's own `Exit`: both roles are taken off and the car goes. He stays at the party. EA's end of a kegger sends nobody home who belongs to a service, so once the party is over he is sent home with EA's `MakeSimGoHome` (looked at once an hour; not saved).

## nopolicestation

- Cause: CreateCopAndRoute.Init ends the situation when there is no police station and goes on all the same: no return after Exit; the same lines are in the teen party and the arrest.
- When: EA ends the visit and then sends a policeman and a car whose arrival belongs to nothing any more; the arrest later reads the station that is not there.
- Fix: without a station the visit ends and nothing else runs, in all three situations that have these lines: kegger, teen party and arrest.

## bikerackgone

- Cause: a household bike keeps its place while it is out; if it is sold, destroyed or moves away then, nobody clears the place before the next load.
- When: The rack looks empty and the new bike is parked on the street, or goes into the pocket.
- Fix: when a rack is asked for room, places kept for a bike that no longer exists, or whose home is another lot, are cleared first. A bike of the house that is only out keeps its place. EA still checks that nothing stands there.

## groupstudyitem

- Cause: the choice rolls for a laptop, then for a textbook, and falls to the smartphone without asking whether the item it passed over is all the Sim has.
- When: The Sim sits down with his group and does nothing.
- Fix: when nothing was chosen and the Sim has no smartphone, he takes his textbook, or his laptop if he has a seat. The dice are thrown as before, so Sims with a phone behave as before.

## Overlap

- simler90's core mod changes `CreateCopAndRoute.Init` of the kegger and of the teen party: it drops the station test, so police come to towns without a station. When that mod is there `nopolicestation` stands down for these two and changes the arrest only. Its forced repro calls the shared step directly and works either way.
- The same mod takes the "joins the party" case out of the warning step. `kegcopjoin` then has nothing to do there and still covers the other step.
- `copbreakleave` (docs/964) covers the talk that never starts and docs/587 the missing party in `OnScoldCompletion`; both work together with `kegcopjoin`.
- The juice keg fixes `kegstandself` and `kegstandreset` are in #1708. That branch does not touch the police.

## Looked at and left alone

- "The mascot cannot be called again when a request was never served": no fault. The first request stays with the service until it is served, and every end of a visit takes it off the mascot's own list.
- "Talk to professor at the booth takes the first professor on the lot": two professors on the booth's lot at once are rare, and the action only greets one.
- The keg stand helper who is the Sim himself: #1708.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
