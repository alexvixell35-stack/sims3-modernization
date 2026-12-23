using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // emptylistguard (docs/929 §3, leads of docs/926 ZERODIV / TABLEINDEX / LAZYNULL): arithmetic or a loop on a list
    // that is empty or was set to null when its last entry left. [verified, decompiled]
    //
    //   site 0  Sim.StandingPosture.Shoo(yield, sims): turns to Posture.FindAveragePosition(sims) = sum / Count, NaN for an
    //           empty list (a NaN turn target). Every caller traced passes a non-empty list; guard: an empty (or null)
    //           list returns before EA's turn and shoo animation (nobody to shoo).
    //   site 1  BowlingLane.EndBowlerTurn(sim): `(i + 1) % mBowlingSimIDs.Count` (and `[0]` on a restart) on a lane whose
    //           bowler list was emptied while the Sim was still in its turn: DivideByZeroException, Sim reset. Guard: with
    //           the list empty the lane takes EA's own "nobody bowling" state (mCurrentSimID = 0, as RemoveBowler sets;
    //           the restart flag cleared, as EA's first step does) and the Sim's bowling ends (ExitReason.Finished)
    //           instead of waiting for a turn that cannot come.
    //   site 2  Telescope.GetReacionIndex: when the [Tunable] kReactionTypeChances sum to under 100 (or the table is
    //           shorter than 4) EA's fallback returns the last chance value as an index (mReactionTypeJazzName[25]:
    //           IndexOutOfRangeException). Fix (fixing the input, as gypsyfishpick): for the call the table is 4 entries
    //           with the last taking the remainder to 100 (MissingEntryCore.PadChances); EA's shipped 25/25/25/25 is untouched.
    //   site 3  AcademicCareer.SetNewProfessor (level 2 of a university career): foreach over the static sAcademicSims,
    //           which EA sets to null when its last Sim leaves (and before the first joins). Fix: an empty list for the
    //           call (EA's own lazy-create value), set back to null afterwards if still empty.
    //   site 4  GroupingSituation.OnParticpantAdded: the last loop reads mParticipants.Keys; mParticipants is set to null
    //           when the last participant leaves, which can happen inside the steps before it (role assignment, greeting).
    //           Catch-and-resume: a NullReferenceException with mParticipants null now ends the method (EA's loop over no
    //           participants does nothing, and it is the method's last statement).
    //
    // No household variant: the guards replace an exception (or a NaN) with EA's own end state. Site 1 ends a household
    // bowler's turn loop where EA reset the Sim instead. Counters [7612-7616] per site 0-4, [7617] seen with the switch
    // off, [7618] errors.
    public static partial class Fixes
    {
        static readonly Type sElLane = typeof(Telescope).Assembly.GetType("Sims3.Gameplay.Objects.HobbiesSkills.BowlingLane");  // internal
        static readonly FieldInfo sElBowlers = sElLane == null ? null : sElLane.GetField("mBowlingSimIDs", kInstAll);
        static readonly FieldInfo sElCurrent = sElLane == null ? null : sElLane.GetField("mCurrentSimID", kInstAll);
        static readonly FieldInfo sElRestart = sElLane == null ? null : sElLane.GetField("mRestartGame", kInstAll);
        static readonly FieldInfo sElChances = typeof(Telescope).GetField("kReactionTypeChances", kStaticAll);
        static readonly FieldInfo sElParticipants = typeof(GroupingSituation).GetField("mParticipants", kInstAll);
        static string sElMissing = "";

        static void ApplyEmptyListGuard()
        {
            Patch(typeof(Sim.StandingPosture), "Shoo", new Type[] { typeof(bool), typeof(List<Sim>) }, typeof(ElShooHook), "ShooHook", "ShooOrig");
            if (sElBowlers == null || sElCurrent == null || sElRestart == null) sElMissing += "BowlingLane.mBowlingSimIDs/mCurrentSimID/mRestartGame ";
            else Patch(sElLane, "EndBowlerTurn", new Type[] { typeof(Sim) }, typeof(ElBowlHook), "EndHook", "EndOrig");
            if (sElChances == null || sElChances.FieldType != typeof(int[])) sElMissing += "Telescope.kReactionTypeChances ";
            else Patch(typeof(Telescope), "GetReacionIndex", new Type[] { typeof(Sim), typeof(int) }, typeof(ElScopeHook), "IndexHook", "IndexOrig");
            Patch(typeof(AcademicCareer), "SetNewProfessor", new Type[] { typeof(SimDescription) }, typeof(ElProfHook), "SetHook", "SetOrig");
            if (sElParticipants == null) sElMissing += "GroupingSituation.mParticipants";
            else Patch(typeof(GroupingSituation), "OnParticpantAdded", new Type[] { typeof(Sim), typeof(VisualEffect) }, typeof(ElGroupHook), "AddedHook", "AddedOrig");
            sElMissing = sElMissing.Trim();
            if (sElMissing.Length > 0) AppliedLog().Add("emptylistguard: not found: " + sElMissing);
        }

        // true = the switch acts on this empty case (counted per site), false = left to EA (counted as seen off)
        static bool ElAct(int site)
        {
            if (!MissingEntryCore.Guard(ShortcutOn("emptylistguard"), true)) { PatchCounters()[7617]++; return false; }
            PatchCounters()[7612 + site]++;
            return true;
        }

        public class ElShooHook
        {
            public void ShooHook(bool yield, List<Sim> shooedSims)
            {
                if ((shooedSims == null || shooedSims.Count == 0) && yield && ElAct(0)) return;
                ShooOrig(yield, shooedSims);
            }
            public void ShooOrig(bool yield, List<Sim> shooedSims) { } // receives Sim.StandingPosture.Shoo
        }

        public class ElBowlHook
        {
            public void EndHook(Sim sim)
            {
                bool act = false;
                object lane = this;
                try
                {
                    List<ulong> ids = sElBowlers.GetValue(lane) as List<ulong>;
                    act = ids != null && ids.Count == 0 && sim != null && ElAct(1);
                    if (act)
                    {
                        sElRestart.SetValue(lane, false);
                        sElCurrent.SetValue(lane, 0UL);
                        sim.AddExitReason(ExitReason.Finished);
                    }
                }
                catch (Exception) { PatchCounters()[7618]++; act = false; }
                if (!act) EndOrig(sim);
            }
            public void EndOrig(Sim sim) { } // receives BowlingLane.EndBowlerTurn
        }

        public class ElScopeHook
        {
            public int IndexHook(Sim s, int seed)
            {
                int[] table = null, pad = null;
                try
                {
                    table = sElChances.GetValue(null) as int[];
                    pad = MissingEntryCore.PadChances(table, 4);
                    if (pad != null && ElAct(2)) sElChances.SetValue(null, pad);
                    else pad = null;
                }
                catch (Exception) { PatchCounters()[7618]++; pad = null; }
                try { return IndexOrig(s, seed); }
                finally
                {
                    if (pad != null)
                    {
                        try { if (object.ReferenceEquals(sElChances.GetValue(null), pad)) sElChances.SetValue(null, table); }
                        catch (Exception) { PatchCounters()[7618]++; }
                    }
                }
            }
            public int IndexOrig(Sim s, int seed) { return 0; } // receives Telescope.GetReacionIndex
        }

        public class ElProfHook
        {
            public static void SetHook(SimDescription newProfessor)
            {
                List<ulong> made = null;
                try
                {
                    if (AcademicCareer.sAcademicSims == null && ElAct(3)) AcademicCareer.sAcademicSims = made = new List<ulong>();
                }
                catch (Exception) { PatchCounters()[7618]++; }
                try { SetOrig(newProfessor); }
                finally
                {
                    if (made != null && object.ReferenceEquals(AcademicCareer.sAcademicSims, made) && made.Count == 0) AcademicCareer.sAcademicSims = null;
                }
            }
            public static void SetOrig(SimDescription newProfessor) { } // receives AcademicCareer.SetNewProfessor
        }

        // A method of its own: a try inside the hook's catch would make its `throw;` raise ExecutionEngineException (docs/5600).
        static bool ElNoList(object group)
        {
            try { return sElParticipants.GetValue(group) == null; }
            catch (Exception) { PatchCounters()[7618]++; return false; }
        }

        public class ElGroupHook
        {
            public void AddedHook(Sim participant, VisualEffect effect)
            {
                try { AddedOrig(participant, effect); }
                catch (NullReferenceException)
                {
                    if (!ElNoList(this) || !ElAct(4)) throw;
                }
            }
            public void AddedOrig(Sim participant, VisualEffect effect) { } // receives GroupingSituation.OnParticpantAdded
        }
    }
}
