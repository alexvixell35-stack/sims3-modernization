using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // Meals in restaurants, at the bistro tables and at the store's industrial oven (docs/12259). No tuning value changes, no numbers of
    // our own. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   bistrochefloop     [115460-115462] ON   a guest who cancelled no longer keeps the chef of the industrial oven busy
    //   eatoutsidenotable  [115463-115465] ON   who finds no free table at the bistro eats standing and pays
    //   reviewgroupmeal    [115466-115468] ON   only an ordered review of a journalist counts as one
    //   dinerfreefunds     [115469-115471] ON   the price really asked decides whether a Sim can afford a restaurant
    //   bistrolastorder    [115472-115474] OFF  the chef serves the orders he has taken before he goes home
    public static partial class Fixes
    {
        const int kDnrLoop = 115460, kDnrStand = 115463, kDnrReview = 115466, kDnrPrice = 115469, kDnrLast = 115472;
        const BindingFlags kDnrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). DnrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool DnrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void DnrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool DnrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        delegate void DnrChargeFn(Restaurant target, Sim s);
        static readonly Type sDnrOut = typeof(Bistro).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatOutside"), sDnrOutDef = sDnrOut == null ? null : sDnrOut.GetNestedType("EatOutsideDefinition", kDnrAll);
        static readonly FieldInfo sDnrParty = sDnrOut == null ? null : sDnrOut.GetField("Followers", kDnrAll), sDnrKind = typeof(EatHere).BaseType.GetField("mEatingType", kDnrAll);
        static readonly MethodInfo sDnrCharge = sDnrOut == null ? null : sDnrOut.GetMethod("ChargeForMeal", kDnrAll);
        static readonly Type sDnrIdle = typeof(IndustrialOven).GetNestedType("PostureIdle", kDnrAll), sDnrServe = typeof(IndustrialOven).GetNestedType("ServeFood", kDnrAll);
        static readonly FieldInfo sDnrServeDef = sDnrServe == null ? null : sDnrServe.GetField("Singleton", kDnrAll), sDnrChef = typeof(IndustrialOven).GetField("mPreferredChef", kDnrAll),
            sDnrFrom = typeof(IndustrialOven).GetField("mOvenHoursStart", kDnrAll), sDnrTo = typeof(IndustrialOven).GetField("mOvenHoursEnd", kDnrAll), sDnrEarly = typeof(IndustrialOven).GetField("kChefHoursBeforeWorkToHeadToWork", kDnrAll);

        static void ApplyEatoutMeals()
        {
            if (ShortcutOn("bistrochefloop"))
                Patch(typeof(IndustrialOven), "PeopleWaitingForFood", new Type[] { typeof(Sim) }, typeof(DnrWaitHook), "WaitHook", "WaitOrig");
            if (ShortcutOn("eatoutsidenotable") && DnrHave("eatoutsidenotable", sDnrParty, "EatOutside.Followers") && DnrHave("eatoutsidenotable", sDnrCharge, "EatOutside.ChargeForMeal"))
                Patch(sDnrOut, "Run", Type.EmptyTypes, typeof(DnrStandHook), "RunHook", "RunOrig");
            if (ShortcutOn("reviewgroupmeal") && DnrHave("reviewgroupmeal", sDnrKind, "RestaurantInteraction.mEatingType"))
                Patch(typeof(EatHere), "InRabbitHole", Type.EmptyTypes, typeof(DnrReviewHook), "InsideHook", "InsideOrig");
            if (ShortcutOn("dinerfreefunds") && DnrHave("dinerfreefunds", sDnrOutDef, "EatOutside+EatOutsideDefinition"))
            {
                Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
                Patch(sDnrOutDef, "Test", new Type[] { typeof(Sim), typeof(Bistro), typeof(bool), tip }, typeof(DnrOutsideHook), "TestHook", "TestOrig");
                Patch(typeof(Restaurant), "CanEatHere", new Type[] { typeof(Sim), typeof(int), typeof(Restaurant.EatType), tip }, typeof(DnrPriceHook), "CanHook", "CanOrig");
            }
            if (ShortcutOn("bistrolastorder") && DnrHave("bistrolastorder", sDnrIdle, "IndustrialOven+PostureIdle") && DnrHave("bistrolastorder", sDnrServeDef, "IndustrialOven+ServeFood.Singleton") && DnrHave("bistrolastorder", sDnrChef, "IndustrialOven.mPreferredChef")
                && DnrHave("bistrolastorder", sDnrFrom, "IndustrialOven.mOvenHoursStart") && DnrHave("bistrolastorder", sDnrTo, "IndustrialOven.mOvenHoursEnd") && DnrHave("bistrolastorder", sDnrEarly, "IndustrialOven.kChefHoursBeforeWorkToHeadToWork"))
                Patch(sDnrIdle, "Run", Type.EmptyTypes, typeof(DnrLastHook), "RunHook", "RunOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does this menu wait for its food? EA asks only for the chef's mark.
        internal static bool DnrWaits(bool marked, IndustrialOven.Menu.OrderingState state) { return marked && state == IndustrialOven.Menu.OrderingState.WaitingForFood; }

        // What kind of meal it is, from what was ordered and who is with the Sim.
        internal static Restaurant.EatType DnrMeal(Restaurant.EatType now, Restaurant.EatType ordered, bool company)
        {
            return now != Restaurant.EatType.Review || ordered == Restaurant.EatType.Review ? now : company ? Restaurant.EatType.WithOthers : Restaurant.EatType.Alone;
        }

        // Was the Sim turned away only because the full price was asked for?
        internal static bool DnrAffords(int funds, int full, int asked) { return funds < full && funds >= asked; }

        // Does the chef serve once more before he goes home? tried: this very menu was tried after closing time already.
        internal static bool DnrServes(bool closed, bool canStay, bool waiting, bool tried) { return closed && canStay && waiting && !tried; }

        // ---- bistrochefloop ------------------------------------------------------------------------------------------------
        // EA asks this only when the chef is idle or serving, so a guest who is still deciding and has his mark was left behind by an
        // order round that broke off. The mark goes, and the chef's next round asks that guest.

        static int DnrRelease(IndustrialOven oven, Sim chef)
        {
            int n = 0;
            foreach (IndustrialOven.Menu m in oven.LotCurrent.GetObjects<IndustrialOven.Menu>())
                if (m != null && m.mServingChefSimId == chef.SimDescription.SimDescriptionId && m.mOrderingState == IndustrialOven.Menu.OrderingState.Deciding) { m.mServingChefSimId = 0uL; n++; }
            return n;
        }

        public class DnrWaitHook
        {
            public IndustrialOven.Menu WaitHook(Sim actor)
            {
                IndustrialOven.Menu m = WaitOrig(actor);
                try
                {
                    if (m == null || m.mOrderingState != IndustrialOven.Menu.OrderingState.Deciding || !DnrTry("bistrochefloop", kDnrLoop)) return m;
                    int n = DnrRelease((IndustrialOven)(object)this, actor);
                    m = WaitOrig(actor);
                    DnrDone(n > 0 && (m == null || m.mOrderingState != IndustrialOven.Menu.OrderingState.Deciding), kDnrLoop);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnrLoop + 2]++; }
                return m;
            }
            public IndustrialOven.Menu WaitOrig(Sim actor) { return null; }
        }

        // ---- eatoutsidenotable ---------------------------------------------------------------------------------------------
        // EA's Run puts the Sim himself into the party right before the seats are given out. Who still holds a plate afterwards and has no
        // order for it got no seat. He gets EA's orders for a seated guest without the seat; EatHeldFood walks a standing Sim a few steps
        // away first. The hook is on Run, not on SitAndEatAtTables, which eatoutsideevents (docs/9704) replaces.

        static bool DnrServed(Sim s, IGameObject food)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i != null && i.Target == food) return true;
            return false;
        }

        public class DnrStandHook
        {
            public bool RunHook()
            {
                bool r = RunOrig();
                try
                {
                    InteractionInstance me = (InteractionInstance)(object)this;
                    Sim lead = me.InstanceActor;
                    Bistro bistro = me.Target as Bistro;
                    List<Sim> party = sDnrParty.GetValue(this) as List<Sim>;
                    if (lead == null || bistro == null || party == null || !party.Contains(lead)) return r;  // it ended before the meal
                    List<Sim> left = new List<Sim>();
                    foreach (Sim s in party)
                    {
                        IFoodContainer f = s == null || s.HasBeenDestroyed ? null : s.GetObjectInRightHand() as IFoodContainer;
                        if (f != null && !DnrServed(s, f)) left.Add(s);
                    }
                    if (left.Count == 0 || !DnrTry("eatoutsidenotable", kDnrStand)) return r;
                    DnrChargeFn charge = (DnrChargeFn)Bind(typeof(DnrChargeFn), null, sDnrCharge);
                    bool leadEats = false, all = true;
                    List<Sim> eating = new List<Sim>();
                    foreach (Sim s in left)
                    {
                        IGameObject f = s.GetObjectInRightHand();
                        if (s.InteractionQueue.PushAsContinuation(EatHeldFood.Singleton, f, true) == null) { all = false; continue; }
                        s.InteractionQueue.PushAsContinuation(FinishEatingOutside.Singleton, f, true);
                        charge(bistro, s);
                        EventTracker.SendEvent(EventTypeId.kAteAtRestaurant, s, bistro);
                        if (s == lead) leadEats = true; else eating.Add(s);
                    }
                    if (leadEats && eating.Count > 0)
                    {
                        EventTracker.SendEvent(EventTypeId.kAteAtRestaurantWithOthers, lead, bistro);
                        foreach (Sim s in eating) EventTracker.SendEvent(EventTypeId.kAteAtRestaurantWithSim, lead, s);
                    }
                    DnrDone(all, kDnrStand);
                    return r || leadEats;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnrStand + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- reviewgroupmeal -----------------------------------------------------------------------------------------------
        // On the way in EA turns "with others" without picked Sims into a review for every journalist. In a date or a group nobody is ever
        // picked: the company comes from the situation. Here, before the meal, the order decides again.

        public class DnrReviewHook
        {
            public bool InsideHook()
            {
                try
                {
                    EatHere i = (EatHere)(object)this;
                    EatHere.Definition d = i.InteractionDefinition as EatHere.Definition;
                    Restaurant.EatType now = (Restaurant.EatType)sDnrKind.GetValue(this);
                    if (d != null)
                    {
                        Restaurant.EatType meal = DnrMeal(now, d.EatingType, i.SimFollowers != null && i.SimFollowers.Count > 0);
                        if (meal != now && DnrTry("reviewgroupmeal", kDnrReview))
                        {
                            sDnrKind.SetValue(this, meal);
                            DnrDone((Restaurant.EatType)sDnrKind.GetValue(this) == meal, kDnrReview);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnrReview + 2]++; }
                return InsideOrig();
            }
            public bool InsideOrig() { return false; }
        }

        // ---- dinerfreefunds -----------------------------------------------------------------------------------------------
        // The orders for a meal and for drinks inside ask with the full price; the order for a meal outside asks with the reduced one, which
        // must not be reduced twice.

        static bool sDnrReduced;

        public class DnrOutsideHook
        {
            public bool TestHook(Sim a, Bistro target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool was = sDnrReduced;
                sDnrReduced = true;
                try { return TestOrig(a, target, isAutonomous, ref tip); }
                finally { sDnrReduced = was; }
            }
            public bool TestOrig(Sim a, Bistro target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class DnrPriceHook
        {
            public bool CanHook(Sim a, int cost, Restaurant.EatType kind, ref GreyedOutTooltipCallback tip)
            {
                GreyedOutTooltipCallback before = tip;
                bool r = CanOrig(a, cost, kind, ref tip);
                try
                {
                    if (r || sDnrReduced || a == null || a.Household == null || a.FamilyFunds >= cost) return r;
                    Restaurant me = (Restaurant)(object)this;
                    int asked = kind == Restaurant.EatType.WithOthers ? me.GetCostForGroup(a, cost) : me.GetCostForSim(a, cost);  // as in the menu text
                    if (!DnrAffords(a.FamilyFunds, cost, asked)) return r;
                    GreyedOutTooltipCallback again = before;
                    if (!CanOrig(a, asked, kind, ref again) || !DnrTry("dinerfreefunds", kDnrPrice)) return r;  // closed, or nobody to eat with
                    tip = again;
                    DnrDone(true, kDnrPrice);
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnrPrice + 2]++; }
                return r;
            }
            public bool CanOrig(Sim a, int cost, Restaurant.EatType kind, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- bistrolastorder ----------------------------------------------------------------------------------------------
        // After closing time EA's idle order sends the chef home, and every guest who waits is cancelled. Here he serves the orders he has
        // taken first. A menu he could not reach is not tried again, so he can't be kept there.

        static readonly Dictionary<ulong, ObjectGuid> sDnrTried = new Dictionary<ulong, ObjectGuid>();

        public class DnrLastHook
        {
            public bool RunHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim chef = i.InstanceActor;
                    IndustrialOven oven = i.Target as IndustrialOven;
                    if (chef != null && oven != null && oven.LotCurrent != null)
                    {
                        oven.RetestHoursOfOperation();
                        ulong id = chef.SimDescription.SimDescriptionId;
                        bool closed = !SimClock.IsTimeBetweenTimes((float)sDnrFrom.GetValue(oven) - (float)sDnrEarly.GetValue(null), (float)sDnrTo.GetValue(oven));  // EA's own test
                        bool stay = oven.LotCurrent.FireManager.FireCount == 0 && id == (ulong)sDnrChef.GetValue(oven) && oven.InWorld && !oven.InInventory && chef.Posture is IndustrialOven.DoingChefStuffPosture;
                        IndustrialOven.Menu menu = null;
                        if (closed && stay)
                            foreach (IndustrialOven.Menu m in oven.LotCurrent.GetObjects<IndustrialOven.Menu>())
                                if (m != null && DnrWaits(m.mServingChefSimId == id, m.mOrderingState)) { menu = m; break; }
                        ObjectGuid last;
                        if (!DnrServes(closed, stay, menu != null, menu != null && sDnrTried.TryGetValue(id, out last) && last == menu.ObjectId)) sDnrTried.Remove(id);
                        else if (DnrTry("bistrolastorder", kDnrLast))
                        {
                            DnrRelease(oven, chef);  // a guest left behind is not served, and must not be taken for one who waits
                            chef.Motives.MaxEverything();  // as EA does each time he is idle
                            bool pushed = i.TryPushAsContinuation((InteractionDefinition)sDnrServeDef.GetValue(null));
                            DnrDone(pushed, kDnrLast);
                            if (pushed) { sDnrTried[id] = menu.ObjectId; return true; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kDnrLast + 2]++; }
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }
    }
}
