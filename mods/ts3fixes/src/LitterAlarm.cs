using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // litteralarm (tuning kLitterAlarm, ON by default, restores EA intent; docs/2622).
    //
    // [verified, decompiled PetAdoption] A neighbour litter (sNeighborAdoption, [PersistableStatic], so it is saved) is meant
    // to live kNeighborLitterRemoveDays (3 in the shipped tuning: "How long the litter will exist in the neighborhood"). The
    // removal alarm is AlarmType.NeverPersisted, and PetAdoption.Startup (every world load) starts it again with the full
    // 3 days when a litter exists. A litter is therefore removed only after 3 sim days in ONE session; shorter sessions keep it
    // for good: the puppies or kittens (and the adult "mom" EA made for it) stay in that household, grow up there, and no new
    // litter is offered (the adding alarm starts only from the removal).
    // Fix: after EA's Startup, when EA started the removal alarm for a saved litter, the alarm is moved to the time left of the
    // litter's 3 days: EA's own callback, name, type and owner, at Max(1 sim hour, 3 days - elapsed). Elapsed comes from the
    // litter's own saved data: every SimDescription stamps LastMakeoverReceivedUserDirected = now - 4 weeks when it is made
    // (SimDescription field initializer; only Styling's makeover writes it later, and pets get no makeover), and the litter is
    // made by MakePetDescendant in the same call that starts the first removal alarm. The newest member counts (never early).
    // With no usable stamp (negative or no litter member left) EA's full 3 days stay. Nothing new is saved.
    //
    // Counters: [13820] removal alarm moved to the time left, [13821] EA's alarm kept (fresh litter or no usable stamp),
    // [13822] errors, [14460] would: switch off, EA restarted the full removal time for a litter already partly through it.
    public static partial class Fixes
    {
        const int kLaMoved = 13820, kLaKept = 13821, kLaErrors = 13822, kLaWould = 14460;
        const float kLaMinDays = 1f / 24f;  // 1 sim hour: the alarm never fires during the load itself

        static readonly FieldInfo sLaNeighbor = typeof(PetAdoption).GetField("sNeighborAdoption", kStaticAll);
        static readonly FieldInfo sLaAlarm = typeof(PetAdoption).GetField("sPetFromNeighborRemovalAlarm", kStaticAll);
        static readonly FieldInfo sLaDays = typeof(PetAdoption).GetField("kNeighborLitterRemoveDays", kStaticAll);
        static readonly FieldInfo sLaPets = typeof(PetAdoption.NeighborAdoption).GetField("mPetsToAdopt", kInstAll);
        static readonly MethodInfo sLaCallback = typeof(PetAdoption).GetMethod("NeighborPetRemoveCallBack", kStaticAll, null, Type.EmptyTypes, null);

        static void ApplyLitterAlarm()
        {
            if (!ShortcutOn("litteralarm")) return;
            if (sLaNeighbor == null || sLaAlarm == null || sLaDays == null || sLaPets == null || sLaCallback == null)
            {
                AppliedLog().Add("litteralarm: not found: PetAdoption litter fields / NeighborPetRemoveCallBack (EA's alarm stays)");
                return;
            }
            Patch(typeof(PetAdoption), "Startup", Type.EmptyTypes, typeof(LaHook), "StartupHook", "StartupOrig");
        }

        // Pure (also used by the check): days for the removal alarm. elapsed < 0 means no usable stamp: EA's full time.
        internal static float LaDaysLeft(float lifeDays, float elapsedDays, float minDays)
        {
            if (elapsedDays < 0f || elapsedDays != elapsedDays) return lifeDays;
            float left = lifeDays - elapsedDays;
            return left < minDays ? minDays : (left > lifeDays ? lifeDays : left);
        }

        // Days since the newest litter member was made, from EA's creation stamp; -1 when there is none.
        static float LaElapsed(List<SimDescription> pets)
        {
            float k = SimClock.ConvertFromTicks(new DateAndTime(4, DaysOfTheWeek.Sunday, 0, 0, 0).Ticks, TimeUnit.Days);
            float best = -1f;
            if (pets == null) return best;
            foreach (SimDescription sd in pets)
            {
                if (sd == null) continue;
                float e = SimClock.ElapsedTime(TimeUnit.Days, sd.LastMakeoverReceivedUserDirected) - k;
                if (e < 0f) return -1f;  // a stamp in the future: not EA's creation stamp, keep EA's time
                if (best < 0f || e < best) best = e;
            }
            return best;
        }

        // Read-only detection runs with the switch off too (the forced repro's off arm flips it at runtime): counts would.
        static void LaAfterStartup()
        {
            object na = sLaNeighbor.GetValue(null);
            if (na == null || AlarmManager.Global == null) return;
            AlarmHandle h = (AlarmHandle)sLaAlarm.GetValue(null);
            if (h == AlarmHandle.kInvalidHandle) return;  // EA did not start it (vacation, university or future world)
            float life = (int)sLaDays.GetValue(null);
            float left = LaDaysLeft(life, LaElapsed(sLaPets.GetValue(na) as List<SimDescription>), kLaMinDays);
            int[] c = PatchCounters();
            bool on = ShortcutOn("litteralarm");
            if (!(left < life)) { if (on) c[kLaKept]++; return; }
            if (!on) { c[kLaWould]++; return; }
            AlarmTimerCallback cb = (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sLaCallback);
            AlarmManager.Global.RemoveAlarm(h);
            sLaAlarm.SetValue(null, AlarmManager.Global.AddAlarm(left, TimeUnit.Days, cb, "PetAdoptionNeighborRemove Alarm", AlarmType.NeverPersisted, Household.PetHousehold));
            c[kLaMoved]++;
        }

        public class LaHook
        {
            public static void StartupHook()
            {
                StartupOrig();
                try { LaAfterStartup(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLaErrors]++; }
            }
            public static void StartupOrig() { } // receives PetAdoption.Startup's original body
        }

        // LitterAlarmCheck run|result (read-only). Rows: 2 of 3 days gone -> 1 day; 5 gone -> the 1-hour floor; fresh -> 3;
        // no stamp -> 3. live: the saved litter (members, days since made) and the removal alarm's time left.
        public static object LitterAlarmCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "litteralarm: moved 13820=" + c[13820] + ", kept 13821=" + c[13821] + ", errors 13822=" + c[13822] + ", would 14460=" + c[kLaWould];
            if (what == "result")
            {
                string line = "litteralarm result (switch " + (ShortcutOn("litteralarm") ? "on" : "off") + "): would 14460=" + c[kLaWould]
                    + ", fixed 13820=" + c[kLaMoved] + ", errors 13822=" + c[kLaErrors] + ", kept 13821=" + c[kLaKept];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "litteralarm <run|result>";
            bool on = ShortcutOn("litteralarm");
            bool rows = LaDaysLeft(3f, 2f, kLaMinDays) == 1f && LaDaysLeft(3f, 5f, kLaMinDays) == kLaMinDays
                && LaDaysLeft(3f, 0f, kLaMinDays) == 3f && LaDaysLeft(3f, -1f, kLaMinDays) == 3f;
            string live = "no litter";
            try
            {
                object na = sLaNeighbor == null ? null : sLaNeighbor.GetValue(null);
                if (na != null)
                {
                    List<SimDescription> pets = sLaPets.GetValue(na) as List<SimDescription>;
                    AlarmHandle h = (AlarmHandle)sLaAlarm.GetValue(null);
                    float left = h == AlarmHandle.kInvalidHandle || AlarmManager.Global == null ? -1f : AlarmManager.Global.GetTimeLeft(h, TimeUnit.Days);
                    live = "litter of " + (pets == null ? 0 : pets.Count) + ", made " + LaElapsed(pets).ToString("0.00") + " days ago, removal in " + left.ToString("0.00") + " days";
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { c[kLaErrors]++; live = "error " + e.GetType().Name; }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "litteralarm check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + live + "; hooks=" + EpSwapCount(typeof(LaHook))
                + "/1; verdict: " + verdict + "; " + counters;
        }
    }
}
