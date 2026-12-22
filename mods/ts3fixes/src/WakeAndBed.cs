using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AlarmClock = Sims3.Gameplay.Objects.Electronics.AlarmClock;

namespace Ts3Fixes
{
    // Going to bed and getting up (docs/9900), each with its own switch, ON by default:
    //   selfemployedbedtime [86000-86002] a self-employed Sim has a bed time: he wakes at EA's default hour, as a Sim without a job does
    //   alarmmodernwake     [86003-86005] the modern alarm clock wakes the Sims in its room, as the cheap one does
    //   makebedafter        [86006-86008] a Neat Sim makes the bed after the orders that wait, not before them
    public static partial class Fixes
    {
        const int kWabBed = 86000, kWabAlarm = 86003, kWabMake = 86006;
        const BindingFlags kWabAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WabDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WabTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WabDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WabHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sWabWakeUp = WabWakeUp();
        static readonly FieldInfo sWabSim = sWabWakeUp == null ? null : sWabWakeUp.GetField("mSim", kWabAll);

        // AlarmClock.SetAlarmClock.AlarmWakeUp: a public class inside a private one
        static Type WabWakeUp()
        {
            Type set = typeof(AlarmClock).GetNestedType("SetAlarmClock", kWabAll);
            return set == null ? null : set.GetNestedType("AlarmWakeUp", kWabAll);
        }

