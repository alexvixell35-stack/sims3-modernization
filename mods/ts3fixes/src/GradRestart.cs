using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // gradrestart (kGradRestart, docs/2084). EA bug: a Sim ages up to young adult and the graduation never comes.
    //
    // The night after the birthday AgingManager.DayPassedCallback calls School.GraduateSim. It puts the Sim into the saved list
    // School.sGraduatingSims and sets the 6:30 alarm (notice, then the 10:30 "Force graduation" alarm), but only when the list was
    // null. The list becomes null again only when its last Sim has graduated. A Sim whose graduation ended without a diploma (the
    // player cancelled City Hall, the Sim left the world or was removed on the way) stays in it for good, also in the save: every
    // later graduate is added to the old list, no alarm is set, and nobody in that town ever graduates again.
    //
    // Second way to the same end: GraduateSim throws for a Sim without a household, after it was added. DayPassedCallback ends
    // there, the Sim is tried again the next night, and List.Add throws for it every night, so the graduates after it never start.
    //
    // Fix: a check at 0:03, half a day after any ceremony began and just before the day pass, so whoever is still in the list then is
    // a leftover. The list is dropped and each leftover who has no diploma yet goes through EA's GraduateSim again, which sets the
    // alarm. The check is one alarm, set only while there is a list: when a graduation starts and after a load. Not a hook on
    // DayPassedCallback: NRaas Overwatch runs its own copy of that method. GraduateSim skips a Sim that is already in the list, and
    // one without household or careers graduates without a ceremony, as EA does for every Sim outside the played household.
    // [2199] leftovers put back.
    public static partial class Fixes
    {
        static int sGrsLines;

        static void ApplyGradRestart()
        {
            if (!ShortcutOn("gradrestart")) return;  // the swaps only when on at load
            if (sGradTable == null) { AppliedLog().Add("gradrestart: School.sGraduatingSims not found, not patched"); return; }
            Patch(typeof(School), "GraduateSim", new Type[] { typeof(SimDescription) }, typeof(GrsSimHook), "SimHook", "SimOrig");
            World.OnWorldLoadFinishedEventHandler -= GrsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += GrsWorldLoaded;
        }

        static AlarmHandle sGrsAlarm = AlarmHandle.kInvalidHandle;

        static void GrsWorldLoaded(object sender, EventArgs e)
        {
            sGrsAlarm = AlarmHandle.kInvalidHandle;  // the handle was one of the world before
            try { GrsArm(); }
            catch (Exception x) { ShortcutLog("gradrestart: " + x.GetType().Name + ": " + x.Message); }
        }

        // Sets the check of the next midnight when there is a list and no check yet.
        static void GrsArm()
        {
            if (!ShortcutOn("gradrestart") || sGrsAlarm != AlarmHandle.kInvalidHandle || sGradTable.GetValue(null) == null) return;
            sGrsAlarm = AlarmManager.Global.AddAlarm(24.05f - SimClock.HoursPassedOfDay, TimeUnit.Hours, GrsMidnight, "Ts3Fixes.GradRestart", AlarmType.NeverPersisted, null);
        }

        static void GrsMidnight()
        {
            sGrsAlarm = AlarmHandle.kInvalidHandle;
            try { GrsRestart(); }
            catch (Exception e) { if (sGrsLines++ < 5) ShortcutLog("gradrestart: " + e.GetType().Name + ": " + e.Message); }
        }

        public class GrsSimHook
        {
            public static void SimHook(SimDescription simDesc)
            {
                if (ShortcutOn("gradrestart") && GrsSkip(simDesc)) return;
                SimOrig(simDesc);
                GrsArm();
            }
            public static void SimOrig(SimDescription simDesc) { }  // receives School.GraduateSim's original body
        }

        static bool GrsSkip(SimDescription d)
        {
            if (d == null) return true;
            IDictionary table = sGradTable.GetValue(null) as IDictionary;
            if (table != null && table.Contains(d)) return true;
            if (d.Household != null && d.CareerManager != null) return false;
            d.GraduationType = GraduationType.Graduate;
            return true;
        }

        static void GrsRestart()
        {
            if (!ShortcutOn("gradrestart")) return;
            IDictionary table = sGradTable.GetValue(null) as IDictionary;
            if (table == null) return;
            List<SimDescription> left = new List<SimDescription>();
            foreach (object k in table.Keys) if (k is SimDescription) left.Add((SimDescription)k);
            sGradTable.SetValue(null, null);
            foreach (SimDescription d in left)
            {
                if (!d.IsValidDescription || d.GraduationType != GraduationType.None) continue;
                School.GraduateSim(d);
                PatchCounters()[2199]++;
                if (sGrsLines++ < 20) ShortcutLog("gradrestart: " + d.FullName + " was left in the graduation list without a diploma, starts again");
            }
        }

        // Repro (tools/harness/repros.json gradrestart-check). "setup" makes the state of the report with two Sims of the active
        // household: one sits in the list as after a cancelled ceremony, the other had the birthday yesterday (EA's day pass brings
        // it to the graduation). "state" tells who is in the list, both diplomas and the alarms. "load" does what the fix does after a
        // world load, "night" what it does at midnight. "end" puts the diplomas and the list back.
        static SimDescription sGrsA, sGrsB;
        static GraduationType sGrsAWas, sGrsBWas;
        static int sGrsBDays;

        static int GrsAlarms(string callback)
        {
            int n = 0;
            FieldInfo fT = typeof(AlarmManager).GetField("mTimers", kInstAll), fN = null;
            foreach (DictionaryEntry e in (IDictionary)fT.GetValue(AlarmManager.Global))
                foreach (object t in (IEnumerable)e.Value)
                {
                    if (t == null) continue;
                    if (fN == null) fN = t.GetType().GetField("CallBack", kInstAll);
                    Delegate c = fN.GetValue(t) as Delegate;
                    if (c != null && c.Method != null && c.Method.Name == callback) n++;
                }
            return n;
        }

        static string GrsState()
        {
            IDictionary table = sGradTable.GetValue(null) as IDictionary;
            string list = "";
            if (table != null)
                foreach (DictionaryEntry e in table)
                    list += (list == "" ? "" : ", ") + ((SimDescription)e.Key).FullName + " " + e.Value.GetType().GetField("State", kInstAll).GetValue(e.Value);
            return "day " + SimClock.ElapsedCalendarDays() + " " + SimClock.HoursPassedOfDay.ToString("0.0") + " h; list: " + (table == null ? "null" : list == "" ? "empty" : list)
                + "; notice alarm " + GrsAlarms("ShowGraduationMessageCallback") + ", ceremony alarm " + GrsAlarms("StartGraduationCallback")
                + "; leftover " + (sGrsA == null ? "-" : sGrsA.FullName + " " + sGrsA.GraduationType)
                + "; birthday Sim " + (sGrsB == null ? "-" : sGrsB.FullName + " " + sGrsB.GraduationType + " days " + sGrsB.UserDaysInCurrentAge)
                + "; put back [2199]=" + PatchCounters()[2199];
        }

        public static object GradRestartCheck(string what)
        {
            if (what == "state") return GrsState();
            if (what == "load") { GrsWorldLoaded(null, null); return GrsState() + "; check alarm " + GrsAlarms("GrsMidnight"); }
            if (what == "night") { GrsRestart(); return GrsState(); }
            if (what == "end")
            {
                if (sGrsA != null) sGrsA.GraduationType = sGrsAWas;
                if (sGrsB != null) { sGrsB.GraduationType = sGrsBWas; sGrsB.UserDaysInCurrentAge = sGrsBDays; }
                sGradTable.SetValue(null, null);
                sGrsA = sGrsB = null;
                return "done";
            }
            if (what != "setup") return "gradrestart <setup|state|load|night|end>";
            if (sGradTable.GetValue(null) != null) return "N/A: a graduation is under way; " + GrsState();
            List<SimDescription> two = new List<SimDescription>();
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
                if (d.IsHuman && d.CreatedSim != null && d.CareerManager != null && d.YoungAdultOrAbove && !d.IsEnrolledInBoardingSchool()) two.Add(d);
            two.Sort(delegate(SimDescription x, SimDescription y) { return y.YoungAdult.CompareTo(x.YoungAdult); });
            if (two.Count < 2 || !two[0].YoungAdult) return "N/A: needs a young adult and one more grown Sim in the active household";
            sGrsB = two[0]; sGrsA = two[1];
            sGrsAWas = sGrsA.GraduationType; sGrsBWas = sGrsB.GraduationType; sGrsBDays = sGrsB.UserDaysInCurrentAge;
            sGrsA.GraduationType = GraduationType.None; sGrsB.GraduationType = GraduationType.None; sGrsB.UserDaysInCurrentAge = 0;
            Type infoT = typeof(School).GetNestedType("GraduationInformation", BindingFlags.NonPublic);
            object info = Activator.CreateInstance(infoT, true);
            infoT.GetField("State", kInstAll).SetValue(info, School.GraduationState.None);
            IDictionary table = (IDictionary)Activator.CreateInstance(sGradTable.FieldType);
            table.Add(sGrsA, info);
            sGradTable.SetValue(null, table);
            return GrsState();
        }
    }
}
