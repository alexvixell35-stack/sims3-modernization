using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Promotions out of the world and news about strangers (docs/11801). Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   raidnotice      [105030-105032] a promotion whose reward needs the Sim in the world goes on without him, and "may now raid criminals" is told for the player's Sims only
    //   strangernotes   [105033-105035] "his time has come" and "found a falling meteor" are told for the player's Sims only
    //   swdaycareempty  [105036-105038] the social worker leaves a day care when there is nobody to scold and nobody to take
    public static partial class Fixes
    {
        const int kCnwRaid = 105030, kCnwNote = 105033, kCnwCare = 105036;
        const BindingFlags kCnwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CnwDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CnwTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CnwDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CnwHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sCnwRaid = typeof(LawEnforcement).GetField("mbUnlockedRaidCriminalInteraciton", kCnwAll), sCnwAged = typeof(AgingState).GetField("SimDescription", kCnwAll),
            sCnwTake = typeof(SocialWorkerChildAbuseSituation).GetField("mSimsToCollect", kCnwAll), sCnwTarget = typeof(SocialWorkerChildAbuseSituation).GetField("mTargetedSimPickup", kCnwAll);

        static void ApplyCareerNews()
        {
            if (ShortcutOn("raidnotice") && CnwHave("raidnotice", sCnwRaid, "LawEnforcement.mbUnlockedRaidCriminalInteraciton"))
            {
                Type[] level = new Type[] { typeof(CareerLevel) };
                Patch(typeof(LawEnforcement), "GivePromotionRewardObjects", level, typeof(CnwLawHook), "GiveHook", "GiveOrig");
                Patch(typeof(Journalism), "GivePromotionRewardObjects", level, typeof(CnwPressHook), "GiveHook", "GiveOrig");
                Patch(typeof(Film), "GivePromotionRewardObjects", level, typeof(CnwFilmHook), "GiveHook", "GiveOrig");
                Patch(typeof(SportsAgentCareer), "GivePromotionRewardObjects", level, typeof(CnwSportHook), "GiveHook", "GiveOrig");
                if (CnwHave("raidnotice", sCnwRock, "Music.kRockIdleLevel"))
                {
                    Patch(typeof(Music), "SetLevel", level, typeof(CnwMusicHook), "LevelHook", "LevelOrig");
                    Patch(typeof(ProSports), "SetLevel", level, typeof(CnwGameHook), "LevelHook", "LevelOrig");
                    World.OnWorldLoadFinishedEventHandler -= CnwLoaded;
                    World.OnWorldLoadFinishedEventHandler += CnwLoaded;
                }
            }
            if (ShortcutOn("strangernotes") && CnwHave("strangernotes", sCnwAged, "AgingState.SimDescription"))
            {
                Patch(typeof(Telescope), "ShowTNSForFallingMeteor", new Type[] { typeof(Sim), typeof(FallenRock) }, typeof(CnwMeteorHook), "TellHook", "TellOrig");
                Patch(typeof(AgingManager), "AgeTransitionWithoutCake", new Type[] { typeof(AgingState), typeof(bool) }, typeof(CnwGhostHook), "AgeHook", "AgeOrig");
            }
            if (ShortcutOn("swdaycareempty") && CnwHave("swdaycareempty", sCnwTake, "SocialWorkerChildAbuseSituation.mSimsToCollect") && CnwHave("swdaycareempty", sCnwTarget, "SocialWorkerChildAbuseSituation.mTargetedSimPickup"))
                Patch(typeof(SocialWorkerChildAbuseSituation.RouteToLot), "ScoldAdultAndStartGrabbingKids", new Type[] { typeof(SocialWorkerChildAbuseSituation) }, typeof(CnwCareHook), "ScoldHook", "ScoldOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this one of the player's business? A Sim who is not in the world is not.
        internal static bool CnwTell(bool inWorld, bool selectable) { return inWorld && selectable; }

        // Does this reward need the Sim in the world?
        internal static bool CnwNeedsSim(string reward)
        {
            return reward == "RaidCriminals" || reward == "ImpressiveStorySocial" || reward == "UnlockImpressiveStory" || reward == "ActorsSimmyAward" || reward == "DirectorsSimmyAward" || reward == "sculptureRewardSportsAgent";
        }

        // ---- raidnotice --------------------------------------------------------------------------------------------------

        // The Sim is not in the world and EA's reward would fail on him, before the new level is set?
        static bool CnwAway(Occupation o, CareerLevel l) { return o.OwnerSim == null && CnwNeedsSim(l.PromotionRewardData) && CnwTry("raidnotice", kCnwRaid); }

        // A reward object for a Sim out of the world goes where EA puts it when his pockets are full: the family inventory.
        static void CnwHome(Occupation o, string name, ProductVersion v)
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(name, v, null, null) as GameObject;
            Household h = o.OwnerDescription.Household;
            if (g != null && (h == null || h.SharedFamilyInventory == null || !h.SharedFamilyInventory.Inventory.TryToAdd(g))) g.Destroy();
        }

        public class CnwLawHook
        {
            public void GiveHook(CareerLevel newLevel)
            {
                LawEnforcement job = (LawEnforcement)(object)this;
                try
                {
                    bool raid = newLevel.PromotionRewardData == "RaidCriminals";
                    // the other rewards of this method test for a Sim themselves
                    if (raid ? !job.ShouldShowNotification() && CnwTry("raidnotice", kCnwRaid) : CnwAway(job, newLevel))
                    {
                        if (raid) sCnwRaid.SetValue(job, true);
                        CnwDone(!raid || job.CanRaidCriminalWarehouses, kCnwRaid);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnwRaid + 2]++; }
                GiveOrig(newLevel);
            }
            public void GiveOrig(CareerLevel newLevel) { }
        }

        public class CnwPressHook
        {
            public void GiveHook(CareerLevel newLevel)
            {
                if (!CnwAway((Occupation)(object)this, newLevel)) { GiveOrig(newLevel); return; }
                CnwDone(true, kCnwRaid);  // only a topic for his next conversation
            }
            public void GiveOrig(CareerLevel newLevel) { }
        }

        public class CnwFilmHook
        {
            public void GiveHook(CareerLevel newLevel)
            {
                Film job = (Film)(object)this;
                if (!CnwAway(job, newLevel)) { GiveOrig(newLevel); return; }
                try
                {
                    string reward = newLevel.PromotionRewardData;
                    CnwHome(job, reward == "ActorsSimmyAward" ? "trailerCelebrity" : "barstoolDirector", ProductVersion.EP3);
                    if (job.mAwardsToCollect == null) job.mAwardsToCollect = new List<string>();
                    job.mAwardsToCollect.Add(reward);
                    CnwDone(true, kCnwRaid);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnwRaid + 2]++; }
            }
            public void GiveOrig(CareerLevel newLevel) { }
        }

        public class CnwSportHook
        {
            public void GiveHook(CareerLevel newLevel)
            {
                Occupation job = (Occupation)(object)this;
                if (!CnwAway(job, newLevel)) { GiveOrig(newLevel); return; }
                try { CnwHome(job, "sculptureRewardSportsAgent", ProductVersion.EP9); CnwDone(true, kCnwRaid); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnwRaid + 2]++; }
            }
            public void GiveOrig(CareerLevel newLevel) { }
        }

        // Music and pro sports: SetLevel gives the topic for conversations and the rocker trait to the body, after the level itself is set.
        static readonly FieldInfo sCnwRock = typeof(Music).GetField("kRockIdleLevel", kCnwAll);

        // The talk topic EA gives with this level, or null.
        internal static string CnwTopic(bool music, string branch, int level, int rockLevel, int symphonicLevel, int sportsLevel)
        {
            if (!music) return level >= sportsLevel ? "Career Athletic" : null;
            return branch == "ElectricRock" && level >= rockLevel || branch == "Symphonic" && level >= symphonicLevel ? "Career Music" : null;
        }
        static string CnwTopic(Career job, CareerLevel l)
        {
            return CnwTopic(job is Music, l.BranchName, l.Level, Music.RockWorshipInteractionLevel, Music.SymphonicWorshipInteractionLevel, ProSports.WorshipInteractionLevel);
        }
        static bool CnwRocker(Career job, CareerLevel l) { return job is Music && l.BranchName == "ElectricRock" && l.Level >= (int)sCnwRock.GetValue(null); }

        static bool CnwNoBody(Career job, CareerLevel l)
        {
            return job.OwnerDescription != null && job.OwnerDescription.CreatedSim == null && (CnwTopic(job, l) != null || CnwRocker(job, l)) && CnwTry("raidnotice", kCnwRaid);
        }

        // Sims who still have to get the topic: it lives on the body, and EA gives it at a change of level only. Not saved, kept until the game is closed.
        static readonly Dictionary<ulong, bool> sCnwOwed = new Dictionary<ulong, bool>();
        static EventListener sCnwBody;

        // What is left of EA's two methods for a Sim without a body, once the level itself is set.
        static void CnwLevel(Career job, CareerLevel l)
        {
            try
            {
                SimDescription d = job.OwnerDescription;
                if (CnwRocker(job, l)) d.TraitManager.AddHiddenElement(TraitNames.Rocker);  // the trait belongs to the description
                if (CnwTopic(job, l) != null)
                {
                    sCnwOwed[d.SimDescriptionId] = true;
                    if (sCnwBody == null) sCnwBody = EventTracker.AddListener(EventTypeId.kSimInstantiated, CnwBodyMade);
                }
                CnwDone(job.CurLevel == l, kCnwRaid);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCnwRaid + 2]++; }
        }

        // A Sim with a body gets the topic, if one is owed.
        static void CnwGive(Sim s)
        {
            if (s == null || !sCnwOwed.Remove(s.SimDescription.SimDescriptionId)) return;
            // the job and level of today, not of that night
            Career job = s.Occupation as Career;
            string topic = (job is Music || job is ProSports) && job.CurLevel != null ? CnwTopic(job, job.CurLevel) : null;
            if (topic != null) ActiveTopic.AddToSim(s, topic);
        }

        // EA makes a new EventTracker for every world: the listener of the last one is gone.
        static void CnwLoaded(object sender, EventArgs e)
        {
            try
            {
                sCnwBody = null;
                foreach (ulong id in new List<ulong>(sCnwOwed.Keys))
                {
                    SimDescription d = SimDescription.Find(id);
                    if (d != null) CnwGive(d.CreatedSim);  // got the body during the load
                }
                if (sCnwOwed.Count > 0) sCnwBody = EventTracker.AddListener(EventTypeId.kSimInstantiated, CnwBodyMade);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCnwRaid + 2]++; }
        }

        static ListenerAction CnwBodyMade(Event e)
        {
            try
            {
                CnwGive(e.TargetObject as Sim);
                if (sCnwOwed.Count > 0) return ListenerAction.Keep;
                sCnwBody = null;
                return ListenerAction.Remove;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCnwRaid + 2]++; return ListenerAction.Keep; }
        }

        // Derived from Career for the plain call of Career.SetLevel, as EA's two methods do it. Never made.
        public abstract class CnwMusicHook : Career
        {
            public void LevelHook(CareerLevel level)
            {
                if (!CnwNoBody(this, level)) { LevelOrig(level); return; }
                base.SetLevel(level);
                CnwLevel(this, level);
            }
            public void LevelOrig(CareerLevel level) { }  // receives Music.SetLevel
        }

        public abstract class CnwGameHook : Career
        {
            public void LevelHook(CareerLevel level)
            {
                if (!CnwNoBody(this, level)) { LevelOrig(level); return; }
                base.SetLevel(level);
                CnwLevel(this, level);
                // EA ends the game days here when the new level has none; from the topic's level up every level has them
            }
            public void LevelOrig(CareerLevel level) { }  // receives ProSports.SetLevel
        }

        // ---- strangernotes -----------------------------------------------------------------------------------------------

        public class CnwMeteorHook
        {
            public void TellHook(Sim s, FallenRock meteor)
            {
                if (s == null || CnwTell(true, s.IsSelectable) || !CnwTry("strangernotes", kCnwNote)) { TellOrig(s, meteor); return; }
                CnwDone(true, kCnwNote);  // the meteor lies there all the same
            }
            public void TellOrig(Sim s, FallenRock meteor) { }
        }

        public class CnwGhostHook
        {
            public void AgeHook(AgingState agingState, bool allowNpcToAgeViaInteraction)
            {
                try
                {
                    SimDescription d = sCnwAged.GetValue(agingState) as SimDescription;
                    Sim s = d == null ? null : d.CreatedSim;
                    if (s != null && !s.IsSelectable && d.Age == CASAgeGenderFlags.Elder && d.IsGhost)
                    {
                        Urnstone grave = Urnstone.FindGhostsGrave(d);
                        if (grave != null && CnwTry("strangernotes", kCnwNote))
                        {
                            grave.CanBecomePlayable = false;
                            InteractionInstance back = Urnstone.ReturnToGrave.Singleton.CreateInstance(grave, s, new InteractionPriority(InteractionPriorityLevel.MaxDeath), true, false);
                            CnwDone(s.InteractionQueue.Add(back), kCnwNote);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnwNote + 2]++; }
                AgeOrig(agingState, allowNpcToAgeViaInteraction);
            }
            public void AgeOrig(AgingState agingState, bool allowNpcToAgeViaInteraction) { }
        }

        // ---- swdaycareempty ----------------------------------------------------------------------------------------------

        public class CnwCareHook
        {
            public void ScoldHook(SocialWorkerChildAbuseSituation parent)
            {
                try { ScoldOrig(parent); return; }
                catch (ArgumentOutOfRangeException)
                {
                    // EA reads the first Sim to take; with a complaint about the day care only there is none
                    if (((List<Sim>)sCnwTake.GetValue(parent)).Count > 0 || !CnwTry("swdaycareempty", kCnwCare)) throw;
                }
                try
                {
                    // the rest of EA's method: the day care is suspended, she leaves
                    DaycareWorkdaySituation care = (bool)sCnwTarget.GetValue(parent) ? null : DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(parent.Lot);
                    if (care != null) care.Daycare.TriggerSuspension(true);
                    parent.SetState(new SocialWorkerChildAbuseSituation.Leave(parent));
                    CnwDone(true, kCnwCare);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCnwCare + 2]++; }
            }
            public void ScoldOrig(SocialWorkerChildAbuseSituation parent) { }
        }
    }
}
