using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // freegiftkeep (docs/2288, tuning kFreeGiftKeep, on). A celebrity gets a chance of a free gift every 48 to 24 sim hours, by a saved alarm. Every load
    // calls CelebrityManager.OnOwnerSelectabilityChanged for each household Sim, which removes that alarm and starts a full period again. A player whose
    // sessions are shorter than the period never gets a gift. EA's code still runs; the new alarm then gets the time that the old one had left.
    public static partial class Fixes
    {
        static readonly FieldInfo sFgkAlarm = typeof(CelebrityManager).GetField("mFreeStuffAlarmHandle", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplyFreeGiftKeep()
        {
            if (sFgkAlarm == null) return;
            Patch(typeof(CelebrityManager), "OnOwnerSelectabilityChanged", Type.EmptyTypes, typeof(FgkHook), "SelectHook", "SelectOrig");
        }

        // Sim hours until the next chance of a gift; 0 = no alarm. Check: reflect_call Ts3Fixes.Fixes.FreeGiftHours
        static float FgkLeft(CelebrityManager m)
        {
            return AlarmManager.Global == null ? 0f : AlarmManager.Global.GetTimeLeft((AlarmHandle)sFgkAlarm.GetValue(m), TimeUnit.Hours);
        }

        public static string FreeGiftHours()
        {
            Sim s = Sim.ActiveActor;
            return s == null || s.CelebrityManager == null ? "no Sim" : "freegiftkeep: " + FgkLeft(s.CelebrityManager).ToString("0.0") + " h left, level " + s.CelebrityManager.Level;
        }

        public class FgkHook
        {
            public void SelectHook()
            {
                CelebrityManager m = (CelebrityManager)(object)this;
                float left = ShortcutOn("freegiftkeep") ? FgkLeft(m) : 0f;
                SelectOrig();
                if (left > 0f && left < FgkLeft(m)) AlarmManager.Global.SetNewAlarmTime((AlarmHandle)sFgkAlarm.GetValue(m), left, TimeUnit.Hours);
            }

            public void SelectOrig() { }   // receives EA's body
        }
    }
}
