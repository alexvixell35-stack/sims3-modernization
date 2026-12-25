using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.UI;

namespace Ts3Fixes
{
    // Late Night bars, mixology and velvet ropes (docs/7901). Twelve switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each. Counters: would / fixed / errors.
    //   snackbowlslot       [67050-67052] the snack bowl of a professional bar stands where the drinks of the first stool go: it is destroyed.
    //   uniquedrinkcooldown [67053-67055] the cooldown of a custom drink counts from the last cooldown, not from now.
    //   drinkpractice       [67056-67058] mixing a known or custom drink never counts as practice, so its quality bonus stays at zero.
    //   customdrinklook     [67059-67061] a trip or a move drops the glass, colour and garnish of custom drinks.
    //   bartakeover         [67062-67064] taking over from a busy bartender, and a talk with one who leaves, use a bartender that is gone.
    //   barrefund           [67065-67067] pizza, cake and rounds are paid first and never paid back when the bartender fails.
    //   bribepaid           [67068-67070] a bribe the Sim could not pay counts as a bribe that worked.
    //   barstaffstay        [67071-67073] in the last hour the staff of a Late Night venue is sent out with the guests.
    //   ropesstaff          [67074-67076] a hired bartender, a firefighter or a police officer at work is stopped by velvet ropes.
    //   roundcount          [67077-67079] a round is paid for pets, toddlers and the bartender too.
    //   ropeoppfast         [67080-67082] every rope check builds the list of opportunity types again. Same answers. fixed = checks answered.
    //   bartableftover      [67083-67085] a party that opens a tab where an old one was never closed gets a script error.
    // 67086-67099 spare.
    public static partial class Fixes
    {
        const int kLnbBowl = 67050, kLnbCool = 67053, kLnbPractice = 67056, kLnbLook = 67059, kLnbTake = 67062, kLnbRefund = 67065, kLnbBribe = 67068,
            kLnbStaff = 67071, kLnbRopes = 67074, kLnbRound = 67077, kLnbOpp = 67080, kLnbTab = 67083;
        const BindingFlags kLnbAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const uint kLnbKeyGlass = 0x7E57D001u, kLnbKeyColor = 0x7E57D002u, kLnbKeyPick = 0x7E57D003u;
        static readonly Type sLnbBar = typeof(BarAdvanced), sLnbCustom = typeof(Bartending.CustomDrinkData), sLnbPlace = sLnbBar.GetNestedType("PlaceSnackBowl", kLnbAll),
            sLnbTalk = sLnbBar.GetNestedType("OrderConversation", kLnbAll), sLnbPizza = sLnbBar.GetNestedType("OrderPizza", kLnbAll), sLnbCake = sLnbBar.GetNestedType("OrderBirthdayCake", kLnbAll),
            sLnbRoundT = sLnbBar.GetNestedType("OrderRound", kLnbAll), sLnbHouse = sLnbBar.GetNestedType("ServeDrinksOnTheHouse", kLnbAll), sLnbIdle = sLnbBar.GetNestedType("IdleTend", kLnbAll);
        static readonly Type sLnbPlaceDef = sLnbPlace == null ? null : sLnbPlace.GetNestedType("Definition", kLnbAll);
        static readonly FieldInfo sLnbWhen = sLnbCustom.GetField("mTimeWhenAvailable", kLnbAll), sLnbMixed = sLnbCustom.GetField("mNumberOfTimesMixed", kLnbAll),
            sLnbKnown = typeof(Bartending).GetField("mNumberOfDataDrinksMade", kLnbAll), sLnbData = typeof(Bartending.Drink).GetField("mCustomData", kLnbAll),
            sLnbTender = sLnbBar.GetField("mBartender", kLnbAll),
            sLnbBribes = typeof(VelvetRopes).GetField("mBribeDictionary", kLnbAll), sLnbTabs = typeof(Bartending).GetField("sOpenBarTabs", kLnbAll);

