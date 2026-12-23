using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The way of working the player chose for a Sim (docs/9700). Three switches, ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   worktonekeep      [84000-84002] the work or school tone the player chose stays until the player changes it
    //   classtonekeep     [84003-84005] the same for university classes after a load
    //   cheatnextclass    [84006-84008] cheating in an exam ends with that exam: the next class starts in the normal way
    //
    // Where the choice is kept: in EA's own field Career.LastTone, as a TakeItEasyTone that is in no list, whose name holds the
    // key of the chosen tone and of the one before it. It is an EA type in an EA field, so a save opened without the mod reads
    // it and shows Neutral, as EA does after every load.
    public static partial class Fixes
    {
        const int kWtkWork = 84000, kWtkClass = 84003, kWtkCheat = 84006;
        const uint kWtkKey = 0x54334B54u;  // property of an exported career (trip); EA skips keys it does not know
        const string kWtkMark = "Ts3Tone:", kWtkNeutral = "-";
        static bool sWtkPicking;
        const BindingFlags kWtkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). WtkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool WtkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void WtkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool WtkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sWtkList = typeof(InteractionInstance).GetField("mAvailableTones", kWtkAll), sWtkClassList = typeof(AcademicCourse).GetField("sClassToneList", kWtkAll),
            sWtkCaught = typeof(AcademicCourse.AttendUniversityClassInRabbitHole).GetField("mCaughtCheating", kWtkAll), sWtkSpec = typeof(Job).GetField("Specification", kWtkAll);

        static void ApplyWorkTone()
        {
            if (ShortcutOn("worktonekeep") && WtkHave("worktonekeep", sWtkList, "InteractionInstance.mAvailableTones"))
            {
                Patch(typeof(InteractionInstance), "set_CurrentITone", new Type[] { typeof(ITone) }, typeof(WtkPickHook), "PickHook", "PickOrig");
                Patch(typeof(InteractionInstance), "set_CurrentTone", new Type[] { typeof(Tone) }, typeof(WtkSetHook), "SetHook", "SetOrig");
                Patch(typeof(CareerTone), "BeginTone", new Type[] { typeof(InteractionInstance) }, typeof(WtkToneHook), "BeginHook", "BeginOrig");
                Patch(typeof(CareerTone), "End", new Type[] { typeof(InteractionInstance), typeof(Tone) }, typeof(WtkToneHook), "EndHook", "EndOrig");
                Patch(typeof(WorkInRabbitHole), "ConfigureInteraction", Type.EmptyTypes, typeof(WtkWorkHook), "ReadyHook", "ReadyOrig");
                Patch(typeof(GoToSchoolInRabbitHole), "ConfigureInteraction", Type.EmptyTypes, typeof(WtkSchoolHook), "ReadyHook", "ReadyOrig");
                Patch(typeof(Career), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(WtkTripHook), "OutHook", "OutOrig");
                Patch(typeof(Career), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(WtkTripHook), "InHook", "InOrig");
            }
            // Class hooks go in always; the switches are read at each call.
            if (WtkHave("classtonekeep", sWtkClassList, "AcademicCourse.sClassToneList"))
                Patch(typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "ConfigureInteraction", Type.EmptyTypes, typeof(WtkClassHook), "ReadyHook", "ReadyOrig");
            if (WtkHave("cheatnextclass", sWtkCaught, "AttendUniversityClassInRabbitHole.mCaughtCheating") && WtkHave("cheatnextclass", sWtkSpec, "Job.Specification"))
                Patch(typeof(AcademicCourse.AttendUniversityClassInRabbitHole), "Cleanup", Type.EmptyTypes, typeof(WtkClassHook), "OverHook", "OverOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // name of the kept tone object -> { chosen, before }; null: nothing chosen. A plain EA key is a choice made without the fix.
        internal static string[] WtkRead(string kept)
        {
            if (string.IsNullOrEmpty(kept)) return null;
            if (!kept.StartsWith(kWtkMark)) return new string[] { kept, "" };
            string s = kept.Substring(kWtkMark.Length);
            int i = s.IndexOf('|');
            return i < 0 ? new string[] { s, "" } : new string[] { s.Substring(0, i), s.Substring(i + 1) };
        }

        // The new kept name after the player picks a tone. A tone that ends by itself remembers the lasting one before it.
        internal static string WtkPicked(string kept, string pick, bool pickOnce, bool lastOnce)
        {
            string[] was = WtkRead(kept);
            string before = "";
            if (pickOnce && was != null) before = was[0] == pick || lastOnce ? was[1] : was[0];
            return kWtkMark + pick + "|" + before;
        }

        // The kept name after the one-time tone is done: the one before it, or nothing.
        internal static string WtkOver(string kept)
        {
            string[] was = WtkRead(kept);
            return was == null || was[1] == "" ? null : kWtkMark + was[1] + "|";
        }

        // ---- worktonekeep --------------------------------------------------------------------------------------------------

        // Tones that are over once their job is done. Work Hard, Suck Up and the gym also stop by themselves, but can go on later.
        internal static bool WtkOnce(CareerTone t) { return t is MeetCoworkersTone || t is TakeARiskTone || t is LawEnforcement.BuildCaseTone || t is School.WorkOnLateHomeworkTone; }

        static Career WtkCareer(InteractionInstance i)
        {
            if (i == null || i.InstanceActor == null) return null;
            if (i is WorkInRabbitHole) return i.InstanceActor.OccupationAsCareer;
            return i is GoToSchoolInRabbitHole ? i.InstanceActor.School : null;
        }

        internal static void WtkKeep(Career c, string name)
        {
            if (name == null) { c.LastTone = null; return; }
            TakeItEasyTone t = new TakeItEasyTone();
            t.mName = name;
            t.Career = c;
            c.LastTone = t;
        }

        static CareerTone WtkFind(InteractionInstance i, string name)
        {
            IList l = (IList)sWtkList.GetValue(i);
            if (l == null) return null;
            foreach (object o in l) { CareerTone t = o as CareerTone; if (t != null && t.mName == name) return t; }
            return null;
        }

        static bool WtkUsable(InteractionInstance i, Career c, CareerTone t)
        {
            StringDelegate why;
            return t != null && t.ShouldAddTone(c) && t.Test(i, out why);
        }

        // What the player wants now. True: there is a choice (tone null: Neutral). A one-time tone with nothing left to do gives way.
        static bool WtkWanted(InteractionInstance i, Career c, out CareerTone tone)
        {
            tone = null;
            string kept = c.LastTone == null ? null : c.LastTone.mName;
            string[] w = WtkRead(kept);
            if (w == null) return false;
            tone = WtkFind(i, w[0]);
            if (WtkUsable(i, c, tone)) return true;
            bool over = tone == null ? w[1] != "" : WtkOnce(tone);
            if (!over) { tone = null; return true; }  // not today, but it stays the choice
            tone = w[1] == "" ? null : WtkFind(i, w[1]);
            if (!WtkUsable(i, c, tone)) tone = null;
            return w[1] != "";
        }

        static void WtkReady(InteractionInstance i)
        {
            try
            {
                Career c = WtkCareer(i);
                CareerTone want;
                if (c == null || !WtkWanted(i, c, out want) || i.CurrentTone == want || !WtkTry("worktonekeep", kWtkWork)) return;
                i.CurrentTone = want;
                WtkDone(i.CurrentTone == want, kWtkWork);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
        }

        public class WtkWorkHook
        {
            public void ReadyHook() { ReadyOrig(); WtkReady((InteractionInstance)(object)this); }
            public void ReadyOrig() { }
        }

        public class WtkSchoolHook
        {
            public void ReadyHook() { ReadyOrig(); WtkReady((InteractionInstance)(object)this); }
            public void ReadyOrig() { }
        }

        // The setter only the queue panel of the player uses.
        public class WtkPickHook
        {
            public void PickHook(ITone value)
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                Career c = null;
                CareerTone last = null;
                string kept = null;
                try
                {
                    c = ShortcutOn("worktonekeep") ? WtkCareer(i) : null;
                    School s = c as School;
                    if (s != null && s.CurentDetentionStatus == School.DetentionStatus.InDetention) c = null;  // tones of the detention only
                    if (c != null) { kept = c.LastTone == null ? null : c.LastTone.mName; string[] w = WtkRead(kept); last = w == null ? null : WtkFind(i, w[0]); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
                sWtkPicking = true;
                try { PickOrig(value); }
                finally { sWtkPicking = false; }
                try
                {
                    CareerTone t = value as CareerTone;
                    if (c == null || value != null && i.CurrentTone != value) return;
                    WtkKeep(c, WtkPicked(kept, t == null ? kWtkNeutral : t.mName, t != null && WtkOnce(t), last != null && WtkOnce(last)));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
            }
            public void PickOrig(ITone value) { }
        }

        public class WtkSetHook
        {
            public void SetHook(Tone value)
            {
                CareerTone old = null;
                InteractionInstance i = null;
                if (value == null && !sWtkPicking) { i = (InteractionInstance)(object)this; old = i.CurrentTone as CareerTone; }
                SetOrig(value);
                if (old == null) return;
                try
                {
                    // the tone ended by itself
                    Career c = i.StandardExitCalled || !WtkOnce(old) ? null : WtkCareer(i);
                    string[] w = c == null || c.LastTone == null ? null : WtkRead(c.LastTone.mName);
                    if (w == null || w[0] != old.mName) return;
                    string next = WtkOver(c.LastTone.mName);
                    CareerTone t = w[1] == "" ? null : WtkFind(i, w[1]);
                    if (!WtkUsable(i, c, t)) t = null;
                    if (t != null && !WtkTry("worktonekeep", kWtkWork)) return;
                    if (!ShortcutOn("worktonekeep")) return;
                    WtkKeep(c, next);
                    if (t == null) return;
                    i.CurrentTone = t;
                    WtkDone(i.CurrentTone == t, kWtkWork);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
            }
            public void SetOrig(Tone value) { }
        }

        // EA writes the running tone over the choice, also a tone a trait picked, and forgets it at every end but the last one.
        public class WtkToneHook
        {
            public void BeginHook(InteractionInstance i)
            {
                Career c = ShortcutOn("worktonekeep") ? ((CareerTone)(object)this).Career : null;
                CareerTone kept = c == null ? null : c.LastTone;
                BeginOrig(i);
                if (c != null) c.LastTone = kept;
            }
            public void BeginOrig(InteractionInstance i) { }

            public void EndHook(InteractionInstance i, Tone next)
            {
                Career c = ShortcutOn("worktonekeep") ? ((CareerTone)(object)this).Career : null;
                CareerTone kept = c == null ? null : c.LastTone;
                EndOrig(i, next);
                if (c != null) c.LastTone = kept;
            }
            public void EndOrig(InteractionInstance i, Tone next) { }
        }

        public class WtkTripHook
        {
            public bool OutHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(keys, ids, writer);
                try
                {
                    Career c = (Career)(object)this;
                    if (c.LastTone != null && !string.IsNullOrEmpty(c.LastTone.mName) && ShortcutOn("worktonekeep")) writer.WriteString(kWtkKey, c.LastTone.mName);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
                return r;
            }
            public bool OutOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamWriter writer) { return false; }

            public bool InHook(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader)
            {
                bool r = InOrig(keys, ids, reader);
                try
                {
                    string name;
                    if (!ShortcutOn("worktonekeep")) return r;
                    reader.ReadString(kWtkKey, out name, null);
                    if (!string.IsNullOrEmpty(name)) WtkKeep((Career)(object)this, name);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkWork + 2]++; }
                return r;
            }
            public bool InOrig(ResKeyTable keys, ObjectIdTable ids, IPropertyStreamReader reader) { return false; }
        }

        // ---- cheatnextclass ----------------------------------------------------------------------------------------------

        // Pure: does the remembered tone go when a class starts (over = false) or when its order ends (over = true)?
        // A cheat stays while its exam runs, also when the order is stopped and given again before the end hour.
        internal static bool WtkCheatGoes(string key, bool exam, bool over) { return key == "CheatName" && (over || !exam); }

        // The exam of this order is done: caught, timed out, or its end hour is there. EA sets HasTimedOut only for ordinary
        // classes (an exam's order has another definition than the one it looks for), so the hour is asked, too. One Sim
        // minute (our own margin): the order can end a moment before the clock shows the hour.
        static bool WtkExamOver(AcademicCourse.AttendUniversityClassInRabbitHole i)
        {
            if ((bool)sWtkCaught.GetValue(i) || i.Course.HasTimedOut) return true;
            JobCreationSpec j = (JobCreationSpec)sWtkSpec.GetValue(i.Course);
            return SimClock.HoursUntil(SimClock.Add(j.mStartTime, TimeUnit.Hours, j.mHoursAvailable)) <= 1f / 60f;
        }

        // ---- classtonekeep -------------------------------------------------------------------------------------------------

        public class WtkClassHook
        {
            public void ReadyHook()
            {
                ReadyOrig();
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    AcademicCareer c = i.InstanceActor.CareerManager.OccupationAsAcademicCareer;
                    AcademicCourse.AcademicCourseTone last = c == null ? null : c.LastAcademicTone;
                    if (last == null) return;
                    // After a load the remembered tone is a copy, and EA starts normally (CurrentTone null): nothing to do then.
                    if (i.CurrentTone != null && WtkCheatGoes(last.GetToneKeyName(), ((AcademicCourse.AttendUniversityClassInRabbitHole)i).Course.IsTest(), false) && WtkTry("cheatnextclass", kWtkCheat))
                    {
                        c.LastAcademicTone = null;
                        i.CurrentTone = null;  // the normal tone: it is in no list, so EA's setter makes it null as well
                        WtkDone(i.CurrentTone == null, kWtkCheat);
                        return;
                    }
                    if (i.CurrentTone != null) return;
                    foreach (Tone o in (List<Tone>)sWtkClassList.GetValue(null))
                    {
                        AcademicCourse.AcademicCourseTone t = o as AcademicCourse.AcademicCourseTone;
                        StringDelegate why;
                        if (t == null || t.GetToneKeyName() != last.GetToneKeyName() || !t.Test(i, out why)) continue;
                        if (!WtkTry("classtonekeep", kWtkClass)) return;
                        i.CurrentTone = t;
                        WtkDone(i.CurrentTone == t, kWtkClass);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkClass + 2]++; }
            }
            public void ReadyOrig() { }

            // The order of an exam is gone. EA has just remembered its tone for the next class.
            public void OverHook()
            {
                try
                {
                    AcademicCourse.AttendUniversityClassInRabbitHole i = (AcademicCourse.AttendUniversityClassInRabbitHole)(object)this;
                    AcademicCareer c = i.InstanceActor == null || i.InstanceActor.CareerManager == null ? null : i.InstanceActor.CareerManager.OccupationAsAcademicCareer;
                    if (c != null && c.LastAcademicTone != null && i.Course != null && i.Course.IsTest() && WtkCheatGoes(c.LastAcademicTone.GetToneKeyName(), true, WtkExamOver(i))
                        && WtkTry("cheatnextclass", kWtkCheat))
                    {
                        c.LastAcademicTone = null;
                        WtkDone(c.LastAcademicTone == null, kWtkCheat);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtkCheat + 2]++; }
                OverOrig();
            }
            public void OverOrig() { }
        }
    }
}
