using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;

namespace Ts3Agent
{
    // Forced repros for docs/12150 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Test chairs, the second house and the roommates are made for the test and taken back.
    // Op out puts the test fire out as EA does and says when EA has closed it: a destroyed fire leaves EA's list only when it is disposed of.
    public static partial class Handlers
    {
        static void RegisterForceFamilyFire()
        {
            Dispatcher.Register("fireinsurecar_force", delegate (Args a) { return FffqRun(a, 0); });
            Dispatcher.Register("fireownedlot_force", delegate (Args a) { return FffqRun(a, 1); });
            Dispatcher.Register("orphanroommate_force", delegate (Args a) { return FffqRun(a, 2); });
        }

        static readonly string[] kFffqSwitch = { "fireinsurecar", "fireownedlot", "orphanroommate" };
        static readonly int[] kFffqWould = { 109800, 109803, 109812 };
        const BindingFlags kFffqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFffqBase;
        static bool sFffqSet;
        delegate void FffqInfo(Household h, out bool grown, out bool child, out bool grownHome, out bool childHome, out bool pet);
        delegate List<GameObject> FffqTile(ulong lot, LotLocation at);
        delegate void FffqVoid();
        static readonly List<GameObject> sFffqMade = new List<GameObject>();
        static Household sFffqHouse;
        static Lot sFffqLot;
        static Vector3 sFffqAt;
        static GameObject sFffqBurns, sFffqSold;
        static Sims3.Gameplay.RealEstate.PropertyData sFffqOwned;
        static int sFffqWorth, sFffqFunds;
        static bool sFffqBug, sFffqSlowed;
        static string sFffqWhat;
        static readonly List<Sim> sFffqBurning = new List<Sim>();  // Sims who burnt before the test: they are not its business

        static bool FffqOnFire(Sim s) { return Sims3.Gameplay.Services.FirefighterSituation.IsSimOnFire(s); }

