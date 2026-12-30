# Queue pet-recreate-rerun3-1223 2026-12-23

Tool: `tools/harness/queue.ts` (docs/TESTING.md). Times UTC (PHT in brackets). Rows: `probe-out/queue/pet-recreate-rerun3-1223-2026-12-23.jsonl`.

## 2026-12-23T02:23 UTC, build b1a2407b22, jobs pet-recreate-dog-on, pet-recreate-dog-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| pet-recreate-dog-on | 02:24 (10:24) | 0 | **N/A** | N/A: SKIPPED-FIXED bugfix/lostsim-petregex-1223 b1a2407b2: bugfix/lostsim-petregex-1223 b1a2407b2 (pet-recreate-dog-on) fix bugfix/lostsim-petregex-1223 b1a2407b2 not in build (asi ts3native.asi.cfold1221b-steam167=no, fixesPackage ts3fixes.package.lostsim-recreate-1222d=no, agentPackage ts3agent.package.lostsim-petregex-1223b=unknown, worktree HEAD=yes) | - | - | - | - |
| pet-recreate-dog-off | 02:24 (10:24) | 0 | **N/A** | N/A: SKIPPED-FIXED bugfix/lostsim-petregex-1223 b1a2407b2: bugfix/lostsim-petregex-1223 b1a2407b2 (pet-recreate-dog-on) fix bugfix/lostsim-petregex-1223 b1a2407b2 not in build (asi ts3native.asi.cfold1221b-steam167=no, fixesPackage ts3fixes.package.lostsim-recreate-1222d=no, agentPackage ts3agent.package.lostsim-petregex-1223b=unknown, worktree HEAD=yes) | - | - | - | - |

## 2026-12-23T04:57 UTC, build 548b918d42, jobs pet-recreate-dog-on, pet-recreate-dog-off

| job | start | min | result | verdict | exit | commit / private / largest free MB (before -> after) | counters changed | note |
|---|---|---|---|---|---|---|---|---|
| pet-recreate-dog-on | 04:57 (12:57) | 4.1 | **FAIL** | FAIL: save not written: Repro-PetBreak-dog-on was not written: McpException: the game refused the save (popup open or saving disabled) / stack: #0: 0x00099 throw      in Ts3Agent.Ts3Agent.Handlers:RunSave (Sims3.UI.IOptionsModel,string,bool) ([3AB3F720] [3BA04F50] [1] ) / #1: 0x0000f ldnull     in Ts3Agent.Handlers+<>c__DisplayClassb4:<SaveGame>b__b3 () () / #2: 0x00000            in Sims3.Gamepla [cut: full row in the jsonl] | 1 | 1735.4/1665.8/1815.3 -> 1861.5/1582.4/1735.3 | - | timing: invalid (job FAIL: FAIL: save not written: Repro-PetBreak-dog-on was not written: McpException: the game refused the save (popup open or sa; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 9aa3072712c1 ts3native.asi.lostsim-petregex-1223c-steam167 ts3native 0.36.373-cfold1222d (log ok) [cut: full row in the jsonl] |
| pet-recreate-dog-off | 05:02 (13:02) | 4.2 | **FAIL** | FAIL: save not written: Repro-PetBreak-dog-off was not written: McpException: the game refused the save (popup open or saving disabled) / stack: #0: 0x00099 throw      in Ts3Agent.Ts3Agent.Handlers:RunSave (Sims3.UI.IOptionsModel,string,bool) ([45CA1108] [34475690] [1] ) / #1: 0x0000f ldnull     in Ts3Agent.Handlers+<>c__DisplayClassb4:<SaveGame>b__b3 () () / #2: 0x00000            in Sims3.Gamepl [cut: full row in the jsonl] | 1 | 1802/1661.4/1817.1 -> 1867.9/1600.4/1709.3 | - | timing: invalid (job FAIL: FAIL: save not written: Repro-PetBreak-dog-off was not written: McpException: the game refused the save (popup open or s; noise high; correctness-only tool ProbeSnap.CallSites); build: asi 9aa3072712c1 ts3native.asi.lostsim-petregex-1223c-steam167 ts3native 0.36.373-cfold1222d (log ok) [cut: full row in the jsonl] |
