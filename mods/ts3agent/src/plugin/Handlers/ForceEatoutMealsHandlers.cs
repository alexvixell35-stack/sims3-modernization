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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;
using Sims3.Store.Objects;

namespace Ts3Agent
{
    // Forced repros for docs/12259 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test Sims are NPCs. eatoutsidenotable plays EA's own order at a real bistro; the others call EA's method with the state of the case.
    public static partial class Handlers
    {
        static void RegisterForceEatoutMeals()
        {
            Dispatcher.Register("bistrochefloop_force", delegate (Args a) { return FdnrRun(a, 0); });
            Dispatcher.Register("eatoutsidenotable_force", delegate (Args a) { return FdnrRun(a, 1); });
            Dispatcher.Register("reviewgroupmeal_force", delegate (Args a) { return FdnrRun(a, 2); });
            Dispatcher.Register("dinerfreefunds_force", delegate (Args a) { return FdnrRun(a, 3); });
        }

        static readonly string[] kFdnrSwitch = { "bistrochefloop", "eatoutsidenotable", "reviewgroupmeal", "dinerfreefunds" };
        static readonly int[] kFdnrWould = { 115460, 115463, 115466, 115469 };
        const BindingFlags kFdnrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFdnrBase;
        static bool sFdnrSet, sFdnrBad;
        static string sFdnrLine;
        static readonly Sim[] sFdnrSims = new Sim[2];
        static readonly List<GameObject> sFdnrMade = new List<GameObject>();
        static readonly List<KeyValuePair<PartComponent, PartData>> sFdnrTaken = new List<KeyValuePair<PartComponent, PartData>>();
        static int sFdnrFunds;
        static bool sFdnrPaid, sFdnrTrait;
        static float sFdnrHunger;
        delegate bool FdnrBoolFn();
        delegate IndustrialOven.Menu FdnrMenuFn(Sim s);