        static Delegate FffqFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFffqAll)); }  // bind-ok: EA's concrete methods
        static object FffqGet(object o, Type t, string f) { return t.GetField(f, kFffqAll).GetValue(o); }
        // An empty outdoor tile of the lot that can burn.
        static Vector3 FffqSpot(Lot lot, Vector3 awayFrom)
        {
            FffqTile tile = (FffqTile)FffqFn(typeof(FffqTile), null, typeof(Fire), "GetObjectsOnFireTile");
            for (int i = 0; i < 200; i++)
            {
                Vector3 p = lot.GetRandomPosition(false, true, TerrainType.LotTerrain);
                LotLocation at = LotLocation.Invalid;
                if (World.GetLotLocation(p, ref at) != lot.LotId || tile(lot.LotId, at).Count != 0 || Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 1.5f).Length != 0) continue;
                if (awayFrom == Vector3.Zero || (p - awayFrom).Length() > 4f) return p;
            }
            throw new McpException("no empty tile on the lot");
        }

        // A copy of a home object that chars in a fire (never destroyed by it), worth something.
        static GameObject FffqCopy(GameObject of, Vector3 at, int price)
        {
            GameObject g = GlobalFunctions.CreateObject(of.GetResourceKeyForClone(false), at, 0, Vector3.UnitZ) as GameObject;
            if (g == null) throw new McpException("no copy of " + of.GetType().Name);
            sFffqMade.Add(g);
            typeof(GameObject).GetField("mPurchasedPrice", kFffqAll).SetValue(g, price);
            if (price > 0 && g.Value < 100) throw new McpException("the copy is worth " + g.Value);
            return g;
        }

        static GameObject FffqChair()
        {
            foreach (Sims3.Gameplay.Objects.Seating.ChairDining c in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Seating.ChairDining>())
                if (c != null && !c.HasBeenDestroyed && !c.Charred && c.GetFireType() == Sims3.Gameplay.Controllers.FireType.Chars) return c;
            throw new McpException("no dining chair in town to copy");
        }

        static void FffqPlace(Lot lot, bool sold)
        {
            if (lot.FireManager.FireCount != 0) throw new McpException("it burns there already");
            GameObject of = FffqChair();
            sFffqLot = lot;
            sFffqAt = FffqSpot(lot, Vector3.Zero);
            sFffqBurns = FffqCopy(of, sFffqAt, 1000);
            sFffqWorth = sFffqBurns.Value;
            if (sold) sFffqSold = FffqCopy(of, FffqSpot(lot, sFffqAt), 1000);
        }

        static Fire FffqLight()
        {
            sFffqFunds = sFffqHouse.FamilyFunds;
            Fire f = Sims3.Gameplay.Controllers.FireManager.AddFire(sFffqAt, true);
            if (f == null) throw new McpException("no fire at the test chair");
            return f;
        }

        // The hour until EA chars what stands on the tile, without the wait; then the fire is out.
        static void FffqBurn(Fire f)
        {
            ((FffqVoid)FffqFn(typeof(FffqVoid), f, typeof(Fire), "StateChangeObjects"))();
            bool black = sFffqBurns.Charred;
            FffqPutOut();
            if (!black) throw new McpException("the test chair did not char");
        }

        // EA's own list, not a search on the lot; ExtinguishFireNow is what EA's "put all fires out" calls.
        static int FffqPutOut()
        {
            if (sFffqLot == null || sFffqLot.FireManager == null) return 0;
            List<Fire> all = (List<Fire>)FffqGet(sFffqLot.FireManager, typeof(Sims3.Gameplay.Controllers.FireManager), "mFires");
            if (all == null) return 0;
            foreach (Fire x in new List<Fire>(all)) if (x != null && !x.HasBeenDestroyed) x.ExtinguishFireNow(true);
            return sFffqLot.FireManager.FireCount;
        }

        static void FffqNoteBurning()
        {
            sFffqBurning.Clear();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s != null && !s.HasBeenDestroyed && s.InWorld && FffqOnFire(s)) sFffqBurning.Add(s);
        }

        // A Sim who caught fire at the test's fire must not go on burning after it.
        static void FffqSaveBurning()
        {
            if (sFffqLot == null) return;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.InWorld && s.LotCurrent == sFffqLot && FffqOnFire(s) && !sFffqBurning.Contains(s)) Sims3.Gameplay.Services.FirefighterSituation.PutFireOnSimOut(s);
        }

        static object FffqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFffqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FffqUndo(); sFffqSet = true; FffqNoteBurning(); FffqSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFffqSet; FffqUndo(); return r; }
            if (!sFffqSet) throw new McpException(sw + "_force: run op setup first");
            if (op == "out") { int n = FffqPutOut(); r["line"] = "fires left " + n + ", out " + (n == 0); return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109814) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFffqBase = (int[])c.Clone(); FffqTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|out|read|undo");
            if (sFffqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFffqWould[part];
            int would = c[ws] - sFffqBase[ws], fixd = c[ws + 1] - sFffqBase[ws + 1], err = c[ws + 2] - sFffqBase[ws + 2];
            bool bug;
            string detail = FffqRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FffqSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFffqSwitch[part];
            switch (sw)
            {
                case "fireinsurecar":
                {
                    sFffqHouse = Household.ActiveHousehold;
                    if (sFffqHouse == null || sFffqHouse.LotHome == null) throw new McpException("no active household with a home");
                    FffqPlace(sFffqHouse.LotHome, true);
                    r["burns"] = sFffqWorth; r["sold"] = sFffqSold.Value;
                    break;
                }
                case "fireownedlot":
                {
                    sFffqHouse = Household.ActiveHousehold;
                    if (sFffqHouse == null || sFffqHouse.LotHome == null) throw new McpException("no active household with a home");
                    Lot house = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && l.IsResidentialLot && l.Household == null && l.LotId != ulong.MaxValue && !l.IsWorldLot && sFffqHouse.RealEstateManager.FindProperty(l) == null && l.FireManager != null && l.FireManager.FireCount == 0) { house = l; break; }
                    if (house == null) throw new McpException("no empty residential lot in town");
                    sFffqOwned = new Sims3.Gameplay.RealEstate.PropertyData.PrivateLot(house, sFffqHouse.RealEstateManager);
                    sFffqHouse.RealEstateManager.AddToProperties(sFffqOwned);
                    if (house.EffectiveHousehold != sFffqHouse) throw new McpException("the lot does not count as the family's");
                    FffqPlace(house, false);
                    r["lot"] = Util.LotName(house); r["burns"] = sFffqWorth;
                    break;
                }
                case "orphanroommate":
                {
                    foreach (Household h in Household.GetHouseholdsLivingInWorld())
                    {
                        bool child = false, grown = false;
                        foreach (SimDescription d in h.AllSimDescriptions)
                        {
                            if (d.IsPet) continue;
                            if (d.ChildOrBelow) child = true;
                            else if (d.DeathStyle == SimDescription.DeathType.None) grown = true;
                        }
                        if (child && grown) { sFffqHouse = h; break; }
                    }
                    if (sFffqHouse == null) throw new McpException("no family with a child in town");
                    r["family"] = sFffqHouse.Name;
                    break;
                }
            }
        }

        static void FffqTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFffqSwitch[part];
            switch (sw)
            {
                case "fireinsurecar":
                {
                    Fire f = FffqLight();
                    sFffqSold.Destroy();
                    FffqBurn(f);
                    break;
                }
                case "fireownedlot":
                {
                    Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Double, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
                    if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Double) throw new McpException("the game did not take speed 2");
                    Fire f = FffqLight();
                    sFffqSlowed = Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Normal;
                    FffqBurn(f);
                    break;
                }
                case "orphanroommate":
                {
                    List<ulong> list = (List<ulong>)FffqGet(Household.RoommateManager, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mRoommates");
                    List<ulong> added = new List<ulong>();
                    bool grown, child, grownHome, childHome, pet;
                    try
                    {
                        foreach (SimDescription d in sFffqHouse.AllSimDescriptions)
                            if (!d.IsPet && d.TeenOrAbove && !list.Contains(d.SimDescriptionId)) { added.Add(d.SimDescriptionId); list.Add(d.SimDescriptionId); }
                        ((FffqInfo)FffqFn(typeof(FffqInfo), null, typeof(Sims3.Gameplay.Services.GrimReaperSituation), "GetHouseholdInfo"))(sFffqHouse, out grown, out child, out grownHome, out childHome, out pet);
                    }
                    finally { foreach (ulong id in added) list.Remove(id); }
                    if (!child) throw new McpException("EA did not find the child");
                    sFffqBug = grown;
                    sFffqWhat = "a family with a child where every grown-up is only a roommate: somebody there to look after the child " + grown;
                    break;
                }
            }
        }

        static string FffqRead(int part, out bool bug)
        {
            if (part < 2)
            {
                float share = (float)FffqGet(null, typeof(Sims3.Gameplay.Controllers.FireManager), "kPercentOfObjectsCoveredByInsurance");
                int paid = sFffqHouse.FamilyFunds - sFffqFunds, due = (int)(sFffqWorth * share);
                if (sFffqLot.FireManager.FireCount != 0) throw new McpException("the fire is not out");
                bug = part == 0 ? paid > due : paid == 0 && !sFffqSlowed;
                return (part == 0 ? "one chair burnt, another sold during the fire" : "a chair burnt in the second house, told in time " + sFffqSlowed) + ": insurance due " + due + ", paid " + paid;
            }
            bug = sFffqBug;
            return sFffqWhat;
        }

        static void FffqUndo()
        {
            FffqPutOut();
            FffqSaveBurning();
            foreach (GameObject g in sFffqMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFffqMade.Clear();
            if (sFffqOwned != null && sFffqHouse != null) sFffqHouse.RealEstateManager.RemoveFromProperties(sFffqOwned);
            if (sFffqLot != null && sFffqFunds > 0) sFffqHouse.ModifyFamilyFunds(sFffqFunds - sFffqHouse.FamilyFunds);
            sFffqHouse = null; sFffqLot = null; sFffqBurns = null; sFffqSold = null; sFffqOwned = null;
            sFffqWorth = 0; sFffqFunds = 0; sFffqBug = false; sFffqSlowed = false; sFffqWhat = null;
            sFffqSet = false; sFffqBase = null; sFffqBurning.Clear();
        }
    }
}
