using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Career fixes (docs/2035). Six EA defects, each behind a base switch (never a household, selected or unknown-scope
    // Sim) and an `...hh` switch that widens it to those Sims; careerclonefresh (+hh) default on, the rest off. simler90's core has the same code in every
    // place [verified, decompiled; XpBasedCareer.UpdateXp read in the s90 DLL: simler's TuningExtras line runs after the
    // lines fixed here]. Rules: CareerFixCore.cs, tools/selftest/careerfix. Nothing saved.
    // Counters (PatchCounters, block 22880-22919): errors, one slot per fix (every catch of that fix), 22900-22905 in the
    // order below (22880, the old shared errors slot, is unused). Per fix: would (the bug case
    // seen while the switch, or its hh twin for a household Sim, is off: EA's code ran as it is), fixed (non-household Sim),
    // fixed hh (household, selected or unknown-scope Sim): careerclonefresh 22881-22883 (a clone is unknown scope: fresh
    // clones count as fixed), reportsalarmkeep 22884-22886, skillstipendload 22887-22889 (+ [22899] stipend alarms dropped
    // after LeaveJob, part of fixed), xplossbuffs 22890-22892, overmaxgoal 22893-22895, embezzleclamp 22896-22898.
    // 22906-22919 spare. The detection runs the same way on and off (read-only reads and the fix's own pure rules).
    //
    // 1. careerclonefresh: Career.Clone and ActiveCareer.Clone are MemberwiseClone, so Business, Education, Journalism,
    //    LawEnforcement, FortuneTellerCareer, PrivateEye and Daycare careers keep the static career's lists and arrays:
    //    every Sim with the job shares them, and each Sim's daily metric alarm shifts the one array. (a) After EA's Clone the
    //    clone gets fresh containers (empty lists, arrays of the same length), as SingerCareer / PerformanceCareer do
    //    themselves. The owner is not set yet at Clone (unknown scope), so (a) needs the hh switch. (b) At world load and in
    //    the status call, a career that holds a container together with the static career or another Sim's career gets a
    //    copy of its contents. The static career keeps its object, and so does a household Sim's career without hh.
    //    Daycare's weekend phone-alarm list and child managers are copied per career with its own entries only (alarm
    //    callback on this career; manager's mDaycare is this career), so one Daycare no longer removes another's alarms.
    // 2. reportsalarmkeep: Journalism.UpdateReportsAndReviewsAlarm / LawEnforcement.UpdateReportsAlarm, called by SetLevel,
    //    add the daily alarm when there is none and remove it when there is one: every second promotion removes it. When
    //    EA's call removed a live alarm and the Sim can still interview, EA's method runs once more and adds it at the new
    //    level's finish time.
    // 3. skillstipendload: SkillBasedCareer's weekly stipend alarm is NeverPersisted and armed only for a new job. After
    //    XpBasedCareer.OnLoadFixup and Occupation.OnOwnerBecameSelectable, EA's private SetupWeeklyStipendAlarm runs for a
    //    current job with a stipend outside a vacation or future world (ActiveCareer does the same for its own alarm).
    //    SetupWeeklyStipendAlarm removes the alarm it holds first, so a Sim never has two. EA never removes the alarm
    //    when the job ends; after EA's SkillBasedCareer.LeaveJob the hook removes it (a quit career paid on, also the
    //    same-session case).
    // 4. xplossbuffs: XpBasedCareer.UpdateXp multiplies by the Jobtastic and Basil multipliers whatever the sign; every
    //    other modifier waits for xp >= 0 or kApplyXpBonusToXpLoss. A hook before EA's method divides a loss by them first.
    // 5. overmaxgoal: XpBasedCareer.GetCurrentLevelGoalXp adds kOvermaxXpRequiredToLevelUpInitialMultiplier (1.17) to the
    //    goal; its tunable is a multiplier. In overmax the hook runs EA's method and rescales its result by
    //    GoalXp * initial / (GoalXp + initial), which turns the added multiplier into a multiplied one (overmax becomes harder).
    // 6. embezzleclamp: Political.EventTakeCampaignFunds.RunEvent lifts the amount to kEmbezzleMin (50) and takes it from
    //    the fund whatever it holds: the fund goes negative and the money comes from nowhere. When EA's amount is more than
    //    the fund, the event does not run (no dialog), as when EA's own ShouldShowNotification test fails.
    public static partial class Fixes
    {
        sealed class CrxRefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        static readonly Dictionary<Type, FieldInfo[]> sCrxFields = new Dictionary<Type, FieldInfo[]>();  // career class -> its shared containers
        static readonly FieldInfo sCrxJnHandle = typeof(Journalism).GetField("mUpdateReportsandReviewsHandle", kInstAll);
        static readonly FieldInfo sCrxLeHandle = typeof(LawEnforcement).GetField("mUpdateReportsHandle", kInstAll);
        static readonly MethodInfo sCrxStipend = typeof(SkillBasedCareer).GetMethod("SetupWeeklyStipendAlarm", kInstAll);
        static readonly FieldInfo sCrxStipendAlarm = typeof(SkillBasedCareer).GetField("mWeeklyStipendAlarm", kInstAll);
        static readonly FieldInfo sCrxTimers = typeof(AlarmManager).GetField("mTimers", kInstAll);
        static readonly FieldInfo sCrxDcKidOwner = typeof(DaycareChildManager).GetField("mDaycare", kInstAll);
        static readonly FieldInfo sCrxJobtastic = typeof(XpBasedCareer).GetField("kJobtasticMultiple", kStaticAll);
        static readonly FieldInfo sCrxEmbMin = typeof(Political).GetField("kEmbezzleMin", kStaticAll);
        static readonly FieldInfo sCrxEmbMax = typeof(Political).GetField("kEmbezzleMax", kStaticAll);
        static string sCrxMissing = "";
        static int sCrxSharedAtLoad = -1;
        static int sCrxErrors, sCrxGoal;  // written only by the v0.3.6 hook bodies kept below (_v036)
        const int kCrxStipendDropped = 22899;
        // per fix: would, fixed, fixed hh = base, base + 1, base + 2
        static readonly string[] sCrxNames = { "careerclonefresh", "reportsalarmkeep", "skillstipendload", "xplossbuffs", "overmaxgoal", "embezzleclamp" };
        static readonly int[] sCrxBase = { 22881, 22884, 22887, 22890, 22893, 22896 };
        static readonly int[] sCrxErrSlot = { 22900, 22901, 22902, 22903, 22904, 22905 };  // errors, one slot per fix (22880, once shared, unused)
        const int kCrxClone = 0, kCrxAlarm = 1, kCrxStipend = 2, kCrxXp = 3, kCrxGoal = 4, kCrxEmb = 5;

        static void CrxErr(int i) { PatchCounters()[sCrxErrSlot[i]]++; }

        // The bug case of fix `i` was seen: when the switch is in scope for this Sim, counts fixed / fixed hh and returns
        // true (the fix acts); else counts would and returns false (EA's code runs as it is).
        static bool CrxAct(int i, bool on, bool hhOn, bool player)
        {
            int[] c = PatchCounters();
            int b = sCrxBase[i];
            if (!CareerFixCore.Applies(on, hhOn, player)) { c[b]++; return false; }
            c[player ? b + 2 : b + 1]++;
            return true;
        }

        static void CrxFields(Type t, params string[] names)
        {
            List<FieldInfo> fs = new List<FieldInfo>();
            foreach (string n in names)
            {
                FieldInfo f = t.GetField(n, kInstAll | BindingFlags.DeclaredOnly);
                if (f == null) sCrxMissing += " " + t.Name + "." + n;
                else fs.Add(f);
            }
            if (fs.Count != 0) sCrxFields[t] = fs.ToArray();
        }

        static void ApplyCareerFix()
        {
            sCrxFields.Clear();
            sCrxMissing = "";
            CrxFields(typeof(Business), "mMeetingsOnLastNDays");
            CrxFields(typeof(Education), "mLecturesInLastNDays");
            CrxFields(typeof(Journalism), "SimsInterviewed", "SimsTrashScoped", "CompletedStorySubjects", "mStoriesWrittenPastNDays", "RabbitHolesReviewed");
            CrxFields(typeof(LawEnforcement), "SimsInterviewed", "SimsReported", "mReportsWrittenPastNDays");
            CrxFields(typeof(FortuneTellerCareer), "mLastReadingTimes");
            CrxFields(typeof(PrivateEye), "mPossibleBlackmailOpportunities", "mAvailableJobs", "mTakenJobs");
            CrxFields(typeof(Daycare), "mDaycareChildManagers", "mForbiddenList", "mMissedAppointmentsRecordsHistory", "mCustomerReplacementCooldownDays",
                "mWeekendDaycareChildrenSimDescIds", "mWeekendDaycareChildrenCallRejectedSimDescIds", "mWeekendPhoneCallAlarmHandles", "mWeekendDaysWorkedThisWeek");
            if (sCrxJnHandle == null) sCrxMissing += " Journalism.mUpdateReportsandReviewsHandle";
            if (sCrxLeHandle == null) sCrxMissing += " LawEnforcement.mUpdateReportsHandle";
            if (sCrxStipend == null) sCrxMissing += " SkillBasedCareer.SetupWeeklyStipendAlarm";
            if (sCrxStipendAlarm == null) sCrxMissing += " SkillBasedCareer.mWeeklyStipendAlarm";
            if (sCrxTimers == null) sCrxMissing += " AlarmManager.mTimers (Daycare phone alarms left as EA has them)";
            if (sCrxDcKidOwner == null) sCrxMissing += " DaycareChildManager.mDaycare (Daycare children left as EA has them)";
            if (sCrxJobtastic == null) sCrxMissing += " XpBasedCareer.kJobtasticMultiple";
            if (sCrxEmbMin == null || sCrxEmbMax == null) sCrxMissing += " Political.kEmbezzleMin/Max";
            if (sCrxMissing.Length != 0) AppliedLog().Add("careerfix: not found:" + sCrxMissing);

            Patch(typeof(Career), "Clone", Type.EmptyTypes, typeof(CrxCloneHook), "CareerHook", "CareerOrig");
            Patch(typeof(Sims3.Gameplay.ActiveCareer.ActiveCareer), "Clone", Type.EmptyTypes, typeof(CrxCloneHook), "ActiveHook", "ActiveOrig");
            if (sCrxJnHandle != null) Patch(typeof(Journalism), "UpdateReportsAndReviewsAlarm", Type.EmptyTypes, typeof(CrxJnAlarmHook), "AlarmHook", "AlarmOrig");
            if (sCrxLeHandle != null) Patch(typeof(LawEnforcement), "UpdateReportsAlarm", Type.EmptyTypes, typeof(CrxLeAlarmHook), "AlarmHook", "AlarmOrig");
            if (sCrxStipend != null)
            {
                Patch(typeof(XpBasedCareer), "OnLoadFixup", new Type[] { typeof(bool) }, typeof(CrxLoadHook), "LoadHook", "LoadOrig");
                Patch(typeof(Occupation), "OnOwnerBecameSelectable", Type.EmptyTypes, typeof(CrxSelectHook), "SelectHook", "SelectOrig");
            }
            if (sCrxStipendAlarm != null) Patch(typeof(SkillBasedCareer), "LeaveJob", new Type[] { typeof(bool), typeof(Career.LeaveJobReason) }, typeof(CrxLeaveHook), "LeaveHook", "LeaveOrig");
            if (sCrxJobtastic != null) Patch(typeof(XpBasedCareer), "UpdateXp", new Type[] { typeof(float), typeof(bool) }, typeof(CrxXpHook), "XpHook", "XpOrig");
            Patch(typeof(XpBasedCareer), "GetCurrentLevelGoalXp", Type.EmptyTypes, typeof(CrxGoalHook), "GoalHook", "GoalOrig");
            if (sCrxEmbMin != null && sCrxEmbMax != null) Patch(typeof(Political.EventTakeCampaignFunds), "RunEvent", new Type[] { typeof(Career) }, typeof(CrxEmbezzleHook), "RunHook", "RunOrig");
            World.OnWorldLoadFinishedEventHandler -= CrxWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += CrxWorldLoaded;
        }

        // ---- 1. careerclonefresh ----------------------------------------------------------------------------------
        static FieldInfo[] CrxFieldsOf(Type t)
        {
            FieldInfo[] fs = null;
            for (; t != null; t = t.BaseType) if (sCrxFields.TryGetValue(t, out fs)) return fs;
            return null;
        }

        // copy: the same contents in a new object (arrays keep their length); else a new empty one
        static object CrxNew(object v, bool copy)
        {
            Array a = v as Array;
            if (a != null) return copy ? a.Clone() : Array.CreateInstance(a.GetType().GetElementType(), a.Length);
            return copy ? Activator.CreateInstance(v.GetType(), new object[] { v }) : Activator.CreateInstance(v.GetType());
        }

        // The Daycare containers that hold per-career entries (EA's RemoveWeekendCallAlarms removes every handle in its
        // list; a child manager names its Daycare): a shared one is copied per career with that career's entries only.
        static bool CrxPerOwner(FieldInfo f) { return f.DeclaringType == typeof(Daycare) && (f.Name == "mWeekendPhoneCallAlarmHandles" || f.Name == "mDaycareChildManagers"); }

        // The handle's first timer in the global manager has a callback on `owner` (OccultFix's mermaidtimer test).
        static bool CrxAlarmOwnedBy(IDictionary timers, AlarmHandle h, object owner)
        {
            IList l = timers != null && timers.Contains(h) ? timers[h] as IList : null;
            object first = l != null && l.Count > 0 ? l[0] : null;
            FieldInfo cbf = first != null ? first.GetType().GetField("CallBack", kInstAll) : null;
            Delegate cb = cbf != null ? cbf.GetValue(first) as Delegate : null;
            return cb != null && ReferenceEquals(cb.Target, owner);
        }

        // A copy of a per-owner container with the owner's entries only; null when the owner test is not there (the
        // container is then left as EA has it).
        static object CrxOwnedCopy(FieldInfo f, object v, Occupation owner)
        {
            List<AlarmHandle> handles = v as List<AlarmHandle>;
            if (handles != null)
            {
                IDictionary timers = sCrxTimers == null || AlarmManager.Global == null ? null : sCrxTimers.GetValue(AlarmManager.Global) as IDictionary;
                if (timers == null) return null;
                List<AlarmHandle> mine = new List<AlarmHandle>();
                foreach (AlarmHandle h in handles) if (CrxAlarmOwnedBy(timers, h, owner)) mine.Add(h);
                return mine;
            }
            Dictionary<ulong, DaycareChildManager> kids = v as Dictionary<ulong, DaycareChildManager>;
            if (kids == null || sCrxDcKidOwner == null) return null;
            Dictionary<ulong, DaycareChildManager> own = new Dictionary<ulong, DaycareChildManager>();
            foreach (KeyValuePair<ulong, DaycareChildManager> kv in kids) if (kv.Value != null && ReferenceEquals(sCrxDcKidOwner.GetValue(kv.Value), owner)) own[kv.Key] = kv.Value;
            return own;
        }

        static void CrxFresh(Occupation o)
        {
            if (o == null) return;
            FieldInfo[] fs = CrxFieldsOf(o.GetType());
            if (fs == null) return;
            bool shared = false;
            foreach (FieldInfo f in fs) if (f.GetValue(o) != null) { shared = true; break; }  // MemberwiseClone kept the static career's object
            if (!shared) return;
            // the owner is set after Clone: unknown scope, so the hh switch is needed; counted as fixed (not hh), the owner is not known
            if (!CareerFixCore.Applies(ShortcutOn("careerclonefresh"), ShortcutOn("careerclonefreshhh"), true)) { PatchCounters()[sCrxBase[kCrxClone]]++; return; }
            foreach (FieldInfo f in fs)
            {
                object v = f.GetValue(o);
                if (v != null) f.SetValue(o, CrxNew(v, false));
            }
            PatchCounters()[sCrxBase[kCrxClone] + 1]++;
        }

        // Every Sim's current and quit careers of the listed classes, and their static careers. Returns the careers that
        // share a container with another holder; `copied` = the careers given their own copies now.
        static int CrxUnshare(out int copied)
        {
            copied = 0;
            List<Occupation> careers = new List<Occupation>();
            List<Occupation> statics = new List<Occupation>();
            Dictionary<object, bool> seen = new Dictionary<object, bool>(new CrxRefEq());
            if (Household.sHouseholdList == null) return 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.AllSimDescriptions == null) continue;
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    CareerManager cm = d == null ? null : d.CareerManager;
                    if (cm == null) continue;
                    List<Occupation> mine = new List<Occupation>();
                    mine.Add(cm.Occupation);
                    if (cm.QuitCareers != null) mine.AddRange(cm.QuitCareers.Values);
                    foreach (Occupation o in mine)
                    {
                        if (o == null || seen.ContainsKey(o) || CrxFieldsOf(o.GetType()) == null) continue;
                        seen[o] = true;
                        careers.Add(o);
                        Occupation st = CareerManager.GetStaticOccupation(o.Guid);
                        if (st != null && !seen.ContainsKey(st)) { seen[st] = true; statics.Add(st); }
                    }
                }
            }
            Dictionary<object, int> holders = new Dictionary<object, int>(new CrxRefEq());
            List<Occupation> all = new List<Occupation>(statics);
            all.AddRange(careers);
            foreach (Occupation o in all)
            {
                foreach (FieldInfo f in CrxFieldsOf(o.GetType()))
                {
                    object v = f.GetValue(o);
                    if (v == null) continue;
                    int n = 0;
                    holders.TryGetValue(v, out n);
                    holders[v] = n + 1;
                }
            }
            bool on = ShortcutOn("careerclonefresh"), hh = ShortcutOn("careerclonefreshhh");
            int found = 0;
            foreach (Occupation o in careers)
            {
                foreach (FieldInfo f in CrxFieldsOf(o.GetType()))
                {
                    object v = f.GetValue(o);
                    int n = 0;
                    if (v != null && holders.TryGetValue(v, out n) && n > 1) { found++; break; }
                }
            }
            int[] c = PatchCounters();
            foreach (Occupation o in careers)
            {
                bool player = IsPlayerDesc(o.OwnerDescription);
                bool inScope = CareerFixCore.Applies(on, hh, player), any = false, kept = false;
                foreach (FieldInfo f in CrxFieldsOf(o.GetType()))
                {
                    object v = f.GetValue(o);
                    int n = 0;
                    if (v == null || !holders.TryGetValue(v, out n)) continue;
                    if (!CareerFixCore.NeedsCopy(n, false, inScope)) { if (CareerFixCore.NeedsCopy(n, false, true)) kept = true; continue; }
                    bool perOwner = CrxPerOwner(f);
                    object copy = perOwner ? CrxOwnedCopy(f, v, o) : CrxNew(v, true);
                    if (copy == null) continue;
                    f.SetValue(o, copy);
                    if (!perOwner) holders[v] = n - 1;  // per-owner copies: every holder in scope takes its own entries, none keeps the union
                    any = true;
                }
                if (any) { copied++; c[sCrxBase[kCrxClone] + (player ? 2 : 1)]++; }
                else if (kept) c[sCrxBase[kCrxClone]]++;  // shared, out of scope (household Sim with careerclonefreshhh off)
            }
            return found;
        }

        static void CrxWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                if (!ShortcutOn("careerclonefresh")) return;  // a scan over every Sim's careers: only with the switch on
                int copied = 0;
                sCrxSharedAtLoad = CrxUnshare(out copied);
            }
            catch (ResetException) { throw; }
            catch (Exception) { CrxErr(kCrxClone); }
        }

        public class CrxCloneHook
        {
            public Occupation CareerHook()
            {
                Occupation o = CareerOrig();
                try { CrxFresh(o); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxClone); }
                return o;
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public Occupation CareerHook_v036()
            {
                Occupation o = CareerOrig();
                try { CrxFresh(o); } catch (Exception) { sCrxErrors++; }
                return o;
            }
            public Occupation CareerOrig() { return null; } // receives Career.Clone's original body

            public Occupation ActiveHook()
            {
                Occupation o = ActiveOrig();
                try { CrxFresh(o); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxClone); }
                return o;
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public Occupation ActiveHook_v036()
            {
                Occupation o = ActiveOrig();
                try { CrxFresh(o); } catch (Exception) { sCrxErrors++; }
                return o;
            }
            public Occupation ActiveOrig() { return null; } // receives ActiveCareer.Clone's original body
        }

        // ---- 2. reportsalarmkeep ----------------------------------------------------------------------------------
        static bool CrxAlarmLive(FieldInfo f, Career c) { return (AlarmHandle)f.GetValue(c) != AlarmHandle.kInvalidHandle; }

        // Read before EA's call whatever the switch (one field read): the switch is read only when EA removed a live alarm.
        static bool CrxAlarmBefore(FieldInfo f, Career c) { return CrxAlarmLive(f, c); }

        // EA's call just removed a live alarm: true when the Sim can still interview, so EA's method has to run again
        static bool CrxAlarmAgain(FieldInfo f, Career c)
        {
            if (!CareerFixCore.ReAdd(true, CrxAlarmLive(f, c), c.CanInterview())) return false;
            return CrxAct(kCrxAlarm, ShortcutOn("reportsalarmkeep"), ShortcutOn("reportsalarmkeephh"), IsPlayerDesc(c.OwnerDescription));
        }

        public class CrxJnAlarmHook
        {
            public void AlarmHook()
            {
                Career c = (Career)(object)this;
                bool before = false, again = false;
                try { before = CrxAlarmBefore(sCrxJnHandle, c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxAlarm); before = false; }
                AlarmOrig();
                if (!before) return;
                try { again = CrxAlarmAgain(sCrxJnHandle, c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxAlarm); again = false; }
                if (again) AlarmOrig();  // EA's add, at the new level's FinishTime()
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void AlarmHook_v036()
            {
                Career c = (Career)(object)this;
                bool before = false, again = false;
                try { before = CrxAlarmBefore(sCrxJnHandle, c); } catch (Exception) { sCrxErrors++; before = false; }
                AlarmOrig();
                if (!before) return;
                try { again = CrxAlarmAgain(sCrxJnHandle, c); } catch (Exception) { sCrxErrors++; again = false; }
                if (again) AlarmOrig();  // EA's add, at the new level's FinishTime()
            }
            public void AlarmOrig() { } // receives Journalism.UpdateReportsAndReviewsAlarm's original body
        }

        public class CrxLeAlarmHook
        {
            public void AlarmHook()
            {
                Career c = (Career)(object)this;
                bool before = false, again = false;
                try { before = CrxAlarmBefore(sCrxLeHandle, c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxAlarm); before = false; }
                AlarmOrig();
                if (!before) return;
                try { again = CrxAlarmAgain(sCrxLeHandle, c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxAlarm); again = false; }
                if (again) AlarmOrig();  // EA's add, at the new level's FinishTime()
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void AlarmHook_v036()
            {
                Career c = (Career)(object)this;
                bool before = false, again = false;
                try { before = CrxAlarmBefore(sCrxLeHandle, c); } catch (Exception) { sCrxErrors++; before = false; }
                AlarmOrig();
                if (!before) return;
                try { again = CrxAlarmAgain(sCrxLeHandle, c); } catch (Exception) { sCrxErrors++; again = false; }
                if (again) AlarmOrig();  // EA's add, at the new level's FinishTime()
            }
            public void AlarmOrig() { } // receives LawEnforcement.UpdateReportsAlarm's original body
        }

        // ---- 3. skillstipendload ----------------------------------------------------------------------------------
        static void CrxStipend(Occupation o, bool quit)
        {
            SkillBasedCareer s = o as SkillBasedCareer;
            if (s == null) return;
            if (!CareerFixCore.ArmStipend(true, quit, GameUtils.IsOnVacation(), GameUtils.IsFutureWorld(), s.PayPerHourOrStipend)) return;
            bool player = IsPlayerDesc(s.OwnerDescription);
            if (!CareerFixCore.Applies(ShortcutOn("skillstipendload"), ShortcutOn("skillstipendloadhh"), player))
            {
                if (sCrxStipendAlarm != null && (AlarmHandle)sCrxStipendAlarm.GetValue(s) == AlarmHandle.kInvalidHandle) PatchCounters()[sCrxBase[kCrxStipend]]++;  // no alarm: the stipend is not paid
                return;
            }
            sCrxStipend.Invoke(s, null);  // EA's own: removes the alarm it holds, then adds one
            PatchCounters()[sCrxBase[kCrxStipend] + (player ? 2 : 1)]++;
        }

        public class CrxLoadHook
        {
            public bool LoadHook(bool isQuitCareer)
            {
                bool ok = LoadOrig(isQuitCareer);
                if (ok) { try { CrxStipend((Occupation)(object)this, isQuitCareer); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxStipend); } }
                return ok;
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public bool LoadHook_v036(bool isQuitCareer)
            {
                bool ok = LoadOrig(isQuitCareer);
                if (ok) { try { CrxStipend((Occupation)(object)this, isQuitCareer); } catch (Exception) { sCrxErrors++; } }
                return ok;
            }
            public bool LoadOrig(bool isQuitCareer) { return false; } // receives XpBasedCareer.OnLoadFixup's original body
        }

        public class CrxSelectHook
        {
            public void SelectHook()
            {
                SelectOrig();
                try { if (!GameStates.IsTravelling) CrxStipend((Occupation)(object)this, false); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxStipend); }
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void SelectHook_v036()
            {
                SelectOrig();
                try { if (!GameStates.IsTravelling) CrxStipend((Occupation)(object)this, false); } catch (Exception) { sCrxErrors++; }
            }
            public void SelectOrig() { } // receives Occupation.OnOwnerBecameSelectable's original body
        }

        // EA never removes the stipend alarm: LeaveJob, LeaveJobNow and CleanUpAlarmHandles leave it, and the callback does
        // not ask whether the owner still has this career. A quit, fired or retired career keeps paying (twice after a
        // new self-employed job). After EA's LeaveJob the alarm goes, the same-session case included.
        static void CrxStipendDrop(SkillBasedCareer s, bool player)
        {
            if (s == null) return;
            AlarmHandle h = (AlarmHandle)sCrxStipendAlarm.GetValue(s);
            if (!CareerFixCore.DropStipendAlarm(true, true, player, h != AlarmHandle.kInvalidHandle)) return;  // live alarm after EA's LeaveJob
            if (!CrxAct(kCrxStipend, ShortcutOn("skillstipendload"), ShortcutOn("skillstipendloadhh"), player)) return;
            AlarmManager.Global.RemoveAlarm(h);
            sCrxStipendAlarm.SetValue(s, AlarmHandle.kInvalidHandle);
            PatchCounters()[kCrxStipendDropped]++;
        }

        public class CrxLeaveHook
        {
            public void LeaveHook(bool showTNS, Career.LeaveJobReason reason)
            {
                SkillBasedCareer s = (SkillBasedCareer)(object)this;
                bool player = true;
                try { player = IsPlayerDesc(s.OwnerDescription); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxStipend); player = true; }
                LeaveOrig(showTNS, reason);
                try { CrxStipendDrop(s, player); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxStipend); }
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void LeaveHook_v036(bool showTNS, Career.LeaveJobReason reason)
            {
                SkillBasedCareer s = (SkillBasedCareer)(object)this;
                bool player = true;
                try { player = IsPlayerDesc(s.OwnerDescription); } catch (Exception) { sCrxErrors++; player = true; }
                LeaveOrig(showTNS, reason);
                try { CrxStipendDrop(s, player); } catch (Exception) { sCrxErrors++; }
            }
            public void LeaveOrig(bool showTNS, Career.LeaveJobReason reason) { } // receives SkillBasedCareer.LeaveJob's original body
        }

        // ---- 4. xplossbuffs ---------------------------------------------------------------------------------------
        static float CrxXpInput(XpBasedCareer c, float xp)
        {
            if (!(xp < 0f) || XpBasedCareer.kApplyXpBonusToXpLoss) return xp;
            SimDescription d = c.OwnerDescription;
            Sim s = d == null ? null : d.CreatedSim;
            // EA's UpdateXp applies both buffs to any instantiated Sim, NPCs included; so does the fix (scope: CrxAct below)
            if (s == null || s.BuffManager == null) return xp;
            float f = CareerFixCore.BuffFactor(s.BuffManager.HasElement(BuffNames.Jobtastic), (float)sCrxJobtastic.GetValue(null),
                s.BuffManager.HasElement(BuffNames.HerbBasil), Basil.CareerGainMultiplier);
            float input = CareerFixCore.LossInput(xp, f, false);
            if (input == xp) return xp;
            if (!CrxAct(kCrxXp, ShortcutOn("xplossbuffs"), ShortcutOn("xplossbuffshh"), IsPlayerSim(s))) return xp;
            return input;
        }

        public class CrxXpHook
        {
            public void XpHook(float xp, bool fromSkillGain)
            {
                float x = xp;
                try { x = CrxXpInput((XpBasedCareer)(object)this, xp); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxXp); x = xp; }
                XpOrig(x, fromSkillGain);
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void XpHook_v036(float xp, bool fromSkillGain)
            {
                float x = xp;
                try { x = CrxXpInput((XpBasedCareer)(object)this, xp); } catch (Exception) { sCrxErrors++; x = xp; }
                XpOrig(x, fromSkillGain);
            }
            public void XpOrig(float xp, bool fromSkillGain) { } // receives XpBasedCareer.UpdateXp(float, bool)'s original body
        }

        // ---- 5. overmaxgoal ---------------------------------------------------------------------------------------
        static bool CrxGoalFix(XpBasedCareer c)
        {
            if (c.OvermaxLevel < 0) return false;
            return CrxAct(kCrxGoal, ShortcutOn("overmaxgoal"), ShortcutOn("overmaxgoalhh"), IsPlayerDesc(c.OwnerDescription));  // counted per goal read in overmax
        }

        public class CrxGoalHook
        {
            public float GoalHook()
            {
                XpBasedCareer c = (XpBasedCareer)(object)this;
                bool fix = false;
                try { fix = CrxGoalFix(c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxGoal); fix = false; }
                float ea = GoalOrig();
                if (!fix) return ea;
                // EA's goal, (GoalXp + initial) * additional^level, turned into GoalXp * initial * additional^level
                try
                {
                    XpBasedCareerLevelStaticData data = c.GetCurrentLevelStaticDataForXpBasedCareer();
                    if (data == null) return ea;
                    return CareerFixCore.OvermaxFixUp(ea, data.GoalXp, XpBasedCareer.kOvermaxXpRequiredToLevelUpInitialMultiplier);
                }
                catch (ResetException) { throw; }
                catch (Exception) { CrxErr(kCrxGoal); return ea; }
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public float GoalHook_v036()
            {
                XpBasedCareer c = (XpBasedCareer)(object)this;
                bool fix = false;
                try { fix = CrxGoalFix(c); } catch (Exception) { sCrxErrors++; fix = false; }
                float ea = GoalOrig();
                if (!fix) return ea;
                // EA's goal, (GoalXp + initial) * additional^level, turned into GoalXp * initial * additional^level
                try
                {
                    XpBasedCareerLevelStaticData data = c.GetCurrentLevelStaticDataForXpBasedCareer();
                    if (data == null) return ea;
                    float goal = CareerFixCore.OvermaxFixUp(ea, data.GoalXp, XpBasedCareer.kOvermaxXpRequiredToLevelUpInitialMultiplier);
                    if (goal != ea) sCrxGoal++;
                    return goal;
                }
                catch (Exception) { sCrxErrors++; return ea; }
            }
            public float GoalOrig() { return 0f; } // receives XpBasedCareer.GetCurrentLevelGoalXp's original body
        }

        // ---- 6. embezzleclamp -------------------------------------------------------------------------------------
        static bool CrxEmbezzleSkip(Career c)
        {
            Political p = c as Political;
            if (p == null) return false;
            int fund = p.CampaignMoneyRaised;
            int amount = CareerFixCore.EmbezzleAmount(fund, p.PercentCampaignFundsToSteal, (int)sCrxEmbMin.GetValue(null), (int)sCrxEmbMax.GetValue(null));
            if (!CareerFixCore.EmbezzleSkip(fund, amount)) return false;
            // EA's RunEvent returns at once unless ShouldShowNotification (owner selectable): skipping it then changes
            // nothing, so it runs and nothing is counted (the event as before: EA returns)
            if (!p.ShouldShowNotification()) return false;
            return CrxAct(kCrxEmb, ShortcutOn("embezzleclamp"), ShortcutOn("embezzleclamphh"), IsPlayerDesc(p.OwnerDescription));
        }

        public class CrxEmbezzleHook
        {
            public void RunHook(Career c)
            {
                bool skip = false;
                try { skip = CrxEmbezzleSkip(c); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxEmb); skip = false; }
                if (!skip) RunOrig(c);
            }
            // v0.3.6 body, kept for a Sim asleep in it at a save (hookbodies, docs/1021): shared error counter sCrxErrors
            public void RunHook_v036(Career c)
            {
                bool skip = false;
                try { skip = CrxEmbezzleSkip(c); } catch (Exception) { sCrxErrors++; skip = false; }
                if (!skip) RunOrig(c);
            }
            public void RunOrig(Career c) { } // receives Political.EventTakeCampaignFunds.RunEvent's original body
        }

        // ---- check -------------------------------------------------------------------------------------------------
        static string CrxSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // One fix's counters: "would <slot>=<n>, fixed <slot>=<n>, fixed hh <slot>=<n>, errors <slot>=<n>" (+ dropped for skillstipendload).
        static string CrxCounts(int i)
        {
            int[] c = PatchCounters();
            int b = sCrxBase[i];
            int e = sCrxErrSlot[i];
            string t = "would " + b + "=" + c[b] + ", fixed " + (b + 1) + "=" + c[b + 1] + ", fixed hh " + (b + 2) + "=" + c[b + 2]
                + ", errors " + e + "=" + c[e];
            if (i == kCrxStipend) t += ", dropped " + kCrxStipendDropped + "=" + c[kCrxStipendDropped];
            return t;
        }

        // 'status': hooks in place (10 on a full install); careers found sharing a container at the last world load
        // (-1: no scan yet) and in this call, then every fix's counters. The status call unshares as the load does.
        // 'result': one line per fix "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, fixed hh <slot>=<n>,
        //           errors <slot>=<n>" (also to ts3native.log for the queue's logRequire); 'result <sw>': that fix's line only.
        public static string CareerFixCheck(string op)
        {
            if (op != null && op.StartsWith("result"))
            {
                string only = op.Length > 6 ? op.Substring(6).Trim() : "";
                List<string> lines = new List<string>();
                for (int i = 0; i < sCrxNames.Length; i++)
                {
                    if (only.Length != 0 && only != sCrxNames[i]) continue;
                    string line = sCrxNames[i] + " result (switch " + (ShortcutOn(sCrxNames[i]) ? "on" : "off") + "): " + CrxCounts(i);
                    DiagLine(line);
                    lines.Add(line);
                }
                if (lines.Count == 0) return "careerfix: result <" + string.Join("|", sCrxNames) + ">";
                return string.Join("\n", lines.ToArray());
            }
            if (op != "status") return "careerfix <status|result [sw]>";
            int now = 0, copied = 0;
            try { if (ShortcutOn("careerclonefresh")) now = CrxUnshare(out copied); } catch (ResetException) { throw; } catch (Exception) { CrxErr(kCrxClone); }
            int hooks = EpSwapCount(typeof(CrxCloneHook)) + EpSwapCount(typeof(CrxJnAlarmHook)) + EpSwapCount(typeof(CrxLeAlarmHook)) + EpSwapCount(typeof(CrxLoadHook))
                + EpSwapCount(typeof(CrxSelectHook)) + EpSwapCount(typeof(CrxLeaveHook)) + EpSwapCount(typeof(CrxXpHook)) + EpSwapCount(typeof(CrxGoalHook)) + EpSwapCount(typeof(CrxEmbezzleHook));
            string t = "careerfix: status hooks=" + hooks + "/10 shared-at-load=" + sCrxSharedAtLoad + " shared-now=" + now + " unshared-now=" + copied;
            for (int i = 0; i < sCrxNames.Length; i++) t += "; " + sCrxNames[i] + ": " + CrxCounts(i);
            return t + "; not-found=" + (sCrxMissing.Length == 0 ? "none" : sCrxMissing.Trim())
                + " switches=" + CrxSw("careerclonefresh") + CrxSw("reportsalarmkeep") + CrxSw("skillstipendload") + CrxSw("xplossbuffs")
                + CrxSw("overmaxgoal") + CrxSw("embezzleclamp");
        }
    }
}