        static void ApplyWakeAndBed()
        {
            if (ShortcutOn("selfemployedbedtime"))
                Patch(typeof(Sim), "get_HoursUntilWakeupTime", Type.EmptyTypes, typeof(WabHoursHook), "HoursHook", "HoursOrig");
            if (ShortcutOn("alarmmodernwake") && WabHave("alarmmodernwake", sWabSim, "AlarmClock.AlarmWakeUp.mSim"))
                Patch(sWabWakeUp, "AlarmWakeUpCallback", Type.EmptyTypes, typeof(WabRingHook), "RingHook", "RingOrig");
            if (ShortcutOn("makebedafter"))
                Patch(typeof(Bed), "ShouldMakeBed", new Type[] { typeof(BedData), typeof(Sim) }, typeof(WabMakeHook), "MakeHook", "MakeOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // SkillBasedCareer answers float.MaxValue for "hours until he has to get up": no hour at all.
        internal static bool WabNoHour(float hours) { return hours == float.MaxValue; }

        // A venue that EA keeps open past midnight: every bar, lounge and dance club, the performance venues.
        internal static bool WabNightVenue(bool open, bool hasHours, float opens, float closes) { return open && hasHours && closes < opens; }

        // The switch of a fix on another branch: false while that fix is not in the build.
        static bool WabOther(string sw) { return ShortcutOn(sw); }

        // A vampire whose bed time would be that of a human, the night.
        internal static bool WabNightSim(bool grownVampire, bool ownBedTime) { return grownVampire && !ownBedTime; }

        // Does this entry of the queue go before making the bed? Everything somebody ordered (the player, work, school), not autonomy.
        internal static bool WabGoesFirst(bool autonomous, bool ofThisBed) { return !autonomous && !ofThisBed; }

        // ---- selfemployedbedtime -----------------------------------------------------------------------------------------

        // Sim.HoursUntilWakeupTime asks the career. A self-employed one answers float.MaxValue, which only the alarm clock knows as "use
        // the default hour"; bed time, coffee, naps, sleeping in and the butler's breakfast take it as a number. WakeupTime of the
        // same Sim is right already (06:00 for these careers), so the hours are counted to that.
        // Out for the night there is no bed time, as before the fix: EA's push home at bed time is 3000, a bar pulls with 40-60, and
        // the self-employed would all leave the bars and clubs at 22:00. Open night venue, party, or a group away from home.
        static bool WabStaysOut(Sim s)
        {
            Lot l = s.LotCurrent;
            if (l == null || l == s.LotHome || l == s.VirtualLotHome) return false;
            float opens = 0f, closes = 0f;
            if (l.IsCommunityLot && WabNightVenue(l.IsOpenVenue(), l.GetHoursOfOperation(ref opens, ref closes), opens, closes)) return true;
            Party p = s.GetSituationOfType<Party>();
            return p != null && p.Lot == l || s.GetSituationOfType<GroupingSituation>() != null;
        }

        public class WabHoursHook
        {
            public float HoursHook()
            {
                float h = HoursOrig();
                // The default hour would put a vampire to bed when his night begins. vampbedtime (docs/10801) gives him his own; without it in
                // the build this switch is not known, and he keeps EA's answer.
                Sims3.Gameplay.CAS.SimDescription d = ((Sim)(object)this).SimDescription;
                if (!WabNoHour(h) || d != null && WabNightSim(d.IsVampire && d.YoungAdultOrAbove, WabOther("vampbedtime"))) return h;
                try
                {
                    if (WabStaysOut((Sim)(object)this) || !WabTry("selfemployedbedtime", kWabBed)) return h;
                    h = SimClock.HoursUntil(((Sim)(object)this).WakeupTime);
                    WabDone(!WabNoHour(h), kWabBed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWabBed + 2]++; }
                return h;
            }
            public float HoursOrig() { return 0f; }
        }

        // ---- alarmmodernwake ---------------------------------------------------------------------------------------------

        // The part of EA's callback that wakes the Sims stands inside "if (ShouldVibrate)", with the shaking of the clock. The modern
        // clock does not shake, so it rings and nobody gets up. The same steps are done here for the clocks that do not shake.
        static void WabWake(Sim s, AlarmClock clock)
        {
            if (clock.LotCurrent == s.LotCurrent && clock.RoomId == s.RoomId)
            {
                if (!s.IsSleeping || !WabTry("alarmmodernwake", kWabAlarm)) return;
                s.AddExitReason(ExitReason.Canceled);
                WabDone(s.HasExitReason(ExitReason.Canceled), kWabAlarm);
                return;
            }
            foreach (Sim o in new List<Sim>(clock.LotCurrent.GetSims()))
            {
                if (o == null || o.RoomId != clock.RoomId || !o.IsSleeping || !WabTry("alarmmodernwake", kWabAlarm)) continue;
                ReactToDisturbance.NoiseBroadcastCallback(o, clock, true, Origin.FromAlarmClock, false);
                WabDone(true, kWabAlarm);
            }
        }

        public class WabRingHook
        {
            public void RingHook()
            {
                Sim s = null;
                List<AlarmClock> quiet = null;
                try
                {
                    s = sWabSim.GetValue(this) as Sim;
                    if (s != null)
                        foreach (IAlarmClock c in s.WakeupAlarmClocks)
                        {
                            AlarmClock a = c as AlarmClock;
                            if (a == null || a.ShouldVibrate) continue;
                            if (quiet == null) quiet = new List<AlarmClock>();
                            quiet.Add(a);
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWabAlarm + 2]++; }
                RingOrig();
                if (quiet == null) return;
                try
                {
                    // EA has taken the Sim off the clocks that are not his any more (dead, moved out)
                    foreach (AlarmClock a in quiet)
                        if (!s.HasBeenDestroyed && !a.HasBeenDestroyed && a.LotCurrent != null && s.WakeupAlarmClocks.Contains(a)) WabWake(s, a);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWabAlarm + 2]++; }
            }
            public void RingOrig() { }
        }

        // ---- makebedafter ------------------------------------------------------------------------------------------------

        // GetOutOfBed puts "make the bed" in front of everything that waits. When somebody gave an order, it goes to the end of the
        // queue instead; when the order leads away from this lot, or the bladder is about to fail, the bed stays unmade for now ("Make
        // Bed" is offered to autonomy and to the maid as for any unmade bed). 0 = as EA, 1 = after the orders, 2 = leave the bed.
        static int WabWhen(Bed bed, Sim s)
        {
            int when = s.BuffManager.HasElement(BuffNames.ReallyHasToPee) ? 2 : 0;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null || i == s.CurrentInteraction || !WabGoesFirst(i.Autonomous, i.Target == bed)) continue;
                when = Math.Max(when, i.Target != null && i.Target.LotCurrent == bed.LotCurrent ? 1 : 2);
            }
            return when;
        }

        public class WabMakeHook
        {
            public bool MakeHook(BedData part, Sim sim)
            {
                bool make = MakeOrig(part, sim);
                if (!make) return false;
                try
                {
                    Bed bed = (Bed)(object)this;
                    int when = WabWhen(bed, sim);
                    if (when == 0 || !WabTry("makebedafter", kWabMake)) return true;
                    if (when == 1) sim.InteractionQueue.Add(BedMakeBed.Singleton.CreateInstance(bed, sim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                    WabDone(true, kWabMake);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWabMake + 2]++; }
                return true;
            }
            public bool MakeOrig(BedData part, Sim sim) { return false; }
        }
    }
}
