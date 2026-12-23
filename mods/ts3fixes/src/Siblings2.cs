using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Pets;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12344: orders that forget what EA's sibling orders do. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   wallworkout    [117791-117793] the Store climbing wall sends EA's events "worked out" and "cardio time", as the treadmill does
    //   fertilizehelped [117794-117796] who fertilises by hand gets a share in the plant, as for watering and weeding
    //   nightowlcost   [117809-117811] EA's late fun bonus for Night Owls is left out where the order costs fun (novel, homework)
    //   nightowlfun    [117797-117799] EA's late fun bonus for Night Owls: console on the TV, Store tablet; nerd influence for its comics
    //   cleanwish      [117800-117802] a mucked out stall and a cleaned bee box count for "Clean something"
    //   sonicbathwish  [117803-117805] a whole sonic shower counts for "Bathe"
    //   piggyeats      [117806-117808] food off the floor, out of the litter box and a treat count for the Piggy pet's wish to eat something
    public static partial class Fixes
    {
        const int kSbqvWall = 117791, kSbqvFeed = 117794, kSbqvOwl = 117797, kSbqvClean = 117800, kSbqvBath = 117803, kSbqvPiggy = 117806, kSbqvCost = 117809;
        const BindingFlags kSbqvAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sSbqvHelped = typeof(Plant).GetField("mSimsWhoHelpedGrow", kSbqvAll);
        static FieldInfo sSbqvUsed;  // Plant.DoFertilize.mDestroyFertilizer: the fertiliser went on the plant

        static bool SbqvCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void SbqvError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void SbqvRun(Type owner, string order, Type hook, string sw)
        {
            Type t = owner.GetNestedType(order, kSbqvAll);
            if (t == null) AppliedLog().Add(sw + ": " + owner.Name + "." + order + " not found, not patched");
            else Patch(t, "Run", Type.EmptyTypes, hook, "Hook", "Orig");
        }

        static void ApplySiblings2()
        {
            Patch(typeof(RockClimbingWall), "StopFitness", new Type[] { typeof(Sim) }, typeof(SbqvWallHook), "Hook", "Orig");
            Type feed = typeof(Plant).GetNestedType("DoFertilize", kSbqvAll);
            sSbqvUsed = feed == null ? null : feed.GetField("mDestroyFertilizer", kSbqvAll);
            if (sSbqvUsed == null || sSbqvHelped == null) AppliedLog().Add("fertilizehelped: a field of Plant not found, not patched");
            else SbqvRun(typeof(Plant), "DoFertilize", typeof(SbqvFeedHook), "fertilizehelped");
            Patch(typeof(InteractionInstance), "BeginCommodityUpdates", Type.EmptyTypes, typeof(SbqvOwlHook), "Hook", "Orig");
            Patch(typeof(InteractionInstance), "AlterMotiveMultiplier", new Type[] { typeof(CommodityKind), typeof(float) }, typeof(SbqvCostHook), "Hook", "Orig");
            Patch(typeof(Tablet.ReadBookOnTablet), "ReadLoop", Type.EmptyTypes, typeof(SbqvReadHook), "Hook", "Orig");
            Type stall = typeof(BoxStall).GetNestedType("Clean", kSbqvAll);
            if (stall == null) AppliedLog().Add("cleanwish: BoxStall.Clean not found, not patched");
            else Patch(stall, "DoClean", Type.EmptyTypes, typeof(SbqvStallHook), "Hook", "Orig");
            SbqvRun(typeof(BeekeepingBox), "Clean", typeof(SbqvBeeHook), "cleanwish");
            SbqvRun(typeof(SonicShower), "QuickieCleanse", typeof(SbqvQuickHook), "sonicbathwish");
            SbqvRun(typeof(SonicShower), "PowerCleanse", typeof(SbqvPowerHook), "sonicbathwish");
            SbqvRun(typeof(LitterPile), "EatLitterPile", typeof(SbqvPileHook), "piggyeats");
            SbqvRun(typeof(LitterBox), "EatFromLitterBox", typeof(SbqvBoxHook), "piggyeats");
            SbqvRun(typeof(FoodScrap), "EatOffFloor", typeof(SbqvScrapHook), "piggyeats");
            Patch(typeof(SocialCallback), "FeedTreatAfterCallback", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(SbqvTreatHook), "Hook", "Orig");  // chains with PetFix.cs (docs/2038)
        }

        // The Sim of an order that has just ended, or null when he is gone.
        static Sim SbqvActor(object order)
        {
            Sim s = ((InteractionInstance)order).InstanceActor;
            return s == null || s.HasBeenDestroyed || s.SimDescription == null ? null : s;
        }

        // ---- wallworkout

        public class SbqvWallHook  // `this` is the wall. EA calls this once, at the end of a climb or a training, also a cancelled one.
        {
            protected void Hook(Sim actor)
            {
                // Before EA's body: the siblings send "worked out" while they go and "stopped working out" after it.
                try
                {
                    if (actor != null)
                    {
                        float minutes = SimClock.ElapsedTime(TimeUnit.Minutes, ((RockClimbingWall)(object)this).WorkoutStartTime);
                        if (minutes > 0f && SbqvCase("wallworkout", kSbqvWall))
                        {
                            // TimePassedEvent takes minutes and carries hours; EA's workout wishes listen to this class only
                            EventTracker.SendEvent(new TimePassedEvent(EventTypeId.kWorkedOut, actor, (IGameObject)(object)this, minutes));
                            EventTracker.SendEvent(new TimePassedEvent(EventTypeId.kCardioTimeAdded, actor, (IGameObject)(object)this, minutes));
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("wallworkout", kSbqvWall, e); }
                Orig(actor);
            }
            protected void Orig(Sim actor) { }
        }

        // ---- fertilizehelped

        public class SbqvFeedHook
        {
            protected bool Hook()
            {
                bool done = Orig();
                try
                {
                    Sim s = SbqvActor(this);
                    Plant p = ((InteractionInstance)(object)this).Target as Plant;
                    // A plant that turned into a life fruit is gone; EA has named the Sim as the planter of the new one.
                    if (s != null && p != null && !p.HasBeenDestroyed && (bool)sSbqvUsed.GetValue(this))
                    {
                        List<SimDescription> helped = sSbqvHelped.GetValue(p) as List<SimDescription>;
                        if (helped != null && !helped.Contains(s.SimDescription) && SbqvCase("fertilizehelped", kSbqvFeed)) p.AddSimWhoHelpedGrow(s);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("fertilizehelped", kSbqvFeed, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        // ---- nightowlcost

        // The change of fun this order makes now, where that is a loss; null otherwise. An order has one change per motive at most.
        static MotiveDelta SbqvFunLoss(InteractionInstance i)
        {
            foreach (MotiveDelta d in i.MotiveDeltas) if (d.Motive == CommodityKind.Fun && d.ChangePerHour < 0f) return d;
            return null;
        }

        // EA adds its bonus to the factor on the change of fun. Where the order costs fun (novel -10, homework -11 an hour in the shipped
        // tuning) the Night Owl pays 15 % more than anybody else. The factor then stays as it was.
        public class SbqvCostHook  // `this` is any order. EA's only other caller, the chess table, adds and takes away 1.
        {
            protected void Hook(CommodityKind motive, float multiplier)
            {
                MotiveDelta loss = null;
                float was = 0f;
                try
                {
                    if (motive == CommodityKind.Fun && multiplier > 0f && multiplier == TraitTuning.NightOwlFunModifier)
                    {
                        InteractionInstance i = (InteractionInstance)(object)this;
                        Sim s = i.InstanceActor;
                        MotiveDelta d = s != null && s.TraitManager.HasElement(TraitNames.NightOwlTrait) && s.BuffManager.HasElement(BuffNames.PastBedTime) ? SbqvFunLoss(i) : null;
                        if (d != null && SbqvCase("nightowlcost", kSbqvCost)) { was = d.Multiplier; loss = d; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("nightowlcost", kSbqvCost, e); }
                Orig(motive, multiplier);
                if (loss != null) loss.Multiplier = was;
            }
            protected void Orig(CommodityKind motive, float multiplier) { }
        }

        // ---- nightowlfun

        // The lines EA has right behind BeginCommodityUpdates in the sibling orders, never where the order costs fun (a mod's tuning of the
        // tablet's homework; EA's gives 125 an hour). Screenplays are left out on purpose: writing them costs fun (-10 an hour).
        static void SbqvOwl(InteractionInstance i)
        {
            try
            {
                Sim s = i.InstanceActor;
                if (s != null && s.TraitManager.HasElement(TraitNames.NightOwlTrait) && s.BuffManager.HasElement(BuffNames.PastBedTime) && SbqvFunLoss(i) == null && SbqvCase("nightowlfun", kSbqvOwl))
                    i.AlterMotiveMultiplier(CommodityKind.Fun, TraitTuning.NightOwlFunModifier);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SbqvError("nightowlfun", kSbqvOwl, e); }
        }

        public class SbqvOwlHook  // `this` is any order; each of the three begins its motives once per run
        {
            protected void Hook()
            {
                Orig();
                object i = this;
                if (i is TV.PlayVideoGameSystemOnTV || i is Tablet.PlayGameOnTablet || i is Tablet.DoHomeworkOnTablet) SbqvOwl((InteractionInstance)i);
            }
            protected void Orig() { }
        }

        public class SbqvReadHook  // reading on the tablet begins its motives twice, so the bonus goes where EA's book in the hand has it
        {
            protected bool Hook()
            {
                SbqvOwl((InteractionInstance)(object)this);
                bool done = Orig();
                try
                {
                    Sim s = SbqvActor(this);
                    BookComic comic = ((InteractionInstance)(object)this).Target as BookComic;
                    if (s != null && comic != null && SbqvCase("nightowlfun", kSbqvOwl))
                    {
                        Skill nerd = s.SkillManager.AddElement(SkillNames.InfluenceNerd);
                        if (nerd != null) nerd.AddPoints(BookComic.kNerdInfluenceFromReadingComic);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("nightowlfun", kSbqvOwl, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        // ---- cleanwish

        static void SbqvCleaned(object order)
        {
            Sim s = SbqvActor(order);
            if (s != null && SbqvCase("cleanwish", kSbqvClean)) EventTracker.SendEvent(EventTypeId.kCleanedObject, s, ((InteractionInstance)order).Target);
        }

        public class SbqvStallHook  // EA offers the order for a dirty stall only and returns true also after a cancel: clean is what counts
        {
            protected bool Hook()
            {
                bool done = Orig();
                try
                {
                    BoxStall b = ((InteractionInstance)(object)this).Target as BoxStall;
                    if (done && b != null && b.DirtyPoints == 0) SbqvCleaned(this);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("cleanwish", kSbqvClean, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        public class SbqvBeeHook  // EA's own alarm ends the cleaning with CanceledByScript, and by that reason EA makes the box clean
        {
            protected bool Hook()
            {
                bool done = Orig();
                try
                {
                    Sim s = SbqvActor(this);
                    if (done && s != null && s.HasExitReason(ExitReason.CanceledByScript)) SbqvCleaned(this);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("cleanwish", kSbqvClean, e); }
                return done;
            }
            protected bool Orig() { return false; }
        }

        // ---- sonicbathwish: true comes back only after the whole time under the shower

        static void SbqvBathed(object order, bool done)
        {
            try
            {
                Sim s = done ? SbqvActor(order) : null;
                if (s == null || !SbqvCase("sonicbathwish", kSbqvBath)) return;
                IGameObject shower = ((InteractionInstance)order).Target;
                EventTracker.SendEvent(EventTypeId.kEventTakeBath, s, shower);
                EventTracker.SendEvent(EventTypeId.kEventTakeShower, s, shower);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SbqvError("sonicbathwish", kSbqvBath, e); }
        }

        public class SbqvQuickHook
        {
            protected bool Hook() { bool done = Orig(); SbqvBathed(this, done); return done; }
            protected bool Orig() { return false; }
        }

        public class SbqvPowerHook
        {
            protected bool Hook() { bool done = Orig(); SbqvBathed(this, done); return done; }
            protected bool Orig() { return false; }
        }

        // ---- piggyeats: true comes back only when the animal has eaten

        static void SbqvAte(object order, bool done)
        {
            try
            {
                SbqvAteSim(done ? SbqvActor(order) : null);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SbqvError("piggyeats", kSbqvPiggy, e); }
        }

        static void SbqvAteSim(Sim s)
        {
            if (s != null && !s.HasBeenDestroyed && s.HasTrait(TraitNames.PiggyPet) && SbqvCase("piggyeats", kSbqvPiggy)) EventTracker.SendEvent(EventTypeId.kPiggyPetAteSomething, s);
        }

        public class SbqvPileHook
        {
            protected bool Hook() { bool done = Orig(); SbqvAte(this, done); return done; }
            protected bool Orig() { return false; }
        }

        public class SbqvBoxHook
        {
            protected bool Hook() { bool done = Orig(); SbqvAte(this, done); return done; }
            protected bool Orig() { return false; }
        }

        public class SbqvTreatHook  // the treat was taken: a refusal has its own callback
        {
            public static void Hook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                Orig(actor, target, interaction, topic, i);
                try { SbqvAteSim(target); }
                catch (ResetException) { throw; }
                catch (Exception e) { SbqvError("piggyeats", kSbqvPiggy, e); }
            }
            public static void Orig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class SbqvScrapHook
        {
            protected bool Hook() { bool done = Orig(); SbqvAte(this, done); return done; }
            protected bool Orig() { return false; }
        }
    }
}
