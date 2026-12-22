using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // magichomework (docs/10402), ON by default. No tuning value changes. [verified, decompiled].
    // Counters [91120] would, [91121] fixed, [91122] errors.
    //
    // A witch teen finishes half of all homework by magic. EA then sets the progress to exactly 100 and reports "homework finished" only
    // for more than 100, so the wish "Do Homework" stays open, and a teen with a punishment gets no credit for it.
    public static partial class Fixes
    {
        const int kMgwDone = 91120;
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

        static void ApplyMagicHomework()
        {
            if (ShortcutOn("magichomework") && MgwHave("magichomework", sMgwMagic, "Homework.MagicallyComplete"))
                Patch(typeof(Homework), "UpdateProgress", new Type[] { typeof(Sim), typeof(float), typeof(float) }, typeof(MgwHook), "ProgressHook", "ProgressOrig");
        }

        // Pure rule (also used by the check): EA has just finished it by magic and said nothing.
        internal static bool MgwSilent(bool before, bool after, bool magic) { return !before && after && magic; }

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
                bool before = h.IsComplete();
                ProgressOrig(s, rate, deltaTime);
                try { if (s != null && MgwSilent(before, h.IsComplete(), (bool)sMgwMagic.GetValue(h))) MgwTell(h, s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMgwDone + 2]++; }
            }
            public void ProgressOrig(Sim s, float rate, float deltaTime) { }
        }
    }
}
