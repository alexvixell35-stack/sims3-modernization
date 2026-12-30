# Frida "Unable to resolve strcspn" at attach, and a stale read-back (2026-12-20)

Job `gapa2-holidaylights`, chain `gapa2-lights7-1220b`, EA laptop, 13:04Z 2026-12-20. The game never reached the menu; the
triage pack still said `readback: ok`.

## What happened

Probe log (`probe-out/queue/clouding-gap-a2-lights7-rerun1-1220-2026-12-20-gapa2-holidaylights-probe.log`), 11 s after
`EALauncher.exe` was started:

```
Frida-CRITICAL **: ... frida-helper-backend.vala: line 88: uncaught error: Unable to resolve "strcspn" from "api-ms-win-crt-string-l1-1-0.dll"
GLib-GIO-CRITICAL **: GTask Frida.WindowsHelperBackend.inject_library_section ... finalized without ever returning
```

No probe line follows: `frida.attach` never returned. 60 s later queue.ts: `Sims3Launcher.exe process gone for ~60 s
(fail-fast guard)`.

## Cause

- **Verified:** the error comes from Frida's own injector (`frida-helper-backend`, `inject_library_section`), not from
  any script of ours: nothing under `tools/` names `strcspn` or `api-ms-win-crt` (grep), and `agent.js` was never
  loaded (no `attached` line).
- **Verified:** Frida did not change: Python `frida` 17.25.1 / `frida-tools` 14.11.0, files dated 2026-11-02; the daily
  tool update does not touch them. Earlier EA launches today attached with the same version.
- **Verified:** `api-ms-win-crt-string-l1-1-0.dll` resolves to `ucrtbase.dll`; this python (ucrt-linked) shows it in
  its Toolhelp module list (ts3probe self-check). `SysWOW64\gdi32full.dll` and `combase.dll` name ucrtbase in their
  imports (string grep), so a GUI process loads it early, not at creation.
- **Inferred (not proven):** a start-up race. `launch()` polls `frida.attach(GAME_EXE)` every 0.5 s; this time it
  caught `Sims3Launcher.exe` before its loader had mapped ucrtbase (process just created, possibly still suspended by
  the EA app), so the injector could not bind the agent's CRT import, and the attach hung. One hit in hundreds of EA
  launches: one-off, not persistent. Not confirmed with a debugger (that would mean touching a running game).

## Fix

A. `tools/probe/ts3probe.py` `launch()`: before `frida.attach`, `wait_for_crt(pid)` polls the target's Toolhelp32
module list until `ucrtbase.dll` is in it (100 ms tick, at most `TS3_CRT_WAIT_S`, default 10 s), then attaches. On
timeout it attaches anyway (old behaviour) and logs it; a wait > 0 is logged too, so the next runs show whether the
window is real. Self-check: ready at once, ready after two polls, timeout = -1, live read of python's own modules.

B. `tools/harness/triage-pack.ts` `readback()` (Lenovo chain line only; master has no triage-pack): `ok` needed only
no mismatch, so a job whose game never started (queue.ts `logVersionGate` never ran, `buildCheck.logVersion` unset)
passed with the previous game's log. Now: a pinned version without `logVersion`, or a kept ts3native.log whose first
line (`ts3native <ver> <local date time>`) is older than the job start, is `readback: STALE-LOG ... game did not
start`, needs an agent. Self-check cases for both.

## Pre-mortem

- ucrtbase never shows in the list for a target (other exe, Toolhelp refused across bitness): every launch waits 10 s
  and then attaches as before. Cost 10 s, no new failure; the log line makes it visible.
- Toolhelp snapshot of a starting process fails (`ERROR_BAD_LENGTH`): returns `[]`, keeps polling; never raises.
- Early hooks lost by attaching later: the wait ends at the poll after ucrtbase maps (ms), before the menu; agent.js
  hooks nothing that runs before gdi32full loads.
- Stale-log check false positive: a job without a version pin, or vanilla (`buildCheck` absent), is unchanged; local
  clock vs UTC handled by parsing the log time as local time on the same machine.
- A hung `frida.attach` for another reason still hangs until queue.ts's 60 s guard; not addressed here.

## Static review

- `wait_for_crt` runs only in `launch()` (EA, direct and Steam paths), not in `frida_attach()` after a rewind (the game
  is long past start there).
- `get_process` raises `ProcessNotFoundError` before the start, caught by the existing loop: same 0.5 s poll, same 60 s
  budget plus at most 10 s wait.
- 32-bit python, 32-bit game: `TH32CS_SNAPMODULE | SNAPMODULE32`, struct layout `MODULEENTRY32W` checked against the
  live read in the self-check.
- No household or game-state effect: harness only.

Note (fold 2026-12-21): only the ts3probe.py wait_for_crt part is on master. The triage-pack.ts STALE-LOG check (dc0ee650d4 on the chain branch) waits for tools/harness/triage-pack.ts, which is not on master yet.
