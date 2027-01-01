using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Four things a Sim should get and does not (docs/12725). All ON by default (EA bugs). No tuning file changes, no type of ours in a save. Counters: would / done / errors.
    //   shareworries    [123890] "Share Worries" is the only talk for teens, adults and elders that leaves young adults out. They are added at world load.
    //   snowtalk        [123900] a talk about snow takes the Small Talk moodlet from the listener; every other weather talk gives it to both. So does this one now.
    //   tripanniversary [123910] a wedding on a trip has no anniversary at home: EA copies the marriage without it. It is made on the way home, for that day.
    //   revivedschool   [123920] death ends school, GhostToSim does not give one back (its sibling GhostToPlayableGhost does).
    // The two talks change only in memory, and only while they are as the game ships them: a mod that tunes them wins. Switched off, they go back at the next world load.
    public static partial class Fixes
    {
        const int kFtsWorry = 123890, kFtsSnow = 123900, kFtsTrip = 123910, kFtsSchool = 123920;
        const string kFtsWorryTalk = "Share Worries", kFtsSnowTalk = "Talk About Snow";
        const CASAGSAvailabilityFlags kFtsShipped = CASAGSAvailabilityFlags.HumanTeen | CASAGSAvailabilityFlags.HumanAdult | CASAGSAvailabilityFlags.HumanElder,
            kFtsFair = kFtsShipped | CASAGSAvailabilityFlags.HumanYoungAdult;
        static readonly FieldInfo sFtsActor = typeof(ActionDataBase).GetField("mActorAgeAllowed", kInstAll), sFtsTarget = typeof(ActionDataBase).GetField("mTargetAgeAllowed", kInstAll),
            sFtsGive = typeof(SocialRuleRHSBase).GetField("mTargetBuff", kInstAll), sFtsTake = typeof(SocialRuleRHSBase).GetField("mTargetBuffRemove", kInstAll);
        static ActionData sFtsWorry;  // the talk as we changed it
        static readonly List<SocialRuleRHS> sFtsSnow = new List<SocialRuleRHS>();  // the results as we changed them
        static readonly Dictionary<string, bool> sFtsLoad = new Dictionary<string, bool>();  // the switches as the last world load found them, for the checks

        static void ApplyFairTalks()
        {
            if (sFtsActor == null || sFtsTarget == null) AppliedLog().Add("shareworries: not found: the ages of ActionDataBase");
            if (sFtsGive == null || sFtsTake == null) AppliedLog().Add("snowtalk: not found: the moodlets of SocialRuleRHSBase");
            World.OnWorldLoadFinishedEventHandler -= FtsLoaded;
            World.OnWorldLoadFinishedEventHandler += FtsLoaded;
            Patch(typeof(Relationship), "CopyRelationship", new Type[] { typeof(Relationship) }, typeof(FtsCopyHook), "CopyHook", "CopyOrig");
            Patch(typeof(Urnstone), "GhostToSim", new Type[] { typeof(Sim), typeof(bool), typeof(bool) }, typeof(FtsGhostHook), "GhostHook", "GhostOrig");
        }

        static void FtsLoaded(object sender, EventArgs e)
        {
            sFtsReal.Clear();
            sFtsLoad["shareworries"] = ShortcutOn("shareworries");
            sFtsLoad["snowtalk"] = ShortcutOn("snowtalk");
            try { FtsWorries(ShortcutOn("shareworries")); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kFtsWorry + 2]++; }
            try { FtsSnow(ShortcutOn("snowtalk")); } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kFtsSnow + 2]++; }
        }

        // ---- shareworries ------------------------------------------------------------------------------------------------

        static bool FtsAges(ActionData d, CASAGSAvailabilityFlags ages) { return d.ActorAgeSpeciesAllowed == ages && d.TargetAgeSpeciesAllowed == ages; }

        static void FtsSetAges(ActionData d, CASAGSAvailabilityFlags ages) { sFtsActor.SetValue(d, ages); sFtsTarget.SetValue(d, ages); }

        static void FtsWorries(bool on)
        {
            if (sFtsActor == null || sFtsTarget == null) return;
            ActionData d = ActionData.Get(kFtsWorryTalk);
            if (d == null) return;
            if (!on && sFtsWorry == d && FtsAges(d, kFtsFair)) FtsSetAges(d, kFtsShipped);
            if (!on) sFtsWorry = null;
            if (!FtsAges(d, kFtsShipped)) return;
            if (!on) { PatchCounters()[kFtsWorry]++; return; }
            FtsSetAges(d, kFtsFair);
            sFtsWorry = d;
            PatchCounters()[kFtsWorry + 1]++;
        }

        // ---- snowtalk ----------------------------------------------------------------------------------------------------

        static void FtsSnow(bool on)
        {
            if (sFtsGive == null || sFtsTake == null) return;
            List<SocialRuleRHS> all = SocialRuleRHS.Get(kFtsSnowTalk);  // null without Seasons
            if (all == null) return;
            if (!on)
            {
                foreach (SocialRuleRHS r in sFtsSnow)
                    if (r.TargetBuff == BuffNames.Smalltalked && r.TargetBuffRemove == BuffNames.Undefined) { sFtsGive.SetValue(r, BuffNames.Undefined); sFtsTake.SetValue(r, BuffNames.Smalltalked); }
                sFtsSnow.Clear();
            }
            bool any = false;
            foreach (SocialRuleRHS r in all)
            {
                if (r.Buff != BuffNames.Smalltalked || r.TargetBuff != BuffNames.Undefined || r.TargetBuffRemove != BuffNames.Smalltalked) continue;
                any = true;
                if (!on) continue;
                sFtsGive.SetValue(r, BuffNames.Smalltalked);
                sFtsTake.SetValue(r, BuffNames.Undefined);
                sFtsSnow.Add(r);
            }
            if (any) PatchCounters()[on ? kFtsSnow + 1 : kFtsSnow]++;
        }

        // ---- tripanniversary ---------------------------------------------------------------------------------------------

        // EA copies every pair twice (a-b and b-a): the second time it is married already. A couple that was married before the trip is left as it is.
        // "Married at home" is the state and MarriedInGame: for a spouse met on the trip EA makes the home relationship from the mini Sims, already as Spouse, before this copy
        // (SimDescription.Instantiate, UpdateInWorldRelationships). MarriedInGame is not in a mini Sim; only a wedding and this copy set it.
        static void FtsMarried(Relationship r)
        {
            int[] c = PatchCounters();
            try
            {
                if (r.CurrentLTR != LongTermRelationshipTypes.Spouse || !r.MarriedInGame || r.WeddingAnniversary != null || GameUtils.IsAnyTravelBasedWorld() || !SeasonsManager.Enabled) return;
                if (!ShortcutOn("tripanniversary")) { c[kFtsTrip]++; return; }
                // as SocialCallback.OnMarried; no time passes at home during a trip, so today is the day
                WeddingAnniversary a = new WeddingAnniversary(SeasonsManager.CurrentSeason, (int)SeasonsManager.DaysElapsed);
                a.SimA = r.SimDescriptionA;
                a.SimB = r.SimDescriptionB;
                r.WeddingAnniversary = a;
                a.CreateAlarm();
                c[kFtsTrip + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFtsTrip + 2]++; }
        }

        public class FtsCopyHook
        {
            public void CopyHook(Relationship relationship)
            {
                Relationship r = (Relationship)(object)this;
                bool was = r.CurrentLTR == LongTermRelationshipTypes.Spouse && r.MarriedInGame;
                CopyOrig(relationship);
                if (!was) FtsMarried(r);
            }
            public void CopyOrig(Relationship relationship) { } // receives Relationship.CopyRelationship
        }

        // ---- revivedschool -----------------------------------------------------------------------------------------------

        static bool FtsNoSchool(SimDescription d)
        {
            return d != null && d.IsValidDescription && d.IsHuman && (d.Child || d.Teen) && !d.IsDead && d.CareerManager != null && d.CareerManager.School == null;
        }

        static void FtsSchool(SimDescription d)
        {
            int[] c = PatchCounters();
            try
            {
                if (!FtsNoSchool(d) || GameUtils.IsAnyTravelBasedWorld() || d.IsEnrolledInBoardingSchool()) return;
                if (!ShortcutOn("revivedschool")) { c[kFtsSchool]++; return; }
                if (d.AssignSchool()) c[kFtsSchool + 1]++;  // EA's own: refuses a friend who is still a doll, and a town without a school
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFtsSchool + 2]++; }
        }

        public class FtsGhostHook
        {
            public void GhostHook(Sim sim, bool bResetAge, bool modifyHousehold)
            {
                GhostOrig(sim, bResetAge, modifyHousehold);
                try
                {
                    // a moment later: whoever brings the Sim back (a trip, a rescue) may still hand the old school back, with its grades
                    SimDescription d = sim == null ? null : sim.SimDescription;
                    if (FtsNoSchool(d)) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { FtsSchool(d); }));
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFtsSchool + 2]++; }
            }
            public void GhostOrig(Sim sim, bool bResetAge, bool modifyHousehold) { } // receives Urnstone.GhostToSim
        }
    }
}
