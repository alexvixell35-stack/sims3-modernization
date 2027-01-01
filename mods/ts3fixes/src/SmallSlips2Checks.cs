using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.TimeTravel;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of SmallSlips2.cs (docs/12662). Real: EA's own methods for the end of the job, the enrolment, the way out of the exam and the lottery win.
    // Forced: the state before them. Test game only, never saved.
    public static partial class Fixes
    {
        delegate string Sl2Step(Sim me, string what);
        delegate void Sl2Test(bool passed);

        static object Sl2Check(string sw, string what, int slot, Sl2Step step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else line += step(me, what);
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void Sl2Clear(int slot) { for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0; }

        // "<switch> <step>"
        public static object SmallSlips2Check(string what)
        {
            string[] w = what.Split(' ');
            if (w.Length == 2)
                switch (w[0])
                {
                    case "butlerbed": return Sl2Check(w[0], w[1], kBdbWould, BdbStep);
                    case "schoolgreeting": return Sl2Check(w[0], w[1], kSgrdngWould, SgrdngStep);
                    case "examcheer": return Sl2Check(w[0], w[1], kEcgWould, EcgStep);
                    case "lottostatue": return Sl2Check(w[0], w[1], kLsaWould, LsaStep);
                }
            return what + ": not found; verdict: SETUP";
        }

        // ---- butlerbed: make (a butler, his job, a bed), die (EA's Destroy, the end of every death), force (reads the bed, puts it back)
        static Sim sBdbSim;
        static Bed sBdbBed;
        static ButlerSituation sBdbJob;
        static readonly Dictionary<BedData, Sim> sBdbOwners = new Dictionary<BedData, Sim>();

        static Bed BdbPick(Sim me)
        {
            Bed best = null;
            int score = -1;
            foreach (Bed b in Sims3.Gameplay.Queries.GetObjects<Bed>())
            {
                if (b.LotCurrent == null || b.LotCurrent.IsWorldLot || b.PartComp == null || b.InUse || !b.CanBeUsedAsBed) continue;
                bool free = true;
                int parts = 0;
                foreach (BedData p in b.PartComp.PartDataList.Values) if (p != null) { parts++; if (p.Owner != null) free = false; }
                int n = (free ? 4 : 0) + (b.LotCurrent == me.LotHome ? 2 : 0) + (b is BedSingle ? 1 : 0);
                if (parts > 0 && n > score) { best = b; score = n; }
            }
            return best;
        }

        static string BdbStep(Sim me, string what)
        {
            if (what == "make")
            {
                Sl2Clear(kBdbWould);
                sBdbSim = null; sBdbJob = null; sBdbOwners.Clear();
                if (Butler.Instance == null) return "no butlers in this game; verdict: SETUP";
                sBdbBed = BdbPick(me);
                if (sBdbBed == null) return "no bed in this world; verdict: SETUP";
                foreach (BedData p in sBdbBed.PartComp.PartDataList.Values) if (p != null) sBdbOwners[p] = p.Owner;
                Sim w = Butler.Instance.CreateNpcSim(Service.CreateSimDescription(Butler.Instance, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male), me.Position);
                if (w == null) return "no butler could be made; verdict: SETUP";
                sBdbSim = w;
                w.Autonomy.IncrementAutonomyDisabled();
                w.Service = Butler.Instance;
                sBdbJob = new ButlerSituation(Butler.Instance, sBdbBed.LotCurrent, w, 0);
                foreach (BedData p in sBdbBed.PartComp.PartDataList.Values) if (p != null) { sBdbBed.ClaimOwnership(w, p); break; }  // EA's Set Butler Bed
                return "single bed " + (sBdbBed is BedSingle) + ", the butler's bed: " + (sBdbBed.GetPartOwnedBy(w) != null && w.Bed == sBdbBed)
                    + ", lives there: " + BdbLivesThere(w, sBdbBed.LotCurrent) + ", a family member does: " + BdbLivesThere(me, me.LotHome);
            }
            if (sBdbSim == null || sBdbJob == null || sBdbBed == null) return "no butler from the step before; verdict: SETUP";
            if (what == "die")
            {
                string line = "on the job: " + !sBdbJob.SituationExited + ", still his bed: " + (sBdbBed.GetPartOwnedBy(sBdbSim) != null);
                sBdbSim.Destroy();
                return line;
            }
            bool gone = sBdbSim.HasBeenDestroyed, over = sBdbJob.SituationExited, his = sBdbBed.GetPartOwnedBy(sBdbSim) != null, linked = sBdbSim.Bed != null;
            foreach (KeyValuePair<BedData, Sim> p in sBdbOwners) p.Key.Owner = p.Value;
            SimDescription d = sBdbSim.SimDescription;
            sBdbSim = null; sBdbJob = null; sBdbBed = null; sBdbOwners.Clear();
            try { if (d != null) d.Dispose(); } catch (ResetException) { throw; } catch (Exception) { }
            return "butler gone " + gone + ", job over " + over + ", bed still his " + his + "; verdict: " + (!gone || !over ? "SETUP" : his ? "BROKEN" : !linked ? "FIXED" : "WRONG");
        }

        // ---- schoolgreeting: enrol (EA's SchedulePickUp in a task, Yes pressed in a second one), force (reads the new record, takes the enrolment back)
        static SimDescription sSgrdngStudent;
        static BoardingSchool.BoardingSchoolInfo sSgrdngWas, sSgrdngBefore;
        static string sSgrdngNote = "";
        static bool sSgrdngEnded, sSgrdngTook;
        static int sSgrdngFunds;

        // The button Yes of EA's question, through the handler the dialog gave it.
        static bool SgrdngPressYes()
        {
            const uint click = 678582774u;  // UI event: button click
            WindowBase modal = UIManager.GetModalWindow(), yes = modal == null ? null : modal.GetChildByID(2u, true);
            FieldInfo f = typeof(UIManager).GetField("mEventRegistry", BindingFlags.NonPublic | BindingFlags.Static);
            IDictionary registry = f == null || yes == null ? null : f.GetValue(null) as IDictionary;
            if (registry == null) return false;
            List<object> entries = new List<object>();
            foreach (object v in registry.Values) if (v != null) entries.Add(v);
            foreach (object v in entries)
            {
                WindowBase win = v.GetType().GetField("Window").GetValue(v) as WindowBase;
                IDictionary calls = v.GetType().GetField("EventTypesAndCallbacks").GetValue(v) as IDictionary;
                if (win == null || win.ID != 2u || win != yes || calls == null || !calls.Contains(click)) continue;
                object glue = calls[click];
                UIButtonClickEventArgs args = new UIButtonClickEventArgs();
                args.Init(click, yes, yes, (int)yes.ID, 0, 0, 0f, 0f, 0f, 0f, false, null);
                glue.GetType().GetMethod("Invoke", new Type[] { typeof(WindowBase), typeof(UIEventArgs) }).Invoke(glue, new object[] { yes, args });  // the UI's own delegate, never hooked
                return true;
            }
            return false;
        }

        // Takes the enrolment back: the record the pupil had before the check, his school and the family's money.
        static void SgrdngUndo(SimDescription p, BoardingSchool.BoardingSchoolInfo enrolled)
        {
            if (enrolled != null) enrolled.OnRemovedFromSchool();
            p.BoardingSchool = sSgrdngBefore;
            if (enrolled != null) p.AssignSchool();
            if (p.Household != null) p.Household.ModifyFamilyFunds(sSgrdngFunds - p.Household.FamilyFunds);
        }

        static string SgrdngStep(Sim me, string what)
        {
            if (what == "enrol")
            {
                Sl2Clear(kSgrdngWould);
                sSgrdngStudent = null; sSgrdngWas = null; sSgrdngEnded = false; sSgrdngTook = false; sSgrdngNote = "";
                if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "no boarding schools in this game; verdict: SETUP";
                if (UIManager.GetModalWindow() != null) return "a dialog is open; verdict: SETUP";
                Sim adult = null, student = null;
                foreach (Sim s in me.Household.Sims)
                {
                    if (!s.IsHuman) continue;
                    if (s.SimDescription.YoungAdultOrAbove) adult = s;
                    else if ((s.SimDescription.Child || s.SimDescription.Teen) && s.Occupation == null && !s.SimDescription.IsEnrolledInBoardingSchool() && (student == null || s.SimDescription.Teen)) student = s;
                }
                if (adult == null || student == null) return "adult " + (adult != null) + ", pupil without a job " + (student != null) + "; verdict: SETUP";
                SimDescription d = student.SimDescription;
                sSgrdngBefore = d.BoardingSchool;
                sSgrdngFunds = me.Household.FamilyFunds;
                if (sSgrdngFunds < 50000) me.Household.ModifyFamilyFunds(50000);
                sSgrdngWas = new BoardingSchool.BoardingSchoolInfo(d, BoardingSchool.BoardingSchoolTypes.None);
                sSgrdngWas.SetGraduatedSchoolType(BoardingSchool.BoardingSchoolTypes.Military, true);
                sSgrdngWas.SetGraduatedSchoolType(BoardingSchool.BoardingSchoolTypes.Hippy, false);
                d.BoardingSchool = sSgrdngWas;
                sSgrdngStudent = d;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    try { sSgrdngTook = BoardingSchool.SchedulePickUp(adult, student, BoardingSchool.BoardingSchoolTypes.Art); }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { sSgrdngNote += "enrolment failed: " + ex.GetType().Name + " " + ex.Message + ", "; }
                    sSgrdngEnded = true;
                    if (sSgrdngStudent == null && sSgrdngTook) SgrdngUndo(d, d.BoardingSchool);  // Yes came after the check had given up
                }));
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate
                {
                    try
                    {
                        bool pressed = false;
                        for (int i = 0; i < 300 && !pressed && !sSgrdngEnded; i++) { Simulator.Sleep(0u); pressed = SgrdngPressYes(); }
                        if (!pressed) sSgrdngNote += "no Yes to press, ";
                    }
                    catch (ResetException) { throw; }
                    catch (Exception ex) { sSgrdngNote += "Yes failed: " + ex.GetType().Name + " " + ex.Message + ", "; }
                }));
                return "finished before: " + sSgrdngWas.GraduatedElementary + " and " + sSgrdngWas.GraduatedHigh;
            }
            if (sSgrdngStudent == null) return "no enrolment from the step before; verdict: SETUP";
            SimDescription p = sSgrdngStudent;
            if (!sSgrdngEnded)
            {
                sSgrdngStudent = null;
                SgrdngUndo(p, null);
                return sSgrdngNote + "the question is still open; verdict: SETUP";
            }
            BoardingSchool.BoardingSchoolInfo now = p.BoardingSchool;
            bool fresh = sSgrdngTook && now != null && now != sSgrdngWas && now.CurrentSchoolType == BoardingSchool.BoardingSchoolTypes.Art;
            BoardingSchool.BoardingSchoolTypes a = now == null ? BoardingSchool.BoardingSchoolTypes.None : now.GraduatedElementary, b = now == null ? BoardingSchool.BoardingSchoolTypes.None : now.GraduatedHigh;
            sSgrdngStudent = null;
            SgrdngUndo(p, fresh ? now : null);
            return sSgrdngNote + "new record for the art school: " + fresh + ", finished schools in it: " + a + " and " + b + "; verdict: " + (!fresh ? "SETUP"
                : a == BoardingSchool.BoardingSchoolTypes.None && b == BoardingSchool.BoardingSchoolTypes.None ? "BROKEN"
                : a == BoardingSchool.BoardingSchoolTypes.Military && b == BoardingSchool.BoardingSchoolTypes.Hippy ? "FIXED" : "WRONG");
        }

        // ---- examcheer: walk (a Sim plays EA's way out of the exam three times), force (what was played)
        static string sEcgLine;

        [DoesntRequireTuning]
        public class EcgProbe : AcademicCourse.TakeTestInRabbitHole
        {
            [DoesntRequireTuning]
            public sealed class Way : InteractionDefinition<Sim, RabbitHole, EcgProbe>
            {
                protected override string GetInteractionName(Sim a, RabbitHole target, InteractionObjectPair iop) { return "Exam check"; }
                protected override bool Test(Sim a, RabbitHole target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return !isAutonomous; }
            }

            public override void ConfigureInteraction() { }  // EA's reads the tones of a student

            bool mPlayed = true;  // every way out took time: an animation ran

            // EA's AfterExitingRabbitHole; the word is the hook's, the length comes from the game clock
            string Leave()
            {
                sEcgShown = "nothing";
                long t = SimClock.CurrentTicks;
                AfterExitingRabbitHole();
                if (mCurrentStateMachine != null) { mCurrentStateMachine.Dispose(); mCurrentStateMachine = null; }
                t = SimClock.CurrentTicks - t;
                if (t <= 0) mPlayed = false;
                return sEcgShown + " (" + t + " ticks)";
            }

            protected override bool Run()
            {
                bool had = Actor.BuffManager.HasElement(BuffNames.WithFlyingColors);
                try
                {
                    if (had) Actor.BuffManager.RemoveElement(BuffNames.WithFlyingColors);
                    string none = Leave();
                    Actor.BuffManager.AddElement(BuffNames.WithFlyingColors, Origin.FromPassingTest);
                    bool has = Actor.BuffManager.HasElement(BuffNames.WithFlyingColors);
                    // EA's word to the course that the exam was passed; its last lines need a real student
                    try { ((Sl2Test)Bind(typeof(Sl2Test), Course, typeof(AcademicCourse).GetMethod("AdjustAcademicPerformanceForTest", kInstAll)))(true); }
                    catch (NullReferenceException) { }
                    string passed = Leave(), second = Leave();
                    bool still = Actor.BuffManager.HasElement(BuffNames.WithFlyingColors), well = has && still && none.StartsWith("sad", StringComparison.Ordinal) && passed.StartsWith("cheer", StringComparison.Ordinal);
                    sEcgLine = "no moodlet: " + none + ", exam passed: " + passed + ", next exam broken off: " + second + "; verdict: "
                        + (!has || !still || !mPlayed ? "SETUP" : !well ? "WRONG" : second.StartsWith("cheer", StringComparison.Ordinal) ? "BROKEN" : second.StartsWith("sad", StringComparison.Ordinal) ? "FIXED" : "WRONG");
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { sEcgLine = "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
                finally { if (!had) Actor.BuffManager.RemoveElement(BuffNames.WithFlyingColors); }
                return true;
            }
        }

        static string EcgStep(Sim me, string what)
        {
            if (what != "walk") return sEcgLine ?? "not played yet; verdict: SETUP";
            Sl2Clear(kEcgWould);
            sEcgLine = null;
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "no university in this game; verdict: SETUP";
            RabbitHole hole = null;
            foreach (RabbitHole r in Sims3.Gameplay.Queries.GetObjects<RabbitHole>()) { hole = r; break; }
            if (me.SimDescription.TeenOrBelow || !me.IsHuman)  // the selected Sim may be a child
                foreach (Sim h in me.Household.Sims) if (h.IsHuman && h.SimDescription.YoungAdultOrAbove && h.LotCurrent == h.LotHome) { me = h; break; }
            if (hole == null || me.SimDescription.TeenOrBelow || !me.IsHuman) return "building " + (hole != null) + ", grown Sim " + !me.SimDescription.TeenOrBelow + "; verdict: SETUP";
            InteractionInstance i = new EcgProbe.Way().CreateInstance(hole, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            typeof(AcademicCourse.AttendUniversityClassInRabbitHole).GetField("mCourse", kInstAll).SetValue(i, FormatterServices.GetUninitializedObject(typeof(AcademicCourse)));
            me.InteractionQueue.CancelAllInteractions();
            return "on the way out: " + me.InteractionQueue.Add(i);
        }

        // ---- lottostatue: force (a record of its own, so the world's statues, notices and visitors are not touched)
        public class LsaProbe : PhilanthropistRecordData
        {
            public int Awards;
            public ulong Holder { set { mRecordHolderId = value; } }
            public override void MakeSimBreakTheRecord(Sim sim) { mRecordHolderId = sim.SimDescription.SimDescriptionId; Awards++; }
        }

        static string LsaStep(Sim me, string what)
        {
            Sl2Clear(kLsaWould);
            Sim s = null;
            foreach (Sim h in me.Household.Sims) if (h.IsHuman && h.SimDescription.YoungAdultOrAbove && h.IsInActiveHousehold) { s = h; break; }
            if (s == null) return "no grown Sim in the family; verdict: SETUP";
            ulong id = s.SimDescription.SimDescriptionId;
            LsaProbe data = new LsaProbe();
            data.Holder = 1;
            Event won = new Event(EventTypeId.kWinLotto, s);
            data.OnWonLotto(won);
            int poor = data.Awards;
            ((Dictionary<ulong, int>)sLsaGiven.GetValue(data))[id] = PhilanthropistRecordData.kRequiredAmountDonated;
            data.OnWonLotto(won);
            int first = data.Awards - poor;
            data.OnWonLotto(won);
            int again = data.Awards - poor - first;
            data.Holder = 1;  // somebody else got it in between
            data.OnWonLotto(won);
            int back = data.Awards - poor - first - again;
            return "statues for a lottery win: nothing donated " + poor + ", enough donated " + first + ", has it already " + again + ", lost it to another " + back
                + "; verdict: " + (poor != 0 || first != 1 || back != 1 ? "WRONG" : again == 1 ? "BROKEN" : again == 0 ? "FIXED" : "WRONG");
        }
    }
}
