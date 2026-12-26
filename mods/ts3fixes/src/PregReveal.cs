using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pregreveal (tuning kPregReveal, ON by default, restores EA intent; docs/5003). A pregnancy whose reveal is lost is
    // never shown: no bump, no Pregnant buff, no announcement, no maternity leave, the job kept.
    //
    // [verified, decompiled Pregnancy.HourlyCallback / ShowPregnancy / Continue] HourlyCallback AddNexts the hidden
    // ShowPregnancy only when mHourOfPregnancy == kHourToShowPregnantBuff (24), ignoring the result; nothing else pushes it.
    // ShowPregnancy.Run sets mHasShownPregnancy, calls SimDescription.ShowPregnancy, adds the Pregnant buff, the
    // "Announce Pregnancy" topics, TryToGiveLeave and Occupation.RemoveAllJobs. When that queued interaction is removed
    // before it runs (a reset or a cleared queue in that hour), the mom goes on to hour 70 unrevealed. Continue (Sim
    // instantiation, load, travel) re-adds the Pregnant buff at hour >= 24, so after a load the mom has the buff and this
    // fix leaves her alone (no second reveal after travel, where mHasShownPregnancy is not carried over).
    // Also: ShowPregnancy.Definition.Test reads a.SimDescription.Pregnancy.mHasShownPregnancy with no null check, so a
    // queued reveal whose pregnancy was cleared meanwhile throws in the queue's re-test.
    // Fix: after EA's HourlyCallback, for hour 25..69, not shown, no Pregnant buff, no ShowPregnancy queued or running: EA's
    // own ShowPregnancy pushed exactly as EA pushes it (same priority, hidden, not cancellable, AddNext). The Test returns
    // false when the pregnancy is gone.
    // Counters: [43630] reveal pushed again (on), [43631] would (runtime switch off), [43632] errors, [43633] Test null
    // guards. Check: PregRevealChecks.cs.
    public static partial class Fixes
    {
        const int kPrvFixed = 43630, kPrvWould = 43631, kPrvErrors = 43632, kPrvGuard = 43633;
        static readonly Type sPrvShowType = typeof(Pregnancy).GetNestedType("ShowPregnancy", BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sPrvHour = typeof(Pregnancy).GetField("mHourOfPregnancy", kInstAll);
        static readonly FieldInfo sPrvShown = typeof(Pregnancy).GetField("mHasShownPregnancy", kInstAll);
        static readonly FieldInfo sPrvHourShow = typeof(Pregnancy).GetField("kHourToShowPregnantBuff", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sPrvHourContr = typeof(Pregnancy).GetField("kHourToStartContractions", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static InteractionDefinition sPrvSingleton;

        static void ApplyPregReveal()
        {
            if (!ShortcutOn("pregreveal")) return;
            FieldInfo single = sPrvShowType != null ? sPrvShowType.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic) : null;
            sPrvSingleton = single != null ? single.GetValue(null) as InteractionDefinition : null;
            if (sPrvSingleton == null || sPrvHour == null || sPrvShown == null || sPrvHourShow == null || sPrvHourContr == null)
            {
                AppliedLog().Add("pregreveal: Pregnancy.ShowPregnancy or its fields not found, not patched");
                return;
            }
            Patch(typeof(Pregnancy), "HourlyCallback", Type.EmptyTypes, typeof(PrevHook), "HourlyHook", "HourlyOrig");
            Type def = sPrvSingleton.GetType();
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PrevHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): 0 nothing, 1 would (off), 2 push EA's reveal.
        internal static int PrvAction(bool on, int hour, int showHour, int contrHour, bool shown, bool hasBuff, bool queued)
        {
            if (hour <= showHour || hour >= contrHour || shown || hasBuff || queued) return 0;
            return on ? 2 : 1;
        }

        static bool PrvQueued(Sim s)
        {
            InteractionQueue q = s.InteractionQueue;
            return q != null && q.HasInteractionOfType(sPrvShowType);
        }

        // after EA's hourly update, for one pregnancy (the alarm runs on the instantiated mom)
        static void PrvAfterHour(Pregnancy p)
        {
            Sim mom = p.Mom;
            if (mom == null || mom.HasBeenDestroyed || mom.BuffManager == null || mom.SimDescription == null || mom.SimDescription.Pregnancy != p) return;
            int act = PrvAction(ShortcutOn("pregreveal"), (int)sPrvHour.GetValue(p), (int)sPrvHourShow.GetValue(null), (int)sPrvHourContr.GetValue(null),
                (bool)sPrvShown.GetValue(p), mom.BuffManager.HasElement(BuffNames.Pregnant), PrvQueued(mom));
            if (act == 1) { PatchCounters()[kPrvWould]++; return; }
            if (act != 2) return;
            InteractionInstance ii = sPrvSingleton.CreateInstance(mom, mom, new InteractionPriority(InteractionPriorityLevel.ESRB), false, false);
            ii.Hidden = true;
            if (mom.InteractionQueue.AddNext(ii)) PatchCounters()[kPrvFixed]++;
        }

        public class PrevHook
        {
            public void HourlyHook()
            {
                HourlyOrig();
                try
                {
                    Pregnancy p = (Pregnancy)(object)this;
                    if (p.GetType() == typeof(Pregnancy)) PrvAfterHour(p);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrvErrors]++; }
            }
            public void HourlyOrig() { } // Pregnancy.HourlyCallback

            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (a == null || a.SimDescription == null || a.SimDescription.Pregnancy == null) { PatchCounters()[kPrvGuard]++; return false; }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // Pregnancy+ShowPregnancy+Definition.Test
        }
    }
}
