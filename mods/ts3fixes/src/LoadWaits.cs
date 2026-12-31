using System;
using System.Reflection;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // loadwaits (docs/2290, tuning kLoadWaits, on). Two waits are not saved and start again from zero at every load:
    // - the daily chance of an evil gnome in the mail (EvilMagicGnomeUtil) needs 24 sim hours in one session;
    // - the next neighbour litter (PetAdoption) needs a whole sim day too (kNeighborLitterAddDays, shipped as 1 to 1).
    // Players with short sessions never see either. After a load the gnome's day ends at a fixed hour. The litter gets a new wait in whole days, each
    // midnight with the same chance (on average the tuned time; shipped: the next midnight), so it does not matter how often the wait is drawn again. Nothing is saved.
    public static partial class Fixes
    {
        const float kLwGnomeHour = 10f;
        static readonly FieldInfo sLwGnome = typeof(EvilMagicGnomeUtil).GetField("sTryToMailEvilGnomeAlarm", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sLwLitter = typeof(PetAdoption).GetField("sPetFromNeighborAddingAlarm", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly FieldInfo sLwDays = typeof(PetAdoption).GetField("kNeighborLitterAddDays", BindingFlags.Static | BindingFlags.NonPublic);

        static void ApplyLoadWaits()
        {
            World.OnWorldLoadFinishedEventHandler -= LwWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += LwWorldLoaded;
        }

        static void LwWorldLoaded(object sender, EventArgs e)
        {
            if (ShortcutOn("loadwaits")) AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, LwAdjust, "ts3fixes loadwaits", AlarmType.NeverPersisted, null);
        }

        static float LwHoursTo(float hour) { float h = (hour - SimClock.CurrentTime().Hour + 24f) % 24f; return h < 0.05f ? h + 24f : h; }

        static float LwLeft(FieldInfo alarm) { return alarm == null ? 0f : AlarmManager.Global.GetTimeLeft((AlarmHandle)alarm.GetValue(null), TimeUnit.Hours); }

        // whole days until the first success of a daily chance with this mean; every day has the same chance, so drawing again does not make it longer
        static int LwDraw(float meanDays)
        {
            int days = 1;
            while (days < 30 && !RandomUtil.RandomChance01(1f / meanDays)) days++;
            return days;
        }

        static float LwMeanDays() { int[] d = (int[])sLwDays.GetValue(null); return Math.Max(1f, (d[0] + d[1]) / 2f); }

        static void LwAdjust()
        {
            if (LwLeft(sLwGnome) > 0f) AlarmManager.Global.SetNewAlarmTime((AlarmHandle)sLwGnome.GetValue(null), LwHoursTo(kLwGnomeHour), TimeUnit.Hours);
            if (sLwDays != null && LwLeft(sLwLitter) > 0f)
                AlarmManager.Global.SetNewAlarmTime((AlarmHandle)sLwLitter.GetValue(null), LwHoursTo(0f) + 24f * (LwDraw(LwMeanDays()) - 1), TimeUnit.Hours);
        }

        // Check: reflect_call Ts3Fixes.Fixes.LoadWaitsState
        public static string LoadWaitsState()
        {
            float sum = 0f, now = SimClock.CurrentTime().Hour, g = LwLeft(sLwGnome), l = LwLeft(sLwLitter);
            for (int i = 0; i < 2000; i++) sum += LwDraw(LwMeanDays());
            bool gnome = g > 0f && Math.Abs((now + g) % 24f - kLwGnomeHour) < 0.1f, litter = l > 0f && Math.Abs((now + l + 12f) % 24f - 12f) < 0.1f;
            return "loadwaits: at " + now.ToString("0.0") + " h; gnome in " + g.ToString("0.0") + " h (at " + ((now + g) % 24f).ToString("0.0") + "); litter in "
                + l.ToString("0.0") + " h (at " + ((now + l) % 24f).ToString("0.0") + "); mean of 2000 litter waits " + (sum / 2000f).ToString("0.00") + " days; verdict: "
                + (g <= 0f || l <= 0f ? "NOT TESTED" : gnome && litter ? "FIXED" : !gnome && !litter ? "BROKEN" : "HALF");
        }
    }
}
