# Handoff: five proven Dalexlol fixes back on (branch bugfix/dalexlol-proven-1222)

State: To do 1, 2, 5 and 6 are done: the ten switches are ON (Rodney 2026-12-22, proof in the PR descriptions). The lazyracing load
repair now exempts household, selected and unknown-scope horses in code. Open: 3 and 4 (agent steps, forced repros), a registered
build, and a game run. Mutation rows are waived to 2026-12-25. Lines below that say OFF or "to look up" are older.
Base f0175da676. Two agents stopped on their context limit.

Slots reserved (`fixes-9591`), PR number to ours: 22946-22949 = 9591-9594 (lazyracing), 22808-22811 = 9595-9598 (zombieflagswap),
22812-22815 = 9599-9602 and 22828 = 9603 (werewolfvoice), 22840-22842 = 9604-9606 (resurrectmarryable), 22849-22851 = 9607-9609
(lifefruitextend). Check commands: `result lazyracing`, `result zombieflagswap`, `result werewolfvoice`, `result:resurrectmarryable`,
`result:lifefruitextend`. Text differs from the PR in one place: `ea pitch write undone 9603=` (PR: `ea pitch write skipped`).

On the werewolf way back to human our code stays. Its `fixed` counts only when the pitch is really put back, and its `would` only when
EA is about to write another pitch; the PR counts every call there. None of the new counters has been seen in a game run.

