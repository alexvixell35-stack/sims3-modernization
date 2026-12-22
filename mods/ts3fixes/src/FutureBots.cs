using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // A Plumbot's day in the family, and the station they are built at (docs/11400). Nine switches, all ON by default. No tuning
    // value changes, orders of the player are never refused or put behind. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   botstationfirst   [101000-101002] a bot charges at a free charging station; it drains an appliance only without one, and late
    //   botchefwho        [101003-101005] the chef bot cooks for hungry Sims who are here and can eat, unless good food is ready
    //   botstationcancel  [101006-101008] a cancelled "Customize Self" is free, and a cancelled order switches the bot station off
    //   botbuildon        [101009-101011] work at the bot station goes on by itself until it is done or something stops it
    //   botownchoice      [101012-101014] garden and kitchen work that a bot chose itself makes way for an order at once
    //   botrepairnext     [101015-101017] "Instruct to Repair" goes on to the next broken object when one cannot be reached
    //   bottuneupown      [101018-101020] tuning up a bot of the own household is no income
    //   scoutrobotform    [101021-101023] a human in robot form can be scouted
    //   nanitemany        [101024-101026] "Make Many..." in the menu of the bot station: the player says how many nanites
    public static partial class Fixes
    {
        const int kFbtStation = 101000, kFbtChef = 101003, kFbtCancel = 101006, kFbtBuild = 101009, kFbtChoice = 101012, kFbtRepair = 101015, kFbtTune = 101018, kFbtScout = 101021, kFbtMany = 101024;
        const BindingFlags kFbtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FbtDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FbtTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FbtDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FbtHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sFbtTend = typeof(Sim).GetNestedType("ServoTendGarden", kFbtAll), sFbtMealDef = typeof(Sim.PrepareFavoriteMeal).GetNestedType("Definition", kFbtAll);
        static readonly FieldInfo sFbtLevels = typeof(BotArenaCareer).GetField("kScoutRobotTributeBotLevelValues", kFbtAll), sFbtMoods = typeof(BotArenaCareer).GetField("kScoutRobotTributeMoodAxisValues", kFbtAll);

        static void ApplyFutureBots()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (ShortcutOn("botstationfirst"))
            {
                Type[] use = { typeof(Sim), typeof(IGameObject), typeof(bool), tip };
                Patch(typeof(RepairableComponent.SyphonPower.Definition), "Test", use, typeof(FbtDrainTest), "TestHook", "TestOrig");
                Patch(typeof(SyphonableComponent.SyphonPowerComp.Definition), "Test", use, typeof(FbtDrainTest2), "TestHook", "TestOrig");
                Patch(typeof(BotChargingStation.Recharge.Definition), "Test", new Type[] { typeof(Sim), typeof(BotChargingStation), typeof(bool), tip }, typeof(FbtChargeTest), "TestHook", "TestOrig");
                Patch(typeof(RepairableComponent.SyphonPower), "Run", Type.EmptyTypes, typeof(FbtDrainRun), "RunHook", "RunOrig");
                Patch(typeof(RepairableComponent), "CanBreak", Type.EmptyTypes, typeof(FbtBreakHook), "CanHook", "CanOrig");
            }
            if (ShortcutOn("botchefwho") && FbtHave("botchefwho", sFbtMealDef, "Sim.PrepareFavoriteMeal.Definition"))
            {
                Patch(sFbtMealDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), tip }, typeof(FbtMealTest), "TestHook", "TestOrig");  // for botchefwho
                Patch(typeof(Sim.PrepareFavoriteMeal), "Run", Type.EmptyTypes, typeof(FbtMealRun), "RunHook", "RunOrig");
            }
            if (ShortcutOn("botstationcancel"))
            {
                Patch(typeof(BotMakingStation.CustomizeSelf), "Run", Type.EmptyTypes, typeof(FbtSelfRun), "RunHook", "RunOrig");
                Patch(typeof(CASChangeReporter), "SendChangedEvents", new Type[] { typeof(Sim) }, typeof(FbtCasHook), "SendHook", "SendOrig");
                Patch(typeof(CASChangeReporter), "ClearChanges", Type.EmptyTypes, typeof(FbtCasHook), "ClearHook", "ClearOrig");
                Patch(typeof(BotMakingStation.CustomizeServobotA), "Run", Type.EmptyTypes, typeof(FbtOtherRun), "RunHook", "RunOrig");
            }
            if (ShortcutOn("botstationcancel") || ShortcutOn("botbuildon") || ShortcutOn("nanitemany"))
            {
                Patch(typeof(BotMakingStation.CreateNanites), "Run", Type.EmptyTypes, typeof(FbtNaniteRun), "RunHook", "RunOrig");  // for botstationcancel
                Patch(typeof(BotMakingStation.CreateTraitChip), "Run", Type.EmptyTypes, typeof(FbtChipRun), "RunHook", "RunOrig");  // for botstationcancel
            }
            if (ShortcutOn("botbuildon"))
            {
                Patch(typeof(BotMakingStation.DesignSchematics), "Run", Type.EmptyTypes, typeof(FbtDesignRun), "RunHook", "RunOrig");
                Patch(typeof(BotMakingStation.CreateTraitChip), "ShowTraitChipCreationDialog", new Type[] { typeof(BotBuildingSkill) }, typeof(FbtDialogHook), "AskHook", "AskOrig");
            }
            if (ShortcutOn("nanitemany"))
            {
                Patch(typeof(BotMakingStation.CreateNanites.Definition), "AddInteractions", new Type[] { typeof(InteractionObjectPair), typeof(Sim), typeof(BotMakingStation), typeof(List<InteractionObjectPair>) }, typeof(FbtManyMenu), "AddHook", "AddOrig");
                Patch(typeof(BotMakingStation.CreateNanites.Definition), "GetPath", new Type[] { typeof(bool) }, typeof(FbtManyMenu), "PathHook", "PathOrig");
            }
            if (ShortcutOn("botownchoice") && FbtHave("botownchoice", sFbtTend, "Sim.ServoTendGarden"))
                Patch(typeof(InteractionQueue), "AddAfterCheckingForDuplicates", new Type[] { typeof(InteractionInstance) }, typeof(FbtQueueHook), "AddHook", "AddOrig");  // for botownchoice
            if (ShortcutOn("botrepairnext"))
            {
                Patch(typeof(RepairableComponent.ServoBotRepair), "Run", Type.EmptyTypes, typeof(FbtRepairRun), "RunHook", "RunOrig");
                Patch(typeof(Lot), "FindBrokenObject", Type.EmptyTypes, typeof(FbtBrokenHook), "FindHook", "FindOrig");
            }
            if (ShortcutOn("bottuneupown"))
            {
                Type[] cb = { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
                Patch(typeof(SocialCallback), "OnTuneUpFriendlyCompleted", cb, typeof(FbtTuneHook), "TuneHook", "TuneOrig");
                Patch(typeof(SocialCallback), "OnProTuneUpFriendlyCompleted", cb, typeof(FbtProHook), "TuneHook", "TuneOrig");
                Patch(typeof(BotBuildingSkill), "NotifyTuneUpComplete", new Type[] { typeof(uint) }, typeof(FbtEarnHook), "EarnHook", "EarnOrig");
            }
            if (ShortcutOn("scoutrobotform") && FbtHave("scoutrobotform", sFbtLevels, "BotArenaCareer.kScoutRobotTributeBotLevelValues") && FbtHave("scoutrobotform", sFbtMoods, "BotArenaCareer.kScoutRobotTributeMoodAxisValues"))
                Patch(typeof(BotArenaCareer), "CalculateScoutRobotTributeAward", new Type[] { typeof(Sim) }, typeof(FbtScoutHook), "AwardHook", "AwardOrig");  // for scoutrobotform
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // May a bot drain an appliance of its own accord? limit: EA's border at which a low battery ends other work.
        internal static bool FbtDrains(bool freeStation, float battery, float limit) { return !freeStation && battery <= limit; }

        // Can this Sim eat a cooked meal here and now?
        internal static bool FbtEats(bool here, bool human, bool childOrAbove, bool asleep, bool eatsFood) { return here && human && childOrAbove && !asleep && eatsFood; }

        // Does the work go on? left: something is left to do.
        internal static bool FbtGoesOn(bool order, bool brokenOff, bool left, bool need, bool othersWait) { return order && !brokenOff && left && !need && !othersWait; }

        // Nanites still to make after a try. A failed one is made again when botbuildon is on, else it counts as one of them.
        internal static int FbtPieces(int asked, bool made, bool again) { return made || !again ? (made || asked > 1 ? asked - 1 : 0) : asked; }

        // Did something other than its own end stop the action?
        internal static bool FbtBroken(ExitReason r) { return (r & ExitReason.Default & ~ExitReason.Finished) != ExitReason.None; }

        // ---- botstationfirst ---------------------------------------------------------------------------------------------

        static ulong sFbtAskSim;
        static long sFbtAskTick = -1;
        static bool sFbtAskFree;

        // Is there a station on this lot that the bot can use now? One look per bot and moment: autonomy asks for every appliance.
        static bool FbtStation(Sim a)
        {
            ulong id = a.SimDescription.SimDescriptionId;
            long now = SimClock.CurrentTicks;
            if (id == sFbtAskSim && now == sFbtAskTick) return sFbtAskFree;
            bool free = false;
            Lot lot = a.LotCurrent;
            if (lot != null && !lot.IsWorldLot)
                foreach (BotChargingStation b in lot.GetObjects<BotChargingStation>())
                {
                    if (b == null || !b.InWorld || b.InUse && !b.IsActorUsingMe(a) || b.IsBlocked) continue;  // IsBlocked: EA's own mark after a walk that failed
                    List<Sim> owners = b.BedOwners();
                    if (owners.Count > 0 && !owners.Contains(a)) continue;
                    free = true;
                    break;
                }
            sFbtAskSim = id; sFbtAskTick = now; sFbtAskFree = free;
            return free;
        }

        // EA allows this drain. Keep it so?
        static bool FbtMayDrain(Sim a, bool isAutonomous)
        {
            try
            {
                if (!isAutonomous || FbtDrains(FbtStation(a), a.Motives.GetValue(CommodityKind.BatteryPower), Motives.kStressExitBatteryPower)) return true;
                if (!FbtTry("botstationfirst", kFbtStation)) return true;
                PatchCounters()[kFbtStation + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFbtStation + 2]++; }
            return true;
        }

        public class FbtDrainTest
        {
            protected bool TestHook(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous, ref tip) && FbtMayDrain(a, isAutonomous); }
            protected bool TestOrig(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FbtDrainTest2
        {
            protected bool TestHook(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return TestOrig(a, target, isAutonomous, ref tip) && FbtMayDrain(a, isAutonomous); }
            protected bool TestOrig(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FbtChargeTest
        {
            // EA's test does not see that somebody stands in the station, so a second bot chose it again and again.
            protected bool TestHook(Sim a, BotChargingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(a, target, isAutonomous, ref tip)) return false;
                try
                {
                    if (!isAutonomous || !target.InUse || target.IsActorUsingMe(a) || !FbtTry("botstationfirst", kFbtStation)) return true;
                    PatchCounters()[kFbtStation + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtStation + 2]++; }
                return true;
            }
            protected bool TestOrig(Sim a, BotChargingStation target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // The drains that run: the appliance and the power the bot had before.
        sealed class FbtDrain { public RepairableComponent What; public Sim Who; public float Had; }
        static readonly List<FbtDrain> sFbtDrain = new List<FbtDrain>();

        public class FbtDrainRun
        {
            public bool RunHook()
            {
                InteractionInstance i = (InteractionInstance)(object)this;
                FbtDrain d = null;
                try
                {
                    d = new FbtDrain();
                    d.Who = i.InstanceActor; d.What = i.Target.Repairable; d.Had = d.Who.Motives.GetValue(CommodityKind.BatteryPower);
                    if (sFbtDrain.Count > 32) sFbtDrain.Clear();  // Sims that were destroyed on the way
                    sFbtDrain.Add(d);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtStation + 2]++; }
                try { return RunOrig(); }
                finally { sFbtDrain.Remove(d); }
            }
            public bool RunOrig() { return false; }
        }

        public class FbtBreakHook
        {
            // A drain that was broken off before it gave any power does not break the appliance.
            public bool CanHook()
            {
                bool r = CanOrig();
                if (!r || sFbtDrain.Count == 0) return r;
                try
                {
                    foreach (FbtDrain d in sFbtDrain)
                    {
                        if (d.What != (RepairableComponent)(object)this || Simulator.CurrentTask != d.Who.ObjectId || d.Who.Motives.GetValue(CommodityKind.BatteryPower) > d.Had) continue;
                        if (!FbtTry("botstationfirst", kFbtStation)) return r;
                        PatchCounters()[kFbtStation + 1]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtStation + 2]++; }
                return r;
            }
            public bool CanOrig() { return false; }
        }

        // ---- botchefwho --------------------------------------------------------------------------------------------------

        static bool FbtCanEat(Sim cook, Sim s)
        {
            SimDescription d = s.SimDescription;
            return FbtEats(s.LotCurrent == cook.LotCurrent && s.InWorld, s.IsHuman, d.ChildOrAbove, s.IsSleeping, !d.IsVampire && !d.IsZombie && !d.IsEP11Bot && s.Motives.HasMotive(CommodityKind.Hunger));
        }

        // The hungry Sims of the household who can eat now.
        static List<Sim> FbtHungry(Sim cook)
        {
            List<Sim> l = new List<Sim>();
            foreach (Sim s in cook.SimDescription.Household.Sims) if (s != cook && s.Motives != null && s.Motives.IsHungry() && FbtCanEat(cook, s)) l.Add(s);
            return l;
        }

        // Good servings of group meals on this lot and in the fridge.
        static int FbtServings(Sim cook)
        {
            int n = 0;
            foreach (ServingContainerGroup g in cook.LotCurrent.GetObjects<ServingContainerGroup>()) if (g != null && g.InWorld && !g.InUse && !g.IsSpoiled && g.HasFoodLeft()) n += g.NumServingsLeft;
            SharedFridgeInventory f = cook.Household != null ? cook.Household.SharedFridgeInventory : null;
            if (f != null && f.Inventory != null) foreach (ServingContainerGroup g in f.Inventory.FindAll<ServingContainerGroup>(false)) if (!g.IsSpoiled && g.HasFoodLeft()) n += g.NumServingsLeft;
            return n;
        }

        public class FbtMealTest
        {
            protected bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (!TestOrig(a, target, isAutonomous, ref tip)) return false;
                try
                {
                    int eat = FbtHungry(a).Count;
                    if (eat > 0 && FbtServings(a) < eat || !FbtTry("botchefwho", kFbtChef)) return true;
                    PatchCounters()[kFbtChef + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtChef + 2]++; }
                return true;
            }
            protected bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FbtMealRun
        {
            // EA cooks the favourite dish of the last hungry one in the list. When he cannot eat now, that of the last one who can.
            public bool RunHook()
            {
                try
                {
                    Sim cook = ((InteractionInstance)(object)this).InstanceActor, ea = null;
                    foreach (Sim s in cook.SimDescription.Household.Sims) if (s != cook && s.Motives.IsHungry()) ea = s;
                    List<Sim> l = ea != null && !FbtCanEat(cook, ea) ? FbtHungry(cook) : null;
                    if (l != null && l.Count > 0 && FbtTry("botchefwho", kFbtChef))
                    {
                        if (cook.IsEP11Bot && cook.Motives.HasMotive(CommodityKind.ServoBotChef)) cook.Motives.SetMax(CommodityKind.ServoBotChef);
                        Recipe r = Sims3.Gameplay.UI.Responder.Instance.CASModel.GetRecipe(l[l.Count - 1].SimDescription.FavoriteFood) as Recipe;
                        PatchCounters()[kFbtChef + 1]++;
                        return r != null && FbtCook(cook, r.Key) || FbtCook(cook, null);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtChef + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // EA's call in PrepareFavoriteMeal.
        static bool FbtCook(Sim cook, string key)
        {
            IFoodPrepObject at = GlobalFunctions.GetClosestObject(new List<IFoodPrepObject>(cook.LotCurrent.GetObjects<IFoodPrepObject>()), cook);
            InteractionInstance i = at != null ? at.CreatePrepareFoodInteraction(cook, key, true, Recipe.MealQuantity.Group, Recipe.MealDestination.SurfaceOnly) : null;
            if (i == null) return false;
            i.SetPriority(new InteractionPriority(InteractionPriorityLevel.UserDirected));  // botownchoice gives it the rank of the bot's own choice
            return cook.InteractionQueue.AddAfterCheckingForDuplicates(i);
        }

        // ---- botstationcancel --------------------------------------------------------------------------------------------

        static Sim sFbtSelf;      // the bot that customizes itself; the game stands still meanwhile, so there is only one
        static int sFbtSelfFree;  // 1 = its changes were cancelled or there were none

        public static void FbtSelfIn(Sim s) { sFbtSelf = s; sFbtSelfFree = 0; }

        public static void FbtSelfOut()
        {
            if (sFbtSelf != null && sFbtSelfFree == 2) CASChangeReporter.Instance.CasCancelled = false;  // as EA leaves it
            sFbtSelf = null; sFbtSelfFree = 0;
        }

        public class FbtSelfRun
        {
            public bool RunHook()
            {
                FbtSelfIn(((InteractionInstance)(object)this).InstanceActor);
                try { return RunOrig(); }
                finally { FbtSelfOut(); }
            }
            public bool RunOrig() { return false; }
        }

        // EA sends the events, clears the changes and with them the mark "cancelled", and then asks for that mark before it takes the
        // money. The mark is read before, with the rule of "Customize Plumbot", and put back after the clearing.
        public class FbtCasHook
        {
            public void SendHook(Sim sim)
            {
                if (sim != null && sim == sFbtSelf)
                {
                    CASChangeReporter c = (CASChangeReporter)(object)this;
                    if (c.CasCancelled || !c.GetPropertyChanged(CASChangeReporter.ChangeFlags.Any)) sFbtSelfFree = 1;
                }
                SendOrig(sim);
            }
            public void SendOrig(Sim sim) { }

            public void ClearHook()
            {
                ClearOrig();
                if (sFbtSelfFree != 1) return;
                sFbtSelfFree = 0;
                if (!FbtTry("botstationcancel", kFbtCancel)) return;
                CASChangeReporter c = (CASChangeReporter)(object)this;
                c.CasCancelled = true;
                sFbtSelfFree = 2;
                FbtDone(c.CasCancelled, kFbtCancel);
            }
            public void ClearOrig() { }
        }

        // An order that ended early has left the light of the station on.
        static void FbtDark(InteractionInstance i, bool done, bool any)
        {
            try
            {
                BotMakingStation b = i.Target as BotMakingStation;
                if (done || b == null || !i.StandardEntryCalled || !any && !i.InstanceActor.HasExitReason(ExitReason.CancelExternal) || !FbtTry("botstationcancel", kFbtCancel)) return;
                b.SetGeometryState("off");
                PatchCounters()[kFbtCancel + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFbtCancel + 2]++; }
        }

        public class FbtOtherRun
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                FbtDark((InteractionInstance)(object)this, r, true);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- botbuildon --------------------------------------------------------------------------------------------------

        const int kFbtDesign = 0, kFbtNanite = 1, kFbtChip = 2;
        static readonly Dictionary<ulong, TraitChipName> sFbtPicked = new Dictionary<ulong, TraitChipName>();  // order -> the chip chosen for it
        static readonly Dictionary<ulong, TraitChipName> sFbtAgain = new Dictionary<ulong, TraitChipName>();   // next try -> the same chip, no second question

        // Is something left to do? A design: something to learn at this level. A nanite or a chip: the try failed.
        static bool FbtLeft(InteractionInstance i, Sim s, bool done, int kind, int pieces, out TraitChipName chip)
        {
            chip = TraitChipName.Undefined;
            if (kind == kFbtNanite) return pieces > 0;
            if (kind == kFbtDesign)
            {
                BotBuildingSkill k = s.SkillManager.GetElement(SkillNames.BotBuilding) as BotBuildingSkill;
                return k != null && (((BotMakingStation.DesignSchematics)i).IsDesignNantite() ? k.CanLearnCommonNaniteRecipe() || k.CanLearnUncommonNaniteRecipe() : k.CanLearnTraitChipRecipe());
            }
            if (done || !sFbtPicked.TryGetValue(i.Id, out chip) || chip == TraitChipName.Undefined) return false;
            TraitChipStaticData d = TraitChipManager.GetStaticElement(chip);
            return d != null && !d.GetComponentAvailablity(s).Contains(false);
        }

        // The next try of an order, or null. EA's own test asks for the money, the skill and the station.
        static InteractionInstance FbtNext(InteractionInstance i, bool done, int kind)
        {
            InteractionInstance n = null;
            try
            {
                Sim s = i.InstanceActor;
                TraitChipName chip;
                int asked, pieces = 0;
                bool many = sFbtPieces.TryGetValue(i.Id, out asked);
                sFbtPieces.Remove(i.Id);
                if (kind == kFbtNanite) pieces = FbtPieces(many ? asked : 1, done, ShortcutOn("botbuildon"));
                bool left = FbtLeft(i, s, done, kind, pieces, out chip);
                sFbtPicked.Remove(i.Id);
                if (!i.StandardEntryCalled || !FbtGoesOn(!i.Autonomous, i.Cancelled || FbtBroken(s.ExitReason), left, UrgentNeed(s), s.InteractionQueue.Count > 1)) return null;
                n = i.InteractionDefinition.CreateInstance(i.Target, s, i.GetPriority(), false, true);
                if (n == null || !n.Test() || !FbtTry(many ? "nanitemany" : "botbuildon", many ? kFbtMany : kFbtBuild)) return null;
                if (kind == kFbtChip) sFbtAgain[n.Id] = chip;
                if (many) sFbtPieces[n.Id] = pieces;
                FbtDone(s.InteractionQueue.AddNext(n), many ? kFbtMany : kFbtBuild);
                return n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFbtBuild + 2]++; }
            return null;
        }

        public class FbtDesignRun
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                FbtNext((InteractionInstance)(object)this, r, kFbtDesign);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class FbtNaniteRun
        {
            public bool RunHook()
            {
                if (!FbtAskMany((InteractionInstance)(object)this)) return false;
                bool r = RunOrig();
                FbtDark((InteractionInstance)(object)this, r, false);
                FbtNext((InteractionInstance)(object)this, r, kFbtNanite);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class FbtChipRun
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                FbtDark((InteractionInstance)(object)this, r, false);
                FbtNext((InteractionInstance)(object)this, r, kFbtChip);
                return r;
            }
            public bool RunOrig() { return false; }
        }

        public class FbtDialogHook
        {
            private TraitChipName AskHook(BotBuildingSkill skill)
            {
                ulong id = ((InteractionInstance)(object)this).Id;
                TraitChipName c;
                if (sFbtAgain.TryGetValue(id, out c)) sFbtAgain.Remove(id);
                else c = AskOrig(skill);
                if (sFbtPicked.Count > 64) sFbtPicked.Clear();
                sFbtPicked[id] = c;
                return c;
            }
            private TraitChipName AskOrig(BotBuildingSkill skill) { return TraitChipName.Undefined; }
        }

        // ---- nanitemany --------------------------------------------------------------------------------------------------
        // The second menu entry is EA's own definition with the same values. It is only remembered here that it stands for many, so
        // a save holds nothing of this mod; after a load such an order makes one nanite.

        const string kFbtManyText = "Gameplay/Objects/HobbiesSkills/Inventing/InventionWorkBench:MakeMany";  // EA's text of the inventor's bench
        static readonly List<object> sFbtManyDefs = new List<object>();
        static readonly Dictionary<ulong, int> sFbtPieces = new Dictionary<ulong, int>();  // order -> nanites still to make, with this one

        static bool FbtIsMany(object def)
        {
            for (int i = sFbtManyDefs.Count - 1; i >= 0; i--) if (sFbtManyDefs[i] == def) return true;
            return false;
        }

        public class FbtManyMenu
        {
            protected void AddHook(InteractionObjectPair iop, Sim actor, BotMakingStation target, List<InteractionObjectPair> results)
            {
                int had = results.Count;
                AddOrig(iop, actor, target, results);
                try
                {
                    int n = results.Count;
                    if (n == had || !Localization.HasLocalizationString(kFbtManyText + "InteractionPath") || !FbtTry("nanitemany", kFbtMany)) return;
                    if (sFbtManyDefs.Count > 300) sFbtManyDefs.RemoveRange(0, 150);  // entries of old menus
                    for (int i = had; i < n; i++)
                    {
                        BotMakingStation.CreateNanites.Definition d = results[i].InteractionDefinition as BotMakingStation.CreateNanites.Definition;
                        if (d == null) continue;
                        BotMakingStation.CreateNanites.Definition m = new BotMakingStation.CreateNanites.Definition(d.mNaniteName, d.mNaniteCost, d.mNaniteType, d.mNaniteValue);
                        sFbtManyDefs.Add(m);
                        results.Add(new InteractionObjectPair(m, target));
                    }
                    FbtDone(results.Count > n, kFbtMany);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtMany + 2]++; }
            }
            protected void AddOrig(InteractionObjectPair iop, Sim actor, BotMakingStation target, List<InteractionObjectPair> results) { }

            public string[] PathHook(bool isFemale)
            {
                string[] p = PathOrig(isFemale);
                return p != null && p.Length == 1 && FbtIsMany(this) ? new string[] { p[0], Localization.LocalizeString(isFemale, kFbtManyText + "InteractionPath") } : p;
            }
            public string[] PathOrig(bool isFemale) { return null; }
        }

        // Asks for the number when an order for many begins. False: the player cancelled.
        static bool FbtAskMany(InteractionInstance i)
        {
            try
            {
                if (i.Autonomous || sFbtPieces.ContainsKey(i.Id) || !FbtIsMany(i.InteractionDefinition) || !ShortcutOn("nanitemany")) return true;
                BotMakingStation.CreateNanites.Definition d = (BotMakingStation.CreateNanites.Definition)i.InteractionDefinition;
                string t = StringInputDialog.Show(Localization.LocalizeString(kFbtManyText + "InteractionQueue", d.mNaniteName), i.GetInteractionName(), "", true, 3);
                int n;
                if (string.IsNullOrEmpty(t) || !int.TryParse(t, out n) || n < 1) return false;
                if (sFbtPieces.Count > 64) sFbtPieces.Clear();
                sFbtPieces[i.Id] = n;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFbtMany + 2]++; }
            return true;
        }

        // ---- botownchoice ------------------------------------------------------------------------------------------------

        // The two actions that only a bot's own choice starts. Each hands the real work on with the rank of an order.
        static bool FbtOwn(InteractionInstance i) { return i is Sim.PrepareFavoriteMeal || i != null && i.GetType() == sFbtTend; }

        public class FbtQueueHook
        {
            public bool AddHook(InteractionInstance entry)
            {
                try
                {
                    Sim s = entry != null ? entry.InstanceActor : null;
                    InteractionInstance now = s != null && s.IsEP11Bot ? s.CurrentInteraction : null;
                    if (now != null && now != entry && FbtOwn(now) && Simulator.CurrentTask == s.ObjectId && entry.GetPriority().Level > now.GetPriority().Level && FbtTry("botownchoice", kFbtChoice))
                    {
                        entry.SetPriority(now.GetPriority());
                        FbtDone(entry.GetPriority().Level == now.GetPriority().Level, kFbtChoice);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtChoice + 2]++; }
                return AddOrig(entry);
            }
            public bool AddOrig(InteractionInstance entry) { return false; }
        }

        // ---- botrepairnext -----------------------------------------------------------------------------------------------

        static readonly Dictionary<ulong, List<ObjectGuid>> sFbtTried = new Dictionary<ulong, List<ObjectGuid>>();  // one step of a repair order -> what the order could not reach

        // EA's Lot.FindBrokenObject without the objects in the list, and without SimBots, which this action cannot repair.
        static GameObject FbtBrokenBut(Lot lot, List<ObjectGuid> not)
        {
            Lot home = Household.ActiveHousehold != null ? Household.ActiveHousehold.LotHome : null;
            foreach (GameObject o in lot.GetObjects<GameObject>())
                if (o != null && !(o is Sim) && o.IsRepairable && o.Repairable != null && o.Repairable.Broken && !not.Contains(o.ObjectId) && (home != lot || !o.IsInPublicResidentialRoom && !o.IsInHiddenResidentialRoom)) return o;
            return null;
        }

        static RepairableComponent.ServoBotRepair FbtRepairStep(InteractionInstance i)
        {
            RepairableComponent.ServoBotRepair r = i as RepairableComponent.ServoBotRepair;
            return r != null && r.mFromSocial ? r : null;
        }

        public class FbtBrokenHook
        {
            public GameObject FindHook()
            {
                GameObject o = FindOrig();
                if (o == null || sFbtTried.Count == 0) return o;
                try
                {
                    Sim s = GameObject.GetObject<Sim>(Simulator.CurrentTask);
                    RepairableComponent.ServoBotRepair i = s != null ? FbtRepairStep(s.CurrentInteraction) : null;
                    List<ObjectGuid> l;
                    if (i != null && sFbtTried.TryGetValue(i.Id, out l) && l.Contains(o.ObjectId)) return FbtBrokenBut((Lot)(object)this, l);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtRepair + 2]++; }
                return o;
            }
            public GameObject FindOrig() { return null; }
        }

        public class FbtRepairRun
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    RepairableComponent.ServoBotRepair i = FbtRepairStep((InteractionInstance)(object)this);
                    if (i == null) return r;
                    Sim s = i.InstanceActor;
                    List<ObjectGuid> l;
                    bool had = sFbtTried.TryGetValue(i.Id, out l);
                    sFbtTried.Remove(i.Id);
                    if (r)
                    {
                        // EA has queued the next step; what this order could not reach goes with it
                        if (had) foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q != i && FbtRepairStep(q) != null) { sFbtTried[q.Id] = l; break; }
                        return r;
                    }
                    if (i.StandardEntryCalled || i.Cancelled || s.LotHome == null || i.Target == null || FbtBroken(s.ExitReason & ~(ExitReason.RouteFailed | ExitReason.ObjectInUse))) return r;
                    if (l == null) l = new List<ObjectGuid>();
                    l.Add(i.Target.ObjectId);
                    GameObject o = FbtBrokenBut(s.LotHome, l);
                    if (o == null || !FbtTry("botrepairnext", kFbtRepair)) return r;
                    RepairableComponent.ServoBotRepair n = (RepairableComponent.ServoBotRepair)RepairableComponent.ServoBotRepair.Singleton.CreateInstance(o, s, i.GetPriority(), false, true);
                    n.mFromSocial = true;
                    if (sFbtTried.Count > 32) sFbtTried.Clear();
                    sFbtTried[n.Id] = l;
                    FbtDone(s.InteractionQueue.AddAfterCheckingForDuplicates(n), kFbtRepair);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtRepair + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- bottuneupown ------------------------------------------------------------------------------------------------

        static ObjectGuid sFbtOwnTune = ObjectGuid.InvalidObjectGuid;  // the task that is inside EA's callback for a bot of the own household

        static void FbtTuneIn(Sim actor, Sim target) { sFbtOwnTune = actor != null && target != null && actor.Household == target.Household ? Simulator.CurrentTask : ObjectGuid.InvalidObjectGuid; }

        public class FbtTuneHook
        {
            public static void TuneHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                FbtTuneIn(actor, target);
                try { TuneOrig(actor, target, interaction, topic, i); }
                finally { sFbtOwnTune = ObjectGuid.InvalidObjectGuid; }
            }
            public static void TuneOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class FbtProHook
        {
            public static void TuneHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                FbtTuneIn(actor, target);
                try { TuneOrig(actor, target, interaction, topic, i); }
                finally { sFbtOwnTune = ObjectGuid.InvalidObjectGuid; }
            }
            public static void TuneOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class FbtEarnHook
        {
            public void EarnHook(uint simoleonsEarned)
            {
                if (sFbtOwnTune == Simulator.CurrentTask && sFbtOwnTune != ObjectGuid.InvalidObjectGuid && simoleonsEarned > 0u && FbtTry("bottuneupown", kFbtTune))
                {
                    simoleonsEarned = 0u;  // EA pays the tip only for a bot of another household
                    PatchCounters()[kFbtTune + 1]++;
                }
                EarnOrig(simoleonsEarned);
            }
            public void EarnOrig(uint simoleonsEarned) { }
        }

        // ---- scoutrobotform ----------------------------------------------------------------------------------------------

        public class FbtScoutHook
        {
            // EA's sum for somebody without trait chips: the value of level 0 and that of the mood.
            public int AwardHook(Sim servoBot)
            {
                try
                {
                    if (servoBot != null && servoBot.SimDescription.TraitChipManager == null && FbtTry("scoutrobotform", kFbtScout))
                    {
                        int mood = (int)servoBot.MoodManager.GetMoodAxis;
                        int[] m = (int[])sFbtMoods.GetValue(null);
                        PatchCounters()[kFbtScout + 1]++;
                        return ((int[])sFbtLevels.GetValue(null))[0] + (mood >= 0 && mood < m.Length ? m[mood] : 0);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFbtScout + 2]++; }
                return AwardOrig(servoBot);
            }
            public int AwardOrig(Sim servoBot) { return 0; }
        }
    }
}
