# 965. Situation stuck-state scan: leads not fixed in docs/964

Status: static only (decompiled code, `tools/static/situ-stuck-scan.py`, run logs), 2026-12-04. Nothing built here.
The fixes and the rule are in docs/964.

## 1. Scan leads (rule 1 hits not fixed)

| state | what the scan / read shows | why not fixed now |
|---|---|---|
| `TimeTravelerSituation+WaitToRoute` | `TimeTravelerAppear` pushed with a null failure; a failed appear leaves the traveler in WaitToRoute | its unsummoned branch is moved on by the player's time portal (`TimePortal` → `OnAppearComplete`); a watch would need a "pushed" flag. Next: arm only when Init pushed |
| `MaidSituation+QuitCauseOfBonehilda` | quit and drive-away pushed with no callbacks | `EndService` runs in Init before the pushes; not read whether that exits the root (inferred: yes) |
| `HolographicProjectionSituation+Happening` | `Happening` pushes with no callbacks | the root has its own Exit paths (lines 258 / 267); not read in full |
| `VisitSituation+ArrivedOnLot` | "Ask to Go Inside" offered to the hosts with no callbacks | autonomous offer; the visit's own leave / greet paths move it on (by design, inferred) |
| `PlayTagSituation+Playing`, `MascotIntroSituation+MascotGoInside`, `PoliceSituation+LectureSim`, `CaughtSituation+MakeArrest`, `ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice`, `SocialWorkerPetPutUpSituation+RouteToLot`, `VisitSituation+HostOutside`, `AgeUpNpcSituation+GoHome` | one callback-less push next to a push with a real failure handler | the other push's handler moves the state on; low risk |
| 115 other rule 1 states | every push has a real failure handler | none |

## 2. Other shapes looked at

- **DeleteOnReset alarms owned by a Sim** (70 sites in the 92 files with situation states, e.g. service "waiting to leave" alarms on
  `parent.Worker`): `GameObject.DoReset` clears only the Sim's *current lot* `AlarmManager`, and situation alarms live in
  `AlarmManager.Global` (`Situation.AlarmManager => AlarmManager.Global`), so a Sim reset on a lot keeps them. Only a
  reset on the world lot (whose manager may be the global one, not checked) could drop them. Not a confirmed bug.
- **Root situations ignoring a deleted key Sim** (empty `OnParticipantDeleted`): AgeUpNpcSituation, Bonehilda, Picnic
  (picnicexit, docs/645), BodySculptor, ImprovedProtest, Orientation, Test. AgeUpNpcSituation's GoHome push has a
  failure handler (`Parent.Exit`) and `Sim.Destroy` disposes the queue after `NotifyParticipantDeleted`, which fires it,
  so its stale-situation case ("IsAgingInProgress forever") does not happen from deletion. Others not read.
- **Run-end invariants** (docs/918, 1,105 runs): no situation state among the stuck heads. The top stuck rows are
  `Go Home` (35 rows / 23 runs, 29 / 17 routing-still), `Meet Up` (11 / 6, 14 / 9), `Go to Lot` (12 / 10); mostly pets
  in `PetStandingPosture` and the off-world lot, the docs/601 / unseen fallback family, not situations.
- **Rabbit holes, careers, car pools**: covered by existing switches (`rabbitholedirect`, `leavejobdispose`,
  `rhexitshare`, `promcarpool`, `carpoolschoolskip`, post/carpool-1202); not re-audited here.
