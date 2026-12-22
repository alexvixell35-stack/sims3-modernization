using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Corners of the careers with jobs that the hunt had not read (docs/9204). Five switches, all ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   renocarowner      [79210-79212] a car without an owner on the client's lot does not break the start of a renovation
    //   emergencyflag     [79213-79215] quitting during a medical emergency does not end emergencies in the next game
    //   selfmakeover      [79216-79218] a makeover of oneself that was cancelled gives no Stylin' moodlet
    //   filmguests        [79219-79221] a promotion or audition does not call more Sims than it asks for
    //   jobfired          [79222-79224] being thrown out of a job that is over already ends without an error
    public static partial class Fixes
    {
        const int kCcrCar = 79210, kCcrFlag = 79213, kCcrSelf = 79216, kCcrGuests = 79219, kCcrFired = 79222;
        const BindingFlags kCcrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CcrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CcrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CcrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CcrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCcrOwner = typeof(GameObject).GetField("mOwnerLot", kCcrAll), sCcrSpec = typeof(Job).GetField("Specification", kCcrAll), sCcrRunning = typeof(MedicalEmergencySituation).GetField("sEmergencyInProgress", kCcrAll),
            sCcrOnWay = typeof(FilmCareerSituation).GetField("mSimsEnRoute", kCcrAll);
        static bool sCcrWorld;

        static void ApplyCareerCorners()
        {
            if (ShortcutOn("renocarowner") && CcrHave("renocarowner", sCcrOwner, "GameObject.mOwnerLot") && CcrHave("renocarowner", sCcrSpec, "Job.Specification"))
                Patch(typeof(InteriorDesigner.Renovation), "OnEnterBuildBuy", Type.EmptyTypes, typeof(CcrCarHook), "EnterHook", "EnterOrig");
            if (ShortcutOn("selfmakeover"))
                Patch(typeof(Styling), "PostMakeover", new Type[] { typeof(Sim), typeof(Sim), typeof(Styling.MakeoverOutcome), typeof(bool), typeof(SkillLevel), typeof(bool), typeof(bool), typeof(Styling.OnMakeoverCompletedCallback) }, typeof(CcrSelfHook), "PostHook", "PostOrig");
            if (ShortcutOn("filmguests") && CcrHave("filmguests", sCcrOnWay, "FilmCareerSituation.mSimsEnRoute"))
                Patch(typeof(FilmCareerSituation), "AddJobTarget", new Type[] { typeof(Sim) }, typeof(CcrGuestHook), "AddHook", "AddOrig");
            if (ShortcutOn("jobfired"))
                Patch(typeof(Occupation), "GetFiredCallback", new Type[] { typeof(Sim), typeof(float) }, typeof(CcrFiredHook), "FiredHook", "FiredOrig");
            if (!sCcrWorld && ShortcutOn("emergencyflag") && CcrHave("emergencyflag", sCcrRunning, "MedicalEmergencySituation.sEmergencyInProgress"))
            {
                sCcrWorld = true;
                World.OnWorldLoadFinishedEventHandler += delegate { CcrFlag(); };
                World.OnWorldQuitEventHandler += delegate { CcrFlag(); };
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Did a makeover of a played Sim by herself change anything? NPCs never see the screen; their makeovers always count.
        internal static bool CcrCancelled(bool self, bool played, bool changed) { return self && played && !changed; }

        // ---- renocarowner ----------------------------------------------------------------------------------------------------

        public class CcrCarHook
        {
            public void EnterHook()
            {
                List<Vehicle> cars = new List<Vehicle>();
                try
                {
                    Lot lot = ((JobCreationSpec)sCcrSpec.GetValue(this)).mLot;
                    if (LotManager.ActiveLot == lot && lot != null) foreach (Vehicle v in Sims3.Gameplay.Queries.GetObjects<Vehicle>(lot)) if (v.GetOwnerLot() == null) cars.Add(v);
                    if (cars.Count > 0 && !CcrTry("renocarowner", kCcrCar)) cars.Clear();
                    foreach (Vehicle v in cars) sCcrOwner.SetValue(v, lot);  // for EA's look at the visitors' cars it belongs here
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCcrCar + 2]++; }
                try { EnterOrig(); if (cars.Count > 0) CcrDone(true, kCcrCar); }
                finally { foreach (Vehicle v in cars) sCcrOwner.SetValue(v, null); }
            }
            public void EnterOrig() { }
        }

        // ---- emergencyflag ---------------------------------------------------------------------------------------------------

        // The mark "an emergency is running" is static: it goes on in the next game, and is lost over a load.
        public static void CcrFlag()
        {
            try
            {
                bool running = false;
                foreach (Situation s in Situation.sAllSituations) running |= s is MedicalEmergencySituation && !s.SituationExited;
                if ((bool)sCcrRunning.GetValue(null) == running || !CcrTry("emergencyflag", kCcrFlag)) return;
                sCcrRunning.SetValue(null, running);
                CcrDone((bool)sCcrRunning.GetValue(null) == running, kCcrFlag);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCcrFlag + 2]++; }
        }

        // ---- selfmakeover ----------------------------------------------------------------------------------------------------

        public class CcrSelfHook
        {
            public static void PostHook(Sim customer, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool intentionallyEpicFailure, SkillLevel customerReactionType, bool markUserDirectedClothingChange, bool userDirectedMakeoverInCAS, Styling.OnMakeoverCompletedCallback onMakeoverCompleted)
            {
                // the makeover by somebody else asks this before it comes here
                if (CcrCancelled(customer == styler, customer.IsSelectable, CASChangeReporter.Instance.GetPropertyChanged(CASChangeReporter.ChangeFlags.Any)) && CcrTry("selfmakeover", kCcrSelf)) { CcrDone(true, kCcrSelf); return; }
                PostOrig(customer, styler, makeoverOutcome, intentionallyEpicFailure, customerReactionType, markUserDirectedClothingChange, userDirectedMakeoverInCAS, onMakeoverCompleted);
            }
            public static void PostOrig(Sim customer, Sim styler, Styling.MakeoverOutcome makeoverOutcome, bool intentionallyEpicFailure, SkillLevel customerReactionType, bool markUserDirectedClothingChange, bool userDirectedMakeoverInCAS, Styling.OnMakeoverCompletedCallback onMakeoverCompleted) { }
        }

        // ---- filmguests ------------------------------------------------------------------------------------------------------

        public class CcrGuestHook
        {
            public void AddHook(Sim sim)
            {
                AddOrig(sim);
                try
                {
                    // a Sim who was not sent for counts as one less on the way
                    if ((int)sCcrOnWay.GetValue(this) >= 0 || !CcrTry("filmguests", kCcrGuests)) return;
                    sCcrOnWay.SetValue(this, 0);
                    CcrDone(true, kCcrGuests);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCcrGuests + 2]++; }
            }
            public void AddOrig(Sim sim) { }
        }

        // ---- jobfired --------------------------------------------------------------------------------------------------------

        public class CcrFiredHook
        {
            public void FiredHook(Sim sim, float x)
            {
                if (((Occupation)(object)this).CurrentJob == null && CcrTry("jobfired", kCcrFired)) { CcrDone(true, kCcrFired); return; }
                FiredOrig(sim, x);
            }
            public void FiredOrig(Sim sim, float x) { }
        }
    }
}