        static bool LnbAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        static bool LnbHas(string sw, params MemberInfo[] m)
        {
            if (Array.IndexOf(m, null) < 0) return true;
            AppliedLog().Add(sw + ": a member of EA's class was not found, not patched");
            return false;
        }

        // ---- pure rules (rows in BarFixesChecks.cs) ----
        // the price of a round for the Sims who can drink, from EA's price for everybody in the room
        internal static int LnbRoundCost(int cost, int all, int drinkers) { return all <= 0 || drinkers >= all ? cost : (int)((long)cost * drinkers / all); }
        // may a service Sim on duty pass the ropes? EA's list of services that ignore door locks, and the hired bartender
        internal static bool LnbRopeService(ServiceType t)
        {
            return t == ServiceType.Firefighter || t == ServiceType.GrimReaper || t == ServiceType.Police || t == ServiceType.SocialWorkerChildProtection || t == ServiceType.Burglar
                || t == ServiceType.Repoman || t == ServiceType.Bartender;
        }

        static void ApplyBarFixes()
        {
            if (ShortcutOn("snackbowlslot") && LnbHas("snackbowlslot", sLnbPlace, sLnbPlaceDef))
            {
                Patch(typeof(BarProfessional), "GetPlateSlot", new Type[] { typeof(Slot) }, typeof(LnbSlotHook), "SlotHook", "SlotOrig");
                Patch(typeof(PoolBar), "GetPlateSlot", new Type[] { typeof(Slot) }, typeof(LnbPoolSlotHook), "SlotHook", "SlotOrig");
                Patch(sLnbPlaceDef, "Test", new Type[] { typeof(Sim), sLnbBar, typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(LnbPlaceTestHook), "TestHook", "TestOrig");
                Patch(sLnbPlace, "Run", Type.EmptyTypes, typeof(LnbPlaceHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("uniquedrinkcooldown") && LnbHas("uniquedrinkcooldown", sLnbWhen))
                Patch(sLnbCustom, "Use", Type.EmptyTypes, typeof(LnbUseHook), "UseHook", "UseOrig");
            if (ShortcutOn("drinkpractice") && LnbHas("drinkpractice", sLnbMixed, sLnbKnown, sLnbData))
            {
                Patch(typeof(Bartending), "OnMixedDrink", new Type[] { typeof(Bartending.Drink) }, typeof(LnbMixHook), "MixHook", "MixOrig");
                Patch(sLnbCustom, "Use", Type.EmptyTypes, typeof(LnbServedHook), "UseHook", "UseOrig");
            }
            if (ShortcutOn("customdrinklook"))
            {
                Patch(sLnbCustom, "ExportContent", new Type[] { typeof(IPropertyStreamWriter) }, typeof(LnbLookHook), "ExportHook", "ExportOrig");
                Patch(sLnbCustom, "ImportContent", new Type[] { typeof(IPropertyStreamReader) }, typeof(LnbLookHook), "ImportHook", "ImportOrig");
            }
            if (ShortcutOn("bartakeover") && LnbHas("bartakeover", sLnbIdle, sLnbTender, sLnbTalk))
            {
                Patch(typeof(BarProfessional), "RunWaitingLogic", new Type[] { typeof(Sim), typeof(bool) }, typeof(LnbWaitHook), "WaitHook", "WaitOrig");
                Patch(sLnbTalk, "RunBehavior", Type.EmptyTypes, typeof(LnbTalkHook), "TalkHook", "TalkOrig");
                Patch(sLnbTalk, "RunOrderBehavior", Type.EmptyTypes, typeof(LnbTalkHook), "OrderHook", "OrderOrig");
            }
            if (ShortcutOn("barrefund") && LnbHas("barrefund", sLnbPizza, sLnbCake, sLnbRoundT, sLnbHouse))
            {
                Patch(sLnbPizza, "RunOrderBehavior", Type.EmptyTypes, typeof(LnbPayHook), "PizzaHook", "PizzaOrig");
                Patch(sLnbCake, "RunOrderBehavior", Type.EmptyTypes, typeof(LnbPayHook), "CakeHook", "CakeOrig");
                Patch(sLnbRoundT, "RunOrderBehavior", Type.EmptyTypes, typeof(LnbPayHook), "RoundHook", "RoundOrig");
                Patch(typeof(BarAdvanced.BarInteraction), "RunFailureBehaviorBase", new Type[] { typeof(Sim) }, typeof(LnbFailHook), "FailHook", "FailOrig");
                Patch(sLnbBar, "CreateFirstRoundOfDrinks", null, typeof(LnbHouseHook), "FirstHook", "FirstOrig");
            }
            if (ShortcutOn("bribepaid") && LnbHas("bribepaid", sLnbBribes))
                Patch(typeof(SocialCallback), "BouncerBribeSuccess", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(LnbBribeHook), "BribeHook", "BribeOrig");
            if (ShortcutOn("barstaffstay"))
            {
                Patch(typeof(Bartending.BartendingVenueHelper), "RemindVenueNpcGuestsToLeave", Type.EmptyTypes, typeof(LnbRemindHook), "RemindHook", "RemindOrig");
                Patch(typeof(Bartending.BartendingVenueHelper), "MakeSimLeaveVenueIfNecessary", new Type[] { typeof(Sim), typeof(Lot) }, typeof(LnbLeaveHook), "LeaveHook", "LeaveOrig");
            }
            if (ShortcutOn("ropesstaff")) Patch(typeof(VelvetRopes), "CanSimEnter", new Type[] { typeof(SimDescription), typeof(bool) }, typeof(LnbEnterHook), "EnterHook", "EnterOrig");
            if (ShortcutOn("roundcount"))
                Patch(typeof(Bartending), "GetCostForRoundOfDrinks", new Type[] { typeof(Sim), typeof(IBarAdvanced), typeof(int).MakeByRefType() }, typeof(LnbCostHook), "CostHook", "CostOrig");
            if (ShortcutOn("ropeoppfast")) Patch(typeof(VelvetRopes), "IsOpportunityActivatedOnLot", new Type[] { typeof(SimDescription) }, typeof(LnbOppHook), "OppHook", "OppOrig");
            if (ShortcutOn("bartableftover") && LnbHas("bartableftover", sLnbTabs)) Patch(typeof(Bartending), "OpenTab", new Type[] { typeof(Party) }, typeof(LnbTabHook), "OpenHook", "OpenOrig");
        }

        // ---- snackbowlslot ----
        static readonly Slot[] kLnbPlates = { Slot.ContainmentSlot_1, Slot.ContainmentSlot_2 };
        // The bartender destroys whatever stands in the plate slot of a customer. All parties ask this method for the slot, so they agree.
        static Slot LnbPlate(BarAdvanced bar, Slot s)
        {
            if (s != bar.SlotSnackBowl || !(bar.GetContainedObject(s) is ISnackBowl) || !LnbAct("snackbowlslot", kLnbBowl)) return s;
            foreach (Slot o in kLnbPlates) if (bar.GetContainedObject(o) == null) return o;
            return kLnbPlates[0];
        }
        public class LnbSlotHook
        {
            public Slot SlotHook(Slot seat) { return LnbPlate((BarAdvanced)(object)this, SlotOrig(seat)); }
            public Slot SlotOrig(Slot seat) { return Slot.None; }
        }
        public class LnbPoolSlotHook
        {
            public Slot SlotHook(Slot seat) { return LnbPlate((BarAdvanced)(object)this, SlotOrig(seat)); }
            public Slot SlotOrig(Slot seat) { return Slot.None; }
        }
        public class LnbPlaceTestHook
        {
            public bool TestHook(Sim a, BarAdvanced bar, bool auto, ref GreyedOutTooltipCallback tip)
            {
                // the test of EA's basic bar: the place must be free, not only free of bowls
                return TestOrig(a, bar, auto, ref tip) && (bar.GetContainedObject(bar.SlotSnackBowl) == null || !LnbAct("snackbowlslot", kLnbBowl));
            }
            public bool TestOrig(Sim a, BarAdvanced bar, bool auto, ref GreyedOutTooltipCallback tip) { return false; }
        }
        public class LnbPlaceHook
        {
            public bool RunHook()
            {
                BarAdvanced bar = ((InteractionInstance)(object)this).Target as BarAdvanced;
                // a drink was put there while the menu was open: EA takes the money and the bowl finds no place
                if (bar != null && bar.GetContainedObject(bar.SlotSnackBowl) != null && LnbAct("snackbowlslot", kLnbBowl)) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }

        // ---- uniquedrinkcooldown ----
        public class LnbUseHook
        {
            public void UseHook()
            {
                object me = this;
                DateAndTime now = SimClock.CurrentTime();
                if ((DateAndTime)sLnbWhen.GetValue(me) < now && LnbAct("uniquedrinkcooldown", kLnbCool)) sLnbWhen.SetValue(me, now);  // EA adds the cooldown to this
                UseOrig();
            }
            public void UseOrig() { }
        }

        // ---- drinkpractice ----
        static object sLnbServed;  // the custom drink a bartender serves right now: EA has counted it already
        public class LnbServedHook
        {
            public void UseHook() { sLnbServed = this; UseOrig(); }
            public void UseOrig() { }
        }
        public class LnbMixHook
        {
            public void MixHook(Bartending.Drink drink)
            {
                Bartending me = (Bartending)(object)this;
                PairedListDictionary<string, int> made = drink != null && drink.IsDataDrink ? (PairedListDictionary<string, int>)sLnbKnown.GetValue(me) : null;
                bool known = made != null && made.ContainsKey(drink.DataKey);
                Bartending.CustomDrinkData own = drink == null ? null : (Bartending.CustomDrinkData)sLnbData.GetValue(drink);
                MixOrig(drink);
                if (known && LnbAct("drinkpractice", kLnbPractice)) made[drink.DataKey]++;
                if (own != null && !own.IsResortDrink)
                {
                    if (ReferenceEquals(own, sLnbServed)) sLnbServed = null;
                    else if (LnbAct("drinkpractice", kLnbPractice)) sLnbMixed.SetValue(own, own.NumberOfTimesMixed + 1);
                }
            }
            public void MixOrig(Bartending.Drink drink) { }
        }

        // ---- customdrinklook ----
        static object LnbMood(string method, Bartending.DrinkMood mood) { return typeof(Bartending).GetMethod(method, kLnbAll).Invoke(null, new object[] { mood }); }
        public class LnbLookHook
        {
            public void ExportHook(IPropertyStreamWriter w)
            {
                ExportOrig(w);
                if (!ShortcutOn("customdrinklook")) return;
                Bartending.CustomDrinkData me = (Bartending.CustomDrinkData)(object)this;
                w.WriteInt32(kLnbKeyGlass, (int)me.Glass);
                w.WriteInt32(kLnbKeyColor, (int)me.Color);
                w.WriteInt32(kLnbKeyPick, (int)me.Pick);
            }
            public void ExportOrig(IPropertyStreamWriter w) { }

            public void ImportHook(IPropertyStreamReader r)
            {
                ImportOrig(r);
                Bartending.CustomDrinkData me = (Bartending.CustomDrinkData)(object)this;
                int glass, color, pick;
                r.ReadInt32(kLnbKeyGlass, out glass, -1);
                r.ReadInt32(kLnbKeyColor, out color, -1);
                r.ReadInt32(kLnbKeyPick, out pick, -1);
                bool ours = Enum.IsDefined(typeof(Bartending.DrinkGlass), glass) && Enum.IsDefined(typeof(Bartending.DrinkColor), color) && Enum.IsDefined(typeof(Bartending.DrinkPick), pick);
                bool mood = !ours && Bartending.IsMood(me.Mood);
                if (!ours && !mood || !LnbAct("customdrinklook", kLnbLook)) return;
                // exported before this fix: the look of a mood drink is known from its mood, as in EA's constructor
                me.Glass = ours ? (Bartending.DrinkGlass)glass : (Bartending.DrinkGlass)LnbMood("GetGlassForMood", me.Mood);
                me.Color = ours ? (Bartending.DrinkColor)color : (Bartending.DrinkColor)LnbMood("GetColorForMood", me.Mood);
                me.Pick = ours ? (Bartending.DrinkPick)pick : (Bartending.DrinkPick)LnbMood("GetPickForMood", me.Mood);
            }
            public void ImportOrig(IPropertyStreamReader r) { }
        }

        // ---- bartakeover ----
        static Sim LnbTender(BarAdvanced bar) { return (Sim)sLnbTender.GetValue(bar); }
        public class LnbWaitHook
        {
            public bool WaitHook(Sim actor, bool route)
            {
                BarAdvanced bar = (BarAdvanced)(object)this;
                Sim was = LnbTender(bar), t;
                bool on = ShortcutOn("bartakeover");
                // EA's wait, with the bartender read once per pass; EA's own loop then has nothing left to wait for
                while (on && (t = LnbTender(bar)) != null && t.CurrentInteraction != null && !sLnbIdle.IsInstanceOfType(t.CurrentInteraction))
                {
                    actor.LoopIdle();
                    Simulator.Sleep(0u);
                    if (actor.HasExitReason()) return false;
                }
                if (on)
                {
                    if (was != null && LnbTender(bar) == null) PatchCounters()[kLnbTake + 1]++;
                    return WaitOrig(actor, route);
                }
                try { return WaitOrig(actor, route); }
                catch (NullReferenceException) { PatchCounters()[kLnbTake]++; throw; }
            }
            public bool WaitOrig(Sim actor, bool route) { return false; }
        }
        static readonly Dictionary<object, Sim> sLnbTalks = new Dictionary<object, Sim>();  // who the guest talks to
        public class LnbTalkHook
        {
            public bool OrderHook()
            {
                InteractionInstance link = ((InteractionInstance)(object)this).LinkedInteractionInstance;
                if (sLnbTalks.Count > 32) sLnbTalks.Clear();
                if (link != null) sLnbTalks[this] = link.InstanceActor;
                return OrderOrig();
            }
            public bool OrderOrig() { return false; }

            public bool TalkHook()
            {
                BarAdvanced bar = ((InteractionInstance)(object)this).Target as BarAdvanced;
                Sim talked;
                if (sLnbTalks.TryGetValue(this, out talked)) sLnbTalks.Remove(this);
                if (bar == null || LnbTender(bar) != null || talked == null || talked.HasBeenDestroyed || !LnbAct("bartakeover", kLnbTake)) return TalkOrig();
                // the bartender left as the talk ended: EA reads the Sim from the bar
                sLnbTender.SetValue(bar, talked);
                try { return TalkOrig(); }
                finally { if (LnbTender(bar) == talked) sLnbTender.SetValue(bar, null); }
            }
            public bool TalkOrig() { return false; }
        }

        // ---- barrefund ----
        class LnbBill { public int Paid; public bool Tab; }
        static readonly Dictionary<object, LnbBill> sLnbBills = new Dictionary<object, LnbBill>();
        delegate bool LnbOrderFn();
        static bool LnbPay(BarAdvanced.BarInteraction i, LnbOrderFn ea)
        {
            Sim s = i.Actor;
            Lot lot = i.Target.LotCurrent;
            bool tab = Bartending.HasTabOpen(s, lot);
            int before = tab ? Bartending.GetTabAmount(lot) : s.FamilyFunds;
            if (!ea()) return false;
            LnbBill b = new LnbBill();
            int after = tab ? Bartending.GetTabAmount(lot) : s.FamilyFunds;
            b.Paid = tab ? after - before : before - after;
            b.Tab = tab;
            if (sLnbBills.Count > 32) sLnbBills.Clear();  // orders that went well are not taken out one by one
            if (b.Paid > 0) sLnbBills[i] = b;
            return true;
        }
        public class LnbPayHook
        {
            public bool PizzaHook() { return LnbPay((BarAdvanced.BarInteraction)(object)this, PizzaOrig); }
            public bool PizzaOrig() { return false; }
            public bool CakeHook() { return LnbPay((BarAdvanced.BarInteraction)(object)this, CakeOrig); }
            public bool CakeOrig() { return false; }
            public bool RoundHook() { return LnbPay((BarAdvanced.BarInteraction)(object)this, RoundOrig); }
            public bool RoundOrig() { return false; }
        }
        public class LnbFailHook
        {
            public void FailHook(Sim bartender)
            {
                BarAdvanced.BarInteraction me = (BarAdvanced.BarInteraction)(object)this;
                LnbBill b;
                if (sLnbBills.TryGetValue(me, out b))
                {
                    sLnbBills.Remove(me);
                    // delivered all the same: the bartender is done, only the wait for him was cut short
                    bool served = bartender != null && !bartender.HasBeenDestroyed && bartender.SynchronizationLevel >= Sim.SyncLevel.Completed && bartender.SynchronizationTarget == me.Actor;
                    if (!served && LnbAct("barrefund", kLnbRefund))
                    {
                        if (b.Tab) Bartending.AddToTab(me.Target.LotCurrent, -b.Paid);
                        else me.Actor.ModifyFunds(b.Paid);
                    }
                }
                FailOrig(bartender);
            }
            public void FailOrig(Sim bartender) { }
        }
        public class LnbHouseHook
        {
            public bool FirstHook(Sim actor, Delegate make, int drinks, out IGameObject tray)
            {
                // ServeDrinksOnTheHouse has paid this price a moment ago
                int n, cost = sLnbHouse.IsInstanceOfType(actor.CurrentInteraction) ? Bartending.GetCostForRoundOfDrinks(actor, (IBarAdvanced)(object)this, out n) : 0;
                bool ok = FirstOrig(actor, make, drinks, out tray);
                if (!ok && cost > 0 && LnbAct("barrefund", kLnbRefund)) actor.ModifyFunds(cost);
                return ok;
            }
            public bool FirstOrig(Sim actor, Delegate make, int drinks, out IGameObject tray) { tray = null; return false; }
        }

        // ---- bribepaid ----
        static int LnbBribePrice(int level)
        {
            string f = level == 1 ? "kBribeAmountLow" : level == 2 ? "kBribeAmountMedium" : level == 3 ? "kBribeAmountHigh" : null;
            return f == null ? 0 : Convert.ToInt32(typeof(VelvetRopes).GetField(f, kLnbAll).GetValue(null));
        }
        public class LnbBribeHook
        {
            public static void BribeHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                Role role = target.SimDescription.AssignedRole;
                VelvetRopes ropes = role != null && role.Type == Role.RoleType.Bouncer && role.IsActive ? role.RoleGivingObject as VelvetRopes : null;
                System.Collections.IDictionary bribes = ropes == null ? null : (System.Collections.IDictionary)sLnbBribes.GetValue(ropes);
                ulong id = actor.SimDescription.SimDescriptionId;
                object level = bribes == null || !bribes.Contains(id) ? null : bribes[id];  // the game's Mono throws for a missing key
                if (bribes != null && (level == null || actor.FamilyFunds < LnbBribePrice(Convert.ToInt32(level))) && LnbAct("bribepaid", kLnbBribe))
                {
                    // EA's branch for "no money", without the event of a bribe that worked
                    actor.ShowTNSIfSelectable(Localization.LocalizeString(actor.IsFemale, "Gameplay/Objects/Miscellaneous/VelvetRopes:BribeNoMoney", actor), StyledNotification.NotificationStyle.kSimTalking, target.ObjectId, actor.ObjectId);
                    return;
                }
                BribeOrig(actor, target, interaction, topic, i);
            }
            public static void BribeOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- barstaffstay ----
        static bool sLnbReminding;
        public class LnbRemindHook
        {
            public void RemindHook()
            {
                sLnbReminding = true;
                try { RemindOrig(); }
                finally { sLnbReminding = false; }
            }
            public void RemindOrig() { }
        }
        public class LnbLeaveHook
        {
            public static bool LeaveHook(Sim s, Lot lot)
            {
                // the hourly part only, as in EA's later VenueFlowUtility; at closing time everybody goes
                if (sLnbReminding && s.SimDescription.HasActiveRole && !Bartending.IsActiveBarVenueRole(s) && LnbAct("barstaffstay", kLnbStaff)) return false;
                return LeaveOrig(s, lot);
            }
            public static bool LeaveOrig(Sim s, Lot lot) { return false; }
        }

        // ---- ropesstaff ----
        public class LnbEnterHook
        {
            public bool EnterHook(SimDescription d, bool exiting)
            {
                if (EnterOrig(d, exiting)) return true;
                if (d.IsHorse || d.CreatedSim == null || d.Service == null || !LnbRopeService(d.Service.ServiceType)) return false;
                Lot here = ((VelvetRopes)(object)this).LotCurrent;
                foreach (Situation job in d.CreatedSim.Autonomy.SituationComponent.Situations)
                    if (job.Lot == here) return LnbAct("ropesstaff", kLnbRopes);
                return false;
            }
            public bool EnterOrig(SimDescription d, bool exiting) { return false; }
        }

        // ---- roundcount ----
        public class LnbCostHook
        {
            public static int CostHook(Sim sim, IBarAdvanced bar, out int drinks)
            {
                int cost = CostOrig(sim, bar, out drinks);
                BarAdvanced b = bar as BarAdvanced;
                Sim tender = b == null ? null : LnbTender(b);
                int no = 0;
                foreach (Sim s in bar.LotCurrent.GetSims())
                    if ((!s.IsHuman || s.SimDescription.ToddlerOrBelow || s == tender && s != sim) && Lot.AreInSameRoom(bar, s)) no++;
                if (no <= 0 || no >= drinks || !LnbAct("roundcount", kLnbRound)) return cost;
                cost = LnbRoundCost(cost, drinks, drinks - no);
                drinks -= no;
                return cost;
            }
            public static int CostOrig(Sim sim, IBarAdvanced bar, out int drinks) { drinks = 0; return 0; }
        }

        // ---- ropeoppfast ----
        static OpportunityCategory[] sLnbCategories;
        public class LnbOppHook
        {
            public bool OppHook(SimDescription d)
            {
                if (!LnbAct("ropeoppfast", kLnbOpp)) return OppOrig(d);
                OpportunityManager m = d.CreatedSim.OpportunityManager;
                if (m == null) return false;
                if (sLnbCategories == null) sLnbCategories = (OpportunityCategory[])Enum.GetValues(typeof(OpportunityCategory));
                Lot here = ((VelvetRopes)(object)this).LotCurrent;
                if (here == null) return OppOrig(d);
                foreach (OpportunityCategory c in sLnbCategories)
                {
                    Opportunity o = m.GetActiveOpportunity(c);
                    if (o != null && (o.TargetObject == here || o.SourceObject == here)) return true;
                }
                return false;
            }
            public bool OppOrig(SimDescription d) { return false; }
        }

        // ---- bartableftover ----
        public class LnbTabHook
        {
            public static void OpenHook(Party party)
            {
                PairedListDictionary<ulong, Pair<Party, int>> tabs = (PairedListDictionary<ulong, Pair<Party, int>>)sLnbTabs.GetValue(null);
                // the old host pays, as when the venue closes
                if (tabs != null && tabs.ContainsKey(party.Lot.LotId) && LnbAct("bartableftover", kLnbTab)) Bartending.CloseTab(party.Lot);
                OpenOrig(party);
            }
            public static void OpenOrig(Party party) { }
        }
    }
}
