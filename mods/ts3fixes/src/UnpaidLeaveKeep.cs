using System;
using System.Reflection;
using Sims3.Gameplay.Careers;

namespace Ts3Fixes
{
    // unpaidkeep (docs/2291, tuning kUnpaidKeep, on). A Sim on unpaid leave (1, 2 or 5 days, asked for by phone) who then gets paid days off, for a wedding,
    // an adoption or a pregnancy, loses the whole rest of the unpaid leave: Occupation.TakePaidTimeOff sets it to 0. The time until they may ask again stays.
    // The paid days still replace unpaid ones, but only as many as were given, so days off never make the leave shorter.
    public static partial class Fixes
    {
        static readonly FieldInfo sUlkUnpaid = typeof(Occupation).GetField("mUnpaidDaysOff", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sUlkHours = typeof(Occupation).GetMethod("SetHoursUntilWork", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);

        static void ApplyUnpaidLeaveKeep()
        {
            if (sUlkUnpaid == null || sUlkHours == null) return;
            Patch(typeof(Occupation), "TakePaidTimeOff", new Type[] { typeof(int) }, typeof(UlkHook), "PaidHook", "PaidOrig");
        }

        public class UlkHook
        {
            public void PaidHook(int daysOff)
            {
                object job = this;
                int before = ShortcutOn("unpaidkeep") ? (int)sUlkUnpaid.GetValue(job) : 0;
                PaidOrig(daysOff);
                if (daysOff <= 0 || before <= daysOff) return;
                sUlkUnpaid.SetValue(job, before - daysOff);
                sUlkHours.Invoke(job, null);
            }

            public void PaidOrig(int daysOff) { }   // receives EA's body
        }
    }
}
