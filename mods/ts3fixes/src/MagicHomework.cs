using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // magichomework, magichomeworkreset (docs/10402), both ON by default. No tuning value changes. [verified, decompiled].
    // Counters would, fixed, errors: magichomework [91120-91122], magichomeworkreset [115490-115492].
    //
    // A witch teen finishes half of all homework by magic. EA then sets the progress to exactly 100 and reports "homework finished" only
    // for more than 100, so the wish "Do Homework" stays open, and a teen with a punishment gets no credit for it.
    //
    // EA never takes the mark "finished by magic" off the homework again, and a pupil keeps the same homework object for the whole school:
    // the next homework, and every one after it, is finished at its first step.
    public static partial class Fixes
    {
        const int kMgwDone = 91120, kMgwReset = 115490;
        const BindingFlags kMgwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). MgwDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool MgwTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void MgwDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool MgwHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sMgwMagic = typeof(Homework).GetField("MagicallyComplete", kMgwAll);
        static readonly Type sMgwSolo = typeof(Homework).GetNestedType("DoHomework", BindingFlags.Public | BindingFlags.NonPublic);  // private in EA's code
        static readonly FieldInfo sMgwHalf = sMgwSolo == null ? null : sMgwSolo.GetField("kDonePercentage", kMgwAll);

        static void ApplyMagicHomework()
        {
            bool done = ShortcutOn("magichomework") && MgwHave("magichomework", sMgwMagic, "Homework.MagicallyComplete");
            bool reset = ShortcutOn("magichomeworkreset") && MgwHave("magichomeworkreset", sMgwMagic, "Homework.MagicallyComplete")
                && MgwHave("magichomeworkreset", sMgwHalf, "Homework.DoHomework.kDonePercentage");
            if (done || reset)
                Patch(typeof(Homework), "UpdateProgress", new Type[] { typeof(Sim), typeof(float), typeof(float) }, typeof(MgwHook), "ProgressHook", "ProgressOrig");
        }

        // Pure rule (also used by the check): EA has just finished it by magic and said nothing.
        internal static bool MgwSilent(bool before, bool after, bool magic) { return !before && after && magic; }

        // Pure rule (also used by the check): EA's magic works only from this progress on, and nothing but the bell or the study club takes
        // progress away again. So a mark on less progress than that is left over from an earlier homework.
        internal static bool MgwLeft(float progress, float half) { return progress < half; }

        static void MgwUnmark(Homework h)
        {
            if (!MgwTry("magichomeworkreset", kMgwReset)) return;
            sMgwMagic.SetValue(h, false);
            MgwDone(!(bool)sMgwMagic.GetValue(h), kMgwReset);
        }

        static void MgwTell(Homework h, Sim s)
        {
            if (!MgwTry("magichomework", kMgwDone)) return;
            EventTracker.SendEvent(EventTypeId.kFinishedHomework, s, h);
            if (h.IsSimsHomework(s)) Punishment.ApplyAbsolvingActionToSim(s, Punishment.AbsolvingActionType.DoingHomework);  // as EA does for homework finished by hand
            PatchCounters()[kMgwDone + 1]++;
        }

        public class MgwHook
        {
            public void ProgressHook(Sim s, float rate, float deltaTime)
            {
                Homework h = (Homework)(object)this;
                bool before = h.IsComplete(), left = false;
                try
                {
                    left = (bool)sMgwMagic.GetValue(h) && MgwLeft(h.PercentComplete, (float)sMgwHalf.GetValue(null));
                    if (left) MgwUnmark(h);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMgwReset + 2]++; }
                ProgressOrig(s, rate, deltaTime);
                bool magic = false;
                try
                {
                    magic = (bool)sMgwMagic.GetValue(h);
                    if (s != null && MgwSilent(before, h.IsComplete(), magic)) MgwTell(h, s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMgwDone + 2]++; }
                // The magic has done its work: EA reads the mark no more for this homework.
                try { if (magic && !left && h.IsComplete()) MgwUnmark(h); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMgwReset + 2]++; }
            }
            public void ProgressOrig(Sim s, float rate, float deltaTime) { }
        }
    }
}
