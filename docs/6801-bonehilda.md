# 6801. Bonehilda: dismissal, lost coffins, dead situations (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Bonehilda.cs`, checks in `BonehildaChecks.cs`.
Each fix has its own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes.
All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `bonehildastayin` | `kBonehildaStayIn` | on | 57020 / 57021 / 57022 |
| `bonehildadismiss` | `kBonehildaDismiss` | on | 57023 / 57024 / 57025 |
| `bonehildaorphan` | `kBonehildaOrphan` | on | 57026 / 57027 / 57028 |
| `bonehildasituation` | `kBonehildaSituationEnd` | on | 57029 / 57030 / 57031 |

57032-57039 are spare.

## bonehildastayin

An active coffin with Bonehilda inside runs an alarm: five hours of rest, then a look around every five minutes. Dismissing her in
that time makes the coffin inactive and stops there, because no Sim is out. The alarm goes on, and neither `CheckForSpawn` nor
`SpawnBonehilda` tests the active flag. The next dirty plate brings her back.

Fix: the alarm ends when the coffin becomes inactive, by dismissal or by a reset, and an inactive coffin sends nobody out (this also
covers saves with the alarm still running). A reset that makes the coffin inactive now also puts its candles out, as EA does on
dismissal.

## bonehildadismiss

"Dismiss" is offered whenever she is out. Its `Run` starts with `SetCoffinActive(false)`, which refuses a coffin that is already
inactive. That state is reached by the bug above, or when her walk back is cancelled or reset. "Awaken" is hidden too, so nothing in
the menu gets her back. Only her own roam alarm (four hours without work) does.

Fix: the coffin is marked active again right before EA's `Run`, so EA's dismissal runs in full, animation and walk back included.

## bonehildaorphan

`ReturnToBox` and `FindBonehildaCoffin` look for her coffin on the lot she stands on. When the coffin is gone (household moved, lot
replaced or bulldozed, sold after a reset freed it), she stays for good. `mRoamAlarm` also keeps its spent handle, so the alarm is
not armed again. While she is out and nothing was reset, Buy mode refuses to pick the coffin up because she uses it, so the reach is
medium.

Fix:

- Her check for work (every three minutes) and her roam alarm look for the coffin on her lot, then anywhere, inventories included.
  When it is elsewhere she returns to it through EA's `BonehildaReturnToCoffin`, which fades her out when the walk fails.
- With no coffin left she leaves the world the way EA's walk back ends, and her description leaves the service household.
- EA deletes her check for work at any reset of hers. It now outlives a reset, so she still goes home afterwards.
- A packed coffin sends nobody out.
- At load, a Bonehilda in the service household that no coffin in the world or in an inventory knows is removed, with or without
  a Sim in the world. This is certain: only a coffin makes a Bonehilda, and it keeps the reference. It is skipped on vacation and when
  `cloudedborn` leaves lots unloaded, because a missing coffin proves nothing there.

## bonehildasituation

`SpawnBonehilda` creates a root `BonehildaSituation` for every outing. `OnParticipantDeleted` is empty and nothing calls `Exit`, so
`Situation.sAllSituations` gains one entry per outing, each holding a destroyed Sim. EA walks the list at build mode exit, household
switch, age-up and parties, and root situations are saved.

Fix: the situation ends when its Bonehilda is destroyed. The hook is on EA's `Situation.NotifyParticipantDeleted`, which `Sim.Dispose` calls for every
situation. Until 2026-12-23 it was on the empty `OnParticipantDeleted`; `Patch` refuses empty bodies (docs/293), so that hook never went in. At load, situations whose Bonehilda is gone are ended.

Siblings, all root situations with an empty `OnParticipantDeleted`: `AgeUpNpcSituation`, `ImprovedProtestSituation` and
`OrientationSituation` end themselves in their last state; `TestSituation` is debug only. Bonehilda's was the only one with no `Exit`.

## Works with

- `DeadRefsPin` hooks `SpawnBonehilda`; no shared method.
- Lead A24 (chat with Bonehilda) and the other Supernatural fixes of the same day are in their own branches; no shared method.
- The current simler90 core mod (242) leaves every hooked method as EA has it (bodies compared).
- Larger or streamed worlds: the search is by class over all loaded objects; coffins are few.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force` (`ForceBonehildaHandlers.cs`).
A step buys the coffin. In all but the first the active Sim wakes Bonehilda with EA's Awaken.

| Repro | What it does |
|---|---|
| `bonehildastayin-force` | A coffin that looks for work is made inactive, as Dismiss does. |
| `bonehildadismiss-force` | Dismiss is ordered while she is out and the coffin is inactive. |
| `bonehildaorphan-force` | Her coffin is destroyed, then EA's `ReturnToBox` runs. |
| `bonehildasituation-force` | She is destroyed as at the end of her walk back; counts the situations left. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes the changes back. The
repairs at load are not forced.

Repro built, not yet run in game.

Run r22-q2 (2026-12-22): `bonehildastayin-force` BROKEN off, FIXED on. The other three stopped: EA refused the Awaken order of the active Sim. The reason is not
known; `AddNext` does not tell it, and EA's tuning allows every lot and every age from child up. The step now asks EA's test for the active Sim, then for his
household and the idle people of the town, takes the first who may, and prints each refusal with its reason. It waits until she is out. Not run since.
