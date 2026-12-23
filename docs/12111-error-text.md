# 12111. The text of errors that were only counted (2026-12-23)

Status: built from code, NOT RUN in game. No switch and no new counter: nothing changes in what a fix does.
Source `mods/ts3fixes/src/ErrText.cs`, rules `ErrTextCore.cs`, self-check `tools/selftest/errtext`.

Many of our fixes catch an exception, add one to a counter and go on with EA's way. The counter says that something threw,
not what. **For 13 fixes the first error of each kind now also writes one line to ts3native.log**: switch, exception type,
first stack frame, message.

## Which fixes

A script listed the `catch (Exception)` blocks on main (v0.3.6) that only count: 1,109 places. 132 of them have a counter
that the agent reports by name. Of those, the fixes that did any work in nine recorded play sessions of 2026-12-22 were looked at, 17 of them. Text was added to 13:

`autshadow`, `autunseen`, `deadrefsweep`, `elevatorlightrig`,
`minirelset`, `simresetalarms`, `stairchain`, `stairflow`, `streetparkinglisten`,
`unseenboatgenboat`, `unseenlanesnap`, `unseenoutfitnospin`, `vhomefadewalk` (49 places, and the autonomy shadow run).

Left out (`hookbodies` check): `icecreamdirect`, `mooddrift`, `shore` and `venueintensity`, and the places of the other fixes that
stand in a hook body itself. A changed hook body makes a Sim who was saved inside it start that action again at load,
or breaks its saved locals. A log line is not worth that.

Two of them had errors in those sessions:

| Counter | Errors in the nine sessions | Known |
|---|---|---|
| `autshadow_exceptions` [121] | 162 | not the cause. Most other places of this counter already write a note, and no such note was found in the recorded output, so the likely source is the shadow run itself (`Result.Exceptions`, or a run that ended by an exception, `LastRun` 5), where no text was kept. Three places in hook bodies (`AddHook`, `PushHook`, `MetaHook`) stay silent: errors without a line would come from there |
| `deadrefsweep_refused` [410] | 2 | not the cause |

No cause is fixed here, because none is certain without the text.

## How

- `ErrText(switch, exception)` stands behind the counter in the same catch block. `ResetException` is not written.
- The shadow run partly works on a worker thread, which must not log. `Result.NoteErr` keeps the first text of a run and
  `AutFinish` writes it on the Sim thread, marked `game thread:` or `worker:`. A run that ended with
  `LastRun` 5 gets a line without the exception: the native side has caught it by then.
- Limits: 4 kinds per switch, 60 in all per session. These two numbers are ours; no EA code or tuning gives them.
- Without ts3native, or with `[UserDiag]` off, nothing is written.
- Cost: nothing unless something throws. Save data: none. Unbounded worlds: the table of kinds is bounded by the limits.

## Searched for the same mistake as docs/2179

The game's `Dictionary` throws `KeyNotFoundException` for an absent key, also through `IDictionary`. Reads without a
`Contains` before them, on main:

| Place | Judgement |
|---|---|
| `CloudedIdentityUrn.cs:158` `CiIdleLeft` | a dead alarm handle is answered with the fallback of 24 hours instead of "no idle alarm"; the ghost returns up to a day late. Reach not shown, not changed |
| `CasExitSweep.cs:74`, `CompositorLeak.cs:86` | key taken from the same table just before; throws only if a removal in the loop takes another entry with it; caught per window |
| `OccultFix.cs:269` | safe: asked only for a handle that still has time left |
| `SimResetAlarms.cs:178` | safe: the handles come from the same entry |
| `WishContent.cs:1932` | test code only |

## Test

There is no forced repro: there is no switch to turn off and on. In any session where one of the counters above is not 0,
ts3native.log must hold a line `<switch>: error (counted, once per kind): ...`.
