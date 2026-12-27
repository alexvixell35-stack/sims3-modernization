using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // strollalone (docs/12548, on by default: EA bug fix). [read in decompiled Stroller.GoOnStroll and GoOnStrollSocial]
    // EA lets a Sim choose the stroll with the stroller on his own (tuning: autonomous allowed, advertises fun and social), but Run wants
    // a child picked in the player's window and gives up without one. Fix: on his own he takes one of EA's own valid children, by
    // preference his own, then EA's body runs. On his own the test also says no at night, in rain, snow or hail, in a heat or cold wave,
    // when every child sleeps, and when his work or school starts within the walk's length plus an hour. An order of the player is EA's.
    // [120532] would, [120533] fixed, [120534] errors
    public static partial class Fixes
    {
        const int kStaWould = 120532;
        const int kStaSpareHours = 1;  // kept free between the walk and work
        static readonly Type sStaOrder = typeof(Stroller).GetNestedType("GoOnStroll", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sStaDef = sStaOrder == null ? null : sStaOrder.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sStaLengthField = typeof(Stroller.GoOnStrollSocial).GetField("kTimeToStrollInMinutes", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static float sStaHours = float.NaN;  // EA's length of the walk in hours, read at the first test (the tunings are in by then)

        // from ApplyTuned
        static void ApplyStrollAlone()
        {
            if (!ShortcutOn("strollalone")) return;
            if (sStaDef == null || sStaLengthField == null) { AppliedLog().Add("strollalone: not found: Stroller.GoOnStroll, its Definition or kTimeToStrollInMinutes"); return; }
            Patch(sStaDef, "Test", typeof(StaTestHook), "TestHook", "TestOrig");
            Patch(sStaOrder, "RunFromInventory", typeof(StaRunHook), "RunHook", "RunOrig");
        }

        // Pure: is this a time for a walk with a small child?
        internal static bool StaGoodTime(bool night, bool wet, bool wave, bool work) { return !night && !wet && !wave && !work; }

        internal static bool StaWet(Weather w) { return w == Weather.Rain || w == Weather.Snow || w == Weather.Hail || w == Weather.BewitchingRain || w == Weather.RevivingSprinkle; }

        // Work or school runs now or starts within the hours given. Asks EA's own timetable hour by hour.
        static bool StaWorkSoon(Occupation job, float hours)
        {
            if (job == null) return false;
            DateAndTime now = SimClock.CurrentTime();
            for (float h = 0f; h < hours; h += 1f)
                if (job.IsWorkHour(SimClock.Add(now, TimeUnit.Hours, h))) return true;
            return job.IsWorkHour(SimClock.Add(now, TimeUnit.Hours, hours));
        }

        static bool StaNight(float hoursAhead)
        {
            return SimClock.IsTimeBetweenTimes(SimClock.Add(SimClock.CurrentTime(), TimeUnit.Hours, hoursAhead).Hour, World.GetSunsetTime(), World.GetSunriseTime());
        }

        static bool StaTimeOk(Sim a)
        {
            if (float.IsNaN(sStaHours)) sStaHours = (float)sStaLengthField.GetValue(null) / 60f;
            bool seasons = SeasonsManager.Enabled;
            float busy = sStaHours + kStaSpareHours;
            return StaGoodTime(SimClock.IsNightTime() || StaNight(sStaHours), seasons && StaWet(SeasonsManager.CurrentWeather),
                seasons && SeasonsManager.GetTemperatureWaveType() != SimDisplay.WaveTypes.None,
                StaWorkSoon(a.Occupation, busy) || StaWorkSoon(a.School, busy));
        }

        // The child he takes: awake, not in somebody else's arms, his own before the others of the household. Null: nobody. Reads only.
        static Sim StaChild(Sim a, Stroller s)
        {
            Sim other = null;
            foreach (Sim c in s.GetValidFollowers(a))
            {
                if (c == null || c.HasBeenDestroyed || c.IsSleeping) continue;
                Sim holder = c.Posture == null ? null : c.Posture.Container as Sim;
                if (holder != null && holder != c && holder != a) continue;  // in somebody else's arms: EA refuses the walk (Age_HeldByOtherSim)
                if (a.Genealogy != null && c.Genealogy != null && a.Genealogy.Children.Contains(c.Genealogy)) return c;
                if (other == null) other = c;
            }
            return other;
        }

        public class StaTestHook
        {
            public bool TestHook(Sim a, Stroller target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                if (!isAutonomous || !ShortcutOn("strollalone")) return true;
                try { return StaTimeOk(a) && StaChild(a, target) != null; }
                catch (ResetException) { throw; }
                catch (Exception) { if (!OnWorker()) PatchCounters()[kStaWould + 2]++; return false; }  // not sure: he stays at home, as before
            }
            public bool TestOrig(Sim a, Stroller target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives GoOnStroll.Definition.Test
        }

        public class StaRunHook
        {
            public bool RunHook()
            {
                StaPick((InteractionInstance)(object)this);
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives GoOnStroll.RunFromInventory
        }

        // On his own and nothing picked: his child stands in for the one of the player's window.
        static void StaPick(InteractionInstance order)
        {
            try
            {
                if (order == null || !order.Autonomous) return;
                List<object> picked = order.SelectedObjects;
                if (picked != null && picked.Count > 0) return;
                Sim a = order.InstanceActor;
                Stroller s = order.Target as Stroller;
                Sim child = a == null || s == null ? null : StaChild(a, s);
                if (child == null) return;
                bool on = ShortcutOn("strollalone");
                PatchCounters()[on ? kStaWould + 1 : kStaWould]++;
                if (!on) return;
                picked = new List<object>();
                picked.Add(child);
                order.SelectedObjects = picked;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStaWould + 2]++; }
        }
    }
}
