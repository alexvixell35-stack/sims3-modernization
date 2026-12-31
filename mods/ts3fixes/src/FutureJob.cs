using System;
using System.Collections;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // futurejob (docs/12665), ON by default (EA bug). No tuning change.
    // SimDescription.MergeTravelInformation brings a traveller's skills, traits and degrees across, but no job. Only Oasis Landing has jobs on a trip: school,
    // Astronomer, Bot Arena and self-employment (Occupation.AvailableInFutureWorld). EA drops every other job of the copy when it is unpacked there, and drops
    // one without a workplace when the copy is unpacked at home, so a job still on the copy can be worked in this world.
    //   Coming home: the same job gets the level, experience, grade, raise and earnings of the trip, but never goes down. A job from there is given only to a Sim who has
    //     none at home and draws no pension. Any other job at home stays, also when the copy has none.
    //   Arriving: a Sim who was there before is kept by EA as he left. He gets the job he has at home as it is now. A job taken there which has no counterpart at home
    //     stays his job there, unless he has quit or retired from it at home since. A pension he no longer draws at home ends when he gets a job from home.
    // A job and its copy in the other world keep one date of hire: that tells a job quit since from one he quit long ago and took again there.
    // simler90's core mod brings the list of jobs he has quit (with the job he has at home), the school and the pension along itself, inside the merge and only in a travel
    // world. So all three are looked at before the merge: what he knew here would be written over by then (FjbBefore).
    // EA packs a job without its performance (the school grade, too), so the trip starts at 0 and would end there: it is packed as a property of our own.
    public static partial class Fixes
    {
        const int kFjb = 121550;  // jobs not carried (off) / carried (on) / errors
        const uint kFjbGrade = 0x54334647u;  // property of a packed job; EA never asks for it

        internal delegate void FjbTestStep(SimDescription into, SimDescription from);
        internal static FjbTestStep sFjbArriveTest;  // test only (FutureJobChecks.cs): merge as on the arrival, in the home town; called right after the game's merge

        // What the Sim had in this world before the merge.
        class FjbOwn { public School School; public Occupation Past, Pension; }

        static readonly FieldInfo sFjbHighest = typeof(Occupation).GetField("mHighestLevelAchievedVal", kInstAll), sFjbSince = typeof(Occupation).GetField("mWhenCurLevelStarted", kInstAll),
            sFjbBranch = typeof(Career).GetField("mCurLevelBranchName", kInstAll), sFjbLevel = typeof(Career).GetField("mCurLevelVal", kInstAll),
            sFjbTopBranch = typeof(Career).GetField("mHighestLevelAchievedBranchName", kInstAll), sFjbPlace = typeof(Career).GetField("mCareerLocOwnerGuid", kInstAll),
            sFjbRaise = typeof(Career).GetField("mPayPerHourExtra", kInstAll), sFjbPerf = typeof(Career).GetField("mPerformance", kInstAll),
            sFjbPerfStart = typeof(Career).GetField("mPerformanceAtBeginningOfData", kInstAll),
            sFjbXpLevel = typeof(XpBasedCareer).GetField("mLevel", kInstAll), sFjbXp = typeof(XpBasedCareer).GetField("mXp", kInstAll), sFjbOver = typeof(XpBasedCareer).GetField("mOvermaxLevel", kInstAll),
            sFjbEarned = typeof(SkillBasedCareer).GetField("mMoneyEarned", kInstAll), sFjbDaysA = typeof(School).GetField("mConsecutiveDaysWithA", kInstAll);
        delegate void FjbStep();
        delegate void FjbToLevel(CareerLevel level);

        static void ApplyFutureJob()
        {
            FieldInfo[] need = { sFjbHighest, sFjbSince, sFjbBranch, sFjbLevel, sFjbTopBranch, sFjbPlace, sFjbRaise, sFjbPerf, sFjbPerfStart, sFjbXpLevel, sFjbXp, sFjbOver, sFjbEarned, sFjbDaysA };
            foreach (FieldInfo f in need) if (f == null) { AppliedLog().Add("futurejob: a field was not found, does nothing"); return; }
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(FjbMergeHook), "MergeHook", "MergeOrig");
            // the reader first: a property nobody reads would be useless
            if (Patch(typeof(Career), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FjbPackHook), "InHook", "InOrig"))
                Patch(typeof(Career), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(FjbPackHook), "OutHook", "OutOrig");
        }

        static bool FjbTurn() { bool on = ShortcutOn("futurejob"); PatchCounters()[on ? kFjb + 1 : kFjb]++; return on; }

        // Is there more in "from" (forward), or is it different (exact, on the arrival)?
        static bool FjbNews(Occupation into, Occupation from, bool exact)
        {
            if (exact && into.mDateHired.Ticks != FjbHired(from).Ticks) return true;
            XpBasedCareer x = into as XpBasedCareer, y = from as XpBasedCareer;
            if (x != null && y != null)
            {
                bool earned = x is SkillBasedCareer && y is SkillBasedCareer && (exact ? y.TotalCareerMoneyEarned() != x.TotalCareerMoneyEarned() : y.TotalCareerMoneyEarned() > x.TotalCareerMoneyEarned());
                if (exact) return earned || y.CareerLevel != x.CareerLevel || y.OvermaxLevel != x.OvermaxLevel || y.Experience != x.Experience;
                return earned || FjbXpAhead(x, y);
            }
            Career a = into as Career, b = from as Career;
            if (a == null || b == null || b.CurLevel == null) return false;
            if (FjbMoves(a, b, exact)) return true;
            // The performance is 0 when it was not packed: that says nothing.
            return a.CurLevel == b.CurLevel && ((b.Performance != 0f && b.Performance != a.Performance) || (float)sFjbRaise.GetValue(b) > (float)sFjbRaise.GetValue(a) || FjbDays(a) != FjbDays(b));
        }

        static bool FjbXpAhead(XpBasedCareer x, XpBasedCareer y)
        {
            if (y.CareerLevel != x.CareerLevel) return y.CareerLevel > x.CareerLevel;
            return y.OvermaxLevel != x.OvermaxLevel ? y.OvermaxLevel > x.OvermaxLevel : y.Experience > x.Experience;
        }

        static bool FjbMoves(Career a, Career b, bool exact) { return a.CurLevel == null || (exact ? a.CurLevel != b.CurLevel : b.CurLevel.Level > a.CurLevel.Level); }

        static int FjbDays(Career c) { return c is School ? (int)sFjbDaysA.GetValue(c) : 0; }

        static void FjbCopy(Occupation into, Occupation from, bool exact)
        {
            XpBasedCareer x = into as XpBasedCareer, y = from as XpBasedCareer;
            if (x != null && y != null)
            {
                if (exact || FjbXpAhead(x, y)) FjbCopyXp(x, y);
                if (x is SkillBasedCareer && y is SkillBasedCareer && (exact || y.TotalCareerMoneyEarned() > x.TotalCareerMoneyEarned())) sFjbEarned.SetValue(x, sFjbEarned.GetValue(y));
                if (y.HighestLevelAchieved > x.HighestLevelAchieved) sFjbHighest.SetValue(x, y.HighestLevelAchieved);
            }
            else
            {
                Career a = (Career)into, b = (Career)from;
                bool moves = FjbMoves(a, b, exact);
                if (moves)
                {
                    // Career.SetLevel without what the Sim must not get here: it raises the skills to those of the level when he has no body yet (always so on the
                    // arrival) and puts the plain uniform in place of the work outfit he brings along. (EA itself may drop that outfit a step later, see FjbEnd.)
                    ((FjbToLevel)Bind(typeof(FjbToLevel), a, typeof(Career).GetMethod("SetLevelBasic", kInstAll)))(b.CurLevel);
                    if (a.HighestCareerLevelAchieved == null || a.HighestCareerLevelAchieved.Level < b.CurLevel.Level) a.HighestCareerLevelAchieved = b.CurLevel;
                    FjbCall(a, "SetupWorkDayAlarms");
                    FjbCall(a, "RemoveDemotionAlarm");
                    a.UpdateCareerBonusesForDegree();
                    if (a.CareerEventManager != null) a.CareerEventManager.ClearEventManagerAtEndOfDay();
                    FjbCall(a, "CheckBoss");
                    if (a.CarpoolEnabled) a.ScheduleCarpool(false);
                }
                if (moves || (float)sFjbRaise.GetValue(b) > (float)sFjbRaise.GetValue(a)) sFjbRaise.SetValue(a, sFjbRaise.GetValue(b));
                if (moves || b.Performance != 0f) FjbGrade(a, b.Performance);
                if (a is School && b is School) sFjbDaysA.SetValue(a, sFjbDaysA.GetValue(b));
            }
            if (exact) into.mDateHired = FjbHired(from);
            into.OwnerDescription.CareerManager.UpdateCareerUI();
            into.OwnerDescription.CareerManager.UpdatePerformanceUI(into);
        }

        static void FjbCall(Career c, string method) { ((FjbStep)Bind(typeof(FjbStep), c, c.GetType().GetMethod(method, kInstAll)))(); }

        // The date of hire of the same job in the other world, never one that is still to come here (the weekly pay of a self-employed Sim waits for a day after it).
        static DateAndTime FjbHired(Occupation from)
        {
            DateAndTime now = SimClock.CurrentTime();
            return from.mDateHired.Ticks > now.Ticks ? now : from.mDateHired;
        }

        static void FjbCopyXp(XpBasedCareer x, XpBasedCareer y)
        {
            if (x.CareerLevel != y.CareerLevel) sFjbSince.SetValue(x, SimClock.CurrentTime());
            sFjbXpLevel.SetValue(x, y.CareerLevel);
            sFjbXp.SetValue(x, y.Experience);
            sFjbOver.SetValue(x, y.OvermaxLevel);
        }

        static void FjbGrade(Career c, float performance)
        {
            sFjbPerf.SetValue(c, performance);
            sFjbPerfStart.SetValue(c, performance);
        }

        // A new job for this Sim, the way EA unpacks one: a clone of the career, filled in, then the fix-up after a load, which finds the workplace. AcquireOccupation would
        // start at level 1 or half of an old level, give the rewards a second time and end a pension.
        static void FjbGive(SimDescription d, Occupation from)
        {
            Occupation job = CareerManager.GetStaticOccupation(from.Guid).Clone();
            job.OwnerDescription = d;
            job.mAgeWhenJobFirstStarted = d.Age;
            job.mDateHired = FjbHired(from);
            sFjbSince.SetValue(job, SimClock.CurrentTime());
            Career c = job as Career, was = from as Career;
            if (c != null)
            {
                sFjbBranch.SetValue(c, was.CurLevel.BranchName);
                sFjbLevel.SetValue(c, was.CurLevel.Level);
                CareerLevel top = was.HighestCareerLevelAchieved ?? was.CurLevel;
                sFjbTopBranch.SetValue(c, top.BranchName);
                sFjbHighest.SetValue(c, top.Level);
                sFjbPlace.SetValue(c, was.CareerLoc.Owner.ObjectId);
                sFjbRaise.SetValue(c, sFjbRaise.GetValue(was));
                FjbGrade(c, was.Performance);
            }
            else
            {
                FjbCopyXp((XpBasedCareer)job, (XpBasedCareer)from);
                sFjbHighest.SetValue(job, from.HighestLevelAchieved);
                if (job is SkillBasedCareer && from is SkillBasedCareer) sFjbEarned.SetValue(job, sFjbEarned.GetValue(from));
            }
            if (d.CreatedSim != null && d.CreatedSim.IsSelectable && SeasonsManager.Enabled) job.WorkAnniversary = new Anniversary(SeasonsManager.CurrentSeason, (int)SeasonsManager.DaysElapsed);
            // A self-employed Sim's weekly pay is set by the fix-up of the job he holds (skillstipendload), a career has no level before it.
            if (c == null) d.CareerManager.AssignJob(job);
            if (!job.OnLoadFixup(false)) { PatchCounters()[kFjb + 2]++; job.Cleanup(); return; }
            if (c != null) d.CareerManager.AssignJob(job);
            if (c != null)
            {
                c.UpdateCareerBonusesForDegree();
                FjbCall(c, "SetCoworkersAndBoss");
            }
            if (d.CreatedSim != null) d.CreatedSim.CareerOnStartup();
            d.CareerManager.UpdateCareerUI();
        }

        // A job that can be given: one of those of Oasis Landing, complete, with its workplace.
        static bool FjbWhole(Occupation o)
        {
            if (o == null || !o.AvailableInFutureWorld || o.IsAcademicCareer || o is School) return false;
            Career c = o as Career;
            return c == null ? o is XpBasedCareer : c.CurLevel != null && c.CareerLoc != null && c.CareerLoc.Owner != null;
        }

        static Occupation FjbPast(CareerManager m, OccupationNames job)
        {
            Occupation o;
            if (m.QuitCareers.TryGetValue(job, out o)) return o;
            return m.RetiredCareer != null && m.RetiredCareer.Guid == job ? m.RetiredCareer : null;
        }

        static FjbOwn FjbBefore(SimDescription d)
        {
            FjbOwn own = new FjbOwn();
            CareerManager m = d.CareerManager;
            if (m == null) return own;
            own.School = m.School;
            own.Pension = m.RetiredCareer;
            if (m.Occupation != null && m.QuitCareers != null) own.Past = FjbPast(m, m.Occupation.Guid);
            return own;
        }

        // Has he quit or retired from this job at home (n) since the last trip? EA never clears the list of jobs he has quit, and the first trip brings it along
        // (known: his entry for this job before this merge). When in doubt: no.
        static bool FjbLeft(CareerManager n, Occupation here, Occupation known)
        {
            Occupation gone = FjbPast(n, here.Guid);
            if (gone == null) return false;
            if (known == null || gone.mDateHired.Ticks == here.mDateHired.Ticks) return true;
            return known != here && gone.mDateHired.Ticks != known.mDateHired.Ticks;  // EA puts the quit job itself back to work when he takes it again
        }

        // On the arrival he already wears what he brings from home, and EA takes all work outfits away when a job ends: this end does not. EA shares the outfits with
        // the travelling copy, though, and removes them itself when it disposes of a copy that has a job or a school. That is left as it is.
        static void FjbEnd(SimDescription d, Occupation job)
        {
            object outfits = d.Outfits[OutfitCategories.Career];
            if (outfits != null) d.Outfits[OutfitCategories.Career] = new ArrayList();
            try { job.LeaveJob(false, Career.LeaveJobReason.kDebug); }
            finally { if (outfits != null) d.Outfits[OutfitCategories.Career] = outfits; }
        }

        static void FjbMerge(SimDescription into, SimDescription from, bool arriving, FjbOwn own)
        {
            try
            {
                CareerManager m = into.CareerManager, n = from.CareerManager;
                if (m == null || n == null) return;
                School s = own.School, t = n.School;
                if (s != null && t != null && s.Guid == t.Guid && t.AvailableInFutureWorld && (m.School == s || ShortcutOn("futurejob")))
                {
                    // simler90's core has put a clone of the travelling school here. That one shares the alarms of the copy, which end with the copy: his own goes on.
                    m.School = s;
                    if (FjbNews(s, t, arriving) && FjbTurn()) FjbCopy(s, t, arriving);
                }
                FjbMergeJob(into, m, n, arriving, own);
                // A pension that simler90's core has just brought to a Sim with a job here: a job ends the pension.
                if (arriving && own.Pension == null && m.RetiredCareer != null && m.Occupation != null && ShortcutOn("futurejob")) m.RetirementKillPension();
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (PatchCounters()[kFjb + 2]++ < 3) DiagLine("futurejob: error " + e.GetType().Name + " " + e.Message + " " + e.StackTrace);
            }
        }

        // Ends the job there. simler90's core has put the job from home on the list of quit jobs, where the ended one would write over it: the higher level stays.
        static void FjbLeave(SimDescription into, CareerManager m, Occupation here, Occupation past)
        {
            Occupation listed = null;
            if (m.QuitCareers != null) m.QuitCareers.TryGetValue(here.Guid, out listed);
            int level = here.CareerLevel;
            FjbEnd(into, here);
            if (listed != null && listed != past && listed != here && listed.CareerLevel > level) m.QuitCareers[here.Guid] = listed;
        }

        static void FjbMergeJob(SimDescription into, CareerManager m, CareerManager n, bool arriving, FjbOwn own)
        {
            Occupation here = m.Occupation, there = n.Occupation;
            if (there == null)
            {
                if (!arriving || here == null || !FjbLeft(n, here, own.Past) || !FjbTurn()) return;
                FjbLeave(into, m, here, own.Past);
            }
            else if (!FjbWhole(there)) return;
            else if (here != null && here.Guid == there.Guid)
            {
                if (FjbNews(here, there, arriving) && FjbTurn()) FjbCopy(here, there, arriving);
            }
            else if (here == null ? arriving || m.RetiredCareer == null : arriving)
            {
                if (!FjbTurn()) return;
                if (here != null) FjbLeave(into, m, here, own.Past);
                if (arriving && m.RetiredCareer != null && n.RetiredCareer == null) m.RetirementKillPension();  // as when he took the job at home
                FjbGive(into, there);
            }
        }

        static void FjbAfter(SimDescription into, SimDescription from, long before)
        {
            if (from == null) return;
            if (sFjbArriveTest != null) sFjbArriveTest(into, from);
            // In Oasis Landing EA merges on the arrival only. Trips to the other worlds have no jobs.
            bool arriving = sFjbArriveTest != null || GameUtils.IsFutureWorld();
            if (arriving || GameStates.ReturningFromWorld == WorldType.Future) FjbMerge(into, from, arriving, SaveHold.Get<FjbOwn>(before) ?? new FjbOwn());
        }

        public class FjbMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                SimDescription into = (SimDescription)(object)this;
                long before = SaveHold.Put(FjbBefore(into));  // the merge may wait: no local of our own type here
                try
                {
                    MergeOrig(importedDescription);
                    FjbAfter(into, importedDescription, before);
                }
                finally { SaveHold.Drop(before); }
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }

        public class FjbPackHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try
                {
                    Career c = (Career)(object)this;
                    if (GameStates.IsTravelling && c.AvailableInFutureWorld && c.Performance != 0f && ShortcutOn("futurejob")) writer.WriteFloat(kFjbGrade, c.Performance);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjb + 2]++; }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; } // receives Career.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try
                {
                    float grade;
                    if (reader.ReadFloat(kFjbGrade, out grade, 0f) && grade != 0f && ShortcutOn("futurejob")) FjbGrade((Career)(object)this, grade);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjb + 2]++; }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; } // receives Career.ImportContent
        }
    }
}
