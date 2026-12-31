using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wildflowertrip (docs/12649), ON by default (EA bug). No tuning change, nothing new in a save.
    // Wildflower.PostWorldInit starts listening for the change of season, but not while a trip is under way, and coming home still counts as under way.
    // Until the next load the flowers neither go in winter nor come in spring. Here: in a home town the listener is added when it is missing.
    public static partial class Fixes
    {
        const int kWftWould = 121224;  // starts without the listener (off) / listener added (on) / errors
        static readonly FieldInfo sWftField = typeof(Wildflower).GetField("sSeasonChangedListener", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly MethodInfo sWftChanged = typeof(Wildflower).GetMethod("OnSeasonChanged", BindingFlags.Static | BindingFlags.NonPublic);

        static void ApplyWildflowerTrip()
        {
            if (sWftField == null || sWftChanged == null) { AppliedLog().Add("wildflowertrip: not found: Wildflower.sSeasonChangedListener or OnSeasonChanged"); return; }
            Patch(typeof(Wildflower), "PostWorldInit", Type.EmptyTypes, typeof(WftHook), "InitHook", "InitOrig");
        }

        static void WftStarted()
        {
            try
            {
                WorldType t = GameUtils.GetCurrentWorldType();
                if (!GameStates.IsTravelling || (t != WorldType.Base && t != WorldType.Downtown) || EventTracker.Instance == null) return;
                EventListener l = sWftField.GetValue(null) as EventListener;
                if (l != null && EventTracker.ContainsListener(l)) return;
                if (!ShortcutOn("wildflowertrip")) { PatchCounters()[kWftWould]++; return; }
                if (l != null) EventTracker.AddListener(l);
                else sWftField.SetValue(null, EventTracker.AddListener(EventTypeId.kSeasonTransition, (ProcessEventDelegate)Bind(typeof(ProcessEventDelegate), null, sWftChanged)));
                PatchCounters()[kWftWould + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWftWould + 2]++; }
        }

        public static class WftHook
        {
            public static void InitHook() { InitOrig(); WftStarted(); }
            public static void InitOrig() { } // receives Wildflower.PostWorldInit
        }
    }
}
