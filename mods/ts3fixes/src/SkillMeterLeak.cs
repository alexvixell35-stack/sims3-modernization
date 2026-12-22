using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // skillmeterleak (tuning kSkillMeterLeak, ON by default: restores EA's intent; docs/4501). A second visible skill gain
    // no longer leaks the first skill meter.
    //
    // [verified, decompiled SkillManager.ShowSkillMeter + SkillMeter] SkillManager keeps one "current" meter (mSkillMeter).
    // When a second visible skill starts gaining (Skill.StartSkillGain -> ShowSkillMeter), EA creates a new meter with
    // SkillMeter.StartSkillGain and overwrites mSkillMeter without HideMeter on the old one (the IL reads the old value and
    // pops it). The old meter keeps its StateMachineClient on the Sim, its PostureChanged handler, its registration on the
    // first skill's level-up event (see skillcbclone, docs/4500) and its repeating "Plus Plus Alarm" (AlwaysPersisted). It
    // only goes away at a later plus-plus tick that finds no current meter at all, and while it lives its level-up handler
    // can hide the NEW meter (FireSkillUpEffectAndHideIfMaxed -> HideSkillMeter hides whatever is current). The same
    // overwrite happens when StartSkillGain returns null (an NPC, a maxed skill) while a meter is up: the live meter is
    // orphaned. Sources: tunings that flow 2+ visible skills (OccultWerewolf PracticeFight, CollegeOfArts AttendCritiquing,
    // ServoBotArena competition and training, VaultOfAntiquity trivia) and script gains that stack on a running action.
    // Fix: around EA's ShowSkillMeter: when EA replaced a live meter with a new one, the old one gets EA's own HideMeter
    // (alarm removed, Exit state, level-up handler unregistered, object destroyed); when EA replaced it with null, the live
    // meter stays current (its skill is still gaining; that skill's StopSkillGain hides it as before). The same-skill case and
    // every other EA path are unchanged. Applies to all Sims (EA bug fix, no teleport, fake or save-format change).
    //
    // Counters: [40610] old meter hidden, [40611] live meter kept (EA's null result), [40612] would (switch off: a live meter
    // orphaned), [40613] errors.
    public static partial class Fixes
    {
        const int kSmlHidden = 40610, kSmlKept = 40611, kSmlWould = 40612, kSmlErrors = 40613;

        static readonly FieldInfo sSmlMeter = typeof(SkillManager).GetField("mSkillMeter", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplySkillMeterLeak()
        {
            if (!ShortcutOn("skillmeterleak")) return;
            if (sSmlMeter == null) { AppliedLog().Add("tuned: skillmeterleak: SkillManager.mSkillMeter MISSING, not patched"); return; }
            Patch(typeof(SkillManager), "ShowSkillMeter", null, typeof(SmlHook), "ShowSkillMeterHook", "ShowSkillMeterOrig");
        }

        // Pure (also used by the check): what happens to the meter that was current before EA's call.
        // 0 = nothing (none before, same meter, or already gone), 1 = hide it (EA put a new one), 2 = keep it current (EA put null).
        internal static int SmlAction(bool hadLive, bool same, bool nowNull)
        {
            if (!hadLive || same) return 0;
            return nowNull ? 2 : 1;
        }

        public class SmlHook
        {
            public void ShowSkillMeterHook(Skill skill, bool showSkillMeterEvenForNpc)
            {
                SkillManager m = (SkillManager)(object)this;
                SkillMeter old = m.SkillMeter;
                ShowSkillMeterOrig(skill, showSkillMeterEvenForNpc);
                if (old == null) return;
                int[] c = PatchCounters();
                try
                {
                    SkillMeter now = m.SkillMeter;
                    int act = SmlAction(!old.HasBeenDestroyed, ReferenceEquals(old, now), now == null);
                    if (act == 0) return;
                    if (!ShortcutOn("skillmeterleak")) { c[kSmlWould]++; return; }  // runtime switch off: EA's orphan kept
                    if (act == 2) { sSmlMeter.SetValue(m, old); c[kSmlKept]++; return; }
                    old.HideMeter();
                    c[kSmlHidden]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSmlErrors]++; }
            }
            public void ShowSkillMeterOrig(Skill skill, bool showSkillMeterEvenForNpc) { }  // the original
        }

        // skillmeterleak harness check (docs/4501). Read-only.
        //   result  one line "skillmeterleak result (switch on|off): would 40612=, fixed hidden 40610=, kept 40611=, errors 40613="
        //           (also to ts3native.log for the queue's logRequire)
        //   run     rows of SmlAction + live count of SkillMeter objects that are not their Sim's current meter.
        public static object SkillMeterLeakCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("skillmeterleak");
            string counters = "would 40612=" + c[kSmlWould] + ", fixed hidden 40610=" + c[kSmlHidden] + ", kept 40611=" + c[kSmlKept] + ", errors 40613=" + c[kSmlErrors];
            if (what == "result")
            {
                string line = "skillmeterleak result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "skillmeterleak <run|result>";
            bool rows = SmlAction(false, false, false) == 0 && SmlAction(true, true, false) == 0 && SmlAction(true, false, false) == 1 && SmlAction(true, false, true) == 2;
            FieldInfo fSim = typeof(SkillMeter).GetField("mSim", BindingFlags.Instance | BindingFlags.NonPublic);
            int meters = 0, orphans = 0;
            foreach (SkillMeter sm in Sims3.Gameplay.Queries.GetObjects<SkillMeter>())
            {
                if (sm == null || sm.HasBeenDestroyed) continue;
                meters++;
                Sims3.Gameplay.Actors.Sim s = fSim != null ? fSim.GetValue(sm) as Sims3.Gameplay.Actors.Sim : null;
                if (s == null || s.SkillManager == null || !ReferenceEquals(s.SkillManager.SkillMeter, sm)) orphans++;
            }
            return "skillmeterleak check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + meters + " skill meters, " + orphans
                + " not their Sim's current meter (chunk-gain meters count here until their own timer hides them); " + counters;
        }
    }
}
