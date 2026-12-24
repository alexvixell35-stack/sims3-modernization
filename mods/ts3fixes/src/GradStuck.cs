using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // One graduate who never gets through no longer blocks every later graduation, also in saves that are blocked already (docs/12301). One
    // switch, ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   gradstuckbatch  [110030-110032] School.sGraduatingSims (saved) goes back to null only when the last Sim in it is through, and the alarms
    //                                   of a graduation are armed only when it is null. A table without a pending alarm is cleared of whoever
    //                                   is stuck in it, before the next graduate is entered and once after a load
    public static partial class Fixes
    {
        const int kGsbHeal = 110030;
        const BindingFlags kGsbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). GsbDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool GsbTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void GsbDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool GsbHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sGsbTimers = typeof(AlarmManager).GetField("mTimers", kGsbAll), sGsbHour = typeof(School).GetField("kHourToShowGraduationMessage", kGsbAll);
        static readonly MethodInfo sGsbStart = typeof(School).GetMethod("StartGraduationCallback", kGsbAll, null, Type.EmptyTypes, null);
        static readonly MethodInfo sGsbMessage = typeof(School).GetMethod("ShowGraduationMessageCallback", kGsbAll, null, Type.EmptyTypes, null);

        static void ApplyGradStuck()
        {
            if (ShortcutOn("gradstuckbatch") && GsbHave("gradstuckbatch", sGradTable, "School.sGraduatingSims") && GsbHave("gradstuckbatch", sGsbTimers, "AlarmManager.mTimers") && GsbHave("gradstuckbatch", sGsbHour, "School.kHourToShowGraduationMessage")
                && GsbHave("gradstuckbatch", sGsbMessage, "School.ShowGraduationMessageCallback") && GsbHave("gradstuckbatch", sAkCallBack, "AlarmManager.Timer.CallBack"))
            {
                Patch(typeof(School), "GraduateSim", new Type[] { typeof(SimDescription) }, typeof(GsbGraduateHook), "GraduateHook", "GraduateOrig");
                World.OnWorldLoadFinishedEventHandler += delegate { GsbLoaded(); };
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        internal enum GsbFate { Leave, TakeOut, Silent, Keep }

        // What becomes of an entry when no alarm of the graduation is pending any more.
        internal static GsbFate GsbRule(bool onHisWay, bool gone, bool selectable, bool graduated)
        {
            if (onHisWay) return GsbFate.Leave;
            if (gone || graduated) return GsbFate.TakeOut;
            return selectable ? GsbFate.Keep : GsbFate.Silent;
        }

        internal static float GsbHours(float messageHour, float now) { return messageHour >= now ? messageHour - now : messageHour - now + 24f; }

        // ---- gradstuckbatch ----------------------------------------------------------------------------------------------

        public class GsbGraduateHook
        {
            public static void GraduateHook(SimDescription simDesc)
            {
                if (!GsbBefore(simDesc)) GraduateOrig(simDesc);
            }
            public static void GraduateOrig(SimDescription simDesc) { }
        }

        // A minute after the load the family is selectable and all alarms are back.
        static void GsbLoaded()
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, GsbAfterLoad, "gradstuckbatch", AlarmType.NeverPersisted, null); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGsbHeal + 2]++; }
        }

        static void GsbAfterLoad()
        {
            try
            {
                if (!GameUtils.IsOnVacation() && !GameUtils.IsUniversityWorld() && !GameUtils.IsFutureWorld()) GsbHeal(false);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGsbHeal + 2]++; }
        }

        // True = this Sim needs nothing more from EA's body.
        static bool GsbBefore(SimDescription d)
        {
            try
            {
                if (d == null || d.IsEnrolledInBoardingSchool() || BoardingSchool.DidSimGraduate(d, BoardingSchool.BoardingSchoolTypes.None, false)) return false;  // EA does nothing for them
                GsbHeal(true);
                IDictionary table = sGradTable.GetValue(null) as IDictionary;
                bool twice = table != null && table.Contains(d);
                if ((!twice && d.Household != null) || !GsbTry("gradstuckbatch", kGsbHeal)) return false;
                if (!twice) GsbSilent(d, null);  // no household: EA's body fails after it has entered him
                GsbDone(true, kGsbHeal);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGsbHeal + 2]++; }
            return false;
        }

        // newcomer: EA is about to enter the next graduate, so a table without an alarm would swallow him.
        static void GsbHeal(bool newcomer)
        {
            IDictionary table = sGradTable.GetValue(null) as IDictionary;
            if (table == null || GsbPending()) return;
            bool stuck = newcomer || table.Count == 0;
            foreach (object key in table.Keys) stuck |= !GsbOnHisWay(GsbCurrent((SimDescription)key));
            if (!stuck || !GsbTry("gradstuckbatch", kGsbHeal)) return;
            IDictionary keep = (IDictionary)Activator.CreateInstance(table.GetType());
            int gone = 0, silent = 0, waiting = 0;
            foreach (DictionaryEntry e in table)
            {
                SimDescription d = GsbCurrent((SimDescription)e.Key);
                Sim s = d.CreatedSim;
                switch (GsbRule(GsbOnHisWay(d), !d.IsValidDescription || d.IsDead || d.Household == null, s != null && s.IsSelectable, d.GraduationType != GraduationType.None))
                {
                    case GsbFate.TakeOut: gone++; break;
                    case GsbFate.Silent: GsbSilent(d, e.Value); silent++; break;
                    case GsbFate.Keep: waiting++; keep[d] = e.Value; break;
                    default: keep[d] = e.Value; break;
                }
            }
            sGradTable.SetValue(null, keep.Count == 0 ? null : keep);  // null: EA's body arms the alarm itself
            bool arm = keep.Count > 0 && (newcomer || waiting > 0);
            if (arm) AlarmManager.Global.AddAlarm(GsbHours((float)sGsbHour.GetValue(null), SimClock.HoursPassedOfDay), TimeUnit.Hours, (AlarmTimerCallback)Delegate.CreateDelegate(typeof(AlarmTimerCallback), sGsbMessage), "Tell player that graduation is today", AlarmType.AlwaysPersisted, null);  // bind-ok: static, EA's own alarm
            ShortcutLog("gradstuckbatch: a graduation without an alarm" + (newcomer ? "" : " after the load") + ": " + gone + " gone or graduated, skipped; " + silent + " graduated without a ceremony; " + waiting + " of the family wait for the next ceremony");
            GsbDone(!arm || GsbPending(), kGsbHeal);
        }

        // The entry can hold an old description of a Sim who was rebuilt after a trip.
        static SimDescription GsbCurrent(SimDescription d) { return SimDescription.Find(d.SimDescriptionId) ?? d; }

        static bool GsbOnHisWay(SimDescription d)
        {
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i is School.GraduateInCityHall || i is School.GraduateInPlace) return true;
            return false;
        }

        // As EA does for a graduation without a family Sim (StartGraduationCallback).
        static void GsbSilent(SimDescription d, object information)
        {
            FieldInfo best = information == null ? null : information.GetType().GetField("IsValedictorian", kGsbAll);
            if (d.GraduationType == GraduationType.None) d.GraduationType = best != null && (bool)best.GetValue(information) ? GraduationType.Valedictorian : GraduationType.Graduate;
            if (d.CreatedSim != null) d.CreatedSim.SetDefaultGraduatedStateIfNeccessary();
        }

        // Is "graduation is today" or "force graduation" still to come?
        // By handle: a method that another fix has hooked shows the hook's class as its DeclaringType (noschoolgraduate hooks EA's message).
        static bool GsbSame(MethodInfo a, MethodInfo b) { return a != null && b != null && a.MethodHandle.Value == b.MethodHandle.Value; }

        internal static bool GsbPending()
        {
            foreach (object list in ((IDictionary)sGsbTimers.GetValue(AlarmManager.Global)).Values)
                foreach (object timer in (IEnumerable)list)
                {
                    Delegate c = sAkCallBack.GetValue(timer) as Delegate;  // null when cleared
                    if (c != null && (GsbSame(c.Method, sGsbMessage) || GsbSame(c.Method, sGsbStart))) return true;
                }
            return false;
        }
    }
}
