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
            Dispatcher.Register("botstationfirst_force", delegate (Args a) { return FbfRun(a, 0); });
            Dispatcher.Register("botchefwho_force", delegate (Args a) { return FbfRun(a, 1); });
            Dispatcher.Register("botstationcancel_force", delegate (Args a) { return FbfRun(a, 2); });
            Dispatcher.Register("botbuildon_force", delegate (Args a) { return FbfRun(a, 3); });
            Dispatcher.Register("botownchoice_force", delegate (Args a) { return FbfRun(a, 4); });
            Dispatcher.Register("botrepairnext_force", delegate (Args a) { return FbfRun(a, 5); });
            Dispatcher.Register("bottuneupown_force", delegate (Args a) { return FbfRun(a, 6); });
            Dispatcher.Register("scoutrobotform_force", delegate (Args a) { return FbfRun(a, 7); });
            Dispatcher.Register("nanitemany_force", delegate (Args a) { return FbfRun(a, 8); });
        }

        static readonly string[] kFbfSwitch = { "botstationfirst", "botchefwho", "botstationcancel", "botbuildon", "botownchoice", "botrepairnext", "bottuneupown", "scoutrobotform", "nanitemany" };
        static readonly int[] kFbfWould = { 101000, 101003, 101006, 101009, 101012, 101015, 101018, 101021, 101024 };
        const BindingFlags kFbfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFbfBase;
        static bool sFbfSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FbfPick(params Sim[] not)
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

        delegate bool FbfDrainFn(Sim a, IGameObject target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate bool FbfMealFn(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void FbfMenuFn(InteractionObjectPair iop, Sim actor, BotMakingStation target, List<InteractionObjectPair> results);
        static Delegate FbfFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFbfAll | BindingFlags.DeclaredOnly)); }  // bind-ok: EA's concrete methods
        static Sim sFbfSim, sFbfBot;
        static SimDescription sFbfDesc;
        static GameObject sFbfA, sFbfB;
        static float sFbfHunger;
        static bool sFbfBug, sFbfHeld;
        static string sFbfWhat;

        static MethodInfo FbfMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                MethodInfo m = t != null ? t.GetMethod(name, kFbfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        // The object the repro bought for the home lot.
        static T FbfHomeOnly<T>() where T : GameObject
        {
            Lot home = Sim.ActiveActor != null ? Sim.ActiveActor.LotHome : null;
            if (home != null) foreach (T o in home.GetObjects<T>()) if (o != null && o.InWorld && !o.InUse) return o;
            throw new McpException("no free " + typeof(T).Name + " on the home lot (the repro buys one first)");
        }

        // A Plumbot in this household, next to this place, that does nothing by itself.
        static Sim FbfBot(Dictionary<string, object> r, Household h, Vector3 at)
        {
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot) throw new McpException("EA made no Plumbot (Into the Future not installed?)");
            sFbfDesc = d;
            h.Add(d);
            Sim b = Genetics.InstantiateRobotAndGrantPhone(d, at);
            if (b == null) throw new McpException("the bot was not placed");
            Vector3 pos = at, fwd = b.ForwardVector;
            GlobalFunctions.FindGoodLocationNearby(b, ref pos, ref fwd);
            b.SetPosition(pos);
            b.SetForward(fwd);
            b.Autonomy.IncrementAutonomyDisabled();
            r["bot"] = d.FirstName;
            return b;
        }

        static object FbfRun(Args a, int part)
        {
            RequireLive();
            string sw = kFbfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FbfUndo(); sFbfSet = true; FbfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFbfSet; FbfUndo(); return r; }
            if (!sFbfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 101026) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFbfBase = (int[])c.Clone(); FbfTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFbfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFbfWould[part];
            int would = c[ws] - sFbfBase[ws], fixd = c[ws + 1] - sFbfBase[ws + 1], err = c[ws + 2] - sFbfBase[ws + 2];
            bool bug;
            string detail = FbfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FbfSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFbfSwitch[part];
            switch (sw)
            {
                case "botstationfirst":
                {
                    sFbfBot = FbfBot(r, Sim.ActiveActor.Household, FbfHomeOnly<BotChargingStation>().Position);
                    foreach (GameObject o in sFbfBot.LotHome.GetObjects<GameObject>())
                    {
                        if (o is Sim || o.Repairable == null || o.Repairable.ObjectRepairableType != RepairableComponent.RepairableType.Electrical || o.Repairable.Broken || o.InUse || !o.InWorld) continue;
                        sFbfA = o;
                        break;
                    }
                    if (sFbfA == null) throw new McpException("botstationfirst_force: no unbroken electrical object on the home lot");
                    break;
                }
                case "botchefwho":
                {
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    {
                        if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.LotCurrent == s.LotHome || s.SimDescription.IsVampire || !s.Motives.HasMotive(CommodityKind.Hunger)) continue;
                        sFbfSim = s;  // hungry, but not at home
                        break;
                    }
                    if (sFbfSim == null) throw new McpException("botchefwho_force: no resident who is away from home");
                    sFbfBot = FbfBot(r, sFbfSim.Household, sFbfSim.LotHome.EntryPoint());
                    break;
                }
                case "botbuildon":
                {
                    BotMakingStation b = FbfHomeOnly<BotMakingStation>();
                    sFbfSim = FbfPick();
                    Vector3 at = b.Position, to = b.ForwardVector;
                    if (!GlobalFunctions.FindGoodLocationNearby(sFbfSim, ref at, ref to)) throw new McpException("botbuildon_force: no room next to the bot station");
                    sFbfSim.SetPosition(at); sFbfSim.SetForward(to);
                    sFbfSim.Autonomy.IncrementAutonomyDisabled(); sFbfHeld = true;
                    break;
                }
                case "botownchoice":
                {
                    if (Sim.ActiveActor.LotHome.CountObjects<Sims3.Gameplay.Objects.FoodObjects.IFoodPrepObject>() == 0) throw new McpException("botownchoice_force: nothing to cook with at home");
                    sFbfSim = Sim.ActiveActor;
                    sFbfHunger = sFbfSim.Motives.GetValue(CommodityKind.Hunger);
                    if (sFbfSim.LotCurrent != sFbfSim.LotHome || sFbfSim.IsSleeping) throw new McpException("botownchoice_force: the active Sim must be at home and awake");
                    sFbfBot = FbfBot(r, sFbfSim.Household, sFbfSim.Position);
                    break;
                }
                case "botrepairnext":
                {
                    sFbfSim = Sim.ActiveActor;
                    sFbfBot = FbfBot(r, sFbfSim.Household, sFbfSim.LotHome.EntryPoint());
                    foreach (GameObject o in sFbfSim.LotHome.GetObjects<GameObject>())
                    {
                        if (o is Sim || o.Repairable == null || o.Repairable.Broken || o.InUse || !o.InWorld || !o.IsServiceableBySim(sFbfBot)) continue;
                        if (sFbfA == null) sFbfA = o; else { sFbfB = o; break; }
                    }
                    if (sFbfB == null) throw new McpException("botrepairnext_force: the home lot has fewer than two unbroken repairable objects");
                    sFbfA.Repairable.BreakObject(); sFbfB.Repairable.BreakObject();
                    if (!sFbfA.Repairable.Broken || !sFbfB.Repairable.Broken) throw new McpException("botrepairnext_force: the objects did not break");
                    sFbfA.AddToUseList(sFbfSim);  // the first one is out of reach: somebody uses it
                    break;
                }
                case "bottuneupown":
                {
                    sFbfSim = FbfPick();
                    sFbfBot = FbfBot(r, sFbfSim.Household, sFbfSim.Position);
                    break;
                }
                case "nanitemany":
                {
                    sFbfSim = FbfPick();
                    break;
                }
            }
        }

        static void FbfTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFbfSwitch[part];
            switch (sw)
            {
                case "botstationfirst":
                {
                    sFbfBot.Motives.SetValue(CommodityKind.BatteryPower, -65f);  // autonomy begins to care at -60
                    sFbfBot.BuffManager.AddElement(BuffNames.BatteriesRunningLow, Origin.None);
                    if (sFbfBot.LotCurrent != sFbfBot.LotHome) throw new McpException("botstationfirst_force: the bot is not on the home lot");
                    GreyedOutTooltipCallback tip = null;
                    FbfDrainFn ask = (FbfDrainFn)FbfFn(typeof(FbfDrainFn), RepairableComponent.SyphonPower.Singleton, typeof(RepairableComponent.SyphonPower.Definition), "Test");
                    sFbfBug = ask(sFbfBot, sFbfA, true, ref tip);
                    bool order = ask(sFbfBot, sFbfA, false, ref tip);
                    if (!order) throw new McpException("botstationfirst_force: an order to drain is refused");
                    sFbfWhat = "battery -65, a free charging station at home: by itself the bot may drain " + sFbfA.GetType().Name + " " + sFbfBug;
                    break;
                }
                case "botchefwho":
                {
                    foreach (Sim s in sFbfSim.Household.Sims) if (s != sFbfBot && s.Motives.HasMotive(CommodityKind.Hunger)) s.Motives.SetValue(CommodityKind.Hunger, s == sFbfSim ? -80f : 50f);
                    if (sFbfBot.LotCurrent != sFbfBot.LotHome || !sFbfSim.Motives.IsHungry()) throw new McpException("botchefwho_force: the bot is not at home, or the Sim who is away is not hungry");
                    GreyedOutTooltipCallback tip = null;
                    FbfMealFn ask = (FbfMealFn)FbfFn(typeof(FbfMealFn), Sim.PrepareFavoriteMeal.Singleton, Sim.PrepareFavoriteMeal.Singleton.GetType(), "Test");
                    sFbfBug = ask(sFbfBot, sFbfBot, true, ref tip);
                    sFbfWhat = "the only hungry Sim is away from home: the bot wants to cook " + sFbfBug;
                    break;
                }
                case "botstationcancel":
                {
                    Sim s = FbfPick();
                    CASChangeReporter c = CASChangeReporter.Instance;
                    FbfMod("FbtSelfIn").Invoke(null, new object[] { s });  // the calls of EA's "Customize Self" around Create-a-Sim, in EA's order
                    try
                    {
                        c.ClearChanges();
                        c.CasCancelled = true;  // the player pressed "cancel"
                        c.SendChangedEvents(s);
                        c.ClearChanges();
                        sFbfBug = !c.CasCancelled;  // EA takes the money when this mark is not set
                    }
                    finally { FbfMod("FbtSelfOut").Invoke(null, null); }
                    sFbfWhat = "changes cancelled in Create-a-Sim: EA would take the money " + sFbfBug;
                    break;
                }
                case "botbuildon":
                {
                    Sim s = sFbfSim;
                    s.Motives.MaxEverything();
                    InteractionInstance i = BotMakingStation.DesignNanites.Singleton.CreateInstance(FbfHomeOnly<BotMakingStation>(), s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    if (!s.InteractionQueue.AddNext(i)) throw new McpException("botbuildon_force: the order was refused");
                    sFbfWhat = "the first try has not come to its end";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 1500 && !i.StandardExitCalled && !s.HasBeenDestroyed; n++) Simulator.Sleep(10u);
                        if (!i.StandardExitCalled) return;
                        Simulator.Sleep(30u);
                        bool on = false;
                        foreach (InteractionInstance q in s.InteractionQueue.InteractionList) on |= q != i && q is BotMakingStation.DesignNanites;
                        sFbfBug = !on;
                        sFbfWhat = "one order to design nanites, after the first try: the next one is on its way " + on;
                        s.InteractionQueue.CancelAllInteractions();
                    }));
                    break;
                }
                case "botownchoice":
                {
                    Sim b = sFbfBot;
                    sFbfSim.Motives.SetValue(CommodityKind.Hunger, -80f);
                    InteractionInstance i = Sim.PrepareFavoriteMeal.Singleton.CreateInstance(b, b, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    if (!b.InteractionQueue.AddNext(i)) throw new McpException("botownchoice_force: the bot's choice was refused");
                    sFbfWhat = "the bot has not begun to cook";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && !b.HasBeenDestroyed; n++)
                        {
                            foreach (InteractionInstance q in b.InteractionQueue.InteractionList)
                            {
                                if (q == null || q == i || q is Sim.PrepareFavoriteMeal) continue;
                                sFbfBug = q.GetPriority().Level > InteractionPriorityLevel.Autonomous;
                                sFbfWhat = "the bot cooks by its own choice with the rank " + q.GetPriority().Level;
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
                    Sim b = sFbfBot;
                    RepairableComponent.ServoBotRepair i = (RepairableComponent.ServoBotRepair)RepairableComponent.ServoBotRepair.Singleton.CreateInstance(sFbfA, b, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    i.mFromSocial = true;
                    if (!b.InteractionQueue.AddNext(i)) throw new McpException("botrepairnext_force: the order was refused");
                    sFbfWhat = "the first try has not come to its end";
                    Simulator.AddObject(new OneShotFunctionTask(delegate
                    {
                        for (int n = 0; n < 600 && !b.HasBeenDestroyed && b.InteractionQueue.HasInteraction(i); n++) Simulator.Sleep(10u);
                        bool on = false;
                        foreach (InteractionInstance q in b.InteractionQueue.InteractionList) on |= q != i && q is RepairableComponent.ServoBotRepair;
                        sFbfBug = !on;
                        sFbfWhat = "the first broken object cannot be used, another one waits: the bot goes on to it " + on;
                    }));
                    break;
                }
                case "bottuneupown":
                {
                    BotBuildingSkill k = (BotBuildingSkill)sFbfSim.SkillManager.AddElement(SkillNames.BotBuilding);
                    while (k.SkillLevel < 5) k.ForceSkillLevelUp(k.SkillLevel + 1);
                    FieldInfo earned = typeof(BotBuildingSkill).GetField("mSimoleonsEarnedViaTuneUp", kFbfAll);
                    long was = Convert.ToInt64(earned.GetValue(k));
                    int funds = sFbfSim.FamilyFunds;
                    SocialCallback.OnTuneUpFriendlyCompleted(sFbfSim, sFbfBot, "Tune Up", null, null);
                    long more = Convert.ToInt64(earned.GetValue(k)) - was;
                    sFbfBug = more > 0;
                    sFbfWhat = "tuned up a bot of the own household: money received " + (sFbfSim.FamilyFunds - funds) + ", counts as earned " + (more > 0);
                    break;
                }
                case "scoutrobotform":
                {
                    BotArenaCareer job = (BotArenaCareer)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(BotArenaCareer));
                    Sim s = FbfPick();
                    int award = -1;
                    try { award = job.CalculateScoutRobotTributeAward(s); }
                    catch (NullReferenceException) { sFbfBug = true; }
                    sFbfWhat = "tribute for a human in robot form: EA's method failed " + sFbfBug + ", sum above 0 " + (award > 0);
                    break;
                }
                case "nanitemany":
                {
                    BotMakingStation b = FbfHomeOnly<BotMakingStation>();
                    BotBuildingSkill k = (BotBuildingSkill)sFbfSim.SkillManager.AddElement(SkillNames.BotBuilding);
                    if (k.GetKnownNaniteRecipes().Count == 0) k.OnLearnedNaniteRecipe(NaniteData.CommonNanites[0]);
                    List<InteractionObjectPair> l = new List<InteractionObjectPair>();
                    FbfMenuFn ask = (FbfMenuFn)FbfFn(typeof(FbfMenuFn), BotMakingStation.CreateNanites.Singleton, typeof(BotMakingStation.CreateNanites.Definition), "AddInteractions");
                    ask(new InteractionObjectPair(BotMakingStation.CreateNanites.Singleton, b), sFbfSim, b, l);
                    int many = 0;
                    foreach (InteractionObjectPair p in l)
                    {
                        string[] path = ((BotMakingStation.CreateNanites.Definition)p.InteractionDefinition).GetPath(false);
                        if (path != null && path.Length == 2) many++;
                    }
                    if (l.Count == 0) throw new McpException("nanitemany_force: no nanite in the menu");
                    sFbfBug = many == 0;
                    sFbfWhat = "the menu offers to make many " + (many > 0);
                    break;
                }
            }
        }

        static string FbfRead(int part, out bool bug)
        {
            bug = sFbfBug;
            return sFbfWhat;
        }

        static void FbfUndo()
        {
            foreach (GameObject o in new GameObject[] { sFbfA, sFbfB })
                if (o != null && !o.HasBeenDestroyed)
                {
                    if (sFbfB != null && sFbfSim != null) o.RemoveFromUseList(sFbfSim);
                    if (sFbfB != null && o.Repairable != null && o.Repairable.Broken) o.Repairable.ForceRepaired(sFbfSim);
                }
            if (sFbfSim != null && !sFbfSim.HasBeenDestroyed)
            {
                if (sFbfHeld) { sFbfSim.InteractionQueue.CancelAllInteractions(); sFbfSim.Autonomy.DecrementAutonomyDisabled(); }
                if (sFbfHunger != 0f) sFbfSim.Motives.SetValue(CommodityKind.Hunger, sFbfHunger);
            }
            if (sFbfBot != null && !sFbfBot.HasBeenDestroyed) { sFbfBot.InteractionQueue.CancelAllInteractions(); sFbfBot.Destroy(); }
            if (sFbfDesc != null && sFbfDesc.IsValidDescription) { if (sFbfDesc.Household != null) sFbfDesc.Household.Remove(sFbfDesc); sFbfDesc.Dispose(); }
            sFbfSim = null; sFbfBot = null; sFbfDesc = null; sFbfA = null; sFbfB = null; sFbfHunger = 0f; sFbfBug = false; sFbfHeld = false; sFbfWhat = null;
            sFbfSet = false; sFbfBase = null;
        }
    }
}
