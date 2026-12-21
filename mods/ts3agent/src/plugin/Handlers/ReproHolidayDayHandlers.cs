using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // repro_holidaydaycount {op: "arm" | "check" | "restore", days: 1, samples: 300} (repro-1221; forced repro
    //   holidaydaycount-forced). Seasons needed.
    //   arm: keeps the saved HolidayManager.mStartDateTimeOfHoliday once, sets it to the midnight `days` whole days ahead
    //     (days 1 = the eve of the holiday, when Trick or Treat opens), then a task calls EA's
    //     HolidayManager.HowManyDaysUntilAHoliday once per frame for `samples` frames while the clock runs. EA finds "today's
    //     midnight" with float hours truncated to ticks; in roughly a third of the ticks of a day that lands a tick after
    //     midnight and EA answers days - 1 (or -1 on the day itself); ts3fixes' hook judges each call.
    //     Answer: {"days":1,"start_ticks":..,"now_ticks":..,"armed":true}.
    //   check: {"samples":<calls made>,"done":<all made>,"not_days":<answers other than days>}. not_days counts the answers
    //     the caller got: > 0 with the switch off (EA's), 0 with it on.
    //   restore: the saved start back (cleanup). The switch itself is flipped by the repro's `patches` steps, never here.
    public static partial class Handlers
    {
        static void RegisterReproHolidayDay() { Dispatcher.Register("repro_holidaydaycount", ReproHolidayDay); }

        static readonly FieldInfo sRhdStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", BindingFlags.Instance | BindingFlags.NonPublic);
        static DateAndTime sRhdOld;
        static bool sRhdSaved, sRhdDone;
        static int sRhdN, sRhdMiss;

        static object ReproHolidayDay(Args a)
        {
            RequireLive();
            string op = a.Str("op", "arm");
            HolidayManager hm = HolidayManager.Instance;
            if (sRhdStart == null) throw new McpException("repro_holidaydaycount: HolidayManager.mStartDateTimeOfHoliday not found");
            if (hm == null || !SeasonsManager.Enabled) throw new McpException("repro_holidaydaycount: no HolidayManager (Seasons needed)");
            Dictionary<string, object> r = Util.Obj();
            if (op == "restore")
            {
                if (sRhdSaved) sRhdStart.SetValue(hm, sRhdOld);
                r["restored"] = sRhdSaved;
                sRhdSaved = false;
                return r;
            }
            if (op == "check")
            {
                r["samples"] = sRhdN; r["done"] = sRhdDone; r["not_days"] = sRhdMiss;
                return r;
            }
            if (op != "arm") throw new McpException("repro_holidaydaycount: op arm|check|restore");
            int days = (int)a.Long("days", 1);
            int samples = (int)a.Long("samples", 300);
            if (!sRhdSaved) { sRhdOld = (DateAndTime)sRhdStart.GetValue(hm); sRhdSaved = true; }
            long day = SimClock.ConvertToTicks(1f, TimeUnit.Days);
            sRhdStart.SetValue(hm, new DateAndTime((SimClock.CurrentTicks / day + days) * day));
            sRhdN = sRhdMiss = 0; sRhdDone = false;
            RunAsync("repro_holidaydaycount sampler", delegate
            {
                for (int i = 0; i < samples; i++)
                {
                    if (hm.HowManyDaysUntilAHoliday() != days) sRhdMiss++;
                    sRhdN++;
                    Simulator.Sleep(1);
                }
                sRhdDone = true;
            });
            r["days"] = days;
            r["start_ticks"] = ((DateAndTime)sRhdStart.GetValue(hm)).Ticks;
            r["now_ticks"] = SimClock.CurrentTicks;
            r["armed"] = true;
            return r;
        }
    }
}
