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
    // Forced repros for docs/12317 (one agent step per switch; ops setup (case=...)|trigger|read|undo). SIMULATED: no order is given and
    // nobody walks; trigger calls the decisive lines of EA and the fix's step with prepared values, in one command. read prints
    // "<switch> force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG" with the counter deltas since trigger.
    // Objects are made for the test; undo takes them away and puts the money back.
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
        static readonly string[][] kFvnoCases = { new string[] { "buyer", "seller", "control" }, new string[] { "player", "auto", "control" },
            new string[] { "eating", "tank", "control" } };
        const BindingFlags kFvnoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFvnoPrice = 2;
        const int kFvnoFunds = 1000;

        // What undo puts back for a Sim of the test
        class FvnoWas
        {
            public Sim Sim;
            public int Funds;
        }

        static int sFvnoPart = -1;
        static string sFvnoCase, sFvnoWhat;
        static bool sFvnoBug, sFvnoGood;
        static int[] sFvnoBase;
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
                if (part == 2) FvnoContest(); else FvnoSale(part);
                r["given"] = true;
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFvnoBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int w = kFvnoWould[part];
            int would = c[w] - sFvnoBase[w], fixd = c[w + 1] - sFvnoBase[w + 1], err = c[w + 2] - sFvnoBase[w + 2];
            bool on = ModOn(sw) == true;
            string verdict = sFvnoWhat == null || err != 0 ? "NOBUG"
                : sFvnoCase == "control" ? (sFvnoGood && !sFvnoBug && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && would > 0 && fixd == 0 && sFvnoBug && !sFvnoGood ? "BROKEN"
                : on && would == 0 && fixd > 0 && sFvnoGood && !sFvnoBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force " + sFvnoCase + " (switch " + (on ? "on" : "off") + "): " + (sFvnoWhat ?? "the trigger step failed")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // ---- the Sims ----------------------------------------------------------------------------------------------------

        static Sim FvnoTake(Sim s)
        {
            FvnoWas w = new FvnoWas();
            w.Sim = s;
            w.Funds = s.Household.FamilyFunds;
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
            return s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.Household != null && s.LotHome != null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                && s.SimDescription.YoungAdultOrAbove && !s.IsPerformingAService && !FvnoTaken(s);
        }

        // An adult of the player's household, or a townsperson
        static Sim FvnoFind(bool mine)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (FvnoFit(s) && s.IsSelectable == mine && (s.Household == Household.ActiveHousehold) == mine) return FvnoTake(s);
            throw new McpException("setup: no adult " + (mine ? "of the player's household" : "townsperson") + " on a lot");
        }

        static void FvnoBeside(GameObject o, GameObject s)
        {
            if (!GlobalFunctions.PlaceAtGoodLocation(o, new World.FindGoodLocationParams(s.Position), false)) throw new McpException("setup: no room for " + o.GetType().Name);
        }

        // ---- bake sale (bakesalecancel, bakesalepoor) ----------------------------------------------------------------------

        static void FvnoSaleSetup(int part, string kind)
        {
            // The player's Sim buys, or in the cases seller and auto sells
            Sim mine = FvnoFind(true), other = FvnoFind(false);
            Sim seller = kind == "seller" || kind == "auto" ? mine : other;
            BakeSaleTable t = GlobalFunctions.CreateObjectOutOfWorld("tableBakeSale", ProductVersion.EP2) as BakeSaleTable;
            if (t == null) throw new McpException("setup: no bake sale table made (Ambitions missing?)");
            sFvnoMade.Add(t);
            FvnoBeside(t, mine);
            t.SetUpForNPC(seller);  // EA's stock of goods
            t.SetSeller(seller);
            t.VanillaPrice = t.ChocolatePrice = t.OtherPrice = kFvnoPrice;
            foreach (ServingContainer f in FvnoPlates(t)) sFvnoFood.Add(f);
            if (sFvnoFood.Count < 2) throw new McpException("setup: only " + sFvnoFood.Count + " goods on the table");
        }

        static List<ServingContainer> FvnoPlates(BakeSaleTable t) { return t.GetContainedObjectList<ServingContainer>(BakeSaleTable.kPlateContainmentSlots); }

        // One purchase at the till
        class FvnoDeal
        {
            public int Paid, Jar, Plates;   // changes
            public bool Marked, Mark, Told; // EA's order goes on as "bought" (notice and meal), it is still marked as the seller's, the buyer hears a reason
            public bool Sold { get { return Paid == kFvnoPrice && Jar == kFvnoPrice && Plates == -1 && Marked; } }
            public bool Nothing { get { return Paid == 0 && Jar == 0 && Plates == 0 && !Marked; } }
        }

        // The two linked orders are built as EA's PurchaseAutonomously.Run builds them, but never enter a queue. Then the till: the fix's
        // step and, unless it declines, EA's PurchaseBakedGood. (EA's own call does the same through the hook, which finds the seller's
        // order by the running task; that search is not part of the test.)
        static FvnoDeal FvnoBuy(BakeSaleTable t, Sim seller, Sim buyer, bool auto, bool buyerCancels, bool sellerCancels)
        {
            MethodInfo step = null;
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type fixes = a.GetType("Ts3Fixes.Fixes", false);
                if (fixes != null) step = fixes.GetMethod("VnoDeclineSale", kFvnoAll);
                if (step != null) break;
            }
            if (step == null) throw new McpException("ts3fixes has no VnoDeclineSale (older package)");
            InteractionPriority prio = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionDefinition d = BakeSaleTable.BrowseOrPurchaseFromSim.Singleton;
            BakeSaleTable.BrowseOrPurchaseFromSim sale = (BakeSaleTable.BrowseOrPurchaseFromSim)d.CreateInstance(buyer, seller, prio, auto, true);
            BakeSaleTable.BrowseOrPurchaseFromSim look = (BakeSaleTable.BrowseOrPurchaseFromSim)d.CreateInstance(seller, buyer, prio, auto, true);
            sale.IsMaster = true;
            look.IsMaster = false;
            sale.Table = look.Table = t;
            sale.BrowseReason = "";
            look.LinkedInteractionInstance = sale;
            sale.BakedGood = look.BakedGood = FvnoPlates(t)[0];
            if (buyerCancels) look.Cancelled = true;
            if (sellerCancels) sale.Cancelled = true;

            int funds = buyer.FamilyFunds, jar = t.Money, plates = FvnoPlates(t).Count;
            bool finished = seller.HasExitReason(ExitReason.Finished);
            object[] p = { sale, t, sale.BakedGood, buyer };
            try
            {
                bool declined = (bool)step.Invoke(null, p);
                sale.BakedGood = (GameObject)p[2];
                if (!declined) t.PurchaseBakedGood(ref sale.BakedGood, buyer);
            }
            finally { if (!finished) seller.RemoveExitReason(ExitReason.Finished); }  // the fix ends the seller's order with it; he has none here
            FvnoDeal r = new FvnoDeal();
            r.Paid = funds - buyer.FamilyFunds;
            r.Jar = t.Money - jar;
            r.Plates = FvnoPlates(t).Count - plates;
            r.Marked = sale.IsMaster && sale.BakedGood != null;
            r.Mark = sale.IsMaster;
            r.Told = !string.IsNullOrEmpty(sale.BrowseReason);
            return r;
        }

        static void FvnoSale(int part)
        {
            BakeSaleTable t = (BakeSaleTable)sFvnoMade[0];
            bool control = sFvnoCase == "control", auto = sFvnoCase == "auto", sells = auto || sFvnoCase == "seller";
            Sim seller = sFvnoSims[sells ? 0 : 1].Sim, buyer = sFvnoSims[sells ? 1 : 0].Sim;
            buyer.Household.SetFamilyFunds(part == 0 ? kFvnoFunds : control ? kFvnoPrice : kFvnoPrice - 1);
            FvnoDeal d = FvnoBuy(t, seller, buyer, auto, sFvnoCase == "buyer", part == 0 && sFvnoCase == "seller");
            sFvnoWhat = "SIMULATED, " + (part == 0 ? control ? "nobody cancels" : "the " + sFvnoCase + "'s order is cancelled before the till" : "the buyer has " + (control ? "just enough money" : "one too little"))
                + ": paid " + d.Paid + ", in the jar " + d.Jar + ", goods " + d.Plates + ", goes on as bought " + d.Marked + ", order still the seller's " + d.Mark + ", reason for the buyer " + d.Told;
            sFvnoBug = control ? !d.Sold : part == 0 ? d.Sold : d.Paid == 0 && d.Marked;
            // a townsperson without money goes home by EA's own ending, which needs the seller's mark and the reason; else the order just ends
            sFvnoGood = control ? d.Sold : d.Nothing && d.Mark == auto && d.Told == auto;
            if (control || !sFvnoGood) return;
            buyer.Household.SetFamilyFunds(kFvnoFunds);  // the same table goes on selling
            sFvnoGood = FvnoBuy(t, seller, buyer, false, false, false).Sold;
            sFvnoWhat += ", the next purchase works " + sFvnoGood;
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

        static FieldInfo FvnoPlaces(object stand) { return FvnoContestType(stand).GetField("mEaters", kFvnoAll); }

        // Sims of the test: the host (player's Sim), then in the bug cases one who has joined already, then three guests
        static void FvnoContestSetup(string kind)
        {
            Sim host = FvnoFind(true);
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
            for (int i = kind == "control" ? 1 : 0; i < 4; i++) FvnoFind(false);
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

        static void FvnoContest()
        {
            GameObject g = sFvnoMade[0];
            Type contest = FvnoContestType(g);
            bool control = sFvnoCase == "control";
            Sim host = sFvnoSims[0].Sim, first = control ? null : sFvnoSims[1].Sim;
            Sim[] places = new Sim[kFvnoPlaces];
            places[0] = first;
            FvnoPlaces(g).SetValue(g, places);

            // the menu, as the click on the order builds it
            Type invite = contest.GetNestedType(sFvnoCase == "tank" ? "InviteToAppleBobbingContest" : "InviteToEatingContest", kFvnoAll);
            InteractionDefinition menu = (InteractionDefinition)invite.GetField("Singleton", kFvnoAll).GetValue(null);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(menu, g), host, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            List<ObjectPicker.TabInfo> tabs;
            List<ObjectPicker.HeaderInfo> headers;
            int rows;
            menu.PopulatePieMenuPicker(ref p, out tabs, out headers, out rows);

            // As many guests as the menu allows, and the host. A free place is given by hand (EA's JoinContest would make the Sim walk there);
            // with none free EA's JoinContest is asked: it answers before any walk.
            List<Sim> wanted = new List<Sim>();
            for (int i = control ? 1 : 2; i < sFvnoSims.Count && wanted.Count < rows; i++) wanted.Add(sFvnoSims[i].Sim);
            int asked = wanted.Count, seated = 0, refused = 0;
            wanted.Add(host);
            MethodInfo join = contest.GetMethod("JoinContest", kFvnoAll);
            foreach (Sim s in wanted)
            {
                int free = Array.IndexOf(places, null);
                if (free >= 0) { places[free] = s; seated++; continue; }
                object[] args = join.GetParameters().Length == 1 ? new object[] { s } : new object[] { s, Slot.None };
                if (!(bool)join.Invoke(g, args)) refused++;
            }
            int had = first == null ? 0 : 1;
            sFvnoWhat = "SIMULATED, " + (sFvnoCase == "tank" ? "apple bobbing" : "pie eating") + ", contestants before " + had + ": the menu lets the host pick " + rows + " guests, invited " + asked
                + ", places for them and the host " + (kFvnoPlaces - had) + ", took a place " + seated + ", refused by EA for want of a place " + refused;
            sFvnoBug = refused > 0;
            sFvnoGood = refused == 0 && seated == kFvnoPlaces - had;  // no guest too many, no place left empty
        }

        // ---- undo --------------------------------------------------------------------------------------------------------

        static void FvnoUndo()
        {
            foreach (FvnoWas w in sFvnoSims)
            {
                Sim s = w.Sim;
                if (s != null && !s.HasBeenDestroyed && s.Household != null && s.Household.FamilyFunds != w.Funds) s.Household.SetFamilyFunds(w.Funds);
            }
            foreach (GameObject g in sFvnoMade)
            {
                if (g == null || g.HasBeenDestroyed) continue;
                BakeSaleTable t = g as BakeSaleTable;
                if (t != null) { t.SetSeller(null); t.CleanupTable(null); }
                else FvnoPlaces(g).SetValue(g, null);
                g.Destroy();
            }
            foreach (GameObject f in sFvnoFood) if (!f.HasBeenDestroyed) f.Destroy();
            sFvnoSims.Clear(); sFvnoMade.Clear(); sFvnoFood.Clear();
            sFvnoBase = null; sFvnoPart = -1;
            sFvnoCase = sFvnoWhat = null;
            sFvnoBug = sFvnoGood = false;
        }
    }
}
