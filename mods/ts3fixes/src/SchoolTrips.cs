using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Field trips that never end and the failing grade warning (docs/12202). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   fieldtripend    [109060-109062] a field trip that is still open an hour after school is ended with EA's own Exit
    //   failwarnparent  [109063-109065] the failing grade warning leaves out a parent who is not in this world
    public static partial class Fixes
    {
        const int kSctTrip = 109060, kSctWarn = 109063;
        const BindingFlags kSctAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SctDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SctTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SctDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SctHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSctFinish = typeof(FieldTripSituation).GetField("mSchoolFinishTime", kSctAll), sSctAdult = typeof(FieldTripSituation).GetField("mAdult", kSctAll),
            sSctSchool = typeof(FieldTripSituation).GetField("mSchoolLot", kSctAll), sSctWarned = typeof(School).GetField("mReceivedFailingWarning", kSctAll);
        static readonly Type sSctBusWait = typeof(FieldTripSituation).GetNestedType("WaitForBus", kSctAll);
        static AlarmHandle sSctAlarm = AlarmHandle.kInvalidHandle;
        static AlarmManager sSctAlarmOwner;

        static void ApplySchoolTrips()
        {
            if (ShortcutOn("fieldtripend") && SctHave("fieldtripend", sSctFinish, "FieldTripSituation.mSchoolFinishTime") && SctHave("fieldtripend", sSctAdult, "FieldTripSituation.mAdult")
                && SctHave("fieldtripend", sSctSchool, "FieldTripSituation.mSchoolLot") && SctHave("fieldtripend", sSctBusWait, "FieldTripSituation.WaitForBus"))
            {
                World.OnWorldLoadFinishedEventHandler -= SctWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += SctWorldLoaded;
            }
            if (ShortcutOn("failwarnparent") && SctHave("failwarnparent", sSctWarned, "School.mReceivedFailingWarning"))
                Patch(typeof(School), "RegularWorkDayEndAlarmHandler", Type.EmptyTypes, typeof(SctWarnHook), "EndHook", "EndOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is a trip that is still open over? From one hour after school (the time EA gives the bus home) until the next school start.
        // Trips begin in school hours only, so a trip that is open outside them is an old one.
        internal static bool SctOver(float now, float finish, float schoolHours)
        {
            float since = now - finish;
            if (since < 0f) since += 24f;
            return since >= 1f && since < 24f - schoolHours;
        }

        // ---- fieldtripend ------------------------------------------------------------------------------------------------

        // A save can hold children on an old trip, so the first look comes soon after the load; then once an hour.
        static void SctWorldLoaded(object sender, EventArgs e)
        {
            AlarmManager g = AlarmManager.Global;
            if (g == null) return;
            if (sSctAlarm != AlarmHandle.kInvalidHandle && ReferenceEquals(sSctAlarmOwner, g)) g.RemoveAlarm(sSctAlarm);
            sSctAlarmOwner = g;
            sSctAlarm = g.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { SchoolTripPass(); }, 1f, TimeUnit.Hours, "Ts3Fixes.SchoolTrips", AlarmType.NeverPersisted, null);
        }

        // Also called by the forced repro.
        public static void SchoolTripPass()
        {
            try
            {
                if (WorldGone() || !GameStates.IsLiveState || SaveInProgress()) return;
                foreach (FieldTripSituation t in Situation.GetSituations<FieldTripSituation>())
                    if (!t.SituationExited && SctOldTrip(t) && SctTry("fieldtripend", kSctTrip)) SctEndTrip(t);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSctTrip + 2]++; }
        }

        static bool SctHere(Sim s) { return s != null && !s.HasBeenDestroyed && s.InteractionQueue != null; }

        static bool SctOldTrip(FieldTripSituation t)
        {
            float hours = 12f;  // no pupil left: the longest trip EA allows (RabbitHoleFieldTrip.ConfigureInteraction)
            List<Sim> all = SctPeople(t);
            foreach (Sim s in all)
            {
                // still inside, or getting on a bus: they leave by themselves, look again in an hour
                if (s.CurrentInteraction is FieldTripSituation.RabbitHoleFieldTrip || s.CurrentInteraction is CarpoolManager.GetInCarpool) return false;
                if (s.School != null && s.School.DayLength > 0f) hours = s.School.DayLength;
            }
            return SctOver(SimClock.HoursPassedOfDay, (float)sSctFinish.GetValue(t), hours);
        }

        static List<Sim> SctPeople(FieldTripSituation t)
        {
            List<Sim> all = new List<Sim>();
            foreach (Sim s in t.Students) if (SctHere(s)) all.Add(s);
            if (SctHere(t.Adult)) all.Add(t.Adult);
            return all;
        }

        static void SctEndTrip(FieldTripSituation t)
        {
            List<Sim> all = SctPeople(t);
            Lot school = (Lot)sSctSchool.GetValue(t), place = t.Lot;
            // the visit reads the trip without a test when it starts: it must not start any more
            foreach (Sim s in all) s.InteractionQueue.CancelAllInteractionsByType(FieldTripSituation.RabbitHoleFieldTrip.Singleton);
            // EA's Exit takes the trip off everybody on its lists and fails on a Sim who is gone
            t.Students.RemoveAll(delegate(Sim s) { return s == null; });
            t.Exit();
            sSctAdult.SetValue(t, null);
            bool free = t.SituationExited;
            foreach (Sim s in all)
            {
                if (FieldTripSituation.GetFieldTripSituation(s) == t) free = false;
                InteractionInstance now = s.CurrentInteraction;
                if (now != null && now.GetType() == sSctBusWait) s.AddExitReason(ExitReason.StageComplete);  // as EA's bus does
                // as EA does after a trip: the townies go home, the player's Sims do what the player wants. Who is still in class or at
                // an activity is sent home by EA's own school action, now that he is on no trip.
                else if (now is ICountsAsWorking) continue;
                if (s.IsNPC && s.LotCurrent != null && s.LotCurrent != s.LotHome && (s.LotCurrent == school || s.LotCurrent == place)) Sim.MakeSimGoHome(s, false);
            }
            SctDone(free, kSctTrip);
        }

        // ---- failwarnparent ----------------------------------------------------------------------------------------------

        // Would EA's warning meet a parent without a description (he lives in another world)? EA's own conditions.
        static bool SctWarnFails(School s)
        {
            SimDescription d = s.OwnerDescription;
            Sim c = d == null ? null : d.CreatedSim;
            if (c == null || c.CareerManager == null || c.CareerManager.School == null || (bool)sSctWarned.GetValue(s)) return false;
            if (s.Performance > s.SchoolTuning.GradeThresholdF || !c.IsSelectable || d.Genealogy == null) return false;
            foreach (Genealogy p in d.Genealogy.Parents) if (p.SimDescription == null) return true;
            return false;
        }

        public class SctWarnHook
        {
            // EA's warning for the parents who are here; EA's body then sees that it was given and does the rest of the day's end.
            public void EndHook()
            {
                try
                {
                    School s = (School)(object)this;
                    if (SctWarnFails(s) && SctTry("failwarnparent", kSctWarn))
                    {
                        SimDescription d = s.OwnerDescription;
                        sSctWarned.SetValue(s, true);
                        foreach (Genealogy p in d.Genealogy.Parents)
                            if (p.SimDescription != null && p.SimDescription.CreatedSim != null) ActiveTopic.AddToSim(p.SimDescription.CreatedSim, "Worry About Grades", d);
                        s.ShowOccupationTNS(Localization.LocalizeString(d.CreatedSim.IsFemale, "Gameplay/Careers/School:FailingWarning", d));
                        PatchCounters()[kSctWarn + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSctWarn + 2]++; }
                EndOrig();
            }
            public void EndOrig() { }
        }
    }
}
