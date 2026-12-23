using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using LtrBits = Sims3.Gameplay.Socializing.LongTermRelationship.InteractionBits;

namespace Ts3Fixes
{
    // Won back from Death, but divorced and without a job (docs/12224). No tuning value changes. [verified, decompiled].
    //
    //   savedsimkeep  [114200-114202] ON: a Sim won back at chess or by a pet keeps spouse and job, as with a Death Flower
    //
    // Death ends marriage, job, school, pension and band (Urnstone.FinalizeSimDeath) before the match or the pet's try. The Death
    // Flower and the Unlucky trait bring the Sim back before that step. What the step takes away is noted here and put back when the
    // Sim returns by the ResurrectSim that Death itself queues. Ambrosia uses the same interaction, but resets the age.
    // EA's way to take an old job again gives half the level (kPercentLevelRehired 0.5, shipped) and no performance: so the noted
    // level and numbers are written back after it.
    public static partial class Fixes
    {
        const int kSskKeep = 114200;
        const float kSskNoteDays = 1f;  // no match lasts longer; an older note belongs to a Sim who stayed dead
        const BindingFlags kSskAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SskDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SskTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SskDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SskHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        sealed class SskNote
        {
            public SimDescription Sim, Partner;
            public DateAndTime When;
            public Relationship Rel;
            public bool Spouse;
            public LtrBits Had;
            public WeddingAnniversary Wedding;
            public Occupation Job, Pension;
            public CareerLocation Place;
            public CareerLevel Level;
            public Anniversary Hired;
            public object[] Numbers;
            public School School;
            public Homework Work;
            public bool WorkOld;
            public OccupationNames WorkSchool;
            public float WorkDone;
            public RockBandInfo Band;
        }

        static readonly List<SskNote> sSskNotes = new List<SskNote>();
        const LtrBits kSskBits = LtrBits.Marry | LtrBits.Propose | LtrBits.MakeCommitment | LtrBits.Divorce | LtrBits.BreakUp;
        static readonly FieldInfo sSskBand = typeof(RockBand).GetField("mBandInfo", kSskAll);
        static readonly FieldInfo sSskLevel = typeof(XpBasedCareer).GetField("mLevel", kSskAll);

        // What a job loses when it is left or taken again, by class.
        static readonly FieldInfo[] sSskNumbers = SskFields(typeof(Occupation), "mDateHired", "mAgeWhenJobFirstStarted", "mDaysOff", "mUnpaidDaysOff", "mPaySimForTimeOff", "mTookDayOff", "mWhenCurLevelStarted",
            typeof(Career), "mPerformance", "mPayPerHourExtra", "mSalaryMultiplier", "mTotalCashEarned", "LastTimeDemandedRaise",
            typeof(XpBasedCareer), "mLevel", "mXp", "mOvermaxLevel");

        static FieldInfo[] SskFields(params object[] list)
        {
            List<FieldInfo> r = new List<FieldInfo>();
            Type t = null;
            foreach (object o in list)
            {
                if (o is Type) { t = (Type)o; continue; }
                FieldInfo f = t.GetField((string)o, kSskAll);
                if (f == null) return null;
                r.Add(f);
            }
            return r.ToArray();
        }

