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
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12326, one agent step per switch: ops start, step, read, undo. "start" prepares a run that calls EA's own
    // methods directly (SIMULATED); "step" does it all in one go (done = true at the end); "read" prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". The controls run first and no counter may move in them: one that goes
    // wrong ends the run with "error". undo takes back money, tuning, objects and places. Never save afterwards.
    public static partial class Handlers
    {
        static void RegisterForcePaidNothing()
        {
            Dispatcher.Register("synthwaiter_force", PdnfSynth);
            Dispatcher.Register("tattoofunds_force", PdnfTattoo);
        }

        const BindingFlags kPdnfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void PdnfBack();

        static IEnumerator<string> sPdnfRun;
        static string sPdnfSwitch, sPdnfState, sPdnfError, sPdnfWhat;
        static bool sPdnfDone, sPdnfBug, sPdnfGood;
        static int[] sPdnfBase;
        static int sPdnfWould, sPdnfFixed;
        static readonly List<PdnfBack> sPdnfBack = new List<PdnfBack>();  // what undo has to take back, the newest first
        static readonly List<Sim> sPdnfPicked = new List<Sim>();

        // Each command asks for live mode itself: tools/harness/realism.ts reads the gate from the registered method.
        static object PdnfSynth(Args a)
        {
            RequireLive();
            return PdnfOp(a, "synthwaiter");
        }

        static object PdnfTattoo(Args a)
        {
            RequireLive();
            return PdnfOp(a, "tattoofunds");
        }

        static object PdnfOp(Args a, string sw)
        {
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = PdnfUndo(); return r; }
            if (op == "start")
            {
                PdnfUndo();
                sPdnfSwitch = sw;
                sPdnfRun = (sw == "synthwaiter" ? PdnfMeals() : PdnfTattoos()).GetEnumerator();
                op = "step";
            }
            if (sPdnfSwitch != sw) throw new McpException(sw + "_force: run op start first");
            if (op == "step")
            {
                if (sPdnfRun != null)
                {
                    try
                    {
                        if (sPdnfRun.MoveNext()) sPdnfState = sPdnfRun.Current;
                        else { sPdnfRun = null; sPdnfDone = true; sPdnfState = "done"; }
                    }
                    catch (Exception e) { sPdnfRun = null; sPdnfError = sPdnfState + ": " + e.Message; }
                }
                r["done"] = sPdnfDone; r["state"] = sPdnfState;
                if (sPdnfError != null) r["error"] = sPdnfError;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op start|step|read|undo");
            if (!sPdnfDone) throw new McpException(sw + "_force: the run is not finished: " + (sPdnfError ?? sPdnfState));
            string verdict = sPdnfBug && !sPdnfGood && sPdnfWould > 0 && sPdnfFixed == 0 ? "BROKEN" : sPdnfGood && !sPdnfBug && sPdnfFixed > 0 && sPdnfWould == 0 ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (ModOn(sw) == true ? "on" : "off") + "): " + sPdnfWhat + "; controls ok; would " + sPdnfWould + ", fixed " + sPdnfFixed + "; verdict: " + verdict;
            return r;
        }

        static int PdnfUndo()
        {
            int n = sPdnfBack.Count;
            sPdnfRun = null; sPdnfSwitch = null; sPdnfState = null; sPdnfError = null; sPdnfWhat = null; sPdnfBase = null;
            sPdnfDone = sPdnfBug = sPdnfGood = false; sPdnfWould = sPdnfFixed = 0;
            for (int i = n - 1; i >= 0; i--)
                try { sPdnfBack[i](); }
                catch (Exception e) { sAsyncLog.Add("paid nothing undo: " + e.Message); }
            sPdnfBack.Clear();
            sPdnfPicked.Clear();
            return n;
        }

        // ---- counters: would (two of them), fixed (two), errors
        static int[] PdnfSlots() { return sPdnfSwitch == "synthwaiter" ? new int[] { 117056, 117059, 117057, 117060, 117058, 117061 } : new int[] { 117063, 117066, 117064, 117067, 117065 }; }

        static int[] PdnfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 117067) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void PdnfMark() { sPdnfBase = (int[])PdnfCounters().Clone(); }

        static int PdnfMoved(int which) { int s = PdnfSlots()[which]; return PdnfCounters()[s] - sPdnfBase[s]; }

        static void PdnfControl(string name, bool ok)
        {
            if (!ok) throw new McpException("control failed: " + name);
            for (int i = 0; i < 5; i++) if (PdnfMoved(i) != 0) throw new McpException("control failed, a counter moved: " + name);
        }

        static void PdnfTake()
        {
            sPdnfWould += PdnfMoved(0) + PdnfMoved(1);
            sPdnfFixed += PdnfMoved(2) + PdnfMoved(3);
            // the waiter may clear the old plate before the guest's wait looks at the place for the first time: that is the fix too
            if (sPdnfSwitch == "synthwaiter") sPdnfFixed += PdnfMoved(5);
            if (PdnfMoved(4) != 0) throw new McpException("errors counted: " + PdnfMoved(4));
        }

        // ---- tuning, money, Sims
        static void PdnfSet(Type t, string f, object v)
        {
            FieldInfo fi = t.GetField(f, kPdnfAll);
            if (fi == null) throw new McpException("no field " + t.Name + "." + f);
            object was = fi.GetValue(null);
            fi.SetValue(null, v);
            sPdnfBack.Add(delegate { fi.SetValue(null, was); });
        }

        static void PdnfFunds(Sim s, int money)
        {
            Household h = s.Household;
            int was = h.FamilyFunds;
            h.SetFamilyFunds(money);
            sPdnfBack.Add(delegate { h.SetFamilyFunds(was); });
        }

        static void PdnfHold(Sim me)
        {
            Vector3 was = me.Position;
            sPdnfPicked.Add(me);
            me.InteractionQueue.CancelAllInteractions();
            me.Autonomy.IncrementAutonomyDisabled();
            sPdnfBack.Add(delegate
            {
                if (me.HasBeenDestroyed) return;
                me.InteractionQueue.CancelAllInteractions();
                me.Autonomy.DecrementAutonomyDisabled();
                me.SetPosition(was);
            });
        }

        // An idle grown-up resident nobody plays, from another family than those picked before. Undo puts him back.
        static Sim PdnfPick()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || s.Household == null || s.Household.IsSpecialHousehold || s.LotHome == null || s.Parent != null || s.IsSleeping
                    || !s.SimDescription.YoungAdultOrAbove || s.SimDescription.Elder || s.SimDescription.IsPregnant || s.SimDescription.IsGhost || s.SimDescription.IsRobot || s.SimDescription.IsMummy
                    || s.Service != null || s.SimDescription.AssignedRole != null) continue;
                if (sPdnfPicked.Exists(delegate (Sim x) { return x.Household == s.Household; })) continue;
                PdnfHold(s);
                return s;
            }
            throw new McpException("no idle grown-up resident left");
        }

        // Puts a Sim beside a thing, on the same lot and in the same room.
        static void PdnfStand(Sim s, GameObject by)
        {
            for (int i = 0; i < 16; i++)
            {
                double w = Math.PI * i / 8;
                Vector3 p = by.Position + new Vector3((float)(2.5 * Math.Cos(w)), 0f, (float)(2.5 * Math.Sin(w))), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref p, ref fwd) || LotManager.GetLotAtPoint(p) != by.LotCurrent) continue;
                s.SetPosition(p);
                if (s.RoomId == by.RoomId) return;
            }
            throw new McpException("no free place beside the " + by.GetType().Name);
        }

        // ---- synthwaiter ---------------------------------------------------------------------------------------------------

        // A dining table on a community lot with an open chair and nothing at its place.
        static TableDining PdnfTable(out ChairDining chair, out Slot place)
        {
            foreach (TableDining t in Sims3.Gameplay.Queries.GetObjects<TableDining>())
            {
                if (t == null || !t.InWorld || t.LotCurrent == null || !t.LotCurrent.IsCommunityLot || t.InUse) continue;
                foreach (SlotPair p in t.FoodSlotPairs)
                {
                    ChairDining c = t.GetContainedObject(p.ChairSlot) as ChairDining;
                    if (c == null || c.InUse || t.GetContainedObject(p.FoodSlot) != null) continue;
                    chair = c; place = p.FoodSlot;
                    return t;
                }
            }
            throw new McpException("no free dining place on a community lot of this world");
        }

        static ServingContainerSingle PdnfMeal(Recipe r, bool eaten)
        {
            ServingContainerSingle m = r.CreateFinishedFood(Recipe.MealQuantity.Single, Quality.Nice) as ServingContainerSingle;
            if (m == null) throw new McpException("recipe " + r.Key + " made no single serving");
            sPdnfBack.Add(delegate { if (!m.HasBeenDestroyed) m.Destroy(); });
            if (eaten)
            {
                typeof(ServingContainerSingle).GetField("FoodUnitsLeft", kPdnfAll).SetValue(m, 0);
                m.AmountLeft = AmountLeftState.Empty;
                if (m.HasFoodLeft()) throw new McpException("the used plate still has food");
            }
            return m;
        }

        // Puts a thing at the place, or empties the place.
        static void PdnfPut(TableDining table, Slot place, ServingContainerSingle what)
        {
            GameObject there = table.GetContainedObject(place) as GameObject;
            if (there != null) there.UnParent();
            if (what != null && !what.ParentToSlot(table, place) || !ReferenceEquals(table.GetContainedObject(place), what)) throw new McpException("setup: the place at the table does not hold what it should");
        }

        // One look of EA's wait, called directly while the order stands at the head of the guest's queue. True: the wait ends here.
        // came: EA took what stands at the place for the meal.
        static bool PdnfLook(FutureFoodSynthesizer.WaitForFood wait, Sim guest, out bool came)
        {
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kPdnfAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kPdnfAll);
            InteractionQueue q = guest.InteractionQueue;
            object was = list.GetValue(q), wasActive = active.GetValue(q);
            ExitReason reasons = guest.ExitReason;
            try
            {
                list.SetValue(q, new List<InteractionInstance>(new InteractionInstance[] { wait }));
                active.SetValue(q, true);
                guest.ClearExitReasons();
                InteractionInstance.LoopData ld = new InteractionInstance.LoopData();
                ld.mLifeTime = 1f;  // far below EA's longest wait
                wait.WaitForFoodLoopCallback(null, ld);
                came = ((FutureFoodSynthesizer.WaitForFood.Definition)wait.InteractionDefinition).mFoodArrived;
                return guest.HasExitReason(ExitReason.Finished);
            }
            finally
            {
                guest.ClearExitReasons();
                if (reasons != ExitReason.None) guest.AddExitReason(reasons);
                list.SetValue(q, was);
                active.SetValue(q, wasActive);
            }
        }

        static FutureFoodSynthesizer.WaitForFood PdnfWait(TableDining table, Slot place, Sim guest)
        {
            return (FutureFoodSynthesizer.WaitForFood)new FutureFoodSynthesizer.WaitForFood.Definition(place).CreateInstance(table, guest, new InteractionPriority(InteractionPriorityLevel.High), true, true);
        }

        // SIMULATED: nobody walks, sits, eats or pays. The waiter's order only stands in his queue while EA's look at the place is called.
        static IEnumerable<string> PdnfMeals()
        {
            Recipe meal = null;
            foreach (Recipe r in Recipe.Recipes)
                if (r != null && !r.IsSnack && !r.IsPetFood && r.VenueValue > 0 && r.SingleServingContainer != "PlateChild" && !string.IsNullOrEmpty(r.SingleServingContainer)) { meal = r; break; }
            if (meal == null) throw new McpException("no meal with a price");
            ChairDining chair; Slot place;
            TableDining table = PdnfTable(out chair, out place);
            Sim guest = PdnfPick(), waiter = PdnfPick();
            PdnfStand(waiter, table);  // the fix looks for the waiter on the table's lot
            if (waiter.LotCurrent != table.LotCurrent) throw new McpException("setup: the waiter is not on the table's lot");
            ServingContainerSingle dish = PdnfMeal(meal, false), old = PdnfMeal(meal, true);
            InteractionInstance bring = new FutureFoodSynthesizer.TakeFoodToTable.Definition(place, guest.SimDescription.SimDescriptionId, meal).CreateInstance(table, waiter, new InteractionPriority(InteractionPriorityLevel.High), true, false);
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kPdnfAll);
            object was = list.GetValue(waiter.InteractionQueue);
            bool came, ends;
            try
            {
                list.SetValue(waiter.InteractionQueue, new List<InteractionInstance>(new InteractionInstance[] { bring }));
                // control: nothing at the place, then the meal
                PdnfMark();
                FutureFoodSynthesizer.WaitForFood free = PdnfWait(table, place, guest);
                PdnfPut(table, place, null);
                ends = PdnfLook(free, guest, out came);
                PdnfControl("a free place: the wait goes on", !ends && !came);
                PdnfPut(table, place, dish);
                ends = PdnfLook(free, guest, out came);
                PdnfControl("a free place: the meal ends the wait", ends && came);

                // the case: an old used plate stands there while the waiter is on his way
                PdnfPut(table, place, old);
                PdnfMark();
                FutureFoodSynthesizer.WaitForFood wait = PdnfWait(table, place, guest);
                bool oldEnds = PdnfLook(wait, guest, out came), oldTaken = came, mealTaken = false;
                if (!oldEnds)
                {
                    PdnfPut(table, place, dish);
                    mealTaken = PdnfLook(wait, guest, out came) && came;
                }
                PdnfTake();
                sPdnfBug = oldEnds && oldTaken;
                sPdnfGood = !oldEnds && !oldTaken && mealTaken;
                sPdnfWhat = "SIMULATED, EA's look at the place called directly: an old used plate taken for the meal " + oldTaken + ", the wait ends at it " + oldEnds + ", the meal put there later ends the wait " + mealTaken;
            }
            finally
            {
                list.SetValue(waiter.InteractionQueue, was);
                PdnfPut(table, place, null);
            }
            if (ModOn("synthwaiter") != true) yield break;
            // nobody has the order any more: the wait ends without a meal
            PdnfPut(table, place, old);
            ends = PdnfLook(PdnfWait(table, place, guest), guest, out came);
            PdnfPut(table, place, null);
            if (!ends || came || PdnfMoved(4) != 0) throw new McpException("no waiter: the wait ends " + ends + ", plate taken " + came + ", errors " + PdnfMoved(4));
            sPdnfWhat += "; without a waiter the wait ends without a meal";
        }

        // ---- tattoofunds ---------------------------------------------------------------------------------------------------

        static TattooChair PdnfChair()
        {
            Lot home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (home == null) throw new McpException("the played family has no home");
            foreach (Sims3.SimIFace.BuildBuy.BuildBuyProduct p in SortedCatalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("tattoo") < 0) continue;
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                TattooChair chair = o as TattooChair;
                if (chair == null) { if (o != null) o.Destroy(); continue; }
                sPdnfBack.Add(delegate { if (!chair.HasBeenDestroyed) chair.Destroy(); });
                for (int i = 0; i < 5; i++)
                {
                    Vector3 mid = home.GetCenterPosition(), fwd = Vector3.UnitZ;
                    Vector3 at = i == 4 ? mid : home.Corners[i] + (mid - home.Corners[i]) * 0.3f;  // our own number: well inside the lot
                    if (!GlobalFunctions.FindGoodLocationNearby(chair, ref at, ref fwd) || LotManager.GetLotAtPoint(at) != home) continue;
                    chair.SetPosition(at);
                    chair.SetForward(fwd);
                    chair.AddToWorld();
                    if (chair.LotCurrent == home) return chair;
                    chair.RemoveFromWorld();
                }
                throw new McpException("no room for a tattoo chair on the home lot");
            }
            throw new McpException("no tattoo chair in the catalogue (Ambitions not installed)");
        }

        delegate bool PdnfRowTest(Sim a, TattooChair target, bool isAutonomous, ref GreyedOutTooltipCallback tip);
        delegate void PdnfPlain();
        delegate void PdnfReact(Sim actor, Sim target, bool success);

        // EA's own test of the row, called directly.
        static bool PdnfRow(TattooChair chair, Sim s, out string why)
        {
            object def = typeof(TattooChair).GetNestedType("GetTattooFrom", kPdnfAll).GetField("Singleton", kPdnfAll).GetValue(null);
            MethodInfo m = def.GetType().GetMethod("Test", kPdnfAll, null, new Type[] { typeof(Sim), typeof(TattooChair), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, null);
            PdnfRowTest test = (PdnfRowTest)Delegate.CreateDelegate(typeof(PdnfRowTest), def, m);  // bind-ok: the row's test is concrete
            GreyedOutTooltipCallback tip = null;
            bool ok = test(s, chair, false, ref tip);
            why = tip == null ? "" : tip();
            return ok;
        }

        // EA tattoos nobody in work clothes. Undo puts them back on.
        static void PdnfEveryday(Sim s)
        {
            if (s.CurrentOutfitCategory != OutfitCategories.Career) return;
            s.SwitchToOutfitWithoutSpin(OutfitCategories.Everyday);
            sPdnfBack.Add(delegate { if (!s.HasBeenDestroyed) s.SwitchToOutfitWithoutSpin(OutfitCategories.Career); });
        }

        // SIMULATED: the two orders of EA's session are made but not run. EA's method that pays and counts and the one before the "Thank" are
        // called directly; for that moment the receiver's order stands at the head of the queue. sPdnfTopic: the topic is there; sPdnfThanks:
        // EA would say thanks.
        static bool sPdnfTopic, sPdnfThanks;
        static void PdnfSession(TattooChair chair, Sim receiver, Sim giver)
        {
            Type getType = typeof(TattooChair).GetNestedType("GetTattoo", kPdnfAll), giveType = typeof(TattooChair).GetNestedType("GiveTattoo", kPdnfAll);
            InteractionPriority pr = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstance get = ((InteractionDefinition)getType.GetField("Singleton", kPdnfAll).GetValue(null)).CreateInstance(chair, receiver, pr, false, true);
            InteractionInstance give = ((InteractionDefinition)giveType.GetField("Singleton", kPdnfAll).GetValue(null)).CreateInstance(chair, giver, pr, false, true);
            FieldInfo list = typeof(InteractionQueue).GetField("mInteractionList", kPdnfAll), active = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kPdnfAll);
            PdnfPlain pay = (PdnfPlain)Delegate.CreateDelegate(typeof(PdnfPlain), give, giveType.GetMethod("OnDisplayCas", kPdnfAll));  // bind-ok: concrete
            PdnfReact end = (PdnfReact)Delegate.CreateDelegate(typeof(PdnfReact), typeof(TattooChair).GetMethod("PlayTraitBasedReactions", kPdnfAll));  // bind-ok: concrete, static
            FieldInfo done = getType.GetField("mIsSuccess", kPdnfAll);
            InteractionQueue q = receiver.InteractionQueue;
            object was = list.GetValue(q), wasActive = active.GetValue(q);
            ActiveTopic.RemoveTopicFromSim(receiver, "Got a Tattoo");
            try
            {
                give.LinkedInteractionInstance = get;
                list.SetValue(q, new List<InteractionInstance>(new InteractionInstance[] { get }));
                active.SetValue(q, true);
                pay();
                end(receiver, giver, (bool)done.GetValue(get));
                sPdnfThanks = (bool)done.GetValue(get);
                sPdnfTopic = ActiveTopic.HasTopic(receiver, "Got a Tattoo");
            }
            finally
            {
                list.SetValue(q, was);
                active.SetValue(q, wasActive);
                give.LinkedInteractionInstance = null;
                ActiveTopic.RemoveTopicFromSim(receiver, "Got a Tattoo");
            }
        }

        // One command: nobody walks, no order runs.
        static IEnumerable<string> PdnfTattoos()
        {
            Sim buyer = Sim.ActiveActor;
            if (buyer == null || !buyer.IsHuman || !buyer.SimDescription.YoungAdultOrAbove) throw new McpException("the selected Sim must be a grown-up human");
            sPdnfPicked.Add(buyer);
            Sim one = PdnfPick(), two = PdnfPick();
            TattooChair chair = PdnfChair();
            int cost = Tattooing.kCostTattooFromSim;
            PdnfSet(typeof(Tattooing), "kChanceOfFailureAtMinSkill", 0f);  // a botched tattoo is another case
            PdnfSet(typeof(Tattooing), "kChanceOfFailureAtMaxSkill", 0f);
            foreach (FieldInfo f in typeof(TattooChair).GetFields(kPdnfAll)) if (f.Name.StartsWith("kReactionChance")) PdnfSet(typeof(TattooChair), f.Name, 0f);  // reactions by chance push orders
            PdnfEveryday(buyer);
            one.SetPosition(chair.Position + new Vector3(2f, 0f, 0f));  // the row wants another grown-up on the lot
            PdnfFunds(buyer, cost);
            string why;
            PdnfMark();
            bool ok = PdnfRow(chair, buyer, out why);
            PdnfControl("the row with exactly the money: " + ok + " " + why, ok);
            // two Sims nobody plays: EA takes no money and opens no screen, and it counts as a tattoo
            PdnfSession(chair, one, two);
            PdnfControl("a session of two residents, counted as a tattoo: " + sPdnfTopic + ", thanks " + sPdnfThanks, sPdnfTopic && sPdnfThanks);

            buyer.Household.SetFamilyFunds(cost - 1);
            PdnfMark();
            bool offered = PdnfRow(chair, buyer, out why);
            string text = Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/TattooChair:InsufficientFunds");
            PdnfSession(chair, buyer, two);
            PdnfTake();
            int left = buyer.FamilyFunds;
            sPdnfBug = offered && sPdnfTopic && sPdnfThanks && left == cost - 1;
            sPdnfGood = !offered && why == text && !sPdnfTopic && !sPdnfThanks && left == cost - 1;
            sPdnfWhat = "a tattoo for " + cost + " with " + (cost - 1) + " (SIMULATED session): row offered " + offered + ", EA's text " + (why == text) + "; a session without the money counts as a tattoo " + sPdnfTopic + ", thanks " + sPdnfThanks + ", left " + left;
            yield break;
        }
    }
}
