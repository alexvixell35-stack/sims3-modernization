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
    // Test chairs, the second house and the roommates are made for the test and taken back. firesafe burns a bed at home for some seconds.
    public static partial class Handlers
    {
        static void RegisterForceFamilyFire()
        {
            Dispatcher.Register("fireinsurecar_force", delegate (Args a) { return FffRun(a, 0); });
            Dispatcher.Register("fireownedlot_force", delegate (Args a) { return FffRun(a, 1); });
            Dispatcher.Register("firebravepanic_force", delegate (Args a) { return FffRun(a, 2); });
            Dispatcher.Register("firesafe_force", delegate (Args a) { return FffRun(a, 3); });
            Dispatcher.Register("orphanroommate_force", delegate (Args a) { return FffRun(a, 4); });
        }

        static readonly string[] kFffSwitch = { "fireinsurecar", "fireownedlot", "firebravepanic", "firesafe", "orphanroommate" };
        static readonly int[] kFffWould = { 109800, 109803, 109806, 109809, 109812 };
        const BindingFlags kFffAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFffBase;
        static bool sFffSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim FffPick(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant && !s.SimDescription.IsGhost
                    && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && !s.SimDescription.IsImaginaryFriend && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.LotCurrent.IsWorldLot
                    && !s.IsSleeping && s.Household != null && s.Parent == null)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    return s;
                }
            throw new McpException("no idle adult NPC on a lot");
        }

        delegate bool FffHelp(bool fighter, GameObject fire);
        delegate void FffInfo(Household h, out bool grown, out bool child, out bool grownHome, out bool childHome, out bool pet);
        delegate List<GameObject> FffTile(ulong lot, LotLocation at);
        delegate void FffVoid();
        static readonly List<GameObject> sFffMade = new List<GameObject>();
        static Household sFffHouse;
        static Sim sFffSim, sFffOther;
        static Lot sFffLot;
        static Vector3 sFffAt;
        static GameObject sFffBurns, sFffSold;
        static Sims3.Gameplay.RealEstate.PropertyData sFffOwned;
        static int sFffWorth, sFffFunds;
        static bool sFffBug, sFffSlowed;
        static string sFffWhat;

        static Delegate FffFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kFffAll)); }  // bind-ok: EA's concrete methods
        static object FffGet(object o, Type t, string f) { return t.GetField(f, kFffAll).GetValue(o); }
        static InteractionInstance FffMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kFffAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.Fire, 0f), false, true);
        }

        // An empty outdoor tile of the lot that can burn.
        static Vector3 FffSpot(Lot lot, Vector3 awayFrom)
        {
            FffTile tile = (FffTile)FffFn(typeof(FffTile), null, typeof(Fire), "GetObjectsOnFireTile");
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
        static GameObject FffCopy(GameObject of, Vector3 at)
        {
            GameObject g = GlobalFunctions.CreateObject(of.GetResourceKeyForClone(false), at, 0, Vector3.UnitZ) as GameObject;
            if (g == null) throw new McpException("no copy of " + of.GetType().Name);
            sFffMade.Add(g);
            typeof(GameObject).GetField("mPurchasedPrice", kFffAll).SetValue(g, 1000);
            if (g.Value < 100) throw new McpException("the copy is worth " + g.Value);
            return g;
        }

        static void FffPlace(Lot lot, bool sold)
        {
            if (lot.FireManager.FireCount != 0) throw new McpException("it burns there already");
            GameObject of = null;
            foreach (Sims3.Gameplay.Objects.Seating.ChairDining c in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Seating.ChairDining>())
                if (c != null && !c.HasBeenDestroyed && !c.Charred && c.GetFireType() == Sims3.Gameplay.Controllers.FireType.Chars) { of = c; break; }
            if (of == null) throw new McpException("no dining chair in town to copy");
            sFffLot = lot;
            sFffAt = FffSpot(lot, Vector3.Zero);
            sFffBurns = FffCopy(of, sFffAt);
            sFffWorth = sFffBurns.Value;
            if (sold) sFffSold = FffCopy(of, FffSpot(lot, sFffAt));
        }

        static Fire FffLight()
        {
            sFffFunds = sFffHouse.FamilyFunds;
            Fire f = Sims3.Gameplay.Controllers.FireManager.AddFire(sFffAt, true);
            if (f == null) throw new McpException("no fire at the test chair");
            return f;
        }

        // The hour until EA chars what stands on the tile, without the wait; then the fire is out.
        static void FffBurn(Fire f)
        {
            ((FffVoid)FffFn(typeof(FffVoid), f, typeof(Fire), "StateChangeObjects"))();
            bool black = sFffBurns.Charred;
            foreach (Fire x in sFffLot.GetObjects<Fire>()) if (x != null && !x.HasBeenDestroyed) x.Destroy();
            if (!black) throw new McpException("the test chair did not char");
        }

        static object FffRun(Args a, int part)
        {
            RequireLive();
            string sw = kFffSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FffUndo(); sFffSet = true; FffSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sFffSet; FffUndo(); return r; }
            if (!sFffSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 109814) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFffBase = (int[])c.Clone(); FffTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFffBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kFffWould[part];
            int would = c[ws] - sFffBase[ws], fixd = c[ws + 1] - sFffBase[ws + 1], err = c[ws + 2] - sFffBase[ws + 2];
            bool bug;
            string detail = FffRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FffSetup(int part, Dictionary<string, object> r)
        {
            string sw = kFffSwitch[part];
            switch (sw)
            {
                case "fireinsurecar":
                {
                    sFffHouse = Household.ActiveHousehold;
                    if (sFffHouse == null || sFffHouse.LotHome == null) throw new McpException("no active household with a home");
                    FffPlace(sFffHouse.LotHome, true);
                    r["burns"] = sFffWorth; r["sold"] = sFffSold.Value;
                    break;
                }
                case "fireownedlot":
                {
                    sFffHouse = Household.ActiveHousehold;
                    if (sFffHouse == null || sFffHouse.LotHome == null) throw new McpException("no active household with a home");
                    Lot house = null;
                    foreach (Lot l in LotManager.AllLots)
                        if (l != null && l.IsResidentialLot && l.Household == null && l.LotId != ulong.MaxValue && !l.IsWorldLot && sFffHouse.RealEstateManager.FindProperty(l) == null && l.FireManager != null && l.FireManager.FireCount == 0) { house = l; break; }
                    if (house == null) throw new McpException("no empty residential lot in town");
                    sFffOwned = new Sims3.Gameplay.RealEstate.PropertyData.PrivateLot(house, sFffHouse.RealEstateManager);
                    sFffHouse.RealEstateManager.AddToProperties(sFffOwned);
                    if (house.EffectiveHousehold != sFffHouse) throw new McpException("the lot does not count as the family's");
                    FffPlace(house, false);
                    r["lot"] = Util.LotName(house); r["burns"] = sFffWorth;
                    break;
                }
                case "firebravepanic":
                {
                    sFffSim = FffPick();
                    sFffOther = FffPick(sFffSim);
                    if (sFffOther.LotCurrent != sFffSim.LotCurrent)
                    {
                        Vector3 pos, fwd;
                        if (!GlobalFunctions.FindGoodLocation(sFffOther, new World.FindGoodLocationParams(sFffSim.Position), out pos, out fwd)) throw new McpException("no place beside the first Sim");
                        Terrain.Teleport(sFffOther, pos);
                    }
                    r["same_lot"] = sFffOther.LotCurrent == sFffSim.LotCurrent;
                    break;
                }
                case "firesafe":
                {
                    sFffHouse = Household.ActiveHousehold;
                    Lot home = sFffHouse == null ? null : sFffHouse.LotHome;
                    if (home == null) throw new McpException("no active household with a home");
                    if (home.FireManager.FireCount != 0) throw new McpException("it burns already");
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.SimDescription.Child && !s.IsBrave && s.Service == null && !s.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Coward) && !s.HasTrait(Sims3.Gameplay.ActorSystems.TraitNames.Daredevil) && (sFffSim == null || s.Household == sFffHouse)) sFffSim = s;
                    if (sFffSim == null) throw new McpException("no child in town");
                    Vector3 at, dir;
                    foreach (Sims3.Gameplay.Objects.Beds.Bed b in home.GetObjects<Sims3.Gameplay.Objects.Beds.Bed>())
                    {
                        if (b == null || b.HasBeenDestroyed || b.IsOutside || b.Level != 0) continue;
                        World.FindGoodLocationParams p = new World.FindGoodLocationParams(b.Position);
                        p.RequiredRoomID = b.RoomId;
                        sFffSim.InteractionQueue.CancelAllInteractions();
                        if (!GlobalFunctions.FindGoodLocation(sFffSim, p, out at, out dir)) continue;
                        Terrain.Teleport(sFffSim, at);
                        sFffLot = home; sFffAt = b.PositionOnFloor;
                        break;
                    }
                    if (sFffLot == null) throw new McpException("no bed in a ground floor room at home");
                    r["child"] = sFffSim.FullName;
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
                        if (child && grown) { sFffHouse = h; break; }
                    }
                    if (sFffHouse == null) throw new McpException("no family with a child in town");
                    r["family"] = sFffHouse.Name;
                    break;
                }
            }
        }

        static void FffTrigger(int part, Dictionary<string, object> r)
        {
            string sw = kFffSwitch[part];
            switch (sw)
            {
                case "fireinsurecar":
                {
                    Fire f = FffLight();
                    sFffSold.Destroy();
                    FffBurn(f);
                    break;
                }
                case "fireownedlot":
                {
                    Sims3.Gameplay.Gameflow.SetGameSpeed(Sims3.SimIFace.Gameflow.GameSpeed.Double, Sims3.Gameplay.Gameflow.SetGameSpeedContext.Gameplay);
                    if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Double) throw new McpException("the game did not take speed 2");
                    Fire f = FffLight();
                    sFffSlowed = Sims3.Gameplay.Gameflow.CurrentGameSpeed == Sims3.SimIFace.Gameflow.GameSpeed.Normal;
                    FffBurn(f);
                    break;
                }
                case "firebravepanic":
                {
                    if (sFffOther.LotCurrent != sFffSim.LotCurrent) throw new McpException("the two are not on one lot");
                    sFffSim.BuffManager.AddElement(BuffNames.BoostedCourage, Origin.FromFire);
                    sFffOther.BuffManager.AddElement(BuffNames.OnFire, Origin.FromFire);
                    bool burns = Sims3.Gameplay.Services.FirefighterSituation.IsSimOnFireAndNotBeingHelped(sFffOther), help, comes;
                    try
                    {
                        if (!sFffSim.IsBrave || !burns) throw new McpException("setup did not take: brave " + sFffSim.IsBrave + ", burning " + burns);
                        InteractionInstance i = FffMake(typeof(FireSource.ReactToFire), sFffOther, sFffSim);
                        help = ((FffHelp)FffFn(typeof(FffHelp), i, typeof(FireSource.ReactToFire), "TryToExtinguishFire"))(false, sFffOther);
                        comes = sFffSim.InteractionQueue.HasInteractionOfType(Sim.ExtinguishSim.Singleton);
                    }
                    finally
                    {
                        sFffSim.InteractionQueue.CancelAllInteractions();
                        sFffOther.BuffManager.RemoveElement(BuffNames.OnFire);
                        sFffOther.InteractionQueue.CancelAllInteractions();
                    }
                    if (!comes) throw new McpException("EA did not send the brave Sim to the burning one");
                    sFffBug = !help;
                    sFffWhat = "a brave Sim beside a burning one: sent to put him out True, reaction counts as help " + help + " (False = he panics first)";
                    break;
                }
                case "firesafe":
                {
                    if (sFffSim.IsOutside || sFffSim.LotCurrent != sFffLot) throw new McpException("the child is not in the house");
                    if (Sims3.Gameplay.Controllers.FireManager.AddFire(sFffAt, true) == null) throw new McpException("the bed did not catch fire");
                    sFffSim.InteractionQueue.CancelAllInteractions();
                    InteractionInstance i = FireSource.ReactToFire.Singleton.CreateInstance(sFffLot.FireManager.FireSource, sFffSim, new InteractionPriority(InteractionPriorityLevel.Fire, 0f), false, true);
                    if (!sFffSim.InteractionQueue.HasInteractionOfType(FireSource.ReactToFire.Singleton)) sFffSim.InteractionQueue.Add(i);
                    break;
                }
                case "orphanroommate":
                {
                    List<ulong> list = (List<ulong>)FffGet(Household.RoommateManager, typeof(Sims3.Gameplay.ActorSystems.RoommateManager), "mRoommates");
                    List<ulong> added = new List<ulong>();
                    bool grown, child, grownHome, childHome, pet;
                    try
                    {
                        foreach (SimDescription d in sFffHouse.AllSimDescriptions)
                            if (!d.IsPet && d.TeenOrAbove && !list.Contains(d.SimDescriptionId)) { added.Add(d.SimDescriptionId); list.Add(d.SimDescriptionId); }
                        ((FffInfo)FffFn(typeof(FffInfo), null, typeof(Sims3.Gameplay.Services.GrimReaperSituation), "GetHouseholdInfo"))(sFffHouse, out grown, out child, out grownHome, out childHome, out pet);
                    }
                    finally { foreach (ulong id in added) list.Remove(id); }
                    if (!child) throw new McpException("EA did not find the child");
                    sFffBug = grown;
                    sFffWhat = "a family with a child where every grown-up is only a roommate: somebody there to look after the child " + grown;
                    break;
                }
            }
        }

        static string FffRead(int part, out bool bug)
        {
            if (part < 2)
            {
                float share = (float)FffGet(null, typeof(Sims3.Gameplay.Controllers.FireManager), "kPercentOfObjectsCoveredByInsurance");
                int paid = sFffHouse.FamilyFunds - sFffFunds, due = (int)(sFffWorth * share);
                if (sFffLot.FireManager.FireCount != 0) throw new McpException("the fire is not out");
                bug = part == 0 ? paid > due : paid == 0 && !sFffSlowed;
                return (part == 0 ? "one chair burnt, another sold during the fire" : "a chair burnt in the second house, told in time " + sFffSlowed) + ": insurance due " + due + ", paid " + paid;
            }
            if (part == 3)
            {
                if (sFffLot.FireManager.FireCount == 0) throw new McpException("the fire went out too early");
                bug = !sFffSim.IsOutside;
                return "a child in a burning bedroom, some minutes later: outside " + sFffSim.IsOutside;
            }
            bug = sFffBug;
            return sFffWhat;
        }

        static void FffUndo()
        {
            if (sFffLot != null) foreach (Fire f in sFffLot.GetObjects<Fire>()) if (f != null && !f.HasBeenDestroyed) f.Destroy();
            foreach (GameObject g in sFffMade) if (g != null && !g.HasBeenDestroyed) g.Destroy();
            sFffMade.Clear();
            if (sFffOwned != null && sFffHouse != null) sFffHouse.RealEstateManager.RemoveFromProperties(sFffOwned);
            if (sFffLot != null && sFffFunds > 0) sFffHouse.ModifyFamilyFunds(sFffFunds - sFffHouse.FamilyFunds);
            if (sFffSim != null && !sFffSim.HasBeenDestroyed) sFffSim.BuffManager.RemoveElement(BuffNames.BoostedCourage);
            sFffHouse = null; sFffSim = null; sFffOther = null; sFffLot = null; sFffBurns = null; sFffSold = null; sFffOwned = null;
            sFffWorth = 0; sFffFunds = 0; sFffBug = false; sFffSlowed = false; sFffWhat = null;
            sFffSet = false; sFffBase = null;
        }
    }
}
