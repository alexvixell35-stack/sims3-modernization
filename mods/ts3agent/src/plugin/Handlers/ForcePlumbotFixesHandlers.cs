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
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7400 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Every step but the last works on one or two Plumbots made for the test (as EA's makeRobot cheat makes them), in a household of
    // their own next to the selected Sim (Into the Future needed).
    // The bots of the three steps that run an interaction (botshutdownclean, botchargekeep, botstationinuse) join the selected Sim's household, as
    // EA's makeRobot cheat does it: EA allows the forced power down only for a bot that has a home lot, and the queue drops it without a word
    // (12-22 load). A push that EA's test refuses now stops the step with EA's reason. Op "ready" answers {ready} once the set-up state is
    // there (it pushes again when the interaction is gone, and keeps the battery at 0); op "over" once the trigger has had its effect. The
    // repros poll both, so no step depends on how fast the game runs.
    //   botshutdownclean_force: setup runs EA's forced power down; trigger resets the bot in it. BROKEN = still marked as shut down.
    //   botlovechipboth_force:  two bots who like each other, one with the Capacity to Love chip; trigger asks EA's CanGetRomantic. BROKEN = yes.
    //   botchargekeep_force:    setup sends a bot to a charging station (bought by the repro); trigger gives it EA's flat battery moodlet.
    //                           BROKEN = the charging was cancelled.
    //   vacationbotnull_force:  trigger takes a dying bot off the list of parents who leave. BROKEN = EA's method throws.
    //   botstationinuse_force:  a bot that charges at a station; trigger sends a second bot there. BROKEN = both use it.
    //   newbotcredit_force:     trigger runs the step after a creation that EA ended early (ts3fixes' PlbCredit). BROKEN = nothing paid.
    //   soldbotgone_force:      trigger is EA's removal of a sold bot. BROKEN = its description is still valid.
    //   arenahorsenews_force:   an arena object that is not in the world; trigger ends its competition. BROKEN = a horse race event.
    // undo removes the bots and their household.
    public static partial class Handlers
    {
        static void RegisterForcePlumbotFixes()
        {
            Dispatcher.Register("botshutdownclean_force", delegate (Args a) { return PlfRun(a, 0); });
            Dispatcher.Register("botlovechipboth_force", delegate (Args a) { return PlfRun(a, 1); });
            Dispatcher.Register("botchargekeep_force", delegate (Args a) { return PlfRun(a, 2); });
            Dispatcher.Register("vacationbotnull_force", delegate (Args a) { return PlfRun(a, 3); });
            Dispatcher.Register("botstationinuse_force", delegate (Args a) { return PlfRun(a, 4); });
            Dispatcher.Register("newbotcredit_force", delegate (Args a) { return PlfRun(a, 5); });
            Dispatcher.Register("soldbotgone_force", delegate (Args a) { return PlfRun(a, 6); });
            Dispatcher.Register("arenahorsenews_force", delegate (Args a) { return PlfRun(a, 7); });
        }

        static readonly string[] kPlfSwitch = { "botshutdownclean", "botlovechipboth", "botchargekeep", "vacationbotnull", "botstationinuse", "newbotcredit", "soldbotgone", "arenahorsenews" };
        static readonly int[] kPlfWould = { 63000, 63003, 63006, 63009, 63012, 63015, 63018, 63021 };
        const BindingFlags kPlfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sPlfBase;
        static bool sPlfSet;
        delegate void PlfTakeObj(object a);
        delegate void PlfTwo(Sim a, Sim b);
        static Household sPlfHome;
        static Sim sPlfA, sPlfB;
        static SimDescription sPlfDesc;
        static BotChargingStation sPlfStation;
        static bool sPlfBug;
        static string sPlfWhat;
        static int sPlfRaces;
        static InteractionInstance sPlfPushed;

        static Sim PlfBot(Dictionary<string, object> r, bool guest)
        {
            Sim near = PlumbBob.SelectedActor;
            if (near == null || !near.InWorld) throw new McpException("no selected Sim in the world to place the bot next to");
            SimDescription d = OccultRobot.MakeRobot(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, RobotForms.Humanoid);
            if (d == null || !d.IsEP11Bot) throw new McpException("EA made no Plumbot (Into the Future not installed?)");
            if (guest)
            {
                near.Household.Add(d);
                sPlfGuests.Add(d);
            }
            else
            {
                if (sPlfHome == null) { sPlfHome = Household.Create(); sPlfHome.SetName("Plumbot test"); }
                sPlfHome.Add(d);
            }
            Vector3 at = sPlfStation != null ? sPlfStation.Position : near.Position;
            Sim b = Genetics.InstantiateRobotAndGrantPhone(d, at);
            if (b == null) throw new McpException("the bot was not placed");
            Vector3 pos = b.Position, fwd = b.ForwardVector;
            GlobalFunctions.FindGoodLocationNearby(b, ref pos, ref fwd);
            b.SetPosition(pos);
            b.SetForward(fwd);
            b.Autonomy.IncrementAutonomyDisabled();
            r["bot" + (sPlfA == null ? "" : "2")] = d.FirstName;
            return b;
        }

        static System.Reflection.MethodInfo PlfMod(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes");
                System.Reflection.MethodInfo m = t != null ? t.GetMethod(name, kPlfAll) : null;
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (an older ts3fixes package)");
        }

        static readonly List<SimDescription> sPlfGuests = new List<SimDescription>();

        static void PlfPush(Sim bot, InteractionDefinition def, GameObject target)
        {
            bot.InteractionQueue.CancelAllInteractions();
            InteractionInstance i = def.CreateInstance(target, bot, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            InteractionInstanceParameters p = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            InteractionTestResult why = def.Test(ref p, ref tip);
            if (!InteractionDefinitionUtilities.IsPass(why) || !bot.InteractionQueue.AddNext(i)) throw new McpException("EA refuses " + i.GetType().Name + " for the bot: " + why);
            sPlfPushed = i;
        }

        static bool PlfQueued(Sim s, InteractionInstance i)
        {
            foreach (InteractionInstance q in s.InteractionQueue.InteractionList) if (q == i) return true;
            return false;
        }

        static void PlfFlat(Sim s) { s.Motives.SetValue(CommodityKind.BatteryPower, 0f); }  // empty, but above the point where EA's moodlet comes

        // The state the trigger needs. An interaction that ended or was dropped is pushed again.
        static bool PlfReady(int part)
        {
            if (part == 0)
            {
                bool down = PlfRobot(sPlfA).IsShutdown;
                if (!down && !PlfQueued(sPlfA, sPlfPushed)) PlfPush(sPlfA, BuffBatteriesDepleted.ForcedPowerDown.Singleton, sPlfA);
                return down;
            }
            if (part != 2 && part != 4) return true;
            PlfFlat(sPlfA);
            if (part == 4) PlfFlat(sPlfB);
            bool at = sPlfStation.IsActorUsingMe(sPlfA);
            if (!at && !PlfQueued(sPlfA, sPlfPushed)) PlfPush(sPlfA, BotChargingStation.Recharge.Singleton, sPlfStation);
            return at;
        }

        // The trigger has had its effect. For the station the first bot stays on it: his battery is kept low.
        static bool PlfOver(int part)
        {
            if (part == 0) return !(sPlfA.CurrentInteraction is BuffBatteriesDepleted.ForcedPowerDown);
            if (part != 4) return true;
            PlfFlat(sPlfA);
            return sPlfStation.IsActorUsingMe(sPlfB) || !PlfQueued(sPlfB, sPlfPushed);
        }

        static OccultRobot PlfRobot(Sim s) { return s.OccultManager.GetOccultType(Sims3.UI.Hud.OccultTypes.Robot) as OccultRobot; }

        static void PlfSet(object o, string field, object v)
        {
            FieldInfo f = typeof(ServoBotArena).GetField(field, kPlfAll);
            if (f == null) throw new McpException("not found: ServoBotArena." + field);
            f.SetValue(o, v);
        }

        static ListenerAction PlfRace(Event e) { sPlfRaces++; return ListenerAction.Keep; }

        static object PlfRun(Args a, int part)
        {
            RequireLive();
            string sw = kPlfSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { PlfUndo(); sPlfSet = true; PlfSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sPlfSet; PlfUndo(); return r; }
            if (!sPlfSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 63023) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sPlfBase = (int[])c.Clone(); PlfTrigger(part, r); return r; }
            if (op == "ready") { r["ready"] = PlfReady(part); return r; }
            if (op == "over") { r["over"] = sPlfBase != null && PlfOver(part); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|ready|trigger|over|read|undo");
            if (sPlfBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kPlfWould[part];
            int would = c[ws] - sPlfBase[ws], fixd = c[ws + 1] - sPlfBase[ws + 1], err = c[ws + 2] - sPlfBase[ws + 2];
            bool bug;
            string detail = PlfRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void PlfSetup(int part, Dictionary<string, object> r)
        {
            if (part == 7) return;
            if (part == 2 || part == 4)
            {
                Sim me = PlumbBob.SelectedActor;
                foreach (BotChargingStation o in Sims3.Gameplay.Queries.GetObjects<BotChargingStation>())
                    if (o != null && o.InWorld && !o.InUse && me != null && o.LotCurrent == me.LotHome) { sPlfStation = o; break; }  // the one the repro bought
                if (sPlfStation == null) throw new McpException("no free charging station on the home lot (the repro buys one first)");
            }
            sPlfA = PlfBot(r, part == 0 || part == 2 || part == 4);
            sPlfDesc = sPlfA.SimDescription;
            if (part == 1 || part == 4 || part == 5) sPlfB = PlfBot(r, part == 4);
            if (part == 1)
            {
                sPlfA.TraitManager.AddHiddenElement(TraitNames.CapacityToLoveChip);  // as TraitChip.AddTraitChipToSim; AddElement refuses a trait without a CAS group
                sPlfB.TraitManager.RemoveElement(TraitNames.CapacityToLoveChip);
                if (!sPlfA.TraitManager.HasElement(TraitNames.CapacityToLoveChip) || sPlfB.TraitManager.HasElement(TraitNames.CapacityToLoveChip)) throw new McpException("one bot must have the love chip and one not");
                Relationship.Get(sPlfA, sPlfB, true).LTR.UpdateLiking(100f);
            }
            if (part == 5)
            {
                sPlfHome.ModifyFamilyFunds(50000);
                sPlfA.SkillManager.AddElement(SkillNames.BotBuilding);
            }
        }

        static void PlfTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                if (!PlfRobot(sPlfA).IsShutdown) throw new McpException("botshutdownclean_force: the bot is not shut down (poll op ready first)");
                sPlfA.SetObjectToReset();
            }
            else if (part == 1)
            {
                sPlfBug = sPlfA.CanGetRomantic(sPlfB, false);
                sPlfWhat = "romance between a bot with and a bot without the love chip " + sPlfBug;
            }
            else if (part == 2)
            {
                InteractionInstance now = sPlfA.CurrentInteraction;
                if (!(now is BotChargingStation.Recharge) || !now.SatisfiesCommodity(CommodityKind.BatteryPower)) throw new McpException("botchargekeep_force: the bot is not charging (poll op ready first)");
                sPlfA.BuffManager.AddElement(BuffNames.BatteriesDepleted, Origin.None);
                if (!sPlfA.BuffManager.HasElement(BuffNames.BatteriesDepleted)) throw new McpException("botchargekeep_force: the moodlet was refused");
            }
            else if (part == 3)
            {
                // EA's lists as they are before the pickup; a second name keeps EA's method from ending the situation
                object inv = ParentsLeavingTownSituation.sAdultsInventories, chips = ParentsLeavingTownSituation.sAdultBotsTraitChips;
                try
                {
                    ParentsLeavingTownSituation.sAdultsInventories = new PairedListDictionary<ulong, List<InventoryItem>>();
                    ParentsLeavingTownSituation.sAdultsInventories.Add(sPlfDesc.SimDescriptionId, null);
                    ParentsLeavingTownSituation.sAdultsInventories.Add(1uL, null);
                    ParentsLeavingTownSituation.sAdultBotsTraitChips = new PairedListDictionary<ulong, List<TraitChip>>();
                    ParentsLeavingTownSituation.sAdultBotsTraitChips.Add(sPlfDesc.SimDescriptionId, null);
                    try { ((ParentsLeavingTownSituation)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ParentsLeavingTownSituation))).RemoveFromAdultsBeforeLeaving(sPlfA); }
                    catch (NullReferenceException) { sPlfBug = true; }
                }
                finally
                {
                    ParentsLeavingTownSituation.sAdultsInventories = (PairedListDictionary<ulong, List<InventoryItem>>)inv;
                    ParentsLeavingTownSituation.sAdultBotsTraitChips = (PairedListDictionary<ulong, List<TraitChip>>)chips;
                }
                sPlfWhat = "EA's method threw " + sPlfBug;
            }
            else if (part == 4)
            {
                if (!sPlfStation.IsActorUsingMe(sPlfA)) throw new McpException("botstationinuse_force: the first bot is not charging (poll op ready first)");
                PlfPush(sPlfB, BotChargingStation.Recharge.Singleton, sPlfStation);
            }
            else if (part == 5)
            {
                int before = sPlfA.FamilyFunds;
                ((PlfTwo)Delegate.CreateDelegate(typeof(PlfTwo), PlfMod("PlbCredit")))(sPlfA, sPlfB);  // bind-ok: ts3fixes' public static method
                sPlfBug = sPlfA.FamilyFunds == before;
                sPlfWhat = "money " + before + " -> " + sPlfA.FamilyFunds + " for the new bot";
            }
            else if (part == 6)
            {
                ((PlfTakeObj)Delegate.CreateDelegate(typeof(PlfTakeObj), typeof(ServoBotPedestal.RouteServoBotToBeSold).GetMethod("DisposeActor", kPlfAll)))(sPlfA);  // bind-ok: EA's concrete static method
                sPlfBug = sPlfDesc.IsValidDescription;
                sPlfWhat = "description of the sold bot still valid " + sPlfBug;
            }
            else
            {
                object arena = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ServoBotArena));
                PlfSet(arena, "mShowType", ShowVenue.ShowTypes.kBotCompetition);
                PlfSet(arena, "mEndCompetitionAlarm", AlarmHandle.kInvalidHandle);
                sPlfRaces = 0;
                EventListener l = EventTracker.AddListener(EventTypeId.kEquestrianCompetition, PlfRace);
                try { ((ServoBotArena)arena).EndCompetition(); }
                finally { EventTracker.RemoveListener(l); }
                sPlfBug = sPlfRaces > 0;
                sPlfWhat = "horse race events from the bot arena " + sPlfRaces;
            }
        }

        static string PlfRead(int part, out bool bug)
        {
            if (part == 0)
            {
                bug = PlfRobot(sPlfA).IsShutdown;
                return "after the reset the bot is marked as shut down " + bug;
            }
            if (part == 2) { bug = !(sPlfA.CurrentInteraction is BotChargingStation.Recharge); return "charging cancelled by the empty battery " + bug; }
            if (part == 4)
            {
                bug = sPlfStation.IsActorUsingMe(sPlfA) && sPlfStation.IsActorUsingMe(sPlfB);
                return "second bot on the charging station of the first " + bug + ", first still there " + sPlfStation.IsActorUsingMe(sPlfA);
            }
            bug = sPlfBug;
            return sPlfWhat;
        }

        static void PlfUndo()
        {
            foreach (Sim s in new Sim[] { sPlfA, sPlfB })
                if (s != null && !s.HasBeenDestroyed) { s.InteractionQueue.CancelAllInteractions(); s.Destroy(); }
            if (sPlfHome != null)
            {
                foreach (SimDescription d in new List<SimDescription>(sPlfHome.AllSimDescriptions)) { sPlfHome.Remove(d); d.Dispose(); }
                sPlfHome.Dispose();
            }
            foreach (SimDescription d in sPlfGuests)
                if (d != null && d.IsValidDescription) { if (d.Household != null) d.Household.Remove(d); d.Dispose(); }
            sPlfGuests.Clear();
            if (sPlfDesc != null && sPlfDesc.IsValidDescription) sPlfDesc.Dispose();
            sPlfHome = null; sPlfA = null; sPlfB = null; sPlfPushed = null; sPlfDesc = null; sPlfStation = null; sPlfBug = false; sPlfWhat = null;
            sPlfSet = false; sPlfBase = null;
        }
    }
}
