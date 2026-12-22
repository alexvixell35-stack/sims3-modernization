using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Eight small Plumbot fixes (docs/7400), each with its own switch, all ON by default (EA bug fixes). Every Sim (docs/1024).
    // All causes [verified, decompiled].
    //   botshutdownclean: Sim.PowerDown and BuffBatteriesDepleted.ForcedPowerDown set OccultRobot.mIsShutdown before their loop and
    //     clear it after it. A reset or a throw in the loop leaves it set, it is saved, and InteractionDefinitionUtilities then
    //     refuses every interaction on that bot. Cleared when Run ends in any way, when the bot's Sim is made anew, and once a
    //     world load for bots that are not shut down right now.
    //   botlovechipboth: Sim.CanGetRomantic refuses two bots only when BOTH lack the Capacity to Love chip. EA's WooHoo test in the
    //     same method and its phone and cuddle tests refuse when either one lacks it.
    //   botchargekeep: BuffBatteriesDepleted.OnAddition cancels everything before ForcedPowerDown's own test asks whether the bot
    //     is charging. A bot that is on its way to the charger or in it keeps charging.
    //   vacationbotnull: ParentsLeavingTownSituation keeps null as the chip list of a bot until the pickup; two places use it.
    //   botstationinuse: the charging station (two interactions) and the bot pedestal route without EA's in-use check.
    //   newbotcredit: BotMakingStation.CreateServobot returns before the payment, the chip slots, the event and the skill credit
    //     when the new bot is slow to start, although the bot is in the household.
    //   soldbotgone: ServoBotPedestal.DisposeActor leaves the sold bot's description with its job, partner and chips.
    //   arenahorsenews: ServoBotArena.EndCompetition reports a horse race (EquestrianCompetitionEvent) to the newspaper.
    // Counters: would / fixed / errors each: [63000-63002] botshutdownclean, [63003-63005] botlovechipboth, [63006-63008]
    // botchargekeep, [63009-63011] vacationbotnull, [63012-63014] botstationinuse, [63015-63017] newbotcredit, [63018-63020]
    // soldbotgone, [63021-63023] arenahorsenews. 63024-63039 spare.
    public static partial class Fixes
    {
        const int kPlbShut = 63000, kPlbLove = 63003, kPlbCharge = 63006, kPlbTrip = 63009, kPlbUse = 63012, kPlbNew = 63015, kPlbSold = 63018, kPlbNews = 63021;
        static readonly FieldInfo sPlbShut = typeof(OccultRobot).GetField("mIsShutdown", kInstAll);
        static readonly FieldInfo sPlbLink = typeof(BotMakingStation.CreateServobot).GetField("mLinkedInteraction", kInstAll);
        static readonly FieldInfo sPlbCost = typeof(BotMakingStation).GetField("kCostToBuildServoBot", kStaticAll);
        static readonly FieldInfo sPlbShow = typeof(ServoBotArena).GetField("mShowType", kInstAll);
        static readonly FieldInfo sPlbWon = typeof(ServoBotArena).GetField("mPlayerHasParticipatedAndWon", kInstAll);
        static readonly FieldInfo sPlbComp = typeof(ServoBotArena).GetField("mSimInServoBotCompetition", kInstAll);
        static readonly Type sPlbBack = typeof(ParentsLeavingTownSituation).GetNestedType("ParentsAreBack", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyPlumbotFixes()
        {
            if (PlbOn("botshutdownclean", sPlbShut != null, "OccultRobot.mIsShutdown"))
            {
                Patch(typeof(Sim.PowerDown), "Run", Type.EmptyTypes, typeof(PlbPowerHook), "RunHook", "RunOrig");
                Patch(typeof(BuffBatteriesDepleted.ForcedPowerDown), "Run", Type.EmptyTypes, typeof(PlbForcedHook), "RunHook", "RunOrig");
                Patch(typeof(OccultRobot), "SetupInstantiatedSim", new Type[] { typeof(Sim) }, typeof(PlbSetupHook), "SetupHook", "SetupOrig");
                World.OnWorldLoadFinishedEventHandler -= PlbWorldLoaded;
                World.OnWorldLoadFinishedEventHandler += PlbWorldLoaded;
            }
            if (ShortcutOn("botlovechipboth")) Patch(typeof(Sim), "CanGetRomantic", new Type[] { typeof(Sim), typeof(bool) }, typeof(PlbLoveHook), "RomHook", "RomOrig");
            if (ShortcutOn("botchargekeep"))
                Patch(typeof(BuffBatteriesDepleted), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(PlbEmptyHook), "AddHook", "AddOrig");
            if (PlbOn("vacationbotnull", sPlbBack != null, "ParentsLeavingTownSituation.ParentsAreBack"))
            {
                Patch(typeof(ParentsLeavingTownSituation), "RemoveFromAdultsBeforeLeaving", new Type[] { typeof(Sim) }, typeof(PlbTripHook), "RemoveHook", "RemoveOrig");
                Patch(sPlbBack, "BringAdultsBackToWorld", Type.EmptyTypes, typeof(PlbTripHook), "BackHook", "BackOrig");
            }
            if (ShortcutOn("botstationinuse"))
            {
                Patch(typeof(BotChargingStation.Recharge), "Run", Type.EmptyTypes, typeof(PlbRechargeHook), "RunHook", "RunOrig");
                Patch(typeof(BotChargingStation.QuickCharge), "Run", Type.EmptyTypes, typeof(PlbQuickHook), "RunHook", "RunOrig");
                Patch(typeof(ServoBotPedestal), "RouteToPedestal", new Type[] { typeof(Sim), typeof(bool) }, typeof(PlbPedestalHook), "RouteHook", "RouteOrig");
            }
            if (PlbOn("newbotcredit", sPlbLink != null && sPlbCost != null, "BotMakingStation.CreateServobot.mLinkedInteraction or kCostToBuildServoBot"))
                Patch(typeof(BotMakingStation.CreateServobot), "Run", Type.EmptyTypes, typeof(PlbNewHook), "RunHook", "RunOrig");
            if (ShortcutOn("soldbotgone")) Patch(typeof(ServoBotPedestal.RouteServoBotToBeSold), "DisposeActor", new Type[] { typeof(object) }, typeof(PlbSoldHook), "DisposeHook", "DisposeOrig");
            if (PlbOn("arenahorsenews", sPlbShow != null && sPlbWon != null && sPlbComp != null, "ServoBotArena fields"))
                Patch(typeof(ServoBotArena), "EndCompetition", Type.EmptyTypes, typeof(PlbNewsHook), "EndHook", "EndOrig");
        }

        static bool PlbOn(string sw, bool found, string what)
        {
            if (!ShortcutOn(sw)) return false;
            if (!found) AppliedLog().Add(sw + ": not found: " + what);
            return found;
        }

        static void PlbCount(string sw, int slot) { PatchCounters()[ShortcutOn(sw) ? slot + 1 : slot]++; }

        // ---- botshutdownclean -------------------------------------------------------------------------------------------

        static OccultRobot PlbRobot(Sim s) { return s == null || s.OccultManager == null ? null : s.OccultManager.GetOccultType(OccultTypes.Robot) as OccultRobot; }

        // The interactions that hold a bot shut down right now (the fourth is a sold bot on the pedestal, which is deleted).
        static bool PlbHeldNow(InteractionInstance i)
        {
            return i is Sim.PowerDown || i is BuffBatteriesDepleted.ForcedPowerDown || i is TraitFunctions.FearOfHumansFaint || i is ServoBotPedestal.RouteServoBotToBeSold;
        }

        static void PlbWake(Sim s, OccultRobot r, bool lookAts)
        {
            if (r == null || !r.IsShutdown) return;
            PlbCount("botshutdownclean", kPlbShut);
            if (!ShortcutOn("botshutdownclean")) return;
            if (s == null || s.HasBeenDestroyed) { sPlbShut.SetValue(r, false); return; }  // no Sim to put EA's face light on
            r.SetShutDown(false);
            if (lookAts) s.LookAtManager.EnableLookAts();
        }

        static void PlbAfterRun(InteractionInstance i, bool lookAts)
        {
            try { Sim s = i.InstanceActor as Sim; PlbWake(s, PlbRobot(s), lookAts); }
            catch (Exception) { PatchCounters()[kPlbShut + 2]++; }
        }

        static void PlbWorldLoaded(object sender, EventArgs e)
        {
            try { AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, PlbSweep, "Ts3Fixes.PlumbotFixes", AlarmType.NeverPersisted, null); }
            catch (Exception) { PatchCounters()[kPlbShut + 2]++; }
        }

        // Old saves: a bot that says shut down while no shut-down interaction runs on it.
        static void PlbSweep()
        {
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                try { if (s != null && !s.HasBeenDestroyed && s.IsEP11Bot && !PlbHeldNow(s.CurrentInteraction)) PlbWake(s, PlbRobot(s), true); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPlbShut + 2]++; }
            }
        }

        public class PlbPowerHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                finally { PlbAfterRun((InteractionInstance)(object)this, true); }
            }
            public bool RunOrig() { return false; }
        }

        public class PlbForcedHook
        {
            public bool RunHook()
            {
                try { return RunOrig(); }
                finally { PlbAfterRun((InteractionInstance)(object)this, false); }
            }
            public bool RunOrig() { return false; }
        }

        public class PlbSetupHook
        {
            // A new Sim object is never shut down; EA's method starts the face light itself.
            public void SetupHook(Sim owningSim)
            {
                OccultRobot r = (OccultRobot)(object)this;
                if (owningSim != null && r.IsShutdown)
                {
                    PlbCount("botshutdownclean", kPlbShut);
                    if (ShortcutOn("botshutdownclean")) sPlbShut.SetValue(r, false);
                }
                SetupOrig(owningSim);
            }
            public void SetupOrig(Sim owningSim) { }
        }

        // ---- botlovechipboth --------------------------------------------------------------------------------------------

        // Pure (also used by the check): EA's WooHoo rule for two bots.
        internal static bool PlbRomanceOk(bool botA, bool botB, bool chipA, bool chipB) { return !botA || !botB || (chipA && chipB); }

        static bool PlbHasLove(Sim s) { return s.TraitManager != null && s.TraitManager.HasElement(TraitNames.CapacityToLoveChip); }

        public class PlbLoveHook
        {
            public bool RomHook(Sim target, bool tryingToWooHoo)
            {
                bool ok = RomOrig(target, tryingToWooHoo);
                if (!ok) return false;
                Sim me = (Sim)(object)this;
                if (!me.IsEP11Bot || !target.IsEP11Bot || PlbRomanceOk(true, true, PlbHasLove(me), PlbHasLove(target))) return true;
                PlbCount("botlovechipboth", kPlbLove);
                return !ShortcutOn("botlovechipboth");
            }
            public bool RomOrig(Sim target, bool tryingToWooHoo) { return false; }
        }

        // ---- botchargekeep ----------------------------------------------------------------------------------------------

        public class PlbEmptyHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                InteractionInstance now = bm.Actor.CurrentInteraction;
                if (now != null && now.SatisfiesCommodity(CommodityKind.BatteryPower))  // EA's own question in ForcedPowerDown's test
                {
                    PlbCount("botchargekeep", kPlbCharge);
                    if (ShortcutOn("botchargekeep")) return;
                }
                AddOrig(bm, bi, travelReaddition);
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        // ---- vacationbotnull --------------------------------------------------------------------------------------------

        static void PlbFillChips(ulong id)
        {
            PairedListDictionary<ulong, List<TraitChip>> d = ParentsLeavingTownSituation.sAdultBotsTraitChips;
            List<TraitChip> chips;
            if (d == null || !d.TryGetValue(id, out chips) || chips != null) return;
            PlbCount("vacationbotnull", kPlbTrip);
            if (ShortcutOn("vacationbotnull")) d[id] = new List<TraitChip>();
        }

        public class PlbTripHook
        {
            public void RemoveHook(Sim adult)
            {
                try { if (adult.IsEP11Bot) PlbFillChips(adult.SimDescription.SimDescriptionId); }
                catch (Exception) { PatchCounters()[kPlbTrip + 2]++; }
                RemoveOrig(adult);
            }
            public void RemoveOrig(Sim adult) { }

            public void BackHook()
            {
                try
                {
                    if (ParentsLeavingTownSituation.sAdultBotsTraitChips != null)
                        foreach (ulong id in new List<ulong>(ParentsLeavingTownSituation.sAdultBotsTraitChips.Keys)) PlbFillChips(id);
                }
                catch (Exception) { PatchCounters()[kPlbTrip + 2]++; }
                BackOrig();
            }
            public void BackOrig() { }
        }

        // ---- botstationinuse --------------------------------------------------------------------------------------------

        // EA's checked route in place of its plain one. False = somebody else is using the object, or no way there.
        static bool PlbReach(Sim a, GameObject o, Slot slot)
        {
            bool ok = a.RouteToSlotAndCheckInUse(o, slot);
            if (!ok && a.HasExitReason(ExitReason.ObjectInUse)) PatchCounters()[kPlbUse + 1]++;
            return ok;
        }

        static void PlbUseWould(Sim a, GameObject o) { if (o.InUse && !o.IsActorUsingMe(a)) PatchCounters()[kPlbUse]++; }

        static bool PlbMayCharge(InteractionInstance i)
        {
            Sim a = i.InstanceActor as Sim;
            GameObject o = i.Target as GameObject;
            if (ShortcutOn("botstationinuse")) return PlbReach(a, o, Slot.RoutingSlot_0);
            PlbUseWould(a, o);
            return true;
        }

        public class PlbRechargeHook
        {
            public bool RunHook() { return PlbMayCharge((InteractionInstance)(object)this) && RunOrig(); }  // EA's own route is then done at once
            public bool RunOrig() { return false; }
        }

        public class PlbQuickHook
        {
            public bool RunHook() { return PlbMayCharge((InteractionInstance)(object)this) && RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class PlbPedestalHook
        {
            public bool RouteHook(Sim actor, bool checkInUse)
            {
                ServoBotPedestal p = (ServoBotPedestal)(object)this;
                if (checkInUse && ShortcutOn("botstationinuse")) return PlbReach(actor, p, Slot.RoutingSlot_3);
                if (checkInUse) PlbUseWould(actor, p);
                return RouteOrig(actor, checkInUse);
            }
            public bool RouteOrig(Sim actor, bool checkInUse) { return false; }
        }

        // ---- newbotcredit -----------------------------------------------------------------------------------------------

        // The four steps EA's early return leaves out (the repro calls this one). EA's price.
        public static void PlbCredit(Sim builder, Sim bot)
        {
            if (builder == null || bot == null || bot.HasBeenDestroyed || bot.Household == null || bot.Household != builder.Household) return;
            PlbCount("newbotcredit", kPlbNew);
            if (!ShortcutOn("newbotcredit")) return;
            builder.ModifyFunds(-(int)sPlbCost.GetValue(null));
            BotBuildingSkill skill = builder.SkillManager.GetElement(SkillNames.BotBuilding) as BotBuildingSkill;
            if (skill != null && bot.SimDescription.TraitChipManager != null) bot.SimDescription.TraitChipManager.UpgradeNumTraitChips(skill.GetSimMaxAllowedUpgradeSlots());
            EventTracker.SendEvent(EventTypeId.kCreatedBot, builder, bot);
            if (skill != null) skill.OnBotCreated();
        }

        public class PlbNewHook
        {
            public bool RunHook()
            {
                bool done = RunOrig();
                if (done) return true;
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    InteractionInstance link = sPlbLink.GetValue(me) as InteractionInstance;  // set only after the bot has joined the household
                    if (link != null) PlbCredit(me.InstanceActor as Sim, link.InstanceActor as Sim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPlbNew + 2]++; }
                return false;
            }
            public bool RunOrig() { return false; }
        }

        // ---- soldbotgone ------------------------------------------------------------------------------------------------

        public class PlbSoldHook
        {
            public static void DisposeHook(object param)
            {
                Sim s = param as Sim;
                SimDescription d = s != null ? s.SimDescription : null;
                DisposeOrig(param);
                try
                {
                    if (d == null || d.Household != null || !d.IsValidDescription) return;
                    PlbCount("soldbotgone", kPlbSold);
                    if (ShortcutOn("soldbotgone")) d.Dispose();  // as BotMakingStation does with a bot that finds no room
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPlbSold + 2]++; }
            }
            public static void DisposeOrig(object param) { }
        }

        // ---- arenahorsenews ---------------------------------------------------------------------------------------------

        public class PlbNewsHook
        {
            // EA sends the event only when no player Sim has won: that answer is given for the call. StartCompetition clears it.
            public void EndHook()
            {
                bool sends = (ShowVenue.ShowTypes)sPlbShow.GetValue(this) != ShowVenue.ShowTypes.kNoShow && !(bool)sPlbWon.GetValue(this) && !(bool)sPlbComp.GetValue(this);
                bool on = ShortcutOn("arenahorsenews");
                if (sends) PlbCount("arenahorsenews", kPlbNews);
                if (sends && on) sPlbWon.SetValue(this, true);
                try { EndOrig(); }
                finally { if (sends && on) sPlbWon.SetValue(this, false); }
            }
            public void EndOrig() { }
        }
    }
}
