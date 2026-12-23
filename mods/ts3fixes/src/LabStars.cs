using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Chemistry table, telescope and guests in the yard (docs/12280). Five switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   labcoatkeep [116033-116035] the lab coat (or audition / recital costume) one use added leaves the career outfits after that use
    //   starlist    [116036-116038] the telescope's list of finds is made from the finds saved with the Sims, once per world load
    //   ghostlook   [116039-116041] a ghost in the telescope gets a reaction from every Sim, not only from those with five traits
    //   potionagain [116042-116044] "Continue" for a potion that is finished already is dropped
    //   yardhost    [116045-116047] a guest talks only to a host outside who can let him in: no baby or toddler, nobody asleep
    public static partial class Fixes
    {
        const int kLbsCoat = 116033, kLbsStars = 116036, kLbsGhost = 116039, kLbsPotion = 116042, kLbsYard = 116045;
        const BindingFlags kLbsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly Type sLbsBrew = typeof(ChemistryLab).GetNestedType("MakePotionBase", kLbsAll);
        static readonly Type sLbsRecital = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", kLbsAll);
        static readonly Type sLbsMake = typeof(ChemistryLab).GetNestedType("MakePotion", kLbsAll);
        static readonly Type sLbsMakeDef = sLbsMake == null ? null : sLbsMake.GetNestedType("Definition", kLbsAll);
        static readonly FieldInfo sLbsCont = sLbsMakeDef == null ? null : sLbsMakeDef.GetField("IsContinuation", kLbsAll);
        static readonly FieldInfo sLbsProgress = typeof(ChemistryLab).GetField("mPotionProgress", kLbsAll);
        static readonly FieldInfo sLbsFinds = typeof(LogicSkill).GetField("mDiscoveredObjects", kLbsAll);
        static readonly FieldInfo sLbsSmc = typeof(Telescope).GetField("mCurrentStateMachine", kLbsAll);
        static readonly FieldInfo sLbsRadius = typeof(Telescope).GetField("kSearchForSimsRadius", kLbsAll);

        static bool LbsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void LbsError(string sw, int would, Exception e)
        {
            if (PatchCounters()[would + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyLabStars()
        {
            if (ShortcutOn("labcoatkeep"))
            {
                if (sLbsBrew != null) Patch(sLbsBrew, "Cleanup", Type.EmptyTypes, typeof(LbsBrewHook), "CleanupHook", "CleanupOrig");
                Patch(typeof(SchoolRabbitHole.AttendAudition), "Cleanup", Type.EmptyTypes, typeof(LbsAuditionHook), "CleanupHook", "CleanupOrig");
                if (sLbsRecital != null) Patch(sLbsRecital, "Cleanup", Type.EmptyTypes, typeof(LbsRecitalHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("starlist") && sLbsFinds != null)
            {
                Patch(typeof(Telescope), "RunSearchGalaxyCallback", Type.EmptyTypes, typeof(LbsSearchHook), "SearchHook", "SearchOrig");
                World.OnWorldLoadFinishedEventHandler -= LbsWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += LbsWorldLoaded;
            }
            if (ShortcutOn("ghostlook") && sLbsSmc != null && sLbsRadius != null)
                Patch(typeof(Telescope), "PickSim", new Type[] { typeof(Sim), typeof(StateMachineClient), typeof(bool) }, typeof(LbsGhostHook), "PickHook", "PickOrig");
            if (ShortcutOn("potionagain") && sLbsCont != null && sLbsProgress != null)
                Patch(sLbsMakeDef, "Test", new Type[] { typeof(Sim), typeof(ChemistryLab), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(LbsPotionHook), "TestHook", "TestOrig");
            if (ShortcutOn("yardhost"))
                Patch(typeof(Lot), "CheckForHostWhenVisiting", new Type[] { typeof(Sim), typeof(Lot), typeof(Route), typeof(RouteEvent) }, typeof(LbsYardHook), "HostHook", "HostOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The costume is still in the wardrobe after EA's (or another mod's) cleanup, and he has changed out of it.
        internal static bool LbsTakesCoat(int before, int after, bool worn) { return before > 0 && after >= before && !worn; }

        // An order of the player to go on with a potion, while no potion is under way.
        internal static bool LbsDone(bool goesOn, bool autonomous, float progress) { return goesOn && !autonomous && progress <= 0f; }

        internal static bool LbsHosts(bool toddlerOrBelow, bool asleep) { return !toddlerOrBelow && !asleep; }

        // ---- labcoatkeep -------------------------------------------------------------------------------------------------

        // How many career outfits look like this costume; own: the place of the very entry this use added, or -1. Another entry with the same
        // look can be one the player has kept as work clothes.
        static int LbsCoats(SimDescription d, SimOutfit costume, out int own)
        {
            int n = 0;
            own = -1;
            ArrayList all = d.GetOutfits(OutfitCategories.Career);
            for (int i = 0; i < all.Count; i++)
            {
                if (((SimOutfit)all[i]).Key == costume.Key) n++;
                if (ReferenceEquals(all[i], costume)) own = i;
            }
            return n;
        }

        // The costume of this use, or null. EA appends it at the end of the career outfits, one for each use.
        static SimOutfit LbsCostume(object order, Type t) { return t.GetField("mOutfit", kLbsAll).GetValue(order) as SimOutfit; }

        static int LbsBefore(object order, Type t)
        {
            try
            {
                int own;
                SimOutfit o = LbsCostume(order, t);
                Sim s = ((InteractionInstance)order).InstanceActor as Sim;
                return o == null || s == null || s.SimDescription == null ? 0 : LbsCoats(s.SimDescription, o, out own);
            }
            catch (Exception e) { LbsError("labcoatkeep", kLbsCoat, e); return 0; }
        }

        // EA asks Outfits.Remove(key of the costume), but that table is keyed by outfit category, so nothing leaves it. Only the very
        // entry this use added is taken out. When it has gone already (a new job clears the career outfits), nothing is.
        static void LbsAfter(object order, Type t, int before)
        {
            if (before <= 0) return;
            try
            {
                int own;
                SimOutfit o = LbsCostume(order, t);
                Sim s = ((InteractionInstance)order).InstanceActor as Sim;
                if (o == null || s == null || s.HasBeenDestroyed || s.SimDescription == null) return;
                SimDescription d = s.SimDescription;
                int after = LbsCoats(d, o, out own);
                if (own < 0 || !LbsTakesCoat(before, after, after == 1 && s.CurrentOutfit != null && s.CurrentOutfit.Key == o.Key) || !LbsTry("labcoatkeep", kLbsCoat)) return;
                d.RemoveOutfit(OutfitCategories.Career, own, true);
                if (d.CareerOutfitIndex > own) d.CareerOutfitIndex--;
                else if (d.CareerOutfitIndex == own) d.CareerOutfitIndex = 0;
                t.GetField("mNeedToSwitchOutfitOnFinish", kLbsAll).SetValue(order, false);
                t.GetField("mOutfit", kLbsAll).SetValue(order, null);  // a second Cleanup takes nothing more
                PatchCounters()[kLbsCoat + 1]++;
            }
            catch (Exception e) { LbsError("labcoatkeep", kLbsCoat, e); }
        }

        public class LbsBrewHook
        {
            public void CleanupHook()
            {
                int n = LbsBefore(this, sLbsBrew);
                CleanupOrig();
                LbsAfter(this, sLbsBrew, n);
            }
            public void CleanupOrig() { }
        }

        public class LbsAuditionHook
        {
            public void CleanupHook()
            {
                int n = LbsBefore(this, typeof(SchoolRabbitHole.AttendAudition));
                CleanupOrig();
                LbsAfter(this, typeof(SchoolRabbitHole.AttendAudition), n);
            }
            public void CleanupOrig() { }
        }

        public class LbsRecitalHook
        {
            public void CleanupHook()
            {
                int n = LbsBefore(this, sLbsRecital);
                CleanupOrig();
                LbsAfter(this, sLbsRecital, n);
            }
            public void CleanupOrig() { }
        }

        // ---- starlist ----------------------------------------------------------------------------------------------------

        // The list was made for this world load. In memory only: the finds themselves are saved with each Sim's Logic skill.
        static bool sLbsListed;

        static void LbsWorldLoaded(object sender, EventArgs e)
        {
            sLbsListed = false;
            // the finds of the save before this one; what this save knows comes back at the first look
            if (ShortcutOn("starlist") && Telescope.DiscoveredObjects != null) Telescope.DiscoveredObjects.Clear();
        }

        // Every find saved with a Sim of this world, the dead ones too, each once.
        internal static List<Telescope.TelescopeDiscovery> LbsSavedFinds()
        {
            List<Telescope.TelescopeDiscovery> all = new List<Telescope.TelescopeDiscovery>();
            foreach (SimDescription d in SimDescription.GetAll(SimDescription.Repository.Household | SimDescription.Repository.NonPlayableGhost))
            {
                if (d == null || d.SkillManager == null) continue;
                LogicSkill k = d.SkillManager.GetSkill<LogicSkill>(SkillNames.Logic);
                IList finds = k == null ? null : sLbsFinds.GetValue(k) as IList;
                if (finds == null) continue;
                foreach (object o in finds)
                {
                    Telescope.TelescopeDiscovery f = o as Telescope.TelescopeDiscovery;
                    if (f != null && !all.Contains(f)) all.Add(f);
                }
            }
            return all;
        }

        static void LbsList()
        {
            if (sLbsListed) return;
            List<Telescope.TelescopeDiscovery> saved = LbsSavedFinds(), list = Telescope.DiscoveredObjects;
            bool same = list != null && list.Count == saved.Count;
            if (same) foreach (Telescope.TelescopeDiscovery f in saved) if (!list.Contains(f)) { same = false; break; }
            if (same) { sLbsListed = true; return; }
            if (!LbsTry("starlist", kLbsStars)) return;
            Telescope.DiscoveredObjects = saved;
            sLbsListed = true;
            PatchCounters()[kLbsStars + 1]++;
        }

        public class LbsSearchHook
        {
            public void SearchHook()
            {
                try { LbsList(); } catch (Exception e) { LbsError("starlist", kLbsStars, e); }
                SearchOrig();
            }
            public void SearchOrig() { }
        }

        // ---- ghostlook ---------------------------------------------------------------------------------------------------

        static bool LbsHasReaction(Sim s)
        {
            return s.HasTrait(TraitNames.MeanSpirited) || s.HasTrait(TraitNames.Childish) || s.HasTrait(TraitNames.Loner) || s.HasTrait(TraitNames.Neurotic) || s.HasTrait(TraitNames.Coward);
        }

        // Shows the picture of the ghost while the reaction plays, as EA's own helper does.
        class LbsBalloon
        {
            readonly Sim mSim; readonly ThumbnailKey mPicture;
            public LbsBalloon(Sim s, ThumbnailKey picture) { mSim = s; mPicture = picture; }
            public void Show(StateMachineClient sender, IEvent evt)
            {
                ThoughtBalloonManager.BalloonData b = new ThoughtBalloonManager.BalloonData(mPicture);
                b.LowAxis = ThoughtBalloonAxis.kNeutral;
                mSim.ThoughtBalloonManager.ShowBalloon(b);
            }
        }

        // A ghost is near and EA has no reaction to it for this Sim: its picture is set for the reaction, and the animation to play it with is
        // returned. Otherwise null.
        static StateMachineClient LbsGhost(Telescope t, Sim s)
        {
            StateMachineClient m = sLbsSmc.GetValue(t) as StateMachineClient;
            if (s == null || m == null || LbsHasReaction(s)) return null;
            List<Sim> ghosts = new List<Sim>(Sims3.Gameplay.Queries.GetObjects<Sim>(t.Position, Convert.ToSingle(sLbsRadius.GetValue(null))));
            ghosts.Remove(s);
            ghosts.RemoveAll(Telescope.IsSimNotAGhost);
            if (ghosts.Count == 0 || !LbsTry("ghostlook", kLbsGhost)) return null;
            m.AddOneShotScriptEventHandler(100u, new LbsBalloon(s, RandomUtil.GetRandomObjectFromList(ghosts).GetThoughtBalloonThumbnailKey()).Show);
            PatchCounters()[kLbsGhost + 1]++;
            return m;
        }

        public class LbsGhostHook
        {
            // EA has no reaction to a ghost for a Sim without five traits, but says that something was shown. By day he draws one of three.
            public bool PickHook(Sim s, StateMachineClient smc, bool findGhosts)
            {
                StateMachineClient m = null;
                if (findGhosts)
                    try { m = LbsGhost((Telescope)(object)this, s); }
                    catch (Exception e) { LbsError("ghostlook", kLbsGhost, e); }
                if (m == null) return PickOrig(s, smc, findGhosts);
                m.RequestState("x", Telescope.mReactionTypeJazzName[RandomUtil.GetInt(0, 2)]);
                m.RequestState("x", "Loop Look");
                return true;
            }
            public bool PickOrig(Sim s, StateMachineClient smc, bool findGhosts) { return false; }
        }

        // ---- potionagain -------------------------------------------------------------------------------------------------

        public class LbsPotionHook
        {
            // The queue asks this test again before an order starts. "Continue" stands in the menu only for a half-done potion; when an
            // earlier order has finished it, the second one would make a new potion that nobody pays.
            public bool TestHook(Sim a, ChemistryLab target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool may = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!may) return false;
                try
                {
                    if (!LbsDone((bool)sLbsCont.GetValue(this), isAutonomous, (float)sLbsProgress.GetValue(target)) || !LbsTry("potionagain", kLbsPotion)) return true;
                    PatchCounters()[kLbsPotion + 1]++;
                    return false;
                }
                catch (Exception e) { LbsError("potionagain", kLbsPotion, e); return true; }
            }
            public bool TestOrig(Sim a, ChemistryLab target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- yardhost ----------------------------------------------------------------------------------------------------

        static bool LbsCanHost(Sim s) { return LbsHosts(s.SimDescription.ToddlerOrBelow, s.IsSleeping); }

        public class LbsYardHook
        {
            // EA takes the first Sim of the household who is outside. A baby, a toddler or a sleeper cannot chat, and the guest then waits
            // before him without ringing.
            public Sim HostHook(Sim actor, Lot lotTarget, Route r, RouteEvent re)
            {
                try
                {
                    bool other = false;
                    Sim first = null, able = null;
                    if (actor != null && actor.LotCurrent == lotTarget && lotTarget != null && lotTarget.Household != null)
                        foreach (Sim s in lotTarget.Household.Sims)
                        {
                            if (!s.IsAtHome || !s.IsOutside) continue;
                            if (first == null) { first = s; other = !LbsCanHost(s); }
                            if (LbsCanHost(s)) { able = s; break; }
                        }
                    VisitSituation v = other ? VisitSituation.FindVisitSituationInvolvingGuest(actor) : null;
                    if (other && (v == null || !v.IsInStateHostOutside()) && LbsTry("yardhost", kLbsYard))
                    {
                        PatchCounters()[kLbsYard + 1]++;
                        if (able != null && r != null) r.Stop(StopMode.kStop_Soft);
                        return able;
                    }
                }
                catch (Exception e) { LbsError("yardhost", kLbsYard, e); }
                return HostOrig(actor, lotTarget, r, re);
            }
            public Sim HostOrig(Sim actor, Lot lotTarget, Route r, RouteEvent re) { return null; }
        }
    }
}
