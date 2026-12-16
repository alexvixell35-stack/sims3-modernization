# 2076: nextplan pass hold: no second search of a Sim while our pass searches it

Status: built 2026-12-12 from decompiled code and a player log, NOT RUN in game. A fix to `nextplan` (docs/686 §38,
`NextPlan.cs`) under its existing switches (`nextplan`, `nextplanhh`); no new switch. `nextplan` and `nextplanhh` are on
by default (docs/686 §48), so the hold acts in default builds. `nextplan` and `nextplanhh` are
on by default (since 2026-11-29, docs/686 §48), so this change is live in default builds.

**Symptom.** A player log (2026-12-12) has 3 lines
`nextplan: error: InvalidOperationException: List has changed. [... ArrayList+SimpleEnumerator:MoveNext ...]`. Only the
first 3 errors are written; the log has no counter dump, so the full count (counter 4953) is not known. The error
came out of our pass (`NpIdleBefore`'s catch), inside EA's `Autonomy.TryFindBestAction`.

**Cause** [verified, decompiled `Autonomy`, `AutonomyManager`; the order of the two tasks is inferred].
- **Our pass.** `NpPass` runs EA's `TryFindBestAction` on the Sim's own task, and that search yields
  (`YieldIfPossible` in `ScoreInteractionsOnObjects`). Before the search, the pass checks the Sim's autonomy state
  (`InAutonomyManagerQueue`, `CurrentSearchType`), and only then.
- **A second search.** While our pass is yielded, `AutonomyManager.AddWhileInteracting` can queue the same Autonomy. The
  manager's task then runs a second `RunAutonomy(bool)` on it:
  - its `SetSearchType(Autonomy)` over ours sets `mAutonomySearchWasInterrupted`;
  - its `ClearScoring` clears the shared best-score lists;
  - its own first yield takes the interrupt flag (`SearchInterrupted`, it ends).
- **The result.** Our search resumes without seeing the flag and steps an enumerator over a list that changed. The
  other order (ours takes the flag and its `ClearScoring` runs under EA's search) breaks EA's search instead.

**Fix.**
- **The hold.** For the length of its `TryFindBestAction`, `NpPass` holds the Sim's Autonomy with its own task
  (`NextPlanCore.PassHold`, try/finally).
- **The refusal.** The `Autonomy.RunAutonomy(bool)` swap nextplan already has (`NpAutHook.RunHook`) refuses a search
  of a held Autonomy from any other task:
  - it returns false before EA's body, the result EA itself gives an interrupted search;
  - our pass adds EA's pick itself;
  - the manager's `finally` still clears `InAutonomyManagerQueue`.
- **What runs as before.**
  - Same-task (nested) calls run as before.
  - Generic and social searches (`FindBestAction`, `FindActions`) do not go through `RunAutonomy(bool)` and keep EA's
    own interrupt handling.
  - The hold is set only by a pass that runs, so nothing changes with `nextplan` off.
- **Error lines.** They now name the Sim: `nextplan: error (<Sim> 0x<object id>): ...`.

**Counters.** 9813 searches refused while a pass held the Autonomy (reservation `fixes-9810`, 9814 spare). It is also
in the NextPlanCheck counters line as "other searches refused during a pass". 4953 (errors) should stay 0 with the
fix.

**Proof.** Self-test `tools/selftest/nextplan` (+10 checks on `PassHold`: refuse from another task, the pass's own task
goes on, two passes at once, a throw inside the search, world-load clear, reference identity). Four hand mutants are
each killed. Not run in game. No forced repro: the collision needs an `AddWhileInteracting` call inside the few
frames of one pass, which no agent step forces. Judge it by 4953 = 0 and 9813 next to the pass count in a soak with
`nextplan` on.