        static void ApplySavedSimKeep()
        {
            const string sw = "savedsimkeep";
            if (!ShortcutOn("savedsimkeep")) return;
            if (!SskHave(sw, sSskNumbers, "a number of a job") || !SskHave(sw, sSskBand, "RockBand.mBandInfo") || !SskHave(sw, sSskLevel, "XpBasedCareer.mLevel")) return;
            if (Patch(typeof(Urnstone.ResurrectSim), "EventCallbackGhostToSim", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(SskBackHook), "BackHook", "BackOrig"))
                Patch(typeof(Urnstone), "FinalizeSimDeath", new Type[] { typeof(SimDescription), typeof(Household), typeof(bool) }, typeof(SskDeathHook), "DeathHook", "DeathOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The old partner comes back only when he lives and neither of the two has somebody new.
        internal static bool SskPartner(bool partnerLives, bool simFree, bool partnerFree) { return partnerLives && simFree && partnerFree; }

        // The level that EA's rehire (rounded up) turns into this one.
        internal static int SskBefore(int level, float percent) { return percent <= 0f || percent >= 1f ? level : (int)Math.Floor(level / percent); }

        // ---- the note ----------------------------------------------------------------------------------------------------

        static SskNote SskTake(SimDescription d)
        {
            SskNote n = new SskNote();
            n.Sim = d;
            n.When = SimClock.CurrentTime();
            n.Partner = d.Partner;
            if (n.Partner != null) n.Rel = Relationship.Get(d, n.Partner, false);
            if (n.Rel != null) { n.Had = n.Rel.LTR.LTRInteractionBits & kSskBits; n.Wedding = n.Rel.WeddingAnniversary; n.Spouse = d.Genealogy.Spouse != null && d.Genealogy.Spouse == n.Partner.Genealogy; }
            CareerManager m = d.CareerManager;
            if (m != null)
            {
                n.Job = m.Occupation;
                if (n.Job != null && n.Job.IsAcademicCareer) n.Job = null;  // a term at university is not a job: EA drops the student for good
                Career c = n.Job as Career;
                if (c != null) { n.Place = c.CareerLoc; n.Level = c.CurLevel; }
                if (n.Job != null) { n.Numbers = SskRead(n.Job); n.Hired = n.Job.WorkAnniversary; }
                n.Pension = m.RetiredCareer;
                n.School = m.School;
                n.Work = n.School == null ? null : n.School.OwnersHomework;
                if (n.Work != null) { n.WorkOld = n.Work.IsOld; n.WorkSchool = n.Work.OldSchoolGuid; n.WorkDone = n.Work.PercentComplete; }
            }
            RockBand b = d.SkillManager == null ? null : d.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
            if (b != null) n.Band = (RockBandInfo)sSskBand.GetValue(b);
            return n;
        }

        static object[] SskRead(Occupation o)
        {
            object[] r = new object[sSskNumbers.Length];
            for (int i = 0; i < r.Length; i++) if (sSskNumbers[i].DeclaringType.IsInstanceOfType(o)) r[i] = sSskNumbers[i].GetValue(o);
            return r;
        }

        static void SskWrite(Occupation o, object[] v)
        {
            for (int i = 0; i < v.Length; i++) if (v[i] != null) sSskNumbers[i].SetValue(o, v[i]);
        }

        static SskNote SskFind(SimDescription d, bool take)
        {
            SskNote r = null;
            for (int i = sSskNotes.Count - 1; i >= 0; i--)
            {
                SskNote n = sSskNotes[i];
                float days = SimClock.ElapsedTime(TimeUnit.Days, n.When);
                if (days < 0f || days > kSskNoteDays) { sSskNotes.RemoveAt(i); continue; }  // below 0: another save was loaded
                if (n.Sim != d) continue;
                r = n;
                if (take) sSskNotes.RemoveAt(i);
            }
            return r;
        }

        // ---- the way back ------------------------------------------------------------------------------------------------

        static bool SskPartnerOwed(SskNote n)
        {
            SimDescription p = n.Partner;
            return p != null && n.Rel != null && n.Sim.Partner != p
                && SskPartner(p.IsValidDescription && (p.DeathStyle == SimDescription.DeathType.None || p.IsPlayableGhost), n.Sim.Partner == null, p.Partner == null);
        }

        static bool SskOwed(SskNote n)
        {
            CareerManager m = n.Sim.CareerManager;
            return SskPartnerOwed(n) || m != null && (n.Job != null && m.Occupation == null || n.School != null && m.School == null || n.Pension != null && m.RetiredCareer == null && m.Occupation == null);
        }

        static void SskGive(SskNote n)
        {
            SimDescription d = n.Sim;
            if (SskPartnerOwed(n))
            {
                d.Partner = n.Partner;  // not SetPartner: that raises both gender preferences once more
                n.Partner.Partner = d;
                if (n.Spouse && d.Genealogy.Spouse == null) d.Genealogy.Marry(n.Partner.Genealogy);  // clearing the partner had divorced them in the family tree
                LtrBits now = n.Rel.LTR.LTRInteractionBits & kSskBits;
                foreach (LtrBits b in new LtrBits[] { LtrBits.Divorce, LtrBits.BreakUp }) if ((now & ~n.Had & b) != 0) n.Rel.LTR.RemoveInteractionBit(b);
                foreach (LtrBits b in new LtrBits[] { LtrBits.Marry, LtrBits.Propose, LtrBits.MakeCommitment }) if ((n.Had & ~now & b) != 0) n.Rel.LTR.AddInteractionBit(b);
                if (n.Wedding != null && n.Rel.WeddingAnniversary == null)
                {
                    n.Wedding.AnniversaryAlarm = AlarmHandle.kInvalidHandle;  // EA has removed the alarm but not the number
                    n.Rel.WeddingAnniversary = n.Wedding;
                    n.Wedding.CreateAlarm();
                }
            }
            CareerManager m = d.CareerManager;
            if (m == null) return;
            if (n.School != null && m.School == null && (d.Child || d.Teen))
            {
                m.School = n.School;
                if (!n.School.OnLoadFixup(false)) { m.School = null; d.AssignSchool(); }  // the school is gone: EA finds another
                else
                {
                    if (n.Work != null) { n.Work.IsOld = n.WorkOld; n.Work.OldSchoolGuid = n.WorkSchool; n.Work.PercentComplete = n.WorkDone; }
                    if (d.CreatedSim != null && d.CreatedSim.IsSelectable) n.School.OnOwnerBecameSelectable();
                }
            }
            if (n.Job != null && m.Occupation == null) SskJob(n, m);
            if (n.Pension != null && m.RetiredCareer == null && m.Occupation == null)
            {
                m.RetiredCareer = n.Pension;  // as EA does after a load
                m.RetirementPensionAlarm = AlarmManager.Global.AddAlarmDay(12f, n.Pension.PensionPayDays, n.Pension.RetirementAlarmCallback, "Retirement Pension Alarm", AlarmType.NeverPersisted, d);
            }
            m.UpdateCareerUI();
        }

        static void SskJob(SskNote n, CareerManager m)
        {
            Occupation job = n.Job;
            Sim s = n.Sim.CreatedSim;
            if (job is Career)
            {
                CareerLocation at = n.Place != null && n.Place.Owner != null && !n.Place.Owner.HasBeenDestroyed ? n.Place : Career.FindClosestCareerLocation(n.Sim, job.Guid);
                if (at == null || n.Level == null) return;
                AcquireOccupationParameters p = new AcquireOccupationParameters(at, false, false);
                p.ForceAutomaticChange = true;
                p.JumpStartJob = true;
                p.JumpStartLevel = n.Level;
                if (!m.AcquireOccupation(p)) return;
            }
            else
            {
                // A job by experience: EA's rehire hands the level's rewards out again, so the job is taken up as after a load. Its tools
                // are given by OnRejoiningQuitCareer, which halves the level first.
                XpBasedCareer x = job as XpBasedCareer;
                if (x != null) sSskLevel.SetValue(x, SskBefore(x.CareerLevel, kSskRehired));
                job.OnRejoiningQuitCareer();
                SskWrite(job, n.Numbers);
                if (!m.AssignJob(job)) return;
                job.OnLoadFixup(false);
                if (s != null && s.IsSelectable) job.OnOwnerBecameSelectable();
                job.RefreshMapTagForOccupation();
            }
            if (m.Occupation != job) return;
            SskWrite(job, n.Numbers);
            if (n.Hired != null)
            {
                if (job.WorkAnniversary != null) AlarmManager.Global.RemoveAlarm(job.WorkAnniversary.AnniversaryAlarm);
                n.Hired.AnniversaryAlarm = AlarmHandle.kInvalidHandle;
                job.WorkAnniversary = n.Hired;
                n.Hired.CreateAlarm();
            }
            m.UpdatePerformanceUI(job);
        }

        // XpBasedCareer.kPercentLevelRehired, the shipped value.
        static float kSskRehired
        {
            get
            {
                FieldInfo f = typeof(XpBasedCareer).GetField("kPercentLevelRehired", kSskAll);
                return f == null ? 1f : (float)f.GetValue(null);
            }
        }

        // The band, when one is left to come back to.
        static void SskBand(SskNote n)
        {
            RockBand own = n.Sim.SkillManager == null ? null : n.Sim.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
            if (n.Band == null || own == null || sSskBand.GetValue(own) != null) return;
            foreach (SimDescription d in SskMembers(n))
            {
                RockBand b = d.SkillManager == null ? null : d.SkillManager.GetSkill<RockBand>(SkillNames.RockBand);
                if (b == null || sSskBand.GetValue(b) != n.Band) continue;
                b.AddBandMember(n.Sim);
                return;
            }
        }

        static List<SimDescription> SskMembers(SskNote n)
        {
            List<SimDescription> r = new List<SimDescription>();
            foreach (Relationship l in Relationship.Get(n.Sim))
            {
                SimDescription d = l == null ? null : l.GetOtherSimDescription(n.Sim);
                if (d != null) r.Add(d);
            }
            return r;
        }

        static bool SskLives(SimDescription d) { return d != null && !d.IsGhost && d.DeathStyle == SimDescription.DeathType.None; }

        public class SskDeathHook
        {
            public static void DeathHook(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded)
            {
                try
                {
                    if (deadSim != null && deadSim.IsHuman && originalHousehold != null)  // no household: EA's deaths out of sight, nobody plays for them
                    {
                        SskFind(deadSim, true);
                        sSskNotes.Add(SskTake(deadSim));
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSskKeep + 2]++; }
                DeathOrig(deadSim, originalHousehold, requestSocialWorkerIfNeeded);
            }
            public static void DeathOrig(SimDescription deadSim, Household originalHousehold, bool requestSocialWorkerIfNeeded) { }
        }

        public class SskBackHook
        {
            public void BackHook(StateMachineClient sender, IEvent evt)
            {
                BackOrig(sender, evt);
                try
                {
                    Urnstone.ResurrectSim i = (Urnstone.ResurrectSim)(object)this;
                    SimDescription d = i.Target == null ? null : i.Target.SimDescription;
                    SskNote n = d == null || !SskLives(d) ? null : SskFind(d, true);
                    if (n == null || i.ResetAge || !SskOwed(n) || !SskTry("savedsimkeep", kSskKeep)) return;
                    SskGive(n);
                    SskBand(n);
                    SskDone(!SskOwed(n), kSskKeep);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSskKeep + 2]++; }
            }
            public void BackOrig(StateMachineClient sender, IEvent evt) { }
        }
    }
}