        // An idle adult human NPC on a lot, not in the list, without a restaurant discount; his actions are cancelled.
        static Sim FdnrPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsVampire && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.FamilyFunds > 1000 && s.Parent == null && !s.HasTrait(TraitNames.DiscountDiner) && !(s.Occupation is Sims3.Gameplay.Careers.Culinary) && s.SimDescription.CelebrityLevel == 0 && !s.IsInGroupingSituation()
                    && (not.Length == 0 || not[0] == null || s.Household != not[0].Household))
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        // An object of EA's class with the model of a book: the store oven need not be installed. Placed near the first Sim.
        static GameObject FdnrMake(Type t)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld("BookWritten", ProductVersion.BaseGame, t.FullName, null) as GameObject;
            if (o == null || o.GetType() != t) { if (o != null) o.Destroy(); throw new McpException("no object of " + t.FullName); }
            sFdnrMade.Add(o);
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFdnrSims[0].Position);
            if (!GlobalFunctions.PlaceAtGoodLocation(o, at, false)) throw new McpException("no room for the " + t.Name + " near the test Sim");
            return o;
        }

        static object FdnrRun(Args a, int part)
        {
            RequireLive();
            string sw = kFdnrSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FdnrUndo(); sFdnrSet = true; sFdnrSims[0] = FdnrPick(); if (part == 1 || part == 2) sFdnrSims[1] = FdnrPick(sFdnrSims);
                if (part == 0) { FdnrMake(typeof(IndustrialOven)); FdnrMake(typeof(IndustrialOven.Menu)); }  // a step before the trigger: the engine's list of a lot's objects does not know them in the same tick
                return r; }
            if (op == "undo") { r["undone"] = sFdnrSet; FdnrUndo(); return r; }
            if (!sFdnrSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115474) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFdnrBase = (int[])c.Clone(); sFdnrLine = null; sFdnrBad = false;
                if (part == 0) FdnrOven(); else if (part == 1) FdnrTables(); else if (part == 2) FdnrReview(); else FdnrFunds();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFdnrBase == null) throw new McpException(sw + "_force: run op trigger before read");
            if (part == 1) FdnrAte();
            int ws = kFdnrWould[part];
            int would = c[ws] - sFdnrBase[ws], fixd = c[ws + 1] - sFdnrBase[ws + 1], err = c[ws + 2] - sFdnrBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && sFdnrBad ? "BROKEN" : fixd > 0 && would == 0 && !sFdnrBad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFdnrLine + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // A guest who is still deciding has the chef's mark, left behind by an order round that broke off. Is he taken for one who waits?
        static void FdnrOven()
        {
            Sim chef = sFdnrSims[0];
            GameObject oven = sFdnrMade[0];
            IndustrialOven.Menu menu = (IndustrialOven.Menu)sFdnrMade[1];
            if (oven.LotCurrent == null || menu.LotCurrent != oven.LotCurrent || oven.LotCurrent.IsWorldLot) throw new McpException("oven and menu are not on one lot");
            if (Array.IndexOf(oven.LotCurrent.GetObjects<IndustrialOven.Menu>(), menu) < 0) throw new McpException("the engine does not list the stand-in menu on its lot (setup failure, no verdict)");
            menu.mOrderingState = IndustrialOven.Menu.OrderingState.Deciding;
            menu.mServingChefSimId = chef.SimDescription.SimDescriptionId;
            FdnrMenuFn waits = (FdnrMenuFn)Delegate.CreateDelegate(typeof(FdnrMenuFn), oven, typeof(IndustrialOven).GetMethod("PeopleWaitingForFood", kFdnrAll));  // bind-ok: EA's concrete method
            bool served = waits(chef) == menu;
            bool askable = menu.mServingChefSimId == 0;
            sFdnrBad = served && !askable;
            sFdnrLine = "guest without an order: chef brings an empty tray " + served + ", chef can ask him again " + askable;
        }

        // EA's own order at a real bistro. Every chair at its tables counts as taken by the second NPC, who stays where he is.
        static void FdnrTables()
        {
            Sim one = sFdnrSims[0], two = sFdnrSims[1];
            Bistro hole = null;
            foreach (Bistro b in Sims3.Gameplay.Queries.GetObjects<Bistro>())
                if (b.IsOpen && b.RabbitHoleProxy.LotCurrent != null && b.RabbitHoleProxy.LotCurrent.CountObjects<TableDining>() > 0) { hole = b; break; }
            if (hole == null) throw new McpException("no open bistro with dining tables in this town");
            foreach (TableDining t in hole.RabbitHoleProxy.LotCurrent.GetObjects<TableDining>())
            {
                if (t.NumOtherSimsAtSurface(null) > 0) continue;
                foreach (SlotPair p in t.FoodSlotPairs)
                {
                    ISittable seat = t.GetContainedObject(p.ChairSlot) as ISittable;
                    if (seat == null || seat.PartComponent == null) continue;
                    foreach (PartData d in seat.PartComponent.PartDataList.Values)
                    {
                        if (d.ContainedSim != null) continue;
                        d.SetContainedSim(two, seat.PartComponent);
                        sFdnrTaken.Add(new KeyValuePair<PartComponent, PartData>(seat.PartComponent, d));
                        break;
                    }
                    if (t.NumOtherSimsAtSurface(null) > 0) break;
                }
                if (t.NumOtherSimsAtSurface(null) == 0) throw new McpException("a table of the bistro has no chair, so it cannot be taken");
            }
            Type meal = typeof(Bistro).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatOutside");
            InteractionDefinition alone = (InteractionDefinition)Activator.CreateInstance(meal.GetNestedType("EatOutsideAloneDefinition", kFdnrAll), true);
            one.Motives.SetValue(CommodityKind.Hunger, -50f);
            sFdnrHunger = one.Motives.GetValue(CommodityKind.Hunger);
            sFdnrFunds = one.FamilyFunds;
            sFdnrPaid = true;
            if (!one.InteractionQueue.Add(alone.CreateInstance(hole, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true))) throw new McpException("the order was not taken");
        }

        static void FdnrAte()
        {
            Sim one = sFdnrSims[0];
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            if (c[115463] == sFdnrBase[115463] && c[115464] == sFdnrBase[115464] && c[115465] == sFdnrBase[115465])
                throw new McpException("the meal has not come to the seats yet (setup failure, no verdict): he does " + (one.CurrentInteraction == null ? "nothing" : one.CurrentInteraction.GetType().Name));
            bool paid = one.FamilyFunds < sFdnrFunds, ate = one.Motives.GetValue(CommodityKind.Hunger) > sFdnrHunger + 10f;
            sFdnrBad = !paid;  // the bill tells: without a seat he may still eat his plate later on his own, and other food too
            sFdnrLine = "all tables taken: ate " + ate + ", paid " + paid;
        }

        // The state EA's way in leaves for a journalist on a date: type "review" on an order "with others", and the date as follower. The
        // meal is cancelled at once, so nothing is written or paid.
        static void FdnrReview()
        {
            Sim one = sFdnrSims[0];
            Restaurant hole = FdnrRestaurant(false);
            EatHere.Definition d = new EatHere.Definition(Restaurant.EatType.WithOthers, "", new string[0], 0, hole);
            EatHere i = (EatHere)d.CreateInstance(hole, one, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            i.AddFollower(sFdnrSims[1]);
            FieldInfo kind = typeof(EatHere).BaseType.GetField("mEatingType", kFdnrAll);
            kind.SetValue(i, Restaurant.EatType.Review);
            one.ClearExitReasons();  // a left-over "finished" would count the meal as eaten, and then EA asks for his job as a journalist
            one.AddExitReason(ExitReason.UserCanceled);
            try
            {
                if (((FdnrBoolFn)Delegate.CreateDelegate(typeof(FdnrBoolFn), i, typeof(EatHere).GetMethod("InRabbitHole", kFdnrAll | BindingFlags.DeclaredOnly)))()) throw new McpException("the cancelled meal counts as done");  // bind-ok: EA's concrete method
            }
            finally { one.ClearExitReasons(); }
            sFdnrBad = (Restaurant.EatType)kind.GetValue(i) == Restaurant.EatType.Review;
            sFdnrLine = "meal of a journalist with his date counts as a review: " + sFdnrBad;
        }

        static Restaurant FdnrRestaurant(bool open)
        {
            foreach (Restaurant h in Sims3.Gameplay.Queries.GetObjects<Restaurant>()) if (!open || h.IsOpen) return h;
            throw new McpException(open ? "no open restaurant in this town" : "no restaurant in this town");
        }

        // Discount Diner without money: is he let in?
        static void FdnrFunds()
        {
            Sim one = sFdnrSims[0];
            Restaurant hole = FdnrRestaurant(true);
            int price = hole.RestaurantTuning.DinnerCost;
            if (price <= 0) throw new McpException("dinner is free here");
            if (!one.TraitManager.AddElement(TraitNames.DiscountDiner)) throw new McpException("the test Sim cannot get the trait");
            sFdnrTrait = true;
            sFdnrFunds = one.FamilyFunds;
            sFdnrPaid = true;
            one.ModifyFunds(-sFdnrFunds);
            if (one.FamilyFunds != 0 || hole.GetCostForSim(one, price) != 0) throw new McpException("funds or price of the test Sim are not 0");
            GreyedOutTooltipCallback tip = null;
            bool let = hole.CanEatHere(one, price, Restaurant.EatType.Alone, ref tip);
            sFdnrBad = !let;
            sFdnrLine = "Discount Diner without money, price 0: can order " + let;
        }

        static void FdnrUndo()
        {
            foreach (KeyValuePair<PartComponent, PartData> p in sFdnrTaken) if (p.Value.ContainedSim == sFdnrSims[1]) p.Value.SetContainedSim(null, p.Key);
            sFdnrTaken.Clear();
            Sim one = sFdnrSims[0];
            if (one != null && !one.HasBeenDestroyed)
            {
                if (sFdnrPaid) one.ModifyFunds(sFdnrFunds - one.FamilyFunds);
                if (sFdnrTrait) one.TraitManager.RemoveElement(TraitNames.DiscountDiner);
                one.InteractionQueue.CancelAllInteractions();
            }
            foreach (GameObject o in sFdnrMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sFdnrMade.Clear();
            sFdnrPaid = sFdnrTrait = false;
            sFdnrSims[0] = sFdnrSims[1] = null;
            sFdnrSet = false; sFdnrBase = null; sFdnrLine = null;
        }
    }
}
