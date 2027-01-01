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
    // world. So all three are looked at before the merge: what he knew here would be written over by then (FjbdnjBefore).
    // EA packs a job without its performance (the school grade, too), so the trip starts at 0 and would end there: it is packed as a property of our own.
    public static partial class Fixes
    {
        const int kFjbdnj = 121550;  // jobs not carried (off) / carried (on) / errors
        const uint kFjbdnjGrade = 0x54334647u;  // property of a packed job; EA never asks for it

        internal delegate void FjbdnjTestStep(SimDescription into, SimDescription from);
        internal static FjbdnjTestStep sFjbdnjArriveTest;  // test only (FutureJobChecks.cs): merge as on the arrival, in the home town; called right after the game's merge

        // What the Sim had in this world before the merge.
        class FjbdnjOwn { public School School; public Occupation Past, Pension; }

        static readonly FieldInfo sFjbdnjHighest = typeof(Occupation).GetField("mHighestLevelAchievedVal", kInstAll), sFjbdnjSince = typeof(Occupation).GetField("mWhenCurLevelStarted", kInstAll),
            sFjbdnjBranch = typeof(Career).GetField("mCurLevelBranchName", kInstAll), sFjbdnjLevel = typeof(Career).GetField("mCurLevelVal", kInstAll),
            sFjbdnjTopBranch = typeof(Career).GetField("mHighestLevelAchievedBranchName", kInstAll), sFjbdnjPlace = typeof(Career).GetField("mCareerLocOwnerGuid", kInstAll),
            sFjbdnjRaise = typeof(Career).GetField("mPayPerHourExtra", kInstAll), sFjbdnjPerf = typeof(Career).GetField("mPerformance", kInstAll),
            sFjbdnjPerfStart = typeof(Career).GetField("mPerformanceAtBeginningOfData", kInstAll),
            sFjbdnjXpLevel = typeof(XpBasedCareer).GetField("mLevel", kInstAll), sFjbdnjXp = typeof(XpBasedCareer).GetField("mXp", kInstAll), sFjbdnjOver = typeof(XpBasedCareer).GetField("mOvermaxLevel", kInstAll),
            sFjbdnjEarned = typeof(SkillBasedCareer).GetField("mMoneyEarned", kInstAll), sFjbdnjDaysA = typeof(School).GetField("mConsecutiveDaysWithA", kInstAll);
        delegate void FjbdnjStep();
        delegate void FjbdnjToLevel(CareerLevel level);

        static void ApplyFutureJob()
        {
            FieldInfo[] need = { sFjbdnjHighest, sFjbdnjSince, sFjbdnjBranch, sFjbdnjLevel, sFjbdnjTopBranch, sFjbdnjPlace, sFjbdnjRaise, sFjbdnjPerf, sFjbdnjPerfStart, sFjbdnjXpLevel, sFjbdnjXp, sFjbdnjOver, sFjbdnjEarned, sFjbdnjDaysA };
            foreach (FieldInfo f in need) if (f == null) { AppliedLog().Add("futurejob: a field was not found, does nothing"); return; }
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(FjbdnjMergeHook), "MergeHook", "MergeOrig");
            // the reader first: a property nobody reads would be useless
            if (Patch(typeof(Career), "ImportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamReader) }, typeof(FjbdnjPackHook), "InHook", "InOrig"))
                Patch(typeof(Career), "ExportContent", new Type[] { typeof(ResKeyTable), typeof(ObjectIdTable), typeof(IPropertyStreamWriter) }, typeof(FjbdnjPackHook), "OutHook", "OutOrig");
        }

        static bool FjbdnjTurn() { bool on = ShortcutOn("futurejob"); PatchCounters()[on ? kFjbdnj + 1 : kFjbdnj]++; return on; }

        // Is there more in "from" (forward), or is it different (exact, on the arrival)?
        static bool FjbdnjNews(Occupation into, Occupation from, bool exact)
        {
            if (exact && into.mDateHired.Ticks != FjbdnjHired(from).Ticks) return true;
            XpBasedCareer x = into as XpBasedCareer, y = from as XpBasedCareer;
            if (x != null && y != null)
            {
                bool earned = x is SkillBasedCareer && y is SkillBasedCareer && (exact ? y.TotalCareerMoneyEarned() != x.TotalCareerMoneyEarned() : y.TotalCareerMoneyEarned() > x.TotalCareerMoneyEarned());
                if (exact) return earned || y.CareerLevel != x.CareerLevel || y.OvermaxLevel != x.OvermaxLevel || y.Experience != x.Experience;
                return earned || FjbdnjXpAhead(x, y);
            }
            Career a = into as Career, b = from as Career;
            if (a == null || b == null || b.CurLevel == null) return false;
            if (FjbdnjMoves(a, b, exact)) return true;
            // The performance is 0 when it was not packed: that says nothing.
            return a.CurLevel == b.CurLevel && ((b.Performance != 0f && b.Performance != a.Performance) || (float)sFjbdnjRaise.GetValue(b) > (float)sFjbdnjRaise.GetValue(a) || FjbdnjDays(a) != FjbdnjDays(b));
        }

        static bool FjbdnjXpAhead(XpBasedCareer x, XpBasedCareer y)
        {
            if (y.CareerLevel != x.CareerLevel) return y.CareerLevel > x.CareerLevel;
            return y.OvermaxLevel != x.OvermaxLevel ? y.OvermaxLevel > x.OvermaxLevel : y.Experience > x.Experience;
        }

        static bool FjbdnjMoves(Career a, Career b, bool exact) { return a.CurLevel == null || (exact ? a.CurLevel != b.CurLevel : b.CurLevel.Level > a.CurLevel.Level); }

        static int FjbdnjDays(Career c) { return c is School ? (int)sFjbdnjDaysA.GetValue(c) : 0; }

        static void FjbdnjCopy(Occupation into, Occupation from, bool exact)
        {
            XpBasedCareer x = into as XpBasedCareer, y = from as XpBasedCareer;
            if (x != null && y != null)
            {
                if (exact || FjbdnjXpAhead(x, y)) FjbdnjCopyXp(x, y);
                if (x is SkillBasedCareer && y is SkillBasedCareer && (exact || y.TotalCareerMoneyEarned() > x.TotalCareerMoneyEarned())) sFjbdnjEarned.SetValue(x, sFjbdnjEarned.GetValue(y));
                if (y.HighestLevelAchieved > x.HighestLevelAchieved) sFjbdnjHighest.SetValue(x, y.HighestLevelAchieved);
            }
            else
            {
                Career a = (Career)into, b = (Career)from;
                bool moves = FjbdnjMoves(a, b, exact);
                if (moves)
                {
                    // Career.SetLevel without what the Sim must not get here: it raises the skills to those of the level when he has no body yet (always so on the
                    // arrival) and puts the plain uniform in place of the work outfit he brings along. (EA itself may drop that outfit a step later, see FjbdnjEnd.)
                    ((FjbdnjToLevel)Bind(typeof(FjbdnjToLevel), a, typeof(Career).GetMethod("SetLevelBasic", kInstAll)))(b.CurLevel);
                    if (a.HighestCareerLevelAchieved == null || a.HighestCareerLevelAchieved.Level < b.CurLevel.Level) a.HighestCareerLevelAchieved = b.CurLevel;
                    FjbdnjCall(a, "SetupWorkDayAlarms");
                    FjbdnjCall(a, "RemoveDemotionAlarm");
                    a.UpdateCareerBonusesForDegree();
                    if (a.CareerEventManager != null) a.CareerEventManager.ClearEventManagerAtEndOfDay();
                    FjbdnjCall(a, "CheckBoss");
                    if (a.CarpoolEnabled) a.ScheduleCarpool(false);
                }
                if (moves || (float)sFjbdnjRaise.GetValue(b) > (float)sFjbdnjRaise.GetValue(a)) sFjbdnjRaise.SetValue(a, sFjbdnjRaise.GetValue(b));
                if (moves || b.Performance != 0f) FjbdnjGrade(a, b.Performance);
                if (a is School && b is School) sFjbdnjDaysA.SetValue(a, sFjbdnjDaysA.GetValue(b));
            }
            if (exact) into.mDateHired = FjbdnjHired(from);
            into.OwnerDescription.CareerManager.UpdateCareerUI();
            into.OwnerDescription.CareerManager.UpdatePerformanceUI(into);
        }

        static void FjbdnjCall(Career c, string method) { ((FjbdnjStep)Bind(typeof(FjbdnjStep), c, c.GetType().GetMethod(method, kInstAll)))(); }

        // The date of hire of the same job in the other world, never one that is still to come here (the weekly pay of a self-employed Sim waits for a day after it).
        static DateAndTime FjbdnjHired(Occupation from)
        {
            DateAndTime now = SimClock.CurrentTime();
            return from.mDateHired.Ticks > now.Ticks ? now : from.mDateHired;
        }

        static void FjbdnjCopyXp(XpBasedCareer x, XpBasedCareer y)
        {
            if (x.CareerLevel != y.CareerLevel) sFjbdnjSince.SetValue(x, SimClock.CurrentTime());
            sFjbdnjXpLevel.SetValue(x, y.CareerLevel);
            sFjbdnjXp.SetValue(x, y.Experience);
            sFjbdnjOver.SetValue(x, y.OvermaxLevel);
        }

        static void FjbdnjGrade(Career c, float performance)
        {
            sFjbdnjPerf.SetValue(c, performance);
            sFjbdnjPerfStart.SetValue(c, performance);
        }

        // A new job for this Sim, the way EA unpacks one: a clone of the career, filled in, then the fix-up after a load, which finds the workplace. AcquireOccupation would
        // start at level 1 or half of an old level, give the rewards a second time and end a pension.
        static void FjbdnjGive(SimDescription d, Occupation from)
        {
            Occupation job = CareerManager.GetStaticOccupation(from.Guid).Clone();
            job.OwnerDescription = d;
            job.mAgeWhenJobFirstStarted = d.Age;
            job.mDateHired = FjbdnjHired(from);
            sFjbdnjSince.SetValue(job, SimClock.CurrentTime());
            Career c = job as Career, was = from as Career;
            if (c != null)
            {
                sFjbdnjBranch.SetValue(c, was.CurLevel.BranchName);
                sFjbdnjLevel.SetValue(c, was.CurLevel.Level);
                CareerLevel top = was.HighestCareerLevelAchieved ?? was.CurLevel;
                sFjbdnjTopBranch.SetValue(c, top.BranchName);
                sFjbdnjHighest.SetValue(c, top.Level);
                sFjbdnjPlace.SetValue(c, was.CareerLoc.Owner.ObjectId);
                sFjbdnjRaise.SetValue(c, sFjbdnjRaise.GetValue(was));
                FjbdnjGrade(c, was.Performance);
            }
            else
            {
                FjbdnjCopyXp((XpBasedCareer)job, (XpBasedCareer)from);
                sFjbdnjHighest.SetValue(job, from.HighestLevelAchieved);
                if (job is SkillBasedCareer && from is SkillBasedCareer) sFjbdnjEarned.SetValue(job, sFjbdnjEarned.GetValue(from));
            }
            if (d.CreatedSim != null && d.CreatedSim.IsSelectable && SeasonsManager.Enabled) job.WorkAnniversary = new Anniversary(SeasonsManager.CurrentSeason, (int)SeasonsManager.DaysElapsed);
            // A self-employed Sim's weekly pay is set by the fix-up of the job he holds (skillstipendload), a career has no level before it.
            if (c == null) d.CareerManager.AssignJob(job);
            if (!job.OnLoadFixup(false)) { PatchCounters()[kFjbdnj + 2]++; job.Cleanup(); return; }
            if (c != null) d.CareerManager.AssignJob(job);
            if (c != null)
            {
                c.UpdateCareerBonusesForDegree();
                FjbdnjCall(c, "SetCoworkersAndBoss");
            }
            if (d.CreatedSim != null) d.CreatedSim.CareerOnStartup();
            d.CareerManager.UpdateCareerUI();
        }

        // A job that can be given: one of those of Oasis Landing, complete, with its workplace.
        static bool FjbdnjWhole(Occupation o)
        {
            if (o == null || !o.AvailableInFutureWorld || o.IsAcademicCareer || o is School) return false;
            Career c = o as Career;
            return c == null ? o is XpBasedCareer : c.CurLevel != null && c.CareerLoc != null && c.CareerLoc.Owner != null;
        }

        static Occupation FjbdnjPast(CareerManager m, OccupationNames job)
        {
            Occupation o;
            if (m.QuitCareers.TryGetValue(job, out o)) return o;
            return m.RetiredCareer != null && m.RetiredCareer.Guid == job ? m.RetiredCareer : null;
        }

        static FjbdnjOwn FjbdnjBefore(SimDescription d)
        {
            FjbdnjOwn own = new FjbdnjOwn();
            CareerManager m = d.CareerManager;
            if (m == null) return own;
            own.School = m.School;
            own.Pension = m.RetiredCareer;
            if (m.Occupation != null && m.QuitCareers != null) own.Past = FjbdnjPast(m, m.Occupation.Guid);
            return own;
        }

        // Has he quit or retired from this job at home (n) since the last trip? EA never clears the list of jobs he has quit, and the first trip brings it along
        // (known: his entry for this job before this merge). When in doubt: no.
        static bool FjbdnjLeft(CareerManager n, Occupation here, Occupation known)
        {
            Occupation gone = FjbdnjPast(n, here.Guid);
            if (gone == null) return false;
            if (known == null || gone.mDateHired.Ticks == here.mDateHired.Ticks) return true;
            return known != here && gone.mDateHired.Ticks != known.mDateHired.Ticks;  // EA puts the quit job itself back to work when he takes it again
        }

        // On the arrival he already wears what he brings from home, and EA takes all work outfits away when a job ends: this end does not. EA shares the outfits with
        // the travelling copy, though, and removes them itself when it disposes of a copy that has a job or a school. That is left as it is.
        static void FjbdnjEnd(SimDescription d, Occupation job)
        {
            object outfits = d.Outfits[OutfitCategories.Career];
            if (outfits != null) d.Outfits[OutfitCategories.Career] = new ArrayList();
            try { job.LeaveJob(false, Career.LeaveJobReason.kDebug); }
            finally { if (outfits != null) d.Outfits[OutfitCategories.Career] = outfits; }
        }

        static void FjbdnjMerge(SimDescription into, SimDescription from, bool arriving, FjbdnjOwn own)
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
                    if (FjbdnjNews(s, t, arriving) && FjbdnjTurn()) FjbdnjCopy(s, t, arriving);
                }
                FjbdnjMergeJob(into, m, n, arriving, own);
                // A pension that simler90's core has just brought to a Sim with a job here: a job ends the pension.
                if (arriving && own.Pension == null && m.RetiredCareer != null && m.Occupation != null && ShortcutOn("futurejob")) m.RetirementKillPension();
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                if (PatchCounters()[kFjbdnj + 2]++ < 3) DiagLine("futurejob: error " + e.GetType().Name + " " + e.Message + " " + e.StackTrace);
            }
        }

        // Ends the job there. simler90's core has put the job from home on the list of quit jobs, where the ended one would write over it: the higher level stays.
        static void FjbdnjLeave(SimDescription into, CareerManager m, Occupation here, Occupation past)
        {
            Occupation listed = null;
            if (m.QuitCareers != null) m.QuitCareers.TryGetValue(here.Guid, out listed);
            int level = here.CareerLevel;
            FjbdnjEnd(into, here);
            if (listed != null && listed != past && listed != here && listed.CareerLevel > level) m.QuitCareers[here.Guid] = listed;
        }

        static void FjbdnjMergeJob(SimDescription into, CareerManager m, CareerManager n, bool arriving, FjbdnjOwn own)
        {
            Occupation here = m.Occupation, there = n.Occupation;
            if (there == null)
            {
                if (!arriving || here == null || !FjbdnjLeft(n, here, own.Past) || !FjbdnjTurn()) return;
                FjbdnjLeave(into, m, here, own.Past);
            }
            else if (!FjbdnjWhole(there)) return;
            else if (here != null && here.Guid == there.Guid)
            {
                if (FjbdnjNews(here, there, arriving) && FjbdnjTurn()) FjbdnjCopy(here, there, arriving);
            }
            else if (here == null ? arriving || m.RetiredCareer == null : arriving)
            {
                if (!FjbdnjTurn()) return;
                if (here != null) FjbdnjLeave(into, m, here, own.Past);
                if (arriving && m.RetiredCareer != null && n.RetiredCareer == null) m.RetirementKillPension();  // as when he took the job at home
                FjbdnjGive(into, there);
            }
        }

        static void FjbdnjAfter(SimDescription into, SimDescription from, long before)
        {
            if (from == null) return;
            if (sFjbdnjArriveTest != null) sFjbdnjArriveTest(into, from);
            // In Oasis Landing EA merges on the arrival only. Trips to the other worlds have no jobs.
            bool arriving = sFjbdnjArriveTest != null || GameUtils.IsFutureWorld();
            if (arriving || GameStates.ReturningFromWorld == WorldType.Future) FjbdnjMerge(into, from, arriving, SaveHold.Get<FjbdnjOwn>(before) ?? new FjbdnjOwn());
        }

        public class FjbdnjMergeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                SimDescription into = (SimDescription)(object)this;
                long before = SaveHold.Put(FjbdnjBefore(into));  // the merge may wait: no local of our own type here
                try
                {
                    MergeOrig(importedDescription);
                    FjbdnjAfter(into, importedDescription, before);
                }
                finally { SaveHold.Drop(before); }
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }

        public class FjbdnjPackHook
        {
            public bool OutHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer)
            {
                bool r = OutOrig(resKeyTable, objIdTable, writer);
                try
                {
                    Career c = (Career)(object)this;
                    if (GameStates.IsTravelling && c.AvailableInFutureWorld && c.Performance != 0f && ShortcutOn("futurejob")) writer.WriteFloat(kFjbdnjGrade, c.Performance);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbdnj + 2]++; }
                return r;
            }
            public bool OutOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamWriter writer) { return false; } // receives Career.ExportContent

            public bool InHook(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader)
            {
                bool r = InOrig(resKeyTable, objIdTable, reader);
                try
                {
                    float grade;
                    if (reader.ReadFloat(kFjbdnjGrade, out grade, 0f) && grade != 0f && ShortcutOn("futurejob")) FjbdnjGrade((Career)(object)this, grade);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFjbdnj + 2]++; }
                return r;
            }
            public bool InOrig(ResKeyTable resKeyTable, ObjectIdTable objIdTable, IPropertyStreamReader reader) { return false; } // receives Career.ImportContent
        }
    }
}
