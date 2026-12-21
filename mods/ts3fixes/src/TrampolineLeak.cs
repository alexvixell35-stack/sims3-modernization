using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // trampolineleak (tuning kTrampolineLeak, off by default; docs/990 §5a). EA bug fix in Trampoline.Play, a sibling of
    // placeleak found by tools/static/semgrep-robust/run-sub-in-run.yml.
    //
    // [verified, decompiled Sims3.Gameplay.Objects.HobbiesSkills.Trampoline+Play] Run adds this instance's
    // TrampolineSkill_SkillLevelUpEvent to the Sim's Trampoline skill SkillLevelUpEvent with `+=`; nothing removes it (Cleanup
    // only undoes the Athletic modifier, and the skill's own callbackObjects list is not used). Every trampoline play stays on
    // the Sim's skill for the session: the finished interaction, its trampoline and state machine are kept, and each later
    // trampoline level-up runs the handler of every past play (SetParameter on state machines whose driver was released)
    // before Skill.SkillLeveledUp. Fix: Cleanup runs inside try/finally; afterwards this instance's handler is removed with
    // EA's own `-=`. The running play keeps its handler until its Cleanup, so its level-up reaction is unchanged.
    //
    // Counters: [5844] plays whose handler was removed (fixed), [5845] errors, [26121] would: a play's Cleanup ran with the
    // switch off and its handler stayed on the skill. Check: TrampolineLeakCheck.
    public static partial class Fixes
    {
        const BindingFlags kTrInst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type sTrPlay = typeof(Trampoline).GetNestedType("Play", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sTrSkill = sTrPlay == null ? null : sTrPlay.GetField("TrampolineSkill", kTrInst);
        static readonly MethodInfo sTrHandler = sTrPlay == null ? null : sTrPlay.GetMethod("TrampolineSkill_SkillLevelUpEvent", kTrInst);
        static readonly FieldInfo sTrEvent = typeof(Skill).GetField("SkillLevelUpEvent", kTrInst);

        static void ApplyTrampolineLeak()
        {
            if (sTrSkill == null || sTrHandler == null)
            {
                AppliedLog().Add("trampolineleak: Trampoline+Play.TrampolineSkill / TrampolineSkill_SkillLevelUpEvent not found, not patched");
                return;
            }
            Patch(typeof(Trampoline).GetNestedType("Play", BindingFlags.NonPublic | BindingFlags.Public), "Cleanup", Type.EmptyTypes, typeof(TrHook), "CleanupHook", "CleanupOrig");
        }

        // Pure: a Sim's trampoline skill holds stale play handlers when it has more of them than running plays (0 or 1).
        internal static int TrStale(int playHandlers, bool playRunning)
        {
            int n = playHandlers - (playRunning ? 1 : 0);
            return n > 0 ? n : 0;
        }

        public class TrHook
        {
            public void CleanupHook()
            {
                try { CleanupOrig(); }
                finally
                {
                    if (!ShortcutOn("trampolineleak"))
                    {
                        if (sTrSkill.GetValue(this) != null) PatchCounters()[26121]++;  // would: EA keeps the handler (read-only check)
                    }
                    else
                    {
                        try
                        {
                            Skill s = sTrSkill.GetValue(this) as Skill;
                            if (s != null)
                            {
                                s.SkillLevelUpEvent -= (Skill.SkillLevelUpCallback)Fixes.Bind(typeof(Skill.SkillLevelUpCallback), this, sTrHandler);
                                PatchCounters()[5844]++;
                            }
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[5845]++; }
                    }
                }
            }
            public void CleanupOrig() { } // receives Trampoline+Play.Cleanup's original body
        }

        // TrampolineLeakCheck run: the pure rule with controls. check (default): the selected Sim's trampoline skill; throws
        // "LEAK" when it holds handlers of plays that are no longer running (the bug, trampolineleak off).
        static int sTrMarkStale, sTrMarkFixed, sTrMarkWould;

        // TrampolineLeakCheck mark / read (repro trampolineleak-force): read gives BROKEN when the selected Sim's stale play
        // handlers grew since mark, FIXED when they did not and this arm removed handlers, else NOBUG. result: the log line.
        public static object TrampolineLeakCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result") return RobustResult("trampolineleak", 26121, 5844, 5845);
            if (what == "run")
            {
                bool ok = TrStale(3, true) == 2 && TrStale(1, true) == 0 && TrStale(1, false) == 1 && TrStale(0, false) == 0 && TrStale(0, true) == 0;
                return "TrampolineLeakCheck run: rules " + (ok ? "ok" : "WRONG");
            }
            Sim sim = PlumbBob.SelectedActor;
            Skill sk = sim == null || sim.SkillManager == null ? null : sim.SkillManager.GetElement(SkillNames.Trampoline);
            Delegate d = sk == null || sTrEvent == null ? null : sTrEvent.GetValue(sk) as Delegate;
            int plays = 0;
            if (d != null)
                foreach (Delegate h in d.GetInvocationList())
                    if (h.Target != null && h.Target.GetType() == sTrPlay) plays++;
            InteractionInstance run = sim == null || sim.InteractionQueue == null ? null : sim.InteractionQueue.RunningInteraction;
            int stale = TrStale(plays, run != null && run.GetType() == sTrPlay);
            string s = "skill " + (sk == null ? "none" : "level " + sk.SkillLevel) + ", play handlers " + plays + ", stale " + stale
                + "; removed " + c[5844] + ", errors " + c[5845] + ", switch trampolineleak " + (ShortcutOn("trampolineleak") ? "on" : "off");
            if (what == "mark")
            {
                sTrMarkStale = stale; sTrMarkFixed = c[5844]; sTrMarkWould = c[26121];
                return "TrampolineLeakCheck mark: " + s;
            }
            if (what == "read")
                return "trampolineleak force (switch " + (ShortcutOn("trampolineleak") ? "on" : "off") + "): stale " + sTrMarkStale + " -> " + stale + ", would +" + (c[26121] - sTrMarkWould)
                    + ", fixed +" + (c[5844] - sTrMarkFixed) + ", errors " + c[5845] + "; verdict: " + (stale > sTrMarkStale ? "BROKEN" : c[5844] > sTrMarkFixed ? "FIXED" : "NOBUG");
            if (stale > 0) throw new InvalidOperationException("TrampolineLeakCheck LEAK: " + s);
            return "TrampolineLeakCheck result: no leak: " + s;
        }
    }
}
