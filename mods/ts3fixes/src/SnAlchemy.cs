using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Alchemy: elixirs, the alchemy station, the clone elixir and the elixir shop (docs/6900). Eight switches, all ON by default.
    // No tuning value changes. [verified, decompiled] each. Counters are would / fixed / errors.
    //
    //   potionreset       [58000-58002] a reset while a Sim drinks, throws or mixes an elixir gives it back (or destroys a used one)
    //   elixirwhy         [58003-58005] the greyed-out Drink and Throw say why, with the reason EA's test function gives
    //   spikecredit       [58006-58008] who spiked a drink is credited for the cure or the change, as for its zombies and healings
    //   alchsharexp       [58009-58011] the maker of a consigned elixir is not paid career XP twice for one sale
    //   cloneopposite     [58012-58014] the clone's opposite traits: a refused one is picked again or the old one stays
    //   masteralchbook    [58015-58017] the last recipe learned from a book announces Master Alchemist
    //   alchspawnerfail   [58018-58020] an alchemy or bot station spawner that finds no place is destroyed
    //   alchcandlekeep    [58021-58023] a Sim that never got to the station does not put out another Sim's candles and bubbles
    public static partial class Fixes
    {
        const int kApsReset = 58000, kApsWhy = 58003, kApsSpike = 58006, kApsShare = 58009, kApsClone = 58012, kApsMaster = 58015, kApsSpawner = 58018, kApsCandle = 58021;
        const BindingFlags kApsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type sApsDrink = typeof(AlchemyPotion).GetNestedType("DrinkPotion", kApsAll), sApsMystery = typeof(AlchemyPotion).GetNestedType("DrinkMysteriousDrink", kApsAll);
        static readonly Type sApsThrow = typeof(AlchemyPotion).GetNestedType("ThrowAlchemyPotion", kApsAll), sApsMix = typeof(AlchemyPotion).GetNestedType("MixAlchemyPotionIntoDrink", kApsAll);
        static readonly Type sApsResearch = typeof(AlchemyStation).GetNestedType("ResearchAlchemy", kApsAll), sApsBrew = typeof(AlchemyStation).GetNestedType("MixPotion", kApsAll);
        static readonly FieldInfo sApsShown = typeof(Skill).GetField("mLifetimeOppsShown", kApsAll);  // per challenge, in EA's order: Potion Prodigy, Master Alchemist, Alchemists Anonymous
        static readonly FieldInfo sApsDesc = typeof(TraitManager).GetField("mSimDescription", kApsAll);

        static readonly Dictionary<Sim, bool> sApsUsing = new Dictionary<Sim, bool>();  // Sims inside one of the elixir interactions; true = the elixir took effect
        static List<SimDescription> sApsPaid;  // who was paid EA's household share of the sale being processed
        static float sApsPaidShare;
        static long sApsPaidTicks;
        static AlchemyStation sApsKeep;  // the station whose effects belong to another Sim, only while a Cleanup runs

        static bool ApsOn(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // As ApsOn, for a change that can fail: counts only "would". ApsDone counts fixed, or errors when the changed state read back is not there.
        static bool ApsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ApsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        const int kApsGoneTicks = 30;  // ours: how many simulator ticks a destroyed object may take to go

        // Destroys o and counts later: the simulator drops the object after Destroy has returned, so HasBeenDestroyed still says false here.
        static void ApsDestroy(string sw, GameObject o, int would)
        {
            o.Destroy();
            Simulator.AddObject(new LoopTask(delegate
            {
                for (int i = 0; i < kApsGoneTicks && !o.HasBeenDestroyed; i++) Simulator.Sleep(0u);
                ApsDone(o.HasBeenDestroyed, would);
                if (!o.HasBeenDestroyed) DiagLine(sw + ": " + o.GetType().Name + " is still there " + kApsGoneTicks + " ticks after Destroy");
            }));
        }

        static readonly List<string> sApsThrew = new List<string>();

        // Counts an exception and writes its text once per switch and type.
        static void ApsThrew(string sw, int would, Exception e)
        {
            PatchCounters()[would + 2]++;
            string kind = sw + ": threw " + e.GetType().Name;
            if (sApsThrew.Contains(kind)) return;
            sApsThrew.Add(kind);
            DiagLine(kind + ": " + e);
        }

        static bool ApsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static void ApplySnAlchemy()
        {
            if (ShortcutOn("potionreset") && ApsHave("potionreset", sApsDrink, "AlchemyPotion+DrinkPotion") && ApsHave("potionreset", sApsMystery, "AlchemyPotion+DrinkMysteriousDrink")
                && ApsHave("potionreset", sApsThrow, "AlchemyPotion+ThrowAlchemyPotion") && ApsHave("potionreset", sApsMix, "AlchemyPotion+MixAlchemyPotionIntoDrink")
                && Patch(typeof(AlchemyRecipe), "CallConsumptionEffectCallback", new Type[] { typeof(Sim), typeof(Sim) }, typeof(ApsUsedHook), "UsedHook", "UsedOrig"))
            {
                Patch(sApsDrink, "RunCommon", Type.EmptyTypes, typeof(ApsResetHook), "DrinkHook", "DrinkOrig");
                Patch(sApsMystery, "RunCommon", Type.EmptyTypes, typeof(ApsResetHook), "MysteryHook", "MysteryOrig");
                Patch(sApsThrow, "RunCommon", Type.EmptyTypes, typeof(ApsResetHook), "ThrowHook", "ThrowOrig");
                Patch(typeof(AlchemyPotion.ThrowAtSim), "RunCommon", Type.EmptyTypes, typeof(ApsResetHook), "AtSimHook", "AtSimOrig");
                Patch(sApsMix, "RunCommon", Type.EmptyTypes, typeof(ApsResetHook), "MixHook", "MixOrig");
            }
            if (ShortcutOn("elixirwhy"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(AlchemyPotion), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Type drink = sApsDrink != null ? sApsDrink.GetNestedType("Definition", kApsAll) : null, thrown = sApsThrow != null ? sApsThrow.GetNestedType("Definition", kApsAll) : null;
                if (ApsHave("elixirwhy", drink, "DrinkPotion+Definition")) Patch(drink, "Test", test, typeof(ApsWhyHook), "DrinkHook", "DrinkOrig");
                if (ApsHave("elixirwhy", thrown, "ThrowAlchemyPotion+Definition")) Patch(thrown, "Test", test, typeof(ApsWhyHook), "ThrowHook", "ThrowOrig");
            }
            if (ShortcutOn("spikecredit"))
                Patch(typeof(AlchemyPotion), "DoDrinkBehavior", new Type[] { typeof(Sim), typeof(Sim), typeof(InteractionInstance) }, typeof(ApsSpikeHook), "DrinkHook", "DrinkOrig");
            if (ShortcutOn("alchsharexp")
                && Patch(typeof(PotionShopConsignmentRegister), "RewardAlchemistForConsignmentSell", new Type[] { typeof(float) }, typeof(ApsShareHook), "ShareHook", "ShareOrig"))
                Patch(typeof(Skill), "UpdateXpForEarningMoney", new Type[] { typeof(int) }, typeof(ApsSoldHook), "XpHook", "XpOrig");
            if (ShortcutOn("cloneopposite") && ApsHave("cloneopposite", sApsDesc, "TraitManager.mSimDescription"))
                Patch(typeof(TraitManager), "MakeOpposite", Type.EmptyTypes, typeof(ApsCloneHook), "OppositeHook", "OppositeOrig");
            if (ShortcutOn("masteralchbook") && ApsHave("masteralchbook", sApsShown, "Skill.mLifetimeOppsShown"))
                Patch(typeof(SpellcraftSkill), "LearnARecipe", new Type[] { typeof(AlchemyRecipe) }, typeof(ApsMasterHook), "LearnHook", "LearnOrig");
            if (ShortcutOn("alchspawnerfail"))
            {
                Type[] make = new Type[] { typeof(string), typeof(ProductVersion), typeof(string) };
                Patch(typeof(AlchemyStation), "CreateAndPlaceSpawner", make, typeof(ApsSpawnerHook), "AlchemyHook", "AlchemyOrig");
                Patch(typeof(BotMakingStation), "CreateAndPlaceSpawner", make, typeof(ApsSpawnerHook), "BotHook", "BotOrig");
            }
            if (ShortcutOn("alchcandlekeep") && ApsHave("alchcandlekeep", sApsResearch, "AlchemyStation+ResearchAlchemy") && ApsHave("alchcandlekeep", sApsBrew, "AlchemyStation+MixPotion")
                && Patch(typeof(AlchemyStation), "StopLitCandlesVFX", Type.EmptyTypes, typeof(ApsCandleHook), "CandleHook", "CandleOrig")
                && Patch(typeof(AlchemyStation), "StopAndDestroyMixingVFX", Type.EmptyTypes, typeof(ApsCandleHook), "BubbleHook", "BubbleOrig"))
            {
                Patch(sApsResearch, "Cleanup", Type.EmptyTypes, typeof(ApsCleanupHook), "ResearchHook", "ResearchOrig");
                Patch(sApsBrew, "Cleanup", Type.EmptyTypes, typeof(ApsCleanupHook), "BrewHook", "BrewOrig");
            }
        }

        // ---- pure rules (also used by the check) ---------------------------------------------------------------------

        // What happens to an elixir whose interaction was cut off: 0 leave it, 1 give it back, 2 destroy it.
        internal static int ApsFate(bool finished, bool inInventory, bool used) { return finished || inInventory ? 0 : used ? 2 : 1; }

        // Is this a text a player can read? A missing key gives an empty text or the key itself.
        internal static bool ApsReadable(string s) { return !string.IsNullOrEmpty(s) && s.IndexOf("Gameplay/") < 0; }

        // What the maker still gets from a sale after EA's household share of it.
        internal static float ApsRest(float value, float share) { return Math.Max(0f, value - Math.Max(0f, share)); }

        // Are the station's effects another Sim's?
        internal static bool ApsOthers(bool inUse, bool byMe) { return inUse && !byMe; }

        // ---- potionreset -----------------------------------------------------------------------------------------------

        public class ApsUsedHook
        {
            public void UsedHook(Sim actor, Sim target)
            {
                if (actor != null && sApsUsing.ContainsKey(actor)) sApsUsing[actor] = true;  // EA applies the effect on the next line
                UsedOrig(actor, target);
            }
            public void UsedOrig(Sim actor, Sim target) { }
        }

        static void ApsBegin(InteractionInstance i) { if (i.InstanceActor != null) sApsUsing[i.InstanceActor] = false; }

        // After EA's body, normal or thrown. EA's own BlowDewBubble.Cleanup does the same for curious dew.
        static void ApsEnd(InteractionInstance i, bool finished)
        {
            Sim a = i.InstanceActor;
            bool used = false;
            if (a != null) { sApsUsing.TryGetValue(a, out used); sApsUsing.Remove(a); }
            if (finished) return;
            try
            {
                AlchemyPotion p = i.Target as AlchemyPotion;
                if (p == null || p.HasBeenDestroyed || a == null || a.HasBeenDestroyed || a.Inventory == null) return;
                int fate = ApsFate(false, p.InInventory, used);
                if (fate == 0 || !ApsTry("potionreset", kApsReset)) return;
                p.UnParent();
                p.ResetBindPoseWithRotation();
                if (fate == 2) { ApsDestroy("potionreset", p, kApsReset); return; }
                p.mHideIdleVFX = false;
                // TryToAdd destroys an elixir given to an NPC and still says true (Inventory.AddInternal); TryToAddTemporary keeps it
                if (a.IsNPC) a.Inventory.TryToAddTemporary(p); else a.Inventory.TryToAdd(p);
                ApsDone(!p.HasBeenDestroyed && p.InInventory, kApsReset);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ApsThrew("potionreset", kApsReset, e); }
        }

        public class ApsResetHook
        {
            public bool DrinkHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                bool done = false;
                ApsBegin(i);
                try { bool r = DrinkOrig(); done = true; return r; }
                finally { ApsEnd(i, done); }
            }
            public bool DrinkOrig() { return false; }

            public bool MysteryHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                bool done = false;
                ApsBegin(i);
                try { bool r = MysteryOrig(); done = true; return r; }
                finally { ApsEnd(i, done); }
            }
            public bool MysteryOrig() { return false; }

            public bool ThrowHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                bool done = false;
                ApsBegin(i);
                try { bool r = ThrowOrig(); done = true; return r; }
                finally { ApsEnd(i, done); }
            }
            public bool ThrowOrig() { return false; }

            public bool AtSimHook()
            {
                AlchemyPotion.ThrowAtSim i = (AlchemyPotion.ThrowAtSim)(object)this;
                if (!i.Thrower || i.Autonomous) return AtSimOrig();  // EA takes the elixir out for the player's throw only
                bool done = false;
                ApsBegin(i);
                try { bool r = AtSimOrig(); done = true; return r; }
                finally { ApsEnd(i, done); }
            }
            public bool AtSimOrig() { return false; }

            public bool MixHook()
            {
                Interaction<Sim, AlchemyPotion> i = (Interaction<Sim, AlchemyPotion>)(object)this;
                bool done = false;
                if (!ShortcutOn("potionreset"))
                {
                    ApsBegin(i);
                    try { bool r = MixOrig(); done = true; return r; }
                    finally { ApsEnd(i, done); }
                }
                // EA's body: the new glass is its local, so a reset could not find it
                AlchemyPotion glass = null;
                Sim a = i.Actor;
                ApsBegin(i);
                try
                {
                    i.StandardEntry();
                    i.BeginCommodityUpdates();
                    glass = AlchemyPotion.CreatePotion(i.Target.TheAlchemyRecipe, true, a.SimDescription.SimDescriptionId, true);
                    i.AcquireStateMachine("AlchemyPotion");
                    i.SetActor("x", a);
                    i.SetActor("potionFlask", i.Target);
                    i.SetActor("glassbar", glass);
                    i.SetParameter("Age", a.SimDescription.Age);
                    i.SetParameter("ProductVersion", ProductVersion.BaseGame);
                    i.EnterState("x", "EnterPotion");
                    i.AnimateSim("MixIntoDrinkExit");
                    a.Inventory.TryToAdd(glass);
                    glass.mHideIdleVFX = false;
                    sApsUsing[a] = true;
                    SpellcraftSkill s = a.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill;
                    if (s != null) s.OnMixAlchemyPotionIntoDrink(i.Target.TheAlchemyRecipe);
                    i.EndCommodityUpdates(true);
                    i.StandardExit();
                    i.DestroyObject(i.Target);
                    done = true;
                    return true;
                }
                finally
                {
                    if (!done && glass != null && !glass.HasBeenDestroyed && !glass.InInventory) glass.Destroy();
                    ApsEnd(i, done);
                }
            }
            public bool MixOrig() { return false; }
        }

        // ---- elixirwhy --------------------------------------------------------------------------------------------------

        // EA's test function writes its reason into the argument array and the caller drops it. Asked again, on a refusal only.
        static GreyedOutTooltipCallback ApsWhy(AlchemyPotion p, Sim a)
        {
            AlchemyRecipe recipe = p != null ? p.TheAlchemyRecipe : null;
            if (recipe == null || !recipe.IsValid || recipe.ConsumptionTestFunction == null) return null;
            object[] args = new object[] { a, a, recipe, null };
            if ((bool)recipe.ConsumptionTestFunction.Invoke(null, args)) return null;  // refused for another reason: EA has no text for it
            GreyedOutTooltipCallback why = args[3] as GreyedOutTooltipCallback;
            return why != null && ApsReadable(why()) ? why : null;
        }

        static void ApsExplain(Sim a, AlchemyPotion target, ref GreyedOutTooltipCallback tip)
        {
            if (tip == null) return;  // hidden, not greyed out
            try
            {
                GreyedOutTooltipCallback why = ApsWhy(target, a);
                if (why != null && ApsOn("elixirwhy", kApsWhy)) tip = why;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kApsWhy + 2]++; }
        }

        public class ApsWhyHook
        {
            public bool DrinkHook(Sim a, AlchemyPotion target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (DrinkOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                ApsExplain(a, target, ref greyedOutTooltipCallback);
                return false;
            }
            public bool DrinkOrig(Sim a, AlchemyPotion target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }

            public bool ThrowHook(Sim a, AlchemyPotion target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (ThrowOrig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                ApsExplain(a, target, ref greyedOutTooltipCallback);
                return false;
            }
            public bool ThrowOrig(Sim a, AlchemyPotion target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- spikecredit ------------------------------------------------------------------------------------------------

        public class ApsSpikeHook
        {
            public bool DrinkHook(Sim actor, Sim target, InteractionInstance interaction)
            {
                AlchemyPotion p = (AlchemyPotion)(object)this;
                Sim maker = null;
                OccultTypes before = OccultTypes.None;
                try
                {
                    if (p.mIsMixedDrink && p.IsValid && actor != null && actor == target)
                    {
                        SimDescription d = p.CreatorSim;
                        maker = d != null && d.CreatedSim != target ? d.CreatedSim : null;
                        if (maker != null) before = target.OccultManager.CurrentOccultTypes;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kApsSpike + 2]++; maker = null; }
                bool r = DrinkOrig(actor, target, interaction);
                if (!r || maker == null) return r;
                try
                {
                    // EA's two tests at the end of its own method
                    OccultTypes cure = p.TheAlchemyRecipe.GetOccultsThatCanBeRemoved(), turn = p.TheAlchemyRecipe.GetOccultsThatCanBeAdded();
                    bool cured = cure != OccultTypes.None && (before & cure) != OccultTypes.None && !target.OccultManager.HasOccultType(cure);
                    bool turned = turn != OccultTypes.None && (before & turn) == OccultTypes.None && target.OccultManager.HasOccultType(turn);
                    if ((!cured && !turned) || maker.HasBeenDestroyed || !ApsTry("spikecredit", kApsSpike)) return r;
                    SpellcraftSkill s = maker.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill;
                    if (cured)
                    {
                        if (s != null) s.OnCuredSim();
                        EventTracker.SendEvent(new AlchemyObjectEvent(EventTypeId.kCuredThroughAlchemy, maker, target, p.RecipeKey, 1, true, true, (uint)before));
                    }
                    if (turned)
                    {
                        if (s != null) s.OnTurnedSimIntoSupernatural();
                        EventTracker.SendEvent(new AlchemyObjectEvent(EventTypeId.kTurnedThroughAlchemy, maker, target, p.RecipeKey, 1, true, true, (uint)before));
                    }
                    ApsDone(true, kApsSpike);  // both calls returned; who hears the event cannot be read here
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kApsSpike + 2]++; }
                return r;
            }
            public bool DrinkOrig(Sim actor, Sim target, InteractionInstance interaction) { return false; }
        }

        // ---- alchsharexp ------------------------------------------------------------------------------------------------

        public class ApsShareHook
        {
            // EA's own test for who gets a share
            public static void ShareHook(float sellValuePerSim)
            {
                try
                {
                    sApsPaid = new List<SimDescription>();
                    foreach (Sim s in Household.ActiveHousehold.Sims)
                    {
                        if (s == null || !(s.SkillManager.GetElement(SkillNames.Spellcraft) is SpellcraftSkill)) continue;
                        SkillBasedCareer c = s.OccupationAsSkillBasedCareer;
                        if (c != null && c.Level < 10 && c.GetCareerCorrispondingSkill() == SkillNames.Spellcraft) sApsPaid.Add(s.SimDescription);
                    }
                    sApsPaidShare = sellValuePerSim;
                    sApsPaidTicks = SimClock.CurrentTime().Ticks;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kApsShare + 2]++; sApsPaid = null; }
                ShareOrig(sellValuePerSim);
            }
            public static void ShareOrig(float sellValuePerSim) { }
        }

        public class ApsSoldHook
        {
            // EA pays the share first; NotifySellBase then leads to SoldFor and to this call for the same sale at once (OnDailyAlarm)
            public void XpHook(int simoleons)
            {
                List<SimDescription> paid = sApsPaid;
                if (paid != null && (object)this is SpellcraftSkill)
                    try
                    {
                        sApsPaid = null;
                        if (sApsPaidTicks == SimClock.CurrentTime().Ticks && paid.Contains(((Skill)(object)this).SkillOwner) && ApsOn("alchsharexp", kApsShare)) simoleons = (int)ApsRest(simoleons, sApsPaidShare);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kApsShare + 2]++; }
                XpOrig(simoleons);
            }
            public void XpOrig(int simoleons) { }
        }

        // ---- cloneopposite ----------------------------------------------------------------------------------------------

        public class ApsCloneHook
        {
            public void OppositeHook()
            {
                TraitManager m = (TraitManager)(object)this;
                if (!ShortcutOn("cloneopposite"))
                {
                    int had = m.Count;
                    OppositeOrig();
                    if (m.Count < had) PatchCounters()[kApsClone]++;
                    return;
                }
                try
                {
                    SimDescription d = (SimDescription)sApsDesc.GetValue(m);
                    CASAGSAvailabilityFlags ages = CASUtils.CASAGSAvailabilityFlagsFromCASAgeGenderFlags(d.Age | d.Species);
                    bool mended = false, lost = false;
                    foreach (Trait old in new List<Trait>(m.List))
                    {
                        List<Trait> others = new List<Trait>();
                        foreach (Trait t in m.GetDictionaryConflictingTraits(old.Guid)) if (t.Guid != old.Guid) others.Add(t);  // EA's list can hold the trait itself
                        if (others.Count == 0) continue;
                        m.RemoveElement(old.Guid);
                        bool put = false;
                        while (!put && others.Count > 0)
                        {
                            Trait t = others[RandomUtil.GetInt(others.Count - 1)];
                            others.Remove(t);
                            // the age and occult tests are those of EA's RandomizeTraitsDuringGameplay; AddElement has the other rules
                            put = t.TraitValidForAgeSpecies(ages) && t.TraitValidForSimOccultType(d) && m.AddElement(t.Guid);
                            if (!put) mended = true;
                        }
                        if (!put && !m.AddElement(old.Guid, old.CasGroup == Sims3.UI.CAS.TraitGroup.None)) lost = true;
                    }
                    if (mended || lost) ApsDone(!lost, kApsClone);  // no slot stayed empty
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kApsClone + 2]++; }
            }
            public void OppositeOrig() { }
        }

        // ---- masteralchbook ---------------------------------------------------------------------------------------------

        public class ApsMasterHook
        {
            public bool LearnHook(AlchemyRecipe recipe)
            {
                if (!LearnOrig(recipe)) return false;
                try
                {
                    SpellcraftSkill s = (SpellcraftSkill)(object)this;
                    if (!s.IsMasterAlchemist() || s.SkillOwner.CreatedSim == null || !s.SkillOwner.CreatedSim.IsSelectable) return true;  // EA announces it for the player's Sims only
                    List<bool> shown = sApsShown.GetValue(s) as List<bool>;
                    if ((shown == null || shown.Count < 2 || !shown[1]) && ApsTry("masteralchbook", kApsMaster)) ApsDone(s.TestForNewLifetimeOpp(), kApsMaster);  // true = announced
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kApsMaster + 2]++; }
                return true;
            }
            public bool LearnOrig(AlchemyRecipe recipe) { return false; }
        }

        // ---- alchspawnerfail --------------------------------------------------------------------------------------------

        static ObjectSpawner ApsPlaced(ObjectSpawner s)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.Position != Vector3.OutOfWorld || !ApsTry("alchspawnerfail", kApsSpawner)) return s;
                ApsDestroy("alchspawnerfail", s, kApsSpawner);
                return null;  // both callers test the type, so null is skipped
            }
            catch (ResetException) { throw; }
            catch (Exception e) { ApsThrew("alchspawnerfail", kApsSpawner, e); return s; }
        }

        public class ApsSpawnerHook
        {
            public ObjectSpawner AlchemyHook(string medatorInstance, ProductVersion productVersion, string scriptClass) { return ApsPlaced(AlchemyOrig(medatorInstance, productVersion, scriptClass)); }
            public ObjectSpawner AlchemyOrig(string medatorInstance, ProductVersion productVersion, string scriptClass) { return null; }
            public ObjectSpawner BotHook(string medatorInstance, ProductVersion productVersion, string scriptClass) { return ApsPlaced(BotOrig(medatorInstance, productVersion, scriptClass)); }
            public ObjectSpawner BotOrig(string medatorInstance, ProductVersion productVersion, string scriptClass) { return null; }
        }

        // ---- alchcandlekeep ---------------------------------------------------------------------------------------------

        public class ApsCandleHook
        {
            public void CandleHook() { if (!ReferenceEquals(sApsKeep, this)) CandleOrig(); }
            public void CandleOrig() { }
            public void BubbleHook() { if (!ReferenceEquals(sApsKeep, this)) BubbleOrig(); }
            public void BubbleOrig() { }
        }

        // This order never began, and the same Sim is at the station with an earlier one.
        static bool ApsOwnSecond(InteractionInstance i)
        {
            InteractionInstance c = i.InstanceActor != null && !i.InstanceActor.HasBeenDestroyed ? i.InstanceActor.CurrentInteraction : null;
            return c != null && c != i && i.InteractionStartedAt.Ticks == 0 && c.InteractionStartedAt.Ticks != 0 && !c.StandardExitCalled && c.Target == i.Target && (c.GetType() == sApsResearch || c.GetType() == sApsBrew);
        }

        // Sets sApsKeep when the station is used by somebody else or by this Sim's earlier order, so EA's Cleanup leaves its effects alone.
        static void ApsKeepBegin(InteractionInstance i)
        {
            sApsKeep = null;
            try
            {
                AlchemyStation s = i.Target as AlchemyStation;
                if (s != null && (ApsOthers(s.InUse, s.IsActorUsingMe(i.InstanceActor)) || ApsOwnSecond(i)) && ApsOn("alchcandlekeep", kApsCandle)) sApsKeep = s;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kApsCandle + 2]++; }
        }

        public class ApsCleanupHook
        {
            public void ResearchHook()
            {
                ApsKeepBegin((InteractionInstance)(object)this);
                try { ResearchOrig(); }
                finally { sApsKeep = null; }
            }
            public void ResearchOrig() { }
            public void BrewHook()
            {
                ApsKeepBegin((InteractionInstance)(object)this);
                try { BrewOrig(); }
                finally { sApsKeep = null; }
            }
            public void BrewOrig() { }
        }
    }
}
