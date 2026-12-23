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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Agent
{
    // Forced repros for docs/12317 (one agent step per switch; ops setup (case=...)|trigger|read|undo). read prints
    // "<switch> force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG" with the counter deltas since trigger, and
    // "over" once the moment of the test has passed. "verdict: VOID" = the scene did not come about, says nothing about the fix.
    // Objects are made for the test; undo takes them away and puts money, needs, moodlets and the selected Sim back.
    public static partial class Handlers
    {
        static void RegisterForceVenueOrders()
        {
            Dispatcher.Register("bakesalecancel_force", FvnoCancelRun);
            Dispatcher.Register("bakesalepoor_force", FvnoPoorRun);
        }

        static object FvnoCancelRun(Args a) { RequireLive(); return FvnoRun(a, 0); }
        static object FvnoPoorRun(Args a) { RequireLive(); return FvnoRun(a, 1); }

        static readonly string[] kFvnoSwitch = { "bakesalecancel", "bakesalepoor" };
        static readonly int[] kFvnoWould = { 116816, 116819 };  // would, fixed, errors
        static readonly string[][] kFvnoCases = { new string[] { "buyer", "seller", "auto", "control" }, new string[] { "player", "auto", "control" } };
        const BindingFlags kFvnoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFvnoPrice = 2;       // not above any of EA's low price points: a townsperson never refuses by chance
        const int kFvnoFunds = 1000;

        class FvnoVoid : Exception { public FvnoVoid(string m) : base(m) { } }
        delegate bool FvnoTest();

        // What undo puts back for a Sim of the test
        class FvnoWas
        {
            public Sim Sim;
            public int Funds;
            public float Hunger;
            public bool Topic;
            public readonly List<BuffNames> Buffs = new List<BuffNames>();
        }

        static int sFvnoRunId, sFvnoPart = -1;
        static string sFvnoCase, sFvnoWhat, sFvnoVoidWhy;
        static bool sFvnoOver, sFvnoBug, sFvnoGood;
        static int[] sFvnoBase;
        static Sim sFvnoSelected;
        static readonly List<FvnoWas> sFvnoSims = new List<FvnoWas>();
        static readonly List<GameObject> sFvnoMade = new List<GameObject>();
        static readonly List<GameObject> sFvnoFood = new List<GameObject>();

        static object FvnoRun(Args a, int part)
        {
            string sw = kFvnoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFvnoPart >= 0; FvnoUndo(); return r; }
            if (op == "setup")
            {
                string kind = a.Str("case", kFvnoCases[part][0]);
                if (Array.IndexOf(kFvnoCases[part], kind) < 0) throw new McpException(sw + "_force: case " + string.Join("|", kFvnoCases[part]));
                FvnoUndo();
                sFvnoPart = part;
                sFvnoCase = kind;
                FvnoSaleSetup(part, kind);
                r["ready"] = true;
                return r;
            }
            if (sFvnoPart != part) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116821) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                if (sFvnoBase != null) throw new McpException(sw + "_force: this setup was used already, run op setup again");
                sFvnoBase = (int[])c.Clone();
                int run = sFvnoRunId;
                Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(delegate { FvnoTask(run, part); }));
                r["given"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFvnoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFvnoWould[part];
            int would = c[w] - sFvnoBase[w], fixd = c[w + 1] - sFvnoBase[w + 1], err = c[w + 2] - sFvnoBase[w + 2];
            bool on = ModOn(sw) == true;
            string verdict = !sFvnoOver ? "WAIT" : sFvnoVoidWhy != null ? "VOID" : err != 0 ? "NOBUG"
                : sFvnoCase == "control" ? (sFvnoGood && !sFvnoBug && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && would > 0 && fixd == 0 && sFvnoBug && !sFvnoGood ? "BROKEN"
                : on && would == 0 && fixd > 0 && sFvnoGood && !sFvnoBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force " + sFvnoCase + " (switch " + (on ? "on" : "off") + "): " + (sFvnoVoidWhy ?? sFvnoWhat ?? "not over yet")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["over"] = sFvnoOver;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FvnoTask(int run, int part)
        {
            try { FvnoSale(run, part); }
            catch (ResetException) { throw; }
            catch (Exception e) { if (run == sFvnoRunId) sFvnoVoidWhy = e is FvnoVoid ? e.Message : e.GetType().Name + " " + e.Message; }
            if (run == sFvnoRunId) sFvnoOver = true;
        }

        // Every tick until the test is true, at most so many sim-hours
        static void FvnoUntil(int run, float hours, string what, FvnoTest test)
        {
            DateAndTime start = SimClock.CurrentTime();
            while (true)
            {
                if (run != sFvnoRunId) throw new FvnoVoid("undone");
                foreach (FvnoWas w in sFvnoSims) if (w.Sim.HasBeenDestroyed) throw new FvnoVoid("a Sim of the test is gone");
                if (test()) return;
                if (SimClock.ElapsedTime(TimeUnit.Hours, start) >= hours) throw new FvnoVoid("did not come: " + what);
                Simulator.Sleep(0u);
            }
        }

        // ---- the Sims ----------------------------------------------------------------------------------------------------

        static Sim FvnoTake(Sim s)
        {
            s.InteractionQueue.CancelAllInteractions();
            FvnoWas w = new FvnoWas();
            w.Sim = s;
            w.Funds = s.Household.FamilyFunds;
            w.Hunger = s.Motives.GetValue(CommodityKind.Hunger);
            w.Topic = s.SocialComponent.HasActiveTopic("Purchased Bake Sale Item");
            foreach (BuffInstance b in s.BuffManager.Buffs) w.Buffs.Add(b.Guid);
            sFvnoSims.Add(w);
            return s;
        }

        static bool FvnoTaken(Sim s)
        {
            foreach (FvnoWas w in sFvnoSims) if (w.Sim == s) return true;
            return false;
        }

        static bool FvnoFit(Sim s)
        {
            if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSleeping || s.Household == null || s.LotHome == null || s.Parent != null || s.LotCurrent == null) return false;
            SimDescription d = s.SimDescription;
            return d.YoungAdultOrAbove && !d.IsPregnant && !d.IsGhost && !d.IsRobot && !d.IsMummy && !d.IsImaginaryFriend && !d.HasActiveRole && !s.IsPerformingAService && !FvnoTaken(s);
        }

        // An adult of the player's household at a home, made the selected Sim: only his queue is on screen.
        static Sim FvnoMine()
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FvnoFit(s) || !s.IsSelectable || s.Household != Household.ActiveHousehold || !s.LotCurrent.IsResidentialLot) continue;
                sFvnoSelected = Sim.ActiveActor;
                if (sFvnoSelected != s && !PlumbBob.SelectActor(s)) continue;
                return FvnoTake(s);
            }
            throw new McpException("setup: no awake adult of the player's household on a residential lot");
        }

        static Sim FvnoNpc(Sim near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FvnoFit(s) || s.IsSelectable || s.LotCurrent.IsWorldLot || s.Household == Household.ActiveHousehold || s.SimDescription.Elder) continue;
                FvnoTake(s);
                FvnoBeside(s, near);
                return s;
            }
            throw new McpException("setup: no idle adult townsperson on a lot");
        }

        static void FvnoBeside(GameObject o, Sim s)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("setup: no room for " + o.GetType().Name);
        }

        // EA's own order; the private classes by name
        static InteractionInstance FvnoOrder(Type outer, string nested, GameObject target, Sim s, bool auto)
        {
            Type t = outer.GetNestedType(nested, kFvnoAll);
            FieldInfo f = t == null ? null : t.GetField("Singleton", kFvnoAll);
            if (f == null) throw new McpException("not found: " + outer.Name + "+" + nested);
            return FvnoGive((InteractionDefinition)f.GetValue(null), target, s, auto);
        }

        static InteractionInstance FvnoGive(InteractionDefinition d, GameObject target, Sim s, bool auto)
        {
            InteractionInstance i = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), auto, true);
            if (i == null || !s.InteractionQueue.Add(i)) throw new FvnoVoid("the Sim does not take the order " + d.GetType().FullName);
            return i;
        }

        // ---- bake sale (bakesalecancel, bakesalepoor) ----------------------------------------------------------------------

        // The player's Sim is the one whose order is clicked away: the buyer, or in the cases seller and auto the seller.
        static bool FvnoMineSells(string kind) { return kind == "seller" || kind == "auto"; }

        static void FvnoSaleSetup(int part, string kind)
        {
            Sim mine = FvnoMine(), other = FvnoNpc(mine);
            Sim seller = FvnoMineSells(kind) ? mine : other, buyer = seller == mine ? other : mine;
            BakeSaleTable t = GlobalFunctions.CreateObjectOutOfWorld("tableBakeSale", ProductVersion.EP2) as BakeSaleTable;
            if (t == null) throw new McpException("setup: no bake sale table made (World Adventures missing?)");
            sFvnoMade.Add(t);
            FvnoBeside(t, mine);
            FvnoBeside(other, mine);
            t.SetUpForNPC(seller);  // EA's stock of goods
            t.SetOwnerLot(seller.LotHome);
            t.OnHandToolPlacement();
            t.VanillaPrice = t.ChocolatePrice = t.OtherPrice = kFvnoPrice;
            foreach (ServingContainer f in FvnoPlates(t)) sFvnoFood.Add(f);
            if (sFvnoFood.Count < 3) throw new McpException("setup: only " + sFvnoFood.Count + " goods on the table");
            buyer.Household.SetFamilyFunds(kFvnoFunds);
            ActiveTopic.RemoveTopicFromSim(buyer, "Purchased Bake Sale Item");
        }

        static List<ServingContainer> FvnoPlates(BakeSaleTable t) { return t.GetContainedObjectList<ServingContainer>(BakeSaleTable.kPlateContainmentSlots); }

        static BakeSaleTable.BrowseOrPurchaseFromSim FvnoLook(Sim s) { return s.CurrentInteraction as BakeSaleTable.BrowseOrPurchaseFromSim; }

        static bool FvnoQueued(Sim s, Type t)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (t.IsInstanceOfType(i)) return true;
            return false;
        }

        static int FvnoNotices(string name)
        {
            string text = Localization.LocalizeString("Gameplay/Objects/Miscellaneous/BakeSaleTable:" + name);
            NotificationManager m = NotificationManager.Instance;
            if (m == null) return 0;
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFvnoAll).GetValue(m);
            FieldInfo f = typeof(StyledNotification).GetField("mFormat", kFvnoAll);
            int n = 0;
            foreach (List<Notification> l in all.Values) foreach (Notification x in l) if (x is StyledNotification && ((StyledNotification.Format)f.GetValue(x)).mText == text) n++;
            return n;
        }

        // One purchase from the order to the end of both halves
        class FvnoDeal
        {
            public int Paid, Jar, Plates;   // changes since the look began
            public bool Eat, Marked;        // the buyer was told to eat; EA's order ended as "bought"
            public bool Sold { get { return Paid == kFvnoPrice && Jar == kFvnoPrice && Plates == -1 && Marked; } }
            public bool Nothing { get { return Paid == 0 && Jar == 0 && Plates == 0 && !Marked && !Eat; } }
        }

        static FvnoDeal FvnoBuy(int run, BakeSaleTable t, Sim seller, Sim buyer, bool auto, Sim clicked, int fundsAtLook)
        {
            if (auto) FvnoOrder(typeof(BakeSaleTable), "PurchaseAutonomously", t, buyer, true);
            else FvnoGive(ServingContainer.BakeSalePurchase.Singleton, FvnoPlates(t)[0], buyer, false);
            BakeSaleTable.BrowseOrPurchaseFromSim sale = null, look = null;
            FvnoUntil(run, 2f, "the look over the goods", delegate
            {
                sale = FvnoLook(seller);
                look = FvnoLook(buyer);
                return sale != null && look != null && sale.IsMaster && sale.StandardEntryCalled && look.StandardEntryCalled;
            });
            FvnoDeal d = new FvnoDeal();
            int jar = t.Money, plates = FvnoPlates(t).Count;
            if (jar != 0 && fundsAtLook >= 0 || sale.BakedGood == null) throw new FvnoVoid("nothing was chosen, or the sale was over before the test could act");
            if (fundsAtLook >= 0) buyer.Household.SetFamilyFunds(fundsAtLook);
            int funds = buyer.FamilyFunds;
            if (clicked != null)
            {
                if (Sim.ActiveActor != clicked) throw new FvnoVoid("another Sim was selected");
                Sims3.UI.Responder.Instance.HudModel.CancelInteraction((clicked == seller ? sale : look).Id);  // the click on the queue
            }
            FvnoUntil(run, 2f, "the end of the purchase", delegate
            {
                bool ended = !seller.InteractionQueue.HasInteraction(sale) && !buyer.InteractionQueue.HasInteraction(look);
                if (FvnoQueued(buyer, typeof(Eat))) d.Eat = true;
                return ended;
            });
            d.Paid = funds - buyer.FamilyFunds;
            d.Jar = t.Money - jar;
            d.Plates = FvnoPlates(t).Count - plates;
            d.Marked = sale.BakedGood != null;
            return d;
        }

        static void FvnoSale(int run, int part)
        {
            BakeSaleTable t = (BakeSaleTable)sFvnoMade[0];
            Sim mine = sFvnoSims[0].Sim, other = sFvnoSims[1].Sim;
            Sim seller = FvnoMineSells(sFvnoCase) ? mine : other, buyer = seller == mine ? other : mine;
            bool control = sFvnoCase == "control";
            FvnoOrder(typeof(BakeSaleTable), "TendTable", t, seller, false);
            FvnoUntil(run, 2f, "the seller at the table", delegate { return t.HasSeller && !FvnoQueued(seller, typeof(BakeSaleTable).GetNestedType("TendTable", kFvnoAll)); });
            int dear = FvnoNotices("TooExpensive"), bought = FvnoNotices("BoughtBakedGood");
            FvnoDeal d = FvnoBuy(run, t, seller, buyer, sFvnoCase == "auto", part == 0 && !control ? mine : null, part == 0 ? -1 : control ? kFvnoPrice : kFvnoPrice - 1);
            dear = FvnoNotices("TooExpensive") - dear;
            bought = FvnoNotices("BoughtBakedGood") - bought;
            int used = 0;
            foreach (ServingContainer f in FvnoPlates(t)) if (f.IsActorUsingMe(buyer)) used++;
            bool stays = t.GetSeller == seller && seller.Posture is BakeSaleTable.TendTablePosture;
            sFvnoWhat = (part == 0 ? control ? "nobody cancels" : "the " + (mine == seller ? "seller" : "buyer") + "'s order is clicked away while the goods are looked over" : "the buyer has " + (control ? "just enough money" : "one too little"))
                + ": paid " + d.Paid + ", in the jar " + d.Jar + ", goods " + d.Plates + ", counts as bought " + d.Marked + ", told to eat " + d.Eat + ", notices bought " + bought + " too expensive " + dear
                + ", goods still in use " + used + ", seller stays " + stays;
            sFvnoBug = control ? !d.Sold : part == 0 ? d.Sold : d.Paid == 0 && d.Marked;
            sFvnoGood = control ? d.Sold : d.Nothing && used == 0 && stays;
            buyer.InteractionQueue.CancelAllInteractions();
            if (control || !sFvnoGood) return;
            // the same table goes on selling
            buyer.Household.SetFamilyFunds(kFvnoFunds);
            FvnoUntil(run, 1f, "the buyer free again", delegate { return buyer.CurrentInteraction == null; });
            bool again = FvnoBuy(run, t, seller, buyer, false, null, -1).Sold;
            buyer.InteractionQueue.CancelAllInteractions();
            sFvnoWhat += ", the next purchase works " + again;
            sFvnoGood = again;
        }

        // ---- undo --------------------------------------------------------------------------------------------------------

        static void FvnoUndo()
        {
            sFvnoRunId++;  // ends the task
            foreach (FvnoWas w in sFvnoSims)
            {
                Sim s = w.Sim;
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                bool busy = s.Posture is BakeSaleTable.TendTablePosture || FvnoQueued(s, typeof(Eat));
                foreach (GameObject f in sFvnoFood) if (!f.HasBeenDestroyed && f.IsActorUsingMe(s)) busy = true;
                if (busy) s.SetObjectToReset();  // ends his posture without the table
                if (s.Household != null && s.Household.FamilyFunds != w.Funds) s.Household.SetFamilyFunds(w.Funds);
                s.Motives.SetValue(CommodityKind.Hunger, w.Hunger);
                if (!w.Topic) ActiveTopic.RemoveTopicFromSim(s, "Purchased Bake Sale Item");
                List<BuffNames> more = new List<BuffNames>();
                foreach (BuffInstance b in s.BuffManager.Buffs) if (!w.Buffs.Contains(b.Guid)) more.Add(b.Guid);
                foreach (BuffNames b in more) s.BuffManager.RemoveElement(b);
            }
            foreach (GameObject g in sFvnoMade)
            {
                if (g == null || g.HasBeenDestroyed) continue;
                BakeSaleTable t = g as BakeSaleTable;
                if (t != null) { t.SetSeller(null); t.CleanupTable(null); }
                g.Destroy();
            }
            foreach (GameObject f in sFvnoFood) if (!f.HasBeenDestroyed) f.Destroy();
            if (sFvnoSelected != null && !sFvnoSelected.HasBeenDestroyed && sFvnoSelected != Sim.ActiveActor && sFvnoSelected.Household == Household.ActiveHousehold) PlumbBob.SelectActor(sFvnoSelected);
            sFvnoSims.Clear(); sFvnoMade.Clear(); sFvnoFood.Clear();
            sFvnoSelected = null; sFvnoBase = null; sFvnoPart = -1;
            sFvnoCase = sFvnoWhat = sFvnoVoidWhy = null;
            sFvnoOver = sFvnoBug = sFvnoGood = false;
        }
    }
}
