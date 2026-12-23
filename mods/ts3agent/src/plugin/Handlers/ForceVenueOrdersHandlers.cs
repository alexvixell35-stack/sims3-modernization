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
            Dispatcher.Register("contestplaces_force", FvnoContestRun);
        }

        static object FvnoCancelRun(Args a) { RequireLive(); return FvnoRun(a, 0); }
        static object FvnoPoorRun(Args a) { RequireLive(); return FvnoRun(a, 1); }
        static object FvnoContestRun(Args a) { RequireLive(); return FvnoRun(a, 2); }

        static readonly string[] kFvnoSwitch = { "bakesalecancel", "bakesalepoor", "contestplaces" };
        static readonly int[] kFvnoWould = { 116816, 116819, 116813 };  // would, fixed, errors
        static readonly string[][] kFvnoCases = { new string[] { "buyer", "seller", "auto", "control" }, new string[] { "player", "auto", "control" },
            new string[] { "eating", "tank", "control" } };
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
                if (part == 2) FvnoContestSetup(kind); else FvnoSaleSetup(part, kind);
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
            try { if (part == 2) FvnoContest(run); else FvnoSale(run, part); }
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
                if (!FvnoFit(s) || sFvnoPart == 2 && !FvnoCanPlay(s) || !s.IsSelectable || s.Household != Household.ActiveHousehold || !s.LotCurrent.IsResidentialLot) continue;
                sFvnoSelected = Sim.ActiveActor;
                Util.SelectGuard(s, new Args(Util.Obj()));  // never switches the household
                if (sFvnoSelected != s && !PlumbBob.SelectActor(s)) continue;
                return FvnoTake(s);
            }
            throw new McpException("setup: no awake adult of the player's household on a residential lot");
        }

        static Sim FvnoNpc(GameObject near)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (!FvnoFit(s) || sFvnoPart == 2 && !FvnoCanPlay(s) || s.IsSelectable || s.LotCurrent.IsWorldLot || s.Household == Household.ActiveHousehold || s.SimDescription.Elder) continue;
                FvnoTake(s);
                FvnoBeside(s, near);
                return s;
            }
            throw new McpException("setup: no idle adult townsperson on a lot");
        }

        static void FvnoBeside(GameObject o, GameObject s)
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
            if (t == null) throw new McpException("setup: no bake sale table made (Ambitions missing?)");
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

        // ---- contests (contestplaces) --------------------------------------------------------------------------------------

        const int kFvnoPlaces = 4;  // EA's, at both contests

        // Both contest classes are internal in EA's code: the type that declares the orders and the places
        static Type FvnoContestType(object stand)
        {
            Type t = stand.GetType();
            while (t != null && t.GetField("mEaters", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) == null) t = t.BaseType;
            if (t == null) throw new McpException("setup: no contest object: " + stand.GetType().FullName);
            return t;
        }

        // What EA asks of a guest, for both contests
        static bool FvnoCanPlay(Sim s)
        {
            return !s.IsEP11Bot && s.CurrentOutfitCategory != Sims3.SimIFace.CAS.OutfitCategories.Special && !s.BuffManager.HasElement(BuffNames.Stuffed) && !s.BuffManager.HasElement(BuffNames.Nauseous)
                && !s.MoodManager.StressInteractionTest() && !s.Motives.StressInteractionTest();
        }

        static bool FvnoPlays(Sim s) { return FvnoQueued(s, FvnoContestType(sFvnoMade[0]).GetNestedType("ParticipateInContest", kFvnoAll)); }

        static bool FvnoHasPlace(Sim s)
        {
            Sim[] all = (Sim[])FvnoContestType(sFvnoMade[0]).GetField("mEaters", kFvnoAll).GetValue(sFvnoMade[0]);
            return all != null && Array.IndexOf(all, s) >= 0;
        }

        // Sims of the test: the host (player's Sim), then in the bug cases one who has joined already, then three guests
        static void FvnoContestSetup(string kind)
        {
            Sim host = FvnoMine();
            bool tank = kind == "tank";
            // Seasons' own objects; the buy catalogue does not list them, so by key
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld(new ResourceKey(tank ? 0x98B048ul : 0x98B058ul, 0x319E4F1D, 0x78000000)) as GameObject;
            string want = tank ? "AppleBobbingContestTank" : "PieEatingContestStand";
            if (g == null || g.GetType().Name != want)
            {
                if (g != null) g.Destroy();
                throw new McpException("setup: the game makes no " + want + " (Seasons is not installed)");
            }
            sFvnoMade.Add(g);
            FvnoPlaceOnLot(g, host.LotCurrent);
            FvnoBeside(host, g);
            for (int i = kind == "control" ? 1 : 0; i < 4; i++) FvnoNpc(g);
        }

        static void FvnoPlaceOnLot(GameObject g, Lot first)
        {
            List<Lot> lots = new List<Lot>();
            lots.Add(first);
            foreach (Lot l in LotManager.AllLots) if (l != first && !l.IsWorldLot) lots.Add(l);
            foreach (Lot l in lots)
            {
                Vector3 pos = l.GetCenterPosition(), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(g, ref pos, ref fwd) && !NearLotCorner(g, l, ref pos, ref fwd)) continue;
                if (LotManager.GetLotAtPoint(pos) != l) continue;
                g.SetPosition(pos);
                g.SetForward(fwd);
                g.AddToWorld();
                if (g.LotCurrent != l) throw new McpException("setup: the new " + g.GetType().Name + " is not on its lot");
                return;
            }
            throw new McpException("setup: no lot has room for " + g.GetType().Name);
        }

        static void FvnoContest(int run)
        {
            GameObject g = sFvnoMade[0];
            Type contest = FvnoContestType(g);
            bool control = sFvnoCase == "control";
            List<Sim> all = new List<Sim>(), guests = new List<Sim>(), asked = new List<Sim>();
            foreach (FvnoWas w in sFvnoSims) all.Add(w.Sim);
            Sim host = all[0], first = control ? null : all[1];
            for (int i = control ? 1 : 2; i < all.Count; i++) guests.Add(all[i]);
            FvnoUntil(run, 0.5f, "all Sims of the test on the lot", delegate { return all.TrueForAll(delegate(Sim s) { return s.LotCurrent == g.LotCurrent; }); });
            if (first != null)
            {
                FvnoOrder(contest, "ParticipateInContest", g, first, false);
                FvnoUntil(run, 1f, "the first contestant at his place", delegate { return FvnoHasPlace(first) && !first.IsRouting; });
            }

            // the menu, as the click on the order builds it
            Type invite = contest.GetNestedType(sFvnoCase == "tank" ? "InviteToAppleBobbingContest" : "InviteToEatingContest", kFvnoAll);
            InteractionDefinition menu = (InteractionDefinition)invite.GetField("Singleton", kFvnoAll).GetValue(null);
            InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(menu, g), host, prio, false, true);
            List<ObjectPicker.TabInfo> tabs;
            List<ObjectPicker.HeaderInfo> headers;
            int rows;
            menu.PopulatePieMenuPicker(ref p, out tabs, out headers, out rows);
            List<object> listed = new List<object>();
            foreach (ObjectPicker.TabInfo t in tabs) foreach (ObjectPicker.RowInfo row in t.RowInfo) listed.Add(row.Item);
            foreach (Sim s in guests) if (asked.Count < rows && listed.Contains(s)) asked.Add(s);
            if (asked.Count < Math.Min(rows, guests.Count)) throw new FvnoVoid("the menu does not list the guests of the test: " + asked.Count + " of " + guests.Count);

            InteractionInstance order = menu.CreateInstance(g, host, prio, false, true);
            List<object> picked = new List<object>();
            foreach (Sim s in asked) picked.Add(s);
            order.SelectedObjects = picked;
            if (!host.InteractionQueue.Add(order)) throw new FvnoVoid("the host does not take the order to invite");
            FvnoUntil(run, 1f, "the invitation", delegate { return FvnoPlays(asked[0]); });

            // Everybody invited, and the host, takes a place or loses the order. Who has a place keeps it until the contest is over.
            List<Sim> wanted = new List<Sim>(asked);
            wanted.Add(host);
            List<Sim> seated = new List<Sim>();
            FvnoUntil(run, 2f, "a place or none for everybody", delegate
            {
                bool open = false;
                foreach (Sim s in wanted)
                {
                    if (FvnoHasPlace(s)) { if (!seated.Contains(s)) seated.Add(s); }
                    else if (seated.Contains(s)) throw new FvnoVoid("a Sim found no way to his place");
                    else if (FvnoPlays(s) || host.InteractionQueue.HasInteraction(order)) open = true;
                }
                if (first != null && !FvnoHasPlace(first)) throw new FvnoVoid("the first contestant has left");
                foreach (Sim s in (Sim[])contest.GetField("mEaters", kFvnoAll).GetValue(g) ?? new Sim[0]) if (s != null && !all.Contains(s)) throw new FvnoVoid("another Sim has joined on his own");
                return !open;
            });
            int left = wanted.Count - seated.Count, places = kFvnoPlaces - (first == null ? 0 : 1);
            sFvnoWhat = (sFvnoCase == "tank" ? "apple bobbing" : "pie eating") + ", contestants before " + (first == null ? 0 : 1) + ": the menu lets the host pick " + rows + " guests, invited " + asked.Count
                + ", places for them and the host " + places + ", took a place " + seated.Count + ", order lost for want of a place " + left;
            sFvnoBug = left > 0 && seated.Count == places;  // every place taken and still somebody asked in vain
            sFvnoGood = left == 0 && seated.Count == places;  // no guest too many, no place left empty

            foreach (Sim s in all) s.InteractionQueue.CancelAllInteractions();
            try { FvnoUntil(run, 1f, "the end of the contest", delegate { return !all.Exists(FvnoPlays); }); }
            catch (FvnoVoid) { }  // undo resets who is still there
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
                bool busy = s.Posture is BakeSaleTable.TendTablePosture || FvnoQueued(s, typeof(Eat)) || sFvnoPart == 2 && sFvnoMade.Count > 0 && FvnoPlays(s);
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
                else FvnoContestType(g).GetMethod("ResetContest", kFvnoAll).Invoke(g, null);  // EA's own: ends the contest, takes the food away
                g.Destroy();
            }
            foreach (GameObject f in sFvnoFood) if (!f.HasBeenDestroyed) f.Destroy();
            if (sFvnoSelected != null && !sFvnoSelected.HasBeenDestroyed && sFvnoSelected != Sim.ActiveActor && sFvnoSelected.Household == Household.ActiveHousehold)
            {
                Util.SelectGuard(sFvnoSelected, new Args(Util.Obj()));
                PlumbBob.SelectActor(sFvnoSelected);
            }
            sFvnoSims.Clear(); sFvnoMade.Clear(); sFvnoFood.Clear();
            sFvnoSelected = null; sFvnoBase = null; sFvnoPart = -1;
            sFvnoCase = sFvnoWhat = sFvnoVoidWhy = null;
            sFvnoOver = sFvnoBug = sFvnoGood = false;
        }
    }
}
