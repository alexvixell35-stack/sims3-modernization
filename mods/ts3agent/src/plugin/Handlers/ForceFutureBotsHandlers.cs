using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace.CAS;
using Sims3.UI.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/11400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Every step but botstationcancel, botbuildon and scoutrobotform makes a Plumbot; undo removes it.
    public static partial class Handlers
    {
        static void RegisterForceFutureBots()
        {
            Dispatcher.Register("botstationfirst_force", delegate (Args a) { return FbfqRun(a, 0); });
            Dispatcher.Register("botchefwho_force", delegate (Args a) { return FbfqRun(a, 1); });
            Dispatcher.Register("botstationcancel_force", delegate (Args a) { return FbfqRun(a, 2); });
            Dispatcher.Register("botbuildon_force", delegate (Args a) { return FbfqRun(a, 3); });
            Dispatcher.Register("botownchoice_force", delegate (Args a) { return FbfqRun(a, 4); });
            Dispatcher.Register("botrepairnext_force", delegate (Args a) { return FbfqRun(a, 5); });
            Dispatcher.Register("bottuneupown_force", delegate (Args a) { return FbfqRun(a, 6); });
            Dispatcher.Register("scoutrobotform_force", delegate (Args a) { return FbfqRun(a, 7); });
            Dispatcher.Register("nanitemany_force", delegate (Args a) { return FbfqRun(a, 8); });
        }

        static readonly string[] kFbfqSwitch = { "botstationfirst", "botchefwho", "botstationcancel", "botbuildon", "botownchoice", "botrepairnext", "bottuneupown", "scoutrobotform", "nanitemany" };
        static readonly int[] kFbfqWould = { 101000, 101003, 101006, 101009, 101012, 101015, 101018, 101021, 101024 };
        const BindingFlags kFbfqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbfqBase;
        static bool sFbfqSet;
        static string sFbfqOther;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbfqPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate bool FbfqDrainFn(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate bool FbfqMealFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FbfqMenuFn(InteractionObjectPair iop, Sim actor, BotMakingStation target, List<InteractionObjectPair> results);
        static Delegate FbfqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbfqAll | BindingFlags.DeclaredOnly)); }  // bind-ok: EA's concrete methods
        static Sim sFbfqSim, sFbfqBot;
        static SimDescription sFbfqDesc;
        static GameObject sFbfqA, sFbfqB;
        static float sFbfqHunger;
        static bool sFbfqBug, sFbfqHeld;
        static string sFbfqWhat;
        static int sFbfqOdds = -1;

        static MethodInfo FbfqMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFbfqAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        // The object the repro bought for the home lot.
        static T FbfqHomeOnly<T>() where T : GameObject
        {
            Lot home = Sim.ActiveActor != null ? Sim.ActiveActor.LotHome : null;
            if (home != null) foreach (T o in home.GetObjects<T>()) if (o != null && o.InWorld && !o.InUse) return o;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro buys one first)");
        }

        // A free place on the lot; the entry point lies on the street.
        static Vector3 FbfqInside(Lot lot)
        {
            Vector3 v = lot.GetRandomPosition(false, true, TerrainType.LotTerrain, 0);
            return v == Vector3.Invalid ? lot.EntryPoint() : v;
        }

        // A Plumbot in this household, next to this place, that does nothing by itself.
        static Sim FbfqBot(Dictionary<string, object> r, Household h, Vector3 at)
        {
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot) throw new McpException("EA made no Plumbot (Into the Future not installed?)");
            sFbfqDesc = d;
            h.Add(d);
            Sim b = Genetics.InstantiateRobotAndGrantPhone(d, at);
            if (b == null) throw new McpException("the bot was not placed");
            Vector3 pos = at, fwd = b.ForwardVector;
            GlobalFunctions.FindGoodLocationNearby(b, ref pos, ref fwd);
            b.SetPosition(pos);
            b.SetForward(fwd);
            b.TraitManager.AddHiddenElement(Sims3.Gameplay.ActorSystems.TraitNames.ChefChip);      // cooking and repairing ask for these
            b.TraitManager.AddHiddenElement(Sims3.Gameplay.ActorSystems.TraitNames.HandiBotChip);
            b.Autonomy.IncrementAutonomyDisabled();
            r["bot"] = d.FirstName;
            return b;
        }

        // EA's own word for a refused action
        // EA calls a Sim hungry only inside the range of a hunger moodlet, and the ranges do not touch.
        // EA counts a Sim as hungry only inside the ranges of the hunger moodlets; Motives.SetValue does nothing while the need is held
        static void FbfqStarve(Sim s)
        {
            Motive m = s.Motives.GetMotive(CommodityKind.Hunger);
            if (m == null) throw new McpException(s.FullName + " has no hunger");
            string seen = "";
            foreach (MotiveTuning.MotiveBuffTrigger t in m.Tuning.BuffTriggers)
            {
                if (t.mAddBuff != BuffNames.Hungry && t.mAddBuff != BuffNames.VeryHungry && t.mAddBuff != BuffNames.Starving) continue;
                m.Value = (t.mTriggerValueStart + t.mTriggerValueEnd) / 2f;
                if (s.Motives.IsHungry()) return;
                seen += " " + t.mAddBuff + " " + t.mTriggerValueStart + ".." + t.mTriggerValueEnd + " value " + m.Value;
            }
            throw new McpException(s.FullName + " does not get hungry:" + seen);
        }

        static string FbfqWhy(InteractionInstance i)
        {
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            return i.InteractionDefinition.Test(ref p, ref tip).ToString();
        }

        static object FbfqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbfqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbfqUndo(); sFbfqSet = true; FbfqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbfqSet; FbfqUndo(); return r; }
            if (!sFbfqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 101026) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbfqBase = (int[])c.Clone(); FbfqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbfqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbfqWould[part];
            int would = c[ws] - sFbfqBase[ws], fixd = c[ws + 1] - sFbfqBase[ws + 1], err = c[ws + 2] - sFbfqBase[ws + 2];
            bool bug;
            string detail = FbfqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbfqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbfqSwitch[part];
            switch (sw)
            {
                case "botstationfirst":
                {
                    sFbfqBot = FbfqBot(r, Sim.ActiveActor.Household, FbfqHomeOnly<BotChargingStation>().Position);
                    foreach (GameObject o in sFbfqBot.LotHome.GetObjects<GameObject>())
                    {
                        if (o is Sim || o.Repairable == null || o.Repairable.ObjectRepairableType != RepairableComponent.RepairableType.Electrical || o.Repairable.Broken || o.InUse || !o.InWorld) continue;
                        sFbfqA = o;
                        break;
                    }
                    if (sFbfqA == null) throw new McpException("botstationfirst_force: no unbroken electrical object on the home lot");
                    break;
                }
                case "botchefwho":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.LotCurrent == s.LotHome || s.SimDescription.IsVampire || !s.Motives.HasMotive(CommodityKind.Hunger)) continue;
                        sFbfqSim = s;  // hungry, but not at home
                        break;
                    }
                    if (sFbfqSim == null) throw new McpException("botchefwho_force: no resident who is away from home");
                    sFbfqBot = FbfqBot(r, sFbfqSim.Household, FbfqInside(sFbfqSim.LotHome));
                    break;
                }
                case "botbuildon":
                {
                    BotMakingStation b = FbfqHomeOnly<BotMakingStation>();
                    sFbfqSim = FbfqPick();
                    Vector3 at = b.Position, to = b.ForwardVector;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFbfqSim, ref at, ref to)) throw new McpException("botbuildon_force: no room next to the bot station");
                    sFbfqSim.SetPosition(at); sFbfqSim.SetForward(to);
                    sFbfqSim.Autonomy.IncrementAutonomyDisabled(); sFbfqHeld = true;
                    break;
                }
                case "botownchoice":
                {
                    if (Sim.ActiveActor.LotHome.CountObjects<Sims3.Gameplay.Objects.FoodObjects.IFoodPrepObject>() == 0) throw new McpException("botownchoice_force: nothing to cook with at home");
                    sFbfqSim = Sim.ActiveActor;
                    sFbfqHunger = sFbfqSim.Motives.GetValue(CommodityKind.Hunger);
                    if (sFbfqSim.LotCurrent != sFbfqSim.LotHome || sFbfqSim.IsSleeping) throw new McpException("botownchoice_force: the active Sim must be at home and awake");
                    sFbfqBot = FbfqBot(r, sFbfqSim.Household, sFbfqSim.Position);
                    break;
                }
                case "botrepairnext":
                {
                    sFbfqSim = Sim.ActiveActor;
                    sFbfqBot = FbfqBot(r, sFbfqSim.Household, FbfqInside(sFbfqSim.LotHome));
                    foreach (GameObject o in sFbfqSim.LotHome.GetObjects<GameObject>())
                    {
                        if (o is Sim || o.Repairable == null || o.Repairable.Broken || o.InUse || !o.InWorld || !o.IsServiceableBySim(sFbfqBot)) continue;
                        if (sFbfqA == null) sFbfqA = o; else { sFbfqB = o; break; }
                    }
                    if (sFbfqB == null) throw new McpException("botrepairnext_force: the home lot has fewer than two unbroken repairable objects");
                    sFbfqA.Repairable.BreakObject(); sFbfqB.Repairable.BreakObject();
                    if (!sFbfqA.Repairable.Broken || !sFbfqB.Repairable.Broken) throw new McpException("botrepairnext_force: the objects did not break");
                    sFbfqA.AddToUseList(sFbfqSim);  // the first one is out of reach: somebody uses it
                    break;
                }
                case "bottuneupown":
                {
                    sFbfqSim = FbfqPick();
                    sFbfqBot = FbfqBot(r, sFbfqSim.Household, sFbfqSim.Position);
                    break;
                }
                case "nanitemany":
                {
                    sFbfqSim = FbfqPick();
                    break;
                }
            }
        }

        static void FbfqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbfqSwitch[part];
            switch (sw)
            {
                case "botstationfirst":
                {
                    sFbfqBot.Motives.SetValue(CommodityKind.BatteryPower, -65f);  // autonomy begins to care at -60
                    sFbfqBot.BuffManager.AddElement(BuffNames.BatteriesRunningLow, Origin.None);
                    if (sFbfqBot.LotCurrent != sFbfqBot.LotHome) throw new McpException("botstationfirst_force: the bot is not on the home lot");
                    GreyedOutTooltipCallback tip = null;
                    FbfqDrainFn ask = (FbfqDrainFn)FbfqFn(typeof(FbfqDrainFn), RepairableComponent.SyphonPower.Singleton, typeof(RepairableComponent.SyphonPower.Definition), "Test");
                    sFbfqBug = ask(sFbfqBot, sFbfqA, true, ref tip);
                    bool order = ask(sFbfqBot, sFbfqA, false, ref tip);
                    if (!order) throw new McpException("botstationfirst_force: an order to drain is refused");
                    sFbfqWhat = "battery -65, a free charging station at home: by itself the bot may drain " + sFbfqA.GetType().Name + " " + sFbfqBug;
                    break;
                }
                case "botchefwho":
                {
                    foreach (Sim s in sFbfqSim.Household.Sims) if (s != sFbfqBot && s.Motives.HasMotive(CommodityKind.Hunger)) s.Motives.SetValue(CommodityKind.Hunger, s == sFbfqSim ? -80f : 50f);
                    FbfqStarve(sFbfqSim);
                    if (sFbfqBot.LotCurrent != sFbfqBot.LotHome || !sFbfqSim.Motives.IsHungry()) throw new McpException("botchefwho_force: the bot is at home " + (sFbfqBot.LotCurrent == sFbfqBot.LotHome) + ", the Sim who is away is hungry " + sFbfqSim.Motives.IsHungry());
                    GreyedOutTooltipCallback tip = null;
                    FbfqMealFn ask = (FbfqMealFn)FbfqFn(typeof(FbfqMealFn), Sim.PrepareFavoriteMeal.Singleton, Sim.PrepareFavoriteMeal.Singleton.GetType(), "Test");
                    sFbfqBug = ask(sFbfqBot, sFbfqBot, true, ref tip);
                    sFbfqWhat = "the only hungry Sim is away from home: the bot wants to cook " + sFbfqBug;
                    break;
                }
                case "botstationcancel":
                {
                    Sim s = FbfqPick();
                    CASChangeReporter c = CASChangeReporter.Instance;
                    FbfqMod("FbtSelfIn").Invoke(null, new object[] { s });  // the calls of EA's "Customize Self" around Create-a-Sim, in EA's order
                    try
                    {
                        c.ClearChanges();
                        c.CasCancelled = true;  // the player pressed "cancel"
                        c.SendChangedEvents(s);
                        c.ClearChanges();
                        sFbfqBug = !c.CasCancelled;  // EA takes the money when this mark is not set
                    }
                    finally { FbfqMod("FbtSelfOut").Invoke(null, null); }
                    sFbfqWhat = "changes cancelled in Create-a-Sim: EA would take the money " + sFbfqBug;
                    break;
                }
                case "botbuildon":
                {
                    Sim s = sFbfqSim;
                    s.Motives.MaxEverything();
                    int[] odds = (int[])typeof(BotMakingStation).GetField("kDesignSchematicsOutcomes", kFbfqAll).GetValue(null);
                    if (sFbfqOdds < 0) sFbfqOdds = odds[0];
                    odds[0] = 100;  // the first try fails at once: EA's short way, no long loop
                    InteractionInstance i = BotMakingStation.DesignNanites.Singleton.CreateInstance(FbfqHomeOnly<BotMakingStation>(), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("botbuildon_force: the order was refused");
                    sFbfqWhat = "the first try has not come to its end";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 1500 && !i.StandardExitCalled && !s.HasBeenDestroyed; n++) Simulator.Sleep(10u);
                        if (!i.StandardExitCalled) return;
                        Simulator.Sleep(30u);
                        bool on = false;
                        foreach (InteractionInstance q in s.InteractionQueue.InteractionList) on |= q != i && q is BotMakingStation.DesignNanites;
                        sFbfqBug = !on;
                        sFbfqWhat = "one order to design nanites, after the first try: the next one is on its way " + on;
                        s.InteractionQueue.CancelAllInteractions();
                    }));
                    break;
                }
                case "botownchoice":
                {
                    Sim b = sFbfqBot;
                    FbfqStarve(sFbfqSim);
                    if (b.LotCurrent != b.LotHome)  // the place nearby can be off the lot
                    {
                        GlobalFunctions.PlaceAtGoodLocation(b, new World.FindGoodLocationParams(b.LotHome.GetRandomPosition(false, true)), false);
                        throw new McpException("botownchoice_force: the bot is not at home yet");
                    }
                    InteractionInstance i = Sim.PrepareFavoriteMeal.Singleton.CreateInstance(b, b, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    if (!b.InteractionQueue.AddNext(i)) throw new McpException("botownchoice_force: the bot's choice was refused: " + FbfqWhy(i) + ", at home " + (b.LotCurrent == b.LotHome) + ", the family has " + b.Household.Sims.Count + " Sims, hungry " + sFbfqSim.Motives.IsHungry() + " " + sFbfqSim.Motives.GetValue(CommodityKind.Hunger) + ", same family " + (sFbfqSim.Household == b.SimDescription.Household) + ", selectable " + b.IsSelectable);
                    sFbfqWhat = "the bot has not begun to cook"; sFbfqOther = null;
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && !b.HasBeenDestroyed; n++)
                        {
                            foreach (InteractionInstance q in b.InteractionQueue.InteractionList)
                            {
                                if (q == null || q == i || q is Sim.PrepareFavoriteMeal) continue;
                                if (!(q.Target is Sims3.Gameplay.Objects.FoodObjects.IFoodPrepObject)) { sFbfqOther = q.GetType().Name; continue; }  // not the cooking
                                sFbfqBug = q.GetPriority().Level > InteractionPriorityLevel.Autonomous;
                                sFbfqWhat = "the bot cooks by its own choice (" + q.GetType().Name + ") with the rank " + q.GetPriority().Level;
                                b.InteractionQueue.CancelAllInteractions();
                                return;
                            }
                            Simulator.Sleep(5u);
                        }
                    }));
                    break;
                }
                case "botrepairnext":
                {
                    Sim b = sFbfqBot;
                    RepairableComponent.ServoBotRepair i = (RepairableComponent.ServoBotRepair)RepairableComponent.ServoBotRepair.Singleton.CreateInstance(sFbfqA, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.mFromSocial = true;
                    if (!b.InteractionQueue.AddNext(i)) throw new McpException("botrepairnext_force: the order was refused: " + FbfqWhy(i));
                    sFbfqWhat = "the first try has not come to its end";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && !b.HasBeenDestroyed && b.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        bool on = false;
                        foreach (InteractionInstance q in b.InteractionQueue.InteractionList) on |= q != i && q is RepairableComponent.ServoBotRepair;
                        sFbfqBug = !on;
                        sFbfqWhat = "the first broken object cannot be used, another one waits: the bot goes on to it " + on;
                    }));
                    break;
                }
                case "bottuneupown":
                {
                    BotBuildingSkill k = (BotBuildingSkill)sFbfqSim.SkillManager.AddElement(SkillNames.BotBuilding);
                    while (k.SkillLevel < 5) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    FieldInfo earned = typeof(BotBuildingSkill).GetField("mSimoleonsEarnedViaTuneUp", kFbfqAll);
                    long was = Convert.ToInt64(earned.GetValue(k));
                    int funds = sFbfqSim.FamilyFunds;
                    SocialCallback.OnTuneUpFriendlyCompleted(sFbfqSim, sFbfqBot, "Tune Up", null, null);
                    long more = Convert.ToInt64(earned.GetValue(k)) - was;
                    sFbfqBug = more > 0;
                    sFbfqWhat = "tuned up a bot of the own household: money received " + (sFbfqSim.FamilyFunds - funds) + ", counts as earned " + (more > 0);
                    break;
                }
                case "scoutrobotform":
                {
                    BotArenaCareer job = (BotArenaCareer)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BotArenaCareer));
                    Sim s = FbfqPick();
                    int award = -1;
                    try { award = job.CalculateScoutRobotTributeAward(s); }
                    catch (NullReferenceException) { sFbfqBug = true; }
                    sFbfqWhat = "tribute for a human in robot form: EA's method failed " + sFbfqBug + ", sum above 0 " + (award > 0);
                    break;
                }
                case "nanitemany":
                {
                    BotMakingStation b = FbfqHomeOnly<BotMakingStation>();
                    BotBuildingSkill k = (BotBuildingSkill)sFbfqSim.SkillManager.AddElement(SkillNames.BotBuilding);
                    if (k.GetKnownNaniteRecipes().Count == 0) k.OnLearnedNaniteRecipe(NaniteData.CommonNanites[0]);
                    List<InteractionObjectPair> l = new List<InteractionObjectPair>();
                    FbfqMenuFn ask = (FbfqMenuFn)FbfqFn(typeof(FbfqMenuFn), BotMakingStation.CreateNanites.Singleton, typeof(BotMakingStation.CreateNanites.Definition), "AddInteractions");
                    ask(new InteractionObjectPair(BotMakingStation.CreateNanites.Singleton, b), sFbfqSim, b, l);
                    int many = 0;
                    foreach (InteractionObjectPair p in l)
                    {
                        string[] path = ((BotMakingStation.CreateNanites.Definition)p.InteractionDefinition).GetPath(false);
                        if (path != null && path.Length == 2) many++;
                    }
                    if (l.Count == 0) throw new McpException("nanitemany_force: no nanite in the menu");
                    sFbfqBug = many == 0;
                    sFbfqWhat = "the menu offers to make many " + (many > 0);
                    break;
                }
            }
        }

        static string FbfqRead(int part, out bool bug)
        {
            bug = sFbfqBug;
            return sFbfqWhat + (part == 4 && sFbfqOther != null ? " (seen before it: " + sFbfqOther + ")" : "");
        }

        static void FbfqUndo()
        {
            foreach (GameObject o in new GameObject[] { sFbfqA, sFbfqB })
                if (o != null && !o.HasBeenDestroyed)
                {
                    if (sFbfqB != null && sFbfqSim != null) o.RemoveFromUseList(sFbfqSim);
                    if (sFbfqB != null && o.Repairable != null && o.Repairable.Broken) o.Repairable.ForceRepaired(sFbfqSim);
                }
            if (sFbfqSim != null && !sFbfqSim.HasBeenDestroyed)
            {
                if (sFbfqHeld) { sFbfqSim.InteractionQueue.CancelAllInteractions(); sFbfqSim.Autonomy.DecrementAutonomyDisabled(); }
                if (sFbfqHunger != 0f) sFbfqSim.Motives.SetValue(CommodityKind.Hunger, sFbfqHunger);
            }
            if (sFbfqBot != null && !sFbfqBot.HasBeenDestroyed) { sFbfqBot.InteractionQueue.CancelAllInteractions(); sFbfqBot.Destroy(); }
            if (sFbfqDesc != null && sFbfqDesc.IsValidDescription) { if (sFbfqDesc.Household != null) sFbfqDesc.Household.Remove(sFbfqDesc); sFbfqDesc.Dispose(); }
            if (sFbfqOdds >= 0) { ((int[])typeof(BotMakingStation).GetField("kDesignSchematicsOutcomes", kFbfqAll).GetValue(null))[0] = sFbfqOdds; sFbfqOdds = -1; }
            sFbfqSim = null; sFbfqBot = null; sFbfqDesc = null; sFbfqA = null; sFbfqB = null; sFbfqHunger = 0f; sFbfqBug = false; sFbfqHeld = false; sFbfqWhat = null;
            sFbfqSet = false; sFbfqBase = null;
        }
    }
}