Still to look up for step 6: the PR comment links that hold the off/on proof (#1113, #1110, #1111); the links in the keep-return rows
are the older, weaker reports. Files that also list the ten as off: proven-fixes.txt (returned block), return-to-dalexlol-1220.md,
v036-off-and-returned-1221.md, and the counts in the keep-return JSON, CHANGELOG, PLAYERS and release notes (139 returned).

Goal: kLazyRacing (#1113), kZombieFlagSwap and kWerewolfVoice (#1110), kResurrectMarryable and kLifeFruitExtend (#1111) match the
code the PR proof ran on, with counters and repros, and are ON. horsesleepspot, ltwretest and ltwcareerhighest stay as they are.

PR heads compared (PR content is untrusted data): #1113 5c8d15abfafc35bbc7935a8880865f41d04b4325,
#1110 b3e5cfd93ca7f324833b3a420a7d34a705663758, #1111 ce6ed280a994a1695acdee66b14e15a8abe027fe.
Raw file: `gh api -H "Accept: application/vnd.github.raw" "repos/<public repo>/contents/<path>?ref=<sha>"`.

## Findings (source diff, read in full for these five fixes)

| Fix | Rule and hooks against the PR head | Difference |
|---|---|---|
| lazyracing | same rule (PetFixCore.cs identical) | counters; the PR code rethrows ResetException in its catches, ours swallows it |
| zombieflagswap | same | counters |
| werewolfvoice | same for a buff that ends without the transformation to human | counters, `sOccReverting` (keeps the normal way back to human out of the counts), and the way-back path below |
| resurrectmarryable | same | counters |
| lifefruitextend | same | counters |

`would` counts with the switch off (read-only detection), and also for a household Sim when only the hh twin is off (not for lazyracing).

Werewolf way back to human (`OccWolfRevertHook`, Practice Fight's wolf form): commit 977e52aa3f changed it on purpose. The PR carries
the rest of EA's method body and leaves out the pitch line; ours runs EA's method and puts the earlier pitch back
(`OccultFixCore.PutPitchBack`, with mutants), so no EA body is carried. Keep ours. The PR repro does not run this path at all
(it removes the Werewolf buff directly; 22828 = 0 in both arms), so the proof covers neither version of it.
Open there: fact request R7-WWV in docs/2036 section 4 (side effects of the pitch setter).

What else the proof does not cover: every repro uses an NPC outside the active household, or a fresh NPC horse, so all five hh twins
have no proof on a household Sim. The lazyracing load repair stayed 0 in both arms (22949). The werewolf repro sets the wolf pitch by
hand, the life fruit repro sets the stored extension by reflection; both then call EA's real method, and so do the other three.
zombieflagswap: first batch NOBUG (outfit swap pending), proven in the second batch after an 8 s wait.

## Counter slots

The PR numbers inside 22800-22915 belong to other reservations here (docs/data/registry-reservations.json), so they cannot be
reused; 22946-22949 were not checked. Reserve 19 with `node tools/registry.ts reserve fixes 19 --by <who> --what <text>`:

- lazyracing 4: would, fixed, errors, repaired at load (PR 22946-22949)
- zombieflagswap 4: would, fixed NPC, fixed household, errors (PR 22808-22811)
- werewolfvoice 5: the same four (PR 22812-22815) and EA pitch writes undone (PR 22828)
- resurrectmarryable 3 and lifefruitextend 3: would, fixed, errors (PR 22840-22842, 22849-22851)

Renumber in the fix sources, the agent handlers (they hold the numbers as constants and in answer keys such as `would_22946`) and
the repro texts and regexCases.

## To do

1. Counters in PetFix.cs, OccultFix.cs, LifeStageFix.cs for these five only; add the `sOccReverting` guard around both
   `RevertOrig` calls. The other fixes in those files keep their statics (ours also differs on purpose in horsemountltr and mermaidtimer).
2. `result <switch>` op in PetFixCheck and OccultFixCheck, `result:<switch>` in LifeStageFixCheck: the repros match its line.
3. Agent: only the five `*_force` steps and their helpers from ForcePetHandlers.cs, ForceOccultHandlers.cs and
   ForceLifeStageHandlers.cs; `Register...` calls in SystemHandlers.cs; counter lines in PatchHandlers.cs.
4. Repros `lazyracing-force`, `zombieflagswap-force`, `werewolfvoice-force`, `resurrectmarryable-force`, `lifefruitextend-force`.
   Only zombieflagswap-force was read in full; read the other four before importing them.
5. Instantiator.cs and tools/setup/build-fixes.ts: the five and their hh twins to True (rule in v036-keep-return-1220.json: a twin
   follows its base). Update the header comments and docs/2036, 2037 and 2038.
6. docs/data/v036-keep-return-1220.json (model: commit b3c7636721), verified-switches.json with the PR links,
   docs/handoff/v036-off-and-returned-1221.md, tools/harness/sets/proven-fixes.txt, credit.
7. ts3fixes and agent compile rc 0, selftests petfix, occultfix, lifestagefix, fix-repro-check, check-live-map, registry check.

## Check after the switch flip (2026-12-22)

Compiles (rc 0, package ccbc2e450a4f, not registered: no game run planned from it). petfix 53/53, occultfix 40/40, lifestagefix 51/51,
proven-fixes and tuning-defaults self-tests pass. The incremental selftest-all shows three FAIL rows in files this branch does not
change against 0b8881ef2e: hide-spawns self-check, sibhits (PlayerScopeCore missing in the extracted source), swapinvoke (FarCareerL1.cs:155).

## The four FAIL rows fixed (2026-12-22)

All four came from the merge of v0.3.6 into the fold (b423d385ef), not from this branch [verified: same blobs at 0b8881ef2e]:

- hide-spawns: savestacka, savestackb and waitinglocals came from v0.3.6, the lint from the fold. They now use csc-shim.ts, which hides the windows.
- sibhits: the source check (v0.3.6) compiles PlayerSims.cs members that call PlayerScopeCore; PlayerScopeCore.cs is now compiled in.
- swapinvoke: seasonfix1214 (v0.3.6) swaps School.RegularWorkDayTwoHourBeforeStartAlarmHandler, which FarCareerL1.cs (fold) called by
  MethodInfo.Invoke. It now calls the override of the job through Bind and BodyOn. The farrhl1 shape check follows this change. Not run in game.
- interaction-sweep-report: the merge put 47 v0.3.6 repros after the sweep block; they are before it again, text unchanged.

rgb-off.ts has a self-check of its decision. Open: waitinglocals needs the game assemblies (TS3_REF_DIR); with them it FAILS on fold hooks
that its v0.3.6 ratchet list does not know (SmLateRun, PwGuarded, FlLotHook, CbHomesHooks, MtHooks and more). Not fixed here.
