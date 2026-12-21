using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // fountainclean / fountaincleanhh (tunings kFountainClean / kFountainCleanHousehold, off by default; docs/2325). EA bug fix
    // in the store chocolate fountain.
    //
    // [verified, decompiled] ChocolateFountain+CleanOut.Run sets Target.mBeingCleaned = true, then animates, carries the
    // trash bag to a can and only clears the flag at the normal end. CleanOut has no Cleanup override and ChocolateFountain
    // has no DoReset that clears it, so a Sim reset or an exception during the clean keeps the flag. CleanOut's Test refuses
    // the fountain while it is set (target.InUse || target.mBeingCleaned) and Run returns at once, so the fountain can never
    // be cleaned again. The field is saved with the fountain. EA's sibling ChangeChocolate clears its own mIsChanging flag in
    // Cleanup, which shows the intent.
    // Fix: when CleanOut.Run ends by any path, the flag is still set and no other Sim is running a CleanOut on this fountain,
    // EA's normal-path release runs (mBeingCleaned = false). The flag is saved object data and the Sim may be a household Sim:
    // household, selected and unknown-scope Sims need fountaincleanhh.
    //
    // Counters: [12640] flags cleared (non-household), [12641] cleared (household, fountaincleanhh), [12642] household left to
    // EA (fountaincleanhh off), [12643] left: another Sim is cleaning, [12644] errors, [16300] would-fix (both switches off: the
    // flag is still set at the end and no other cleaner, EA keeps it; read-only). Check: FountainCleanChecks.cs.
    public static partial class Fixes
    {
        const int kFclFreed = 12640, kFclFreedHh = 12641, kFclHhLeft = 12642, kFclOther = 12643, kFclErrors = 12644, kFclWould = 16300;
        const BindingFlags kFclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sFclBeing = typeof(ChocolateFountain).GetField("mBeingCleaned", kFclAll);
        static readonly Type sFclClean = typeof(ChocolateFountain).GetNestedType("CleanOut", kFclAll);

        static void ApplyFountainClean()
        {
            if (sFclBeing == null || sFclClean == null)
            {
                AppliedLog().Add("fountainclean: ChocolateFountain.mBeingCleaned or CleanOut not found, not patched");
                return;
            }
            Patch(typeof(ChocolateFountain).GetNestedType("CleanOut", kFclAll), "Run", typeof(FclHook), "RunHook", "RunOrig");
        }

        // ---- decision (also used by the check): 0 = leave, 1 = clear the flag, 2 = household left to EA, 3 = another cleaner ----
        internal static int FclDecide(bool on, bool onHh, bool household, bool stillFlagged, bool otherCleaner)
        {
            if (!stillFlagged) return 0;
            if (otherCleaner) return (on || onHh) ? 3 : 0;
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        // Another Sim on the fountain's use list whose current interaction is a CleanOut on it (EA sets the flag and calls
        // StandardEntry without a yield in between, so a running cleaner is always on the use list).
        static bool FclOtherCleaner(ChocolateFountain t, Sim a)
        {
            if (t.ActorsUsingMe == null) return false;
            foreach (Sim s in t.ActorsUsingMe)
            {
                if (s == null || s == a || s.HasBeenDestroyed) continue;
                InteractionInstance cur = s.CurrentInteraction;
                if (cur != null && object.ReferenceEquals(cur.Target, t) && sFclClean.IsInstanceOfType(cur)) return true;
            }
            return false;
        }

        static void FclAfter(InteractionInstance ii)
        {
            int[] c = PatchCounters();
            try
            {
                Sim a = ii.InstanceActor as Sim;
                ChocolateFountain t = ii.Target as ChocolateFountain;
                if (a == null || t == null || t.HasBeenDestroyed) return;
                bool flagged = (bool)sFclBeing.GetValue(t);
                bool hh = IsPlayerSim(a);
                bool on = ShortcutOn("fountainclean"), onHh = ShortcutOn("fountaincleanhh");
                bool other = flagged && FclOtherCleaner(t, a);
                if (!on && !onHh)
                {
                    if (FclDecide(true, true, hh, flagged, other) == 1) c[kFclWould]++;  // would-fix, EA keeps the flag
                    return;
                }
                int d = FclDecide(on, onHh, hh, flagged, other);
                if (d == 2) { c[kFclHhLeft]++; return; }
                if (d == 3) { c[kFclOther]++; return; }
                if (d != 1) return;
                sFclBeing.SetValue(t, false);  // EA's normal-path release in CleanOut.Run
                c[hh ? kFclFreedHh : kFclFreed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFclErrors]++; }
        }

        public class FclHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { FclAfter(ii); }  // both off: only the would-fix count, EA's behaviour unchanged
            }
            public bool RunOrig() { return false; } // receives ChocolateFountain+CleanOut.Run's original body
        }
    }
}
