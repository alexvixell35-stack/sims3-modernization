# v037-alarm-cancel-1225 handoff (2026-12-25)

Branch `bugfix/v037-alarm-cancel-1225` from 979e535137. Port of 70e1a21ae, 9101628fe, d2b29b93c (docs/512 §6).

- Done: sets `v037alarm-1225-steam167` / `-ea169` in builds.json (packages in the main checkout's game-copy), queue
  `v037-alarm-cancel-ea-1225` (dry-run OK), release notes, CHANGELOG, PLAN, docs.
- PASS: ageupabort, ageupswap, hookbodies, waitinglocals; check-live-map (in build-fixes).
- householdexempt is not in the v0.3.7 tree; the copy from dev/master does not compile here (CloudedHomesCore.cs,
  CloudedHouseholdCore.cs missing). Untracked copy of it left in C:\ts3wt\_selftest-logs.
- Not done: independent review, gate, selftest-all, any game run, merge into merge/v037-final-1224, repin of
  `v037-savematrix-1225` and `townmatch-1223` (both still on v037-1226).

## Test-code port (2026-12-25, part 1; stopped at the context cap)

- Done: `AgeUpLeftoverCheck.cs` (`Fixes.AgeUpLeftoverCheck`: due, after, keep) and `AgeUpCheckCore.cs`, ageupabort
  selftest PASS, one Steam-layout package compile (`--tag v037alarm2-1225`, exit 0, not registered).
- Docs: release notes point at set `v037alarm-1225` (native stays v037-1226); docs/1024 and 512 state the approval.
- Repin also needed: `v037-savematrix-1225` and `townmatch-1223` (both still on v037-1226).
- Left: (1) `repro.ts` keepTo/keepFrom from 5a3fa4daf (`git apply --3way` conflicts in repro.ts; apply by hand;
  walk-target.ts applies cleanly). (2) repros from bugfix/ageup-abort-outfits-1224: `ageup-leftover`,
  `ageup-leftover-save`, `ageup-abort-save`, `ageup-abort-reload`, `ageup-outfits-save`, `ageup-outfits-reload`;
  change the path of every due/after/keep step to `Ts3Fixes.Fixes.AgeUpLeftoverCheck`.
  (3) New check for "a next aging alarm exists": only true after the next daily pass (00:06), Sim old enough, aging on;
  accept alarm armed with time left or one further stage, HOLLOW if no pass ran; read it again after save and reload.
  (4) Register `v037alarm2-1225` rows for both editions, repin the EA queue, add the jobs with new save names
  (suffix `-v037`), dry-run. (5) preconditions CSV only if a new agent command is added (none so far).
  (6) Run ageupswap, hookbodies, waitinglocals selftests again (not rerun after this part).

## State after the second port session (2026-12-25, stopped at the context cap)

- Done: set `v037alarm2-1225` (Steam, EA) registered, release notes point at it; repro.ts keepTo/keepFrom; repros
  `ageup-leftover`, `-leftover-save`, `-abort-save`, `-abort-reload`, `-outfits-save`, `-outfits-reload` (not run);
  EA queue `v037-alarm-cancel-ea-1225` repinned with 7 more jobs incl. the save matrix; repro-loop.ts allows
  `delta` in until.all (the repro runner already reads it). ageupabort, ageupswap, hookbodies, waitinglocals PASS.
- Cancel reached by: ageup-leftover, ageup-leftover-save, ageup-abort-reload, ageup-outfits-reload. The reload jobs
  assert `ageupabort_alarm_cancelled` (HOLLOW); the control's next birthday after its cancel shows EA's day pass
  armed a new alarm after a reload. No check saves and reloads after a cancel and reads the alarm again.
- BLOCKER: queue dry-run exits 2. The `keep state` waits of the two reload repros use `until.progress`, which this
  tree's repro.ts does not read. Fix: port progressSignal / progressStuck / progressBad (and the import) from
  `bugfix/ageup-abort-outfits-1224` repro.ts and its helper, then dry-run again. Do not just delete the key
  (the wait-progress gate then fails).
- Left: the blocker; step 5 repin `v037-savematrix-1225`, `townmatch-1223`, smoke jobs of `v037-ea-1224`
  (`node tools/harness/repin.ts v037alarm2-1225-steam167 --queues <q>`; check no running chain first); step 6
  docs/51 entry on the re-arm inference, PLAN/docs/512 rows.

## Third session (2026-12-25)

- Done: `until.progress` port (commit 7e97fabb2), EA queue dry run exit 0; repins of `v037-ea-1224` (exit 0), `v037-savematrix-1225`, `townmatch-1223` (exit 2 before and after: Steam v037-1226 asi/ini absent in game-copy, rewind-spike.exe not built); docs/51 §880, PLAN, docs/512 rows.
- Refs check `ForceWitchWandsHandlers.cs:151`: file identical at 6fbfa17e17 (test agent only, not shipped fixes). The line reads the `Singleton` field of `JellyBeanBush.EatJellyBeanAutonomously`; edition not determined.
- Open: save-after-cancel alarm read (needs a mods/ change, ledger §880); independent review from 6fbfa17e17.

## 4th session (2026-12-25): aging_alarm command; move of the check code NOT started

Done:
- Agent command `aging_alarm {"due":"young fix"}` or `{"id":"..."}` (`mods/ts3agent/.../AgingAlarmHandlers.cs`), returns
  id, name, age, `state: "handle=invalid|valid left=..h alarms=N oldEnough=True|False"` (failed reads say `unreadable`).
  Compiles (Steam refs); the `due` path reflects `Ts3Fixes.Fixes.sAuDue`, so it must change with the move below.
- CHANGELOG and release notes: "The cancel itself has not run in the game yet." Correct this after the EA run.
- Release fixes package after the move: `v037alarm-1225-steam167` / `-ea169`, sha256
  `51c4d0662f56464353e0fff4640fba9ce45f117df605523f5183040354597b9b` (both); game-copy files match builds.json.
  `git diff 6fbfa17e17 HEAD -- mods/ts3fixes tools/setup` = only the two check files.

Left (coordinator, 2026-12-25: test code must leave the release package; nothing of it is done):
1. Move `AgeUpLeftoverCheck.cs` + `AgeUpCheckCore.cs` to `mods/ts3agent` (all or nothing). Internals to reach by
   reflection: PatchCounters, ShortcutOn, ShortcutLog, IsPlayerDesc, Bind, sCancelAging, sAuDeferred/Task/State/Abort,
   AgeUpAbortCore.kCancelSlots. Fix `tools/selftest/ageupabort/run.ts` source path. Then
   `git diff 6fbfa17e17 -- mods/ts3fixes` must be empty.
2. Release notes and queues from v037alarm2-1225 fixes back to v037alarm-1225; keep the alarm2 rows as history.
3. repros.json reflect_call targets to the agent's place.
4. Repros `ageup-alarm-save` / `-reload` (new, save `AgeUpAlarm-BP-v037`): patches + ShortcutOn read-back, `due young`,
   `due adult`, wait for `ageupabort_alarm_cancelled` >= 2 (hollow), pause, `aging_alarm due`, keep id and age
   (`keepTo`), save; reload (`keepFrom`), `aging_alarm id`. mustMatch both times
   `handle=invalid alarms=0 oldEnough=False` and same age. Why: cancel leaves no alarm; only
   `AgingManager.DayPassedCallback` arms one (about 00:06), so an alarm must exist again after a later day pass for a
   Sim old enough; a just-aged Sim is not. No game time passes between cancel and read.
5. Agent set under a new name, both editions, after the move (game-copy `ts3agent.package.v037agent3-1225-*` are
   unregistered and predate the last edit: rebuild over them); refs check (the `ForceWitchWandsHandlers.cs:151`
   "missing Singleton" line is old); builds.ts register; gameplay-preconditions.csv row for `aging_alarm`;
   queue jobs; `queue.ts --dry-run`; selftests; docs/51 §880.
6. savematrix / townmatch dry-run question (which machine built v037-1226): unanswered.

## 5th session (2026-12-26): check code moved to the test agent

- Done (supersedes 4th session "Left" 1-3 and 5): `Ts3Agent.AgeUpChecks` (reflection into ts3fixes); `git diff 6fbfa17e17 HEAD -- mods/ts3fixes native` empty.
- Release files: set `v037alarm-1225` (both editions): ts3fixes `51c4d0662f56464353e0fff4640fba9ce45f117df605523f5183040354597b9b`, ts3agent `175be2b8d90e57ad496deebebd8948a0e9860b37572682de43d2ac0ec912a8cb`. Release notes and queues point at it; `v037alarm2` rows stay as history.
- Test-only agent `v037ageup-1225` (lineage `testagent-v037ageup`, never a release file): steam167 `2a688a21b9bd59927afbb45faf5fdf5b8f850116e21ca8a80b0733a7ff1f9c7b`, ea169 `fbbf997e5950ca5626c51a59dd47f9b2bb9fa9ce599723748251e6fbedb0dadf`. Pinned on the six ageup jobs of `v037-alarm-cancel-ea-1225` only. Rows hand-appended to builds.json (`builds.ts add` takes no agent file), then `builds.ts register --no-repin`.
- v037-1226 steam167 asi/ini: builds.json rows say same bytes as v037-1225-steam167, commit 3f8f314a8d, not rebuilt; neither set's Steam files are in this machine's main game-copy. Gate on EA skips Steam-pinned queues (savematrix, townmatch), and their `gateBranch` is `merge/v037-final-1224`.
- Left: `ageup-alarm-save` / `-reload` repro (4th session item 4, separate job), docs/51 §880, independent review from 6fbfa17e17, live runs.

## 6th session (2026-12-26): alarm repros; stopped at the context cap

- Done: `ageup-alarm-save` / `-reload` (not run), EA queue jobs, dry run exit 0. `aging_alarm` prints `alarms=unreadable(reason)` plus `managers=N scanned=M`. Agent `v037ageup2-1226` steam167 `f8ee2e9d1ae5c276c376e1cdfca50c9d9ffd9445e837377fa52cb06a151086ae`, ea169 `1c1307f26b8df0c32f8af028b2b446a618a38933c802bfb320577e5d8ccf6a08` (commit of the code row: see builds.json).
- Risk: any timer with a null callback anywhere reads as unreadable (FAIL), as asked; first run shows whether EA has such timers.
- Open, in order:
  1. Steam queue `v037-alarm-cancel-steam-1225` (none exists): same jobs as EA, "edition": "steam", steam167 pins of v037alarm-1225 (native as `v037-steam-smoke-1224` / savematrix do) and agent `v037ageup2-1226-steam167`; dry run, report missing Steam files.
  2. `v037-savematrix-1225.json` and `townmatch-1223.json` jobs lack pinReason while `v037alarm2-1225` (test code in ts3fixes) is newer in lineage release-v037: add pinReason; check `repin.ts` superseded() / pin tools do not offer alarm2 (use the existing way to mark not-for-release, do not delete rows); run the pin audit read-only on the four v0.3.7 queues.
  3. docs/51 §880 update; selftests reprostep, repro-loop, ageupabort, `queue-wiring-selftest --self-check`.

## 5th session (2026-12-26)

- `aging_alarm` counts callback-less timers (`nullcb=`); unreadable only when the owner is this Sim, its aging state, none, or a Sim with no description.
- Test agent `v037ageup3-1226`: steam167 `bd4f52ffd98269547fe77a592bd445c47b9674188bc02819b9cef8dc196f6d9d`, ea169 `501791ffb33b28d7eed16448d10d5a268edb92521c57034393c01b1349fb83fb`.
- Steam queue `v037-alarm-cancel-steam-1225` (11 jobs, not run). Dry run on the EA laptop misses only `ts3native.asi`/`.ini.v037-1226-steam167`.
- `v037alarm2-1225` moved to lineage `testcode-v037alarm2` (not for release). pinReason added to savematrix and townmatch jobs.
- Pin audit (`test-audit.ts --at write`): 28 `superseded` rows, all in 14 `force-*`/`repro-regrolenull` queues pinning `v037-1226-steam167` without pinReason. Not changed.
- Checks: EA dry runs `v037-alarm-cancel-ea-1225`, `v037-ea-1224` exit 0; selftests reprostep, repro-loop, ageupabort, queue-wiring exit 0. No gate, no selftest-all, no game run.
