# Handoff: `boardgradevent` (docs/12536), 2026-12-26

Branch `fix/boardgrad1226`, based on upstream/main 790682275a (v0.3.7). **Done: the trace. Not started: code, repro, docs, checks, PR text.** Only this note is committed; remove it in the last commit.

## Trace [read in decompiled code] - the fix can work, build it

- `BoardingSchoolInfo.Graduate()` -> `BoardingSchool.RemoveCommon(student, Graduated, bsd)`. `RemoveCommon` makes the body itself on its first lines (`InstantiateOffScreen`), before buffs and diploma. So the body is there when the event is due; no waiting needed.
- Diploma branch: reason `Graduated` and `student.YoungAdult`: `SetAlmaMater`, `GiveGraduationBuffs`, `GiveDiploma(.., Grade.A)`. No `GraduationEvent`. The teen branch ("stay on") and the child branch give no diploma.
- `EventTracker.SendEvent` -> life events: `ProcessLifeEvent(e.Actor, data, e)` needs `LifeEventManager.Actor != null` (true here) and an active household in the game. `LifeEventIgnoreCheckFunction` skips `HasNotGraduatedCheckFunction`, so the graduation type that is already set does no harm.
- Exactly one memory: `GraduationEvent(sim, Grade.A, false)` passes only `GraduatedHonors` (A or B, not valedictorian; node 183816902 "Graduated With Honors"). Normal = C (183816899), Badly = D/F (183816906), Valedictorian = the flag (183816904).
- The entry goes into `mLifeEvents` at once; the manager's own task makes it visible a moment later (`PendingEvent.Process` -> `MakeVisible`). A repeat is refused while an entry with the same id is there.
- The nodes need EP4, as boarding schools do. No other reader of `kGraduated` found in gameplay systems than these nodes.
- Townspeople: the event goes with the diploma. A town pupil who is not played gets neither diploma nor event unless a played Sim graduates the same day; a boarding pupil always gets the diploma, so he gets the event too.

## Hook

`LtwFix.cs` (`LtwBsHook`, on main) and the boarding gifts branch (`BsgHomeHook`, #1742) wrap `RemoveCommon` too. `Patch` allows several different hook classes on one method (it only refuses the same class twice), and the order does not matter here. Do not hook `Graduate()` instead: it destroys its own task right after `RemoveCommon`.

Draft for `mods/ts3fixes/src/BoardGrad.cs` (NOT compiled), counters 120476 would (both arms) / 120477 sent / 120478 errors:

```csharp
public class BgeHook
{
    public static void GradHook(SimDescription student, BoardingSchool.RemovalReasons why, BoardingSchool.BoardingSchoolData bsd)
    {
        GradOrig(student, why, bsd);   // EA throws: no diploma, no event
        try
        {
            if (why != BoardingSchool.RemovalReasons.Graduated || student == null || !student.YoungAdult) return;  // no diploma
            Sim s = student.CreatedSim;
            if (s == null || s.HasBeenDestroyed) return;
            PatchCounters()[kBge]++;
            if (!ShortcutOn("boardgradevent")) return;
            EventTracker.SendEvent(new GraduationEvent(s, School.Grade.A, false));
            PatchCounters()[kBge + 1]++;
        }
        catch (ResetException) { throw; }
        catch (Exception) { PatchCounters()[kBge + 2]++; }
    }
    public static void GradOrig(SimDescription student, BoardingSchool.RemovalReasons why, BoardingSchool.BoardingSchoolData bsd) { }
}
```

Args for `Patch`: as in `LtwFix.cs` `ApplyLtwFix`. Add `BoardGradCheck` ("run" = 1 hook in, switch name = counters).

## Wiring (model: branch `fix/workpeople1226`, docs/12535)

`Fixes.cs` (Apply call after `ApplyTownMatch`, counter comment, `kCounterSlots` 120479, switch case), `Instantiator.cs` `kBoardgradevent = true`, `tools/setup/build-fixes.ts`, `CheckLiveMap.cs` (`node tools/static/check-live-map.ts`), `PatchHandlers.cs` names, `SystemHandlers.cs`, `gameplay-preconditions.csv`, `proven-fixes.txt` note, `swap-stack-audit.csv` ("?", stub remap like the `LtwBsHook` row), registry + reservations, `docs/index.md`, `docs/12536-<name>.md`.

## Repro `boardgradevent-force`: plan

Entry before `sweep-ep1` in `repros.json`. Agent command with a play step, a wait of some seconds, then a read-and-undo step (the memory turns visible later).

- Student: new young adult (`Genetics.MakeSim`, as in `ForceTripGrowHandlers.cs`) in a household of townspeople with a home, not the active one: for an active household `RemoveCommon` opens a modal message. No body before. Give him a `BoardingSchoolInfo` with a real school type, call the public `GraduateSim()` (the game's own task).
- The lifetime wish picker opens for townspeople too. `bsltwguard` skips it when the Sim has no wish manager, or had a wish before; keep that switch on in both arms and give him a wish first. Without it the run hangs on a dialog.
- Count `kGraduated` with `EventTracker.AddListener(id, delegate, sim)`; remove the listener afterwards.
- Read `LifeEventManager.mLifeEvents` (private, by node id) for all four ids; visible through `GetVisibleLifeEvents()`. Off: event 0, no memory. On: event 1, only 183816902, once.
- Control: a second new Sim through the private `School.ApplyGraduation(desc, AlmaMater, false)`; it needs an entry in the private `sGraduatingSims` (keep the old value and put it back). No graduated school = grade C, so event 1 and memory 183816899 in both arms.
- Setup error if `sIsLifeEventManagerEnabled` is false. Undo: both Sims with body and description.

Not checked yet: `BoardingSchoolInfo` constructors, `ReportCard` / `RemoveAlarm` for a student without a school alarm, whether `Instantiate` waits, whether the memory task runs for townspeople in time.

## Then

All checks, the self-check of `fixes-require.ts`, the PR text (it writes the game's own "Graduated With Honors" memory into the save, nothing of ours), "not run in the game yet". No mutation runs, no game run.
