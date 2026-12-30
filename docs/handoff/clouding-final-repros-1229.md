# Handoff: forced repros for the release build (merge/clouding-final-1229)

Nothing was run in the game.

## Built
- `route-save-names` + harness steps `route_save` / `save_classes` (178a125f8). Walks and saves (up to 420 s) until a
  save's class table names `RouteBackoffHook` (a plan hook slept at the save; the fix keeps the hook methods, so the
  reference stays). No such save: N/A. One forbidden name in any save: FAIL. Draft
  `tools/harness/queues/drafts/release-forced-repros-1229.json.draft` (timeout 18 min). Dry run with 1224/1228 pins: green.
  Checked: `save-hash.ts --self-test`, `repro-wiring-selftest.ts`, `reach-check.ts --self-check`. Not checked: how often a save catches a hook.
- `tools/harness/queues/drafts/save-own-release-1229.json.draft`: pins FILL. The class scans are `save_classes` steps in `save-own-make-q` (none), `-r` and `-c` (`present`: one must be there).

Fill: every FILL, then rename to `tools/harness/queues/<name>.json` and dry-run.

## Not built (context cap)
1. Queued save without a ceiling. Findings (read in source):
   - A second agent `save_game` cannot queue: `ControlHandlers.cs` SaveGame refuses "a save is already in progress",
     so `SbQueue` is not reachable that way. The reachable wait is `SgRetry`: `recloud:<lot>` until `RcIsOut`,
     `saveguard-fail`, `save_game`. Proof it waited: log line `cloudedsaveload: save retry tries=N left=M ms=X`
     (`log_match`; `naOn` "none" = void). Ceiling `CloudedCore.kSaveRetryTravelMs` 30 s (kCloudedSavePageInFirst on).
   - Open before writing: with `CloudedSaveGuardCore.Separate` on, a lot left out refuses the asked name and the save
     goes to a new name (CloudedSeparateSave.cs), so the harness disk check of the asked name may FAIL. Read
     `SeparateSaveHook` for the outcome. `clouded-save-refused-sv` (`expectRefused`) predates this and was never run.
2. Same clock (pause, save A, page in, save B, equal `time`): start from agent `time` (`minutes_total`) / `clock_state`.
3. trip-short-wait-1228 slow arm: not looked at, so no delay op is named yet.
4. save-own draft: `save_classes` steps.
