# Handoff: missing far-Sim repros and queue (2026-12-13)

Branch `bugfix/far-newrepros-1212` from dev `merge/integration-1212d` @a51a05941. Compiled against EA 1.69, selftests green,
queue dry-run clean except the placeholder pins. NOT RUN in the game. Markers: [code] = read at the emitting line, [inferred].

## What is here
- `mods/ts3fixes/src/FarReproChecks.cs` + `FarReproCore.cs`: harness check `Ts3Fixes.Fixes.FarReproCheck` (arms and verdicts; no switch,
  no hook of its own; one armed line in `DsNote` for the F9 race). Verdict rules offline: `tools/selftest/farrepro` (37 cases, 15 mutant lines).
- `farcensus` prints the far count under the old and the new moodlet rule: counters 9340-9344 (`fixes-9340`, docs/registry.md).
- ts3agent `switch_household` takes `@fixes:<field>` (the household a check chose).
- Eight entries in `tools/harness/repros.json`, each with regexCases built from the format strings that write the line [code].
- Queue `tools/harness/queues/far-newrepros-1212.json`, 8 jobs, one per repro. Draft, placeholder pins.

| Job | Repro | Switch it proves (default off, set by the repro) | Read-back / counters | est |
|---|---|---|---|---|
| bp-far-tie | far-tie-bp | far stack (`farsim` `farsimt3` `farhold` `farsimt4`): a tie to the household keeps the body | "excluded tie"; farcensus `tie=`; buffcensus `rule-on=0`, 9340-9344 | 13 min |
| bp-far-buffs | far-buffs-bp | `farsimbuffs` | buffcensus `rule-on=1`; 9327 +1, 9329 +0 | 11 min |
| bp-far-rebuild-unseen | far-rebuild-unseen-bp | `farrebuildunseen` (off arm first) | `unseen=0/1`; 9300 >= 1, 9301 >= 1, 9302 = 0 at the alarm wake | 11 min |
| bp-far-partyback | far-partyback-bp | `npcpartyhost` put-back (off arm first) | `npcpartyhost True`; log line + slot 9228 of far-mustfix 6076839f6 | 10 min |
| sv-far-claims-tied | far-claims-tied-sv | `clouddesimwake`, `clouddesimtied` (with `clouddesimreturn`, `farrebuildunseen`) | `unseen=1 wake=1 tied=1`; 9303 +1, 9304 +0, 9305 +1; `must0=0` | 25 min |
| sv-far-switch-household | far-switch-household-sv | return table F10 (`clouddesimreturn` + far stack) | `desimreturn: state on=1`, `far state on=True`; switch line twice | 20 min |
| sv-far-switch-race | far-switch-race-sv | return table F9 (far off, `clouddesimreturn`) | `paused-at-removal 1`; EXPECTED FAIL until the F9 fix is merged | 18 min |
| sv-far-eventcrowd | far-eventcrowd-sv | `eventcrowd` | `eventcrowd: state on=1`, errors 0, player 0 | 30 min |

Every job: version read-back `^ts3native 0[.]36[.][0-9]+-int1212d `, `scriptErrorsMax 0`, forbids `far repro check: (WRONG|error)`,
`clouded-desim: household-touched`, `far census .* twice=[1-9]`. Targets are NPCs only (`IsPlayerSim` / `IsPlayerDesc`; unknown scope
is refused). Negative household check in each repro: `household held 0` in every verdict line, plus `household expect fixed`
(BP jobs), `must0=0` (claims), a `household-held=0` step before the switch (both switch jobs).

## Checks run
- `node tools/harness/fix-repro-check.ts`: no finding on the eight repros. 8 findings remain, all in entries this branch does not
  touch (`farsimoccult` has no repro; regexCases of `recloud-auto-visits-sv`, `recloud-auto-homes-sv`, `far-smoke-cloud-bp`).
- `queue.ts --dry-run`: parses, regexCases hold; per job only the 4 placeholder pins fail (asi, ini, fixes, agent).
- Selftests: farrepro, farsimbuffs, unloaddesim, farsimt4, eventcrowd, liveness, `queue.ts --self-check` (with TS3_LAUNCH unset: its
  fixtures refuse `TS3_LAUNCH=ea`). `tools/selftest-all.ts` was not run.

## Open
1. Pins: build ts3fixes + ts3agent from a merge that holds this branch and `bugfix/far-mustfix-1212`, register, `repin.ts`.
   The plain integration-1212d packages have no `FarReproCheck`.
2. `bp-far-partyback` requires `^ts3fixes: npcparty: far hosts put back ...`: that code is on far-mustfix, not on this branch.
   [inferred] EA's `RemoveInvalidHosts` reached by reflection runs our hook (the put-back check depends on it).
3. `sv-far-switch-race` fails until F9 is fixed (owner: the household lane).
4. [inferred] `venue=FallFestival` is the enum name the line prints; the BP waits (90 s park at ultra) are copied from `farsim-fs16-level`, not measured.
5. Four inherited regexes (`done=True`, `farnpc`, two `recloud:`) keep the cases the first pass wrote; their emitting lines were not re-read.
6. Not done: PLAN "Next tasks" ordering, mutants run for FarReproCore, a GIF.

## Next commands
```
node tools/harness/repin.ts tools/harness/queues/far-newrepros-1212.json   # after the build is registered
node tools/harness/queue.ts tools/harness/queues/far-newrepros-1212.json --dry-run
```
