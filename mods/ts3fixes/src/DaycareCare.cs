using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Day care as a job (docs/11302). Five switches. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   daycaresitterreuse  [100020-100022] ON: a babysitter made for one ride is used again for the next
    //   daycaresitterclean  [100023-100025] off: at a load, babysitters nobody needs any more are deleted
    //   daycareweekendnull  [100026-100028] ON: a child who is gone no longer stops every weekend job
    //   daycarehugnull      [100029-100031] ON: a problem child who is cured while he is not in the world does not stop the pay-out
    //   daycarehistory      [100032-100034] ON: the day care remembers 5 days, as tuned, not 6
    public static partial class Fixes
    {
        const int kDccUse = 100020, kDccClean = 100023, kDccLost = 100026, kDccHug = 100029, kDccDays = 100032;
        const BindingFlags kDccAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DccDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DccTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DccDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DccHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sDccTable = typeof(DaycareToddlerTransportSituation).GetField("sBabysittersCreatedForDaycare", kDccAll), sDccKids = typeof(Daycare).GetField("mDaycareChildManagers", kDccAll), sDccMissed = typeof(Daycare).GetField("mMissedAppointmentsRecordsHistory", kDccAll);
        static readonly FieldInfo sDccScores = typeof(DaycareChildManager).GetField("mScoringRecordsHistory", kDccAll), sDccJob = typeof(DaycareChildManager).GetField("mDaycare", kDccAll), sDccCure = typeof(DaycareChildManagerProblemChild).GetField("mProblemChildScore", kDccAll);
        static readonly MethodInfo sDccDrop = typeof(DaycareToddlerTransportSituation).GetMethod("DisposeBabysitterPermanently", kDccAll), sDccCured = typeof(DaycareChildManagerProblemChild).GetMethod("RemoveProblemChildMotivesAndTraits", kDccAll), sDccForget = typeof(DaycareChildManagerProblemChild).GetMethod("ClearProblemChild", kDccAll);
        static readonly Type sDccHelper = typeof(DaycareChildManagerProblemChild).GetNestedType("ProblemChildVictoryHelper", kDccAll);
        static bool sDccCore;  // simler90's core is the loaded gameplay assembly: its own code uses sitters again
        delegate void DccDropFn(ulong id, bool force);
        delegate void DccVoidFn();

        static void ApplyDaycareCare()
        {
            foreach (AssemblyName a in typeof(Daycare).Assembly.GetReferencedAssemblies()) if (a.Name == "simler90Extras") sDccCore = true;
            if (ShortcutOn("daycaresitterreuse") && DccHave("daycaresitterreuse", sDccTable, "DaycareToddlerTransportSituation.sBabysittersCreatedForDaycare"))
            {
                if (sDccCore) AppliedLog().Add("daycaresitterreuse: simler90's core uses babysitters again itself, not patched");
                else Patch(typeof(DaycareToddlerTransportSituation), "GetTownieBabysitterForChild", new Type[] { typeof(Sim) }, typeof(DccUseHook), "UseHook", "UseOrig");
            }
            if (ShortcutOn("daycaresitterclean") && DccHave("daycaresitterclean", sDccTable, "DaycareToddlerTransportSituation.sBabysittersCreatedForDaycare") && DccHave("daycaresitterclean", sDccKids, "Daycare.mDaycareChildManagers") && DccHave("daycaresitterclean", sDccDrop, "DaycareToddlerTransportSituation.DisposeBabysitterPermanently"))
                Patch(typeof(DaycareToddlerTransportSituation), "OnStartupDisposeBabysittersIfNecessary", Type.EmptyTypes, typeof(DccCleanHook), "LoadHook", "LoadOrig");
            if (ShortcutOn("daycareweekendnull")) Patch(typeof(Daycare), "IsValidAfterschoolChild", new Type[] { typeof(SimDescription) }, typeof(DccLostHook), "ValidHook", "ValidOrig");
            if (ShortcutOn("daycarehugnull") && DccHave("daycarehugnull", sDccJob, "DaycareChildManager.mDaycare") && DccHave("daycarehugnull", sDccCure, "DaycareChildManagerProblemChild.mProblemChildScore") && DccHave("daycarehugnull", sDccCured, "RemoveProblemChildMotivesAndTraits") && DccHave("daycarehugnull", sDccForget, "ClearProblemChild") && DccHave("daycarehugnull", sDccHelper, "ProblemChildVictoryHelper"))
                Patch(typeof(DaycareChildManagerProblemChild), "AddProblemChildScore", new Type[] { typeof(float) }, typeof(DccCureHook), "ScoreHook", "ScoreOrig");
            if (ShortcutOn("daycarehistory") && DccHave("daycarehistory", sDccScores, "DaycareChildManager.mScoringRecordsHistory") && DccHave("daycarehistory", sDccMissed, "Daycare.mMissedAppointmentsRecordsHistory"))
            {
                Patch(typeof(DaycareChildManager), "UpdateScoreRecords", new Type[] { typeof(int) }, typeof(DccScoreHook), "DayHook", "DayOrig");
                Patch(typeof(Daycare), "StartDaycareDay", Type.EmptyTypes, typeof(DccStartHook), "DayHook", "DayOrig");  // for daycarehistory
            }
        }

        // ---- babysitters ---------------------------------------------------------------------------------------------------

        // EA's list: every babysitter made for a ride of the day care, and whether she has one now.
        static PairedListDictionary<ulong, bool> DccSitters() { return (PairedListDictionary<ulong, bool>)sDccTable.GetValue(null); }

        // A babysitter of that list who has no ride, is not in the world and still belongs to the hidden household of the services.
        static bool DccFree(SimDescription d) { return d != null && d.CreatedSim == null && !d.IsDead && d.CreatedByService is Babysitter && d.Household != null && d.Household == Household.NpcHousehold; }

        static ulong DccPick(PairedListDictionary<ulong, bool> all)
        {
            if (all != null) foreach (ulong id in new List<ulong>(all.Keys)) if (!all[id] && DccFree(SimDescription.Find(id))) return id;
            return 0;
        }

        // Nobody knows her: no partner, no family, no job in town, no Sim of the player has ever met her, and to everybody else she is an acquaintance at most.
        static bool DccUnknown(SimDescription d)
        {
            if (d.Partner != null || d.IsPregnant || d.AssignedRole != null || d.Genealogy != null && (d.Genealogy.Children.Count > 0 || d.Genealogy.Parents.Count > 0)) return false;
            foreach (Relationship r in Relationship.Get(d))
            {
                SimDescription o = r.GetOtherSimDescription(d);
                if (o != null && o.Household != null && o.Household.IsActive || r.LTR.CurrentLTR != LongTermRelationshipTypes.Stranger && r.LTR.CurrentLTR != LongTermRelationshipTypes.Acquaintance) return false;
            }
            return true;
        }

        // How many of the free ones to delete: the rest is enough for every child to be on the way at once. Also used by the check.
        internal static int DccExtra(int free, int busy, int children)
        {
            int keep = children > busy ? children - busy : 0;
            return free > keep ? free - keep : 0;
        }

        public class DccUseHook
        {
            public Sim UseHook(Sim childSim)
            {
                try
                {
                    PairedListDictionary<ulong, bool> all = DccSitters();
                    ulong id = DccPick(all);
                    if (id != 0 && childSim != null && DccTry("daycaresitterreuse", kDccUse))
                    {
                        Sim s = Babysitter.Instance.CreateNpcSim(SimDescription.Find(id), Service.GetPositionInRandomLot(childSim.LotHome));  // as EA does with a new one
                        DccDone(s != null, kDccUse);
                        if (s != null) { all[id] = true; return s; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDccUse + 2]++; }
                return UseOrig(childSim);
            }
            public Sim UseOrig(Sim childSim) { return null; }
        }

        public class DccCleanHook
        {
            public static void LoadHook()
            {
                LoadOrig();  // without a day care EA deletes all of them here
                try
                {
                    PairedListDictionary<ulong, bool> all = DccSitters();
                    Daycare job = Daycare.GetDaycareActiveCareer();
                    if (all == null || job == null) return;
                    List<ulong> free = new List<ulong>();
                    int busy = 0;
                    foreach (ulong id in new List<ulong>(all.Keys))
                    {
                        if (all[id]) { busy++; continue; }
                        SimDescription d = SimDescription.Find(id);
                        if (DccFree(d) && DccUnknown(d)) free.Add(id);
                    }
                    int extra = DccExtra(free.Count, busy, ((System.Collections.ICollection)sDccKids.GetValue(job)).Count);
                    if (extra == 0 || !DccTry("daycaresitterclean", kDccClean)) return;
                    DccDropFn drop = (DccDropFn)Bind(typeof(DccDropFn), null, sDccDrop);
                    for (int i = 0; i < extra; i++) drop(free[i], false);
                    DccDone(SimDescription.Find(free[0]) == null, kDccClean);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDccClean + 2]++; }
            }
            public static void LoadOrig() { }
        }

        // ---- daycareweekendnull ----------------------------------------------------------------------------------------------

        public class DccLostHook
        {
            // EA looks at the age of the child two lines before it asks whether there is one. "No" takes the lost child off the weekend list.
            public bool ValidHook(SimDescription simDesc)
            {
                if (simDesc == null && DccTry("daycareweekendnull", kDccLost)) { DccDone(true, kDccLost); return false; }
                return ValidOrig(simDesc);
            }
            public bool ValidOrig(SimDescription simDesc) { return false; }
        }

        // ---- daycarehugnull --------------------------------------------------------------------------------------------------

        // Does this day finish the cure? EA's own arithmetic. Also used by the check.
        internal static bool DccCures(float had, float score, int level, float nanny) { return score > 0f && had < DaycareChildManagerProblemChild.kProblemChildScoreMax && had + (level > 5 ? score * nanny : score) >= DaycareChildManagerProblemChild.kProblemChildScoreMax; }

        public class DccCureHook
        {
            public void ScoreHook(float score)
            {
                bool done = false;
                try
                {
                    DaycareChildManagerProblemChild m = (DaycareChildManagerProblemChild)(object)this;
                    Daycare job = (Daycare)sDccJob.GetValue(m);
                    SimDescription kid = m.ChildSimDesc;
                    if (job != null && kid != null && kid.CreatedSim == null && job.OwnerDescription != null && job.OwnerDescription.CreatedSim != null
                        && DccCures(m.ProblemChildScore, score, job.Level, Daycare.kSuperNannyFixingProblemChildMultipler) && DccTry("daycarehugnull", kDccHug))
                    {
                        done = true;
                        DccCure(m, job.OwnerDescription.CreatedSim, kid, job);
                        DccDone(m.IsSolved && !DaycareChildManagerProblemChild.HasProblemChild(), kDccHug);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDccHug + 2]++; }
                if (!done) ScoreOrig(score);
            }
            public void ScoreOrig(float score) { }
        }

        // The end of AddProblemChildScore without the hug: the child is at home and not in the world.
        static void DccCure(DaycareChildManagerProblemChild m, Sim owner, SimDescription kid, Daycare job)
        {
            sDccCure.SetValue(m, DaycareChildManagerProblemChild.kProblemChildScoreMax);
            ((DccVoidFn)Bind(typeof(DccVoidFn), m, sDccCured))();
            SimDescription parent = m.GetParentSimDesc();
            owner.ShowTNSAndPlayStingIfSelectable(Daycare.LocalizeDaycareString("TnsMessage_ProblemChildVictory", parent, kid, owner.SimDescription), StyledNotification.NotificationStyle.kGameMessagePositive, parent, owner.SimDescription, Daycare.kStingVictory);
            object pay = Activator.CreateInstance(sDccHelper, new object[] { owner.SimDescription, kid, parent });
            sDccHelper.GetField("AlarmHandle", kDccAll).SetValue(pay, owner.AddAlarmDay(job.StartTime, SimClock.DayAfter(SimClock.CurrentDayOfWeek), (AlarmTimerCallback)Bind(typeof(AlarmTimerCallback), pay, sDccHelper.GetMethod("VictoryCallback", kDccAll)), "ProblemChildVictoryHelper VictoryCallback for " + kid.FullName, AlarmType.AlwaysPersisted));
            ((DccVoidFn)Bind(typeof(DccVoidFn), null, sDccForget))();
            EventTracker.SendEvent(EventTypeId.kFixedProblemChild, owner);
        }

        // ---- daycarehistory --------------------------------------------------------------------------------------------------

        // EA drops the oldest day only when there are more than the limit, then adds one: 6 days for a limit of 5. Also used by the check.
        internal static int DccTooMany(int count, int limit) { return limit > 0 && count >= limit ? count - limit + 1 : 0; }

        static void DccTrim(List<int> days, int limit)
        {
            try
            {
                int n = days != null ? DccTooMany(days.Count, limit) : 0;
                if (n == 0 || !DccTry("daycarehistory", kDccDays)) return;
                days.RemoveRange(0, n);
                DccDone(days.Count == limit - 1, kDccDays);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kDccDays + 2]++; }
        }

        public class DccScoreHook
        {
            public void DayHook(int nNewScore) { DccTrim((List<int>)sDccScores.GetValue(this), Daycare.kNumScoringRecordsHistory); DayOrig(nNewScore); }
            public void DayOrig(int nNewScore) { }
        }

        public class DccStartHook
        {
            public void DayHook() { DccTrim((List<int>)sDccMissed.GetValue(this), Daycare.kNumMissedAppointmentsRecordsHistory); DayOrig(); }
            public void DayOrig() { }
        }

        internal static bool DccRows()
        {
            return DccExtra(9, 1, 4) == 6 && DccExtra(2, 0, 4) == 0 && DccExtra(3, 5, 4) == 3 && DccTooMany(5, 5) == 1 && DccTooMany(6, 5) == 2 && DccTooMany(4, 5) == 0 && DccCures(92f, 10f, 3, 1.5f) && DccCures(90f, 7f, 6, 1.5f) && !DccCures(90f, 7f, 3, 1.5f) && !DccCures(100f, 7f, 3, 1.5f);
        }
    }
}
