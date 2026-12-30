# Handoff: review fixes on bugfix/recloud-scripttask-refuse-1222

Done: H1 head 13416aba24 merged. Findings 2 and 3: `RcTaskPre` (contents walked from the lot vector) in the trigger pre-check, job pre-check and both harness picks; last check still before `OutBegin`; `TaskRefusal` walks contents (tests, mutants, wiring pins); `recloud` suite run.

Items 1-3 done: BirdCage repro on 0x6C11001CBF267060, fish claim corrected, build `recloudtask-1222b` pinned, dry-run and `savecomplete` pass.
Trigger walk cost (from code): at most one lot per sim step, only a lot that passed every other rule; a refused lot waits 600 s (`CooldownS`), one start per 10 s scan. Walks the lot vector plus inventory and slot children (not a Sim's), stops at the first script task. Not sliced, time not measured; no limit added.
Unproven: nothing run in game; that the bought cage lands on the lot and reads Threaded; walk time on a large lot. `test-audit --at gate` asks for a save-matrix run (branch touches the save path).
