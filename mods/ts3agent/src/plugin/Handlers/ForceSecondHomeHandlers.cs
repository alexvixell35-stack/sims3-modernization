using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Agent
{
    // Forced repros for docs/12370. For the length of one call, without a pause, the played family's home is made to look like a second home (no
    // household, not their LotHome, on their list of properties), a base camp or a resort; then EA's own tests are asked and everything is put back.
    // "setup:" errors say nothing about the fix, "control failed" ends the run.
    public static partial class Handlers
    {
        static void RegisterForceSecondHome()
        {
            Dispatcher.Register("basecampprivate_force", SnhfPrivateCmd);
            Dispatcher.Register("secondkitchen_force", SnhfKitchenCmd);
            Dispatcher.Register("villaboat_force", SnhfBoatCmd);
            Dispatcher.Register("secondhomeowner_force", SnhfOwnerCmd);
            Dispatcher.Register("secondhome_check", SnhfCheckCmd);
        }

        const BindingFlags kSnhfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate int SnhfTest(Sim s, Lot home, out string text);  // -1: as EA's bug has it, 1: right, 0: neither
        delegate T SnhfAsk<T>();
        static int sSnhfScandals;

        static object SnhfPrivateCmd(Args a) { RequireLive(); return SnhfRun("basecampprivate", 118611, SnhfPrivate); }
        static object SnhfKitchenCmd(Args a) { RequireLive(); string op = a.Str("op", "run"); if (op == "home") return SnhfHome(true); if (op == "back") return SnhfBack(); return SnhfRun("secondkitchen", 118614, SnhfKitchen); }
        static object SnhfBoatCmd(Args a) { RequireLive(); return SnhfRun("villaboat", 118617, SnhfBoat); }
        static object SnhfOwnerCmd(Args a) { RequireLive(); string op = a.Str("op", "run"); if (op == "home") return SnhfHome(false); if (op == "back") return SnhfBack(); return SnhfRun("secondhomeowner", 118620, SnhfOwner); }

        static object SnhfCheckCmd(Args a)
        {
            RequireLive();
            string missing = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                FieldInfo f = t == null ? null : t.GetField("SnhHooks", kSnhfAll);
                if (f != null) missing = (string)f.GetValue(null);
            }
            if (missing == null) throw new McpException("setup: Ts3Fixes has no SnhHooks");
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "secondhome check: hooks missing: " + (missing == "" ? "none" : missing) + "; verdict: " + (missing == "" ? "OK" : "UNEXPECTED");
            return r;
        }

        // ---- one step before every run, op home: a teen or older of the played household stands in the open on the home lot, with nothing to do. In a load with
        // many tests he can have gone out since the test before. Op back: the place and the played Sim as before.
        static Sim sSnhfWho, sSnhfPlayed; static Vector3 sSnhfFrom;
        static GameObject sSnhfMicro;
        static GameObject SnhfMicrowave()
        {
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.CatalogName ?? "").ToLowerInvariant().IndexOf("microwave") < 0) continue;
                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
                if (o is Microwave) return o;
                if (o != null) o.Destroy();
            }
            throw new McpException("setup: the catalogue has no microwave");
        }

        static object SnhfHome(bool kitchen)
        {
            SnhfBack();
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.LotHome.LotType != LotType.Residential) throw new McpException("setup: the played household needs a home, a house");
            Sim s = Sim.ActiveActor;
            if (s == null || !s.IsHuman || !s.SimDescription.TeenOrAbove)
            {
                s = null;
                foreach (Sim x in h.Sims) if (x.IsHuman && x.SimDescription.TeenOrAbove) { s = x; break; }
                if (s == null) throw new McpException("setup: no teen or older of the played household is in this town");
                sSnhfPlayed = Sim.ActiveActor;
                Util.SelectGuard(s, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(s);
            }
            sSnhfWho = s; sSnhfFrom = s.Position;
            bool was = s.LotCurrent == h.LotHome;
            if (!was)
            {
                s.InteractionQueue.CancelAllInteractions();
                TstgPlace(s, h.LotHome);
                s.SetObjectToReset();
            }
            // buy_object leaves a microwave in the family inventory; EA offers cooking only on one that stands on a lot
            string made = "";
            if (kitchen && h.LotHome.GetObjects<Microwave>().Length == 0)
            {
                GameObject m = SnhfMicrowave();
                sSnhfMicro = m;
                // the test only reads its menu: a full garden is no reason to stop, so it stands in the fridge's place then
                try { TstgPlace(m, h.LotHome); }
                catch (McpException)
                {
                    Fridge[] cold = h.LotHome.GetObjects<Fridge>();
                    if (cold.Length == 0) throw;
                    m.SetPosition(cold[0].Position);
                }
                m.AddToWorld();
                made = ", a microwave with him";
            }
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "the played Sim " + (was ? "was at home" : "was put on the home lot") + made;
            return r;
        }

        static object SnhfBack()
        {
            Dictionary<string, object> r = Util.Obj();
            r["undone"] = sSnhfWho == null ? 0 : 1;
            if (sSnhfWho != null && !sSnhfWho.HasBeenDestroyed && (sSnhfWho.Position - sSnhfFrom).Length() > 5f) sSnhfWho.SetPosition(sSnhfFrom);
            if (sSnhfPlayed != null && !sSnhfPlayed.HasBeenDestroyed) { Util.SelectGuard(sSnhfPlayed, new Args(new Dictionary<string, object>())); PlumbBob.SelectActor(sSnhfPlayed); }
            sSnhfWho = null; sSnhfPlayed = null;
            if (sSnhfMicro != null && !sSnhfMicro.HasBeenDestroyed) sSnhfMicro.Destroy();
            sSnhfMicro = null;
            return r;
        }

        static object SnhfRun(string sw, int slot, SnhfTest test)
        {
            Household h = Household.ActiveHousehold;
            Sim s = Sim.ActiveActor;
            if (h == null || s == null || !s.SimDescription.TeenOrAbove || h.LotHome == null || s.LotCurrent != h.LotHome || h.LotHome.LotType != LotType.Residential)
                throw new McpException("setup: the played Sim must be a teen or older and stand on the home lot, a house");
            bool on = ModOn(sw) == true;
            int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
            int w = c[slot], f = c[slot + 1], e = c[slot + 2], v;
            string text;
            v = test(s, h.LotHome, out text);
            w = c[slot] - w; f = c[slot + 1] - f; e = c[slot + 2] - e;
            string verdict = v < 0 && !on && w > 0 && f == 0 && e == 0 ? "BROKEN" : v > 0 && on && f > 0 && w == 0 && e == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = sw + " force (switch " + (on ? "on" : "off") + "): " + text + "; controls ok; would " + w + ", fixed " + f + ", errors " + e + "; verdict: " + verdict;
            return r;
        }

        static FieldInfo SnhfField(Type t, string name)
        {
            FieldInfo f = t.GetField(name, kSnhfAll);
            if (f == null) throw new McpException("setup: no field " + name);
            return f;
        }

        static void SnhfControl(bool ok, string text) { if (!ok) throw new McpException("control failed: " + text); }

        // Asks while this lot is a house nobody lives in and the family lives elsewhere; owned: it is on their list of properties.
        static T SnhfAway<T>(Household h, Lot lot, bool owned, SnhfAsk<T> ask)
        {
            Lot other = null;
            foreach (Lot l in LotManager.AllLots) if (l != lot && l.IsResidentialLot && !l.IsWorldLot) { other = l; break; }
            if (other == null) throw new McpException("setup: no second house in this world");
            FieldInfo fh = SnhfField(typeof(Lot), "mHousehold"), fl = SnhfField(typeof(Household), "mLotHome"), ft = SnhfField(typeof(Lot), "mLotType");
            List<PropertyData> list = (List<PropertyData>)SnhfField(typeof(RealEstateManager), "mAllProperties").GetValue(h.RealEstateManager);
            object wh = fh.GetValue(lot), wl = fl.GetValue(h), wt = ft.GetValue(lot);
            PropertyData p = owned ? new PropertyData.PrivateLot(lot, h.RealEstateManager) : null;
            try
            {
                fh.SetValue(lot, null); fl.SetValue(h, other); ft.SetValue(lot, LotType.Residential);
                if (p != null) list.Add(p);
                return ask();
            }
            finally
            {
                if (p != null) list.Remove(p);
                ft.SetValue(lot, wt); fl.SetValue(h, wl); fh.SetValue(lot, wh);
            }
        }

        // How many orders of this kind does the object offer this Sim now? Through EA's own menu step and its whole test.
        static int SnhfOffers(Sim s, GameObject o, string kind)
        {
            int n = 0;
            foreach (InteractionObjectPair iop in new List<InteractionObjectPair>(o.Interactions))
            {
                if (iop.InteractionDefinition.GetType().FullName.IndexOf(kind) < 0) continue;
                List<InteractionObjectPair> all = new List<InteractionObjectPair>();
                iop.InteractionDefinition.AddInteractions(iop, s, all);
                foreach (InteractionObjectPair one in all)
                {
                    InteractionInstanceParameters p = new InteractionInstanceParameters(one, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    GreyedOutTooltipCallback tip = null;
                    if (one.InteractionDefinition.Test(ref p, ref tip) == InteractionTestResult.Pass) n++;
                }
            }
            return n;
        }

        static int SnhfKitchen(Sim s, Lot home, out string text)
        {
            GameObject micro = null, proc = null;
            foreach (Microwave m in home.GetObjects<Microwave>()) if (SnhfOffers(s, m, "Microwave_Have") > 0) micro = m;
            foreach (FoodProcessor m in home.GetObjects<FoodProcessor>()) if (SnhfOffers(s, m, "FoodProcessor_Have") > 0) proc = m;
            if (micro == null && proc == null) throw new McpException("setup: no microwave or food processor at home that offers cooking now; at home " + home.GetObjects<Microwave>().Length + " microwaves, " + home.GetObjects<FoodProcessor>().Length + " food processors, " + home.GetObjects<Fridge>().Length + " fridges");
            string t = ""; int bad = 0, good = 0;
            foreach (GameObject o in new GameObject[] { micro, proc })
            {
                string name = o == micro ? "microwave" : "food processor", kind = o == micro ? "Microwave_Have" : "FoodProcessor_Have";
                if (o == null) { t += (t == "" ? "" : ", ") + name + " none here"; continue; }
                int at = SnhfOffers(s, o, kind), mine = SnhfAway<int>(s.Household, home, true, delegate { return SnhfOffers(s, o, kind); });
                SnhfControl(SnhfAway<int>(s.Household, home, false, delegate { return SnhfOffers(s, o, kind); }) == 0, name + " in a house that is not theirs offers cooking");
                t += (t == "" ? "" : ", ") + name + " " + at + " dishes at home, " + mine + " in the second home";
                if (mine == 0) bad++; else if (mine == at) good++;
            }
            text = t;
            return bad > 0 && good == 0 ? -1 : good > 0 && bad == 0 ? 1 : 0;
        }

        static int SnhfOwner(Sim s, Lot home, out string text)
        {
            string[] kinds = { "PutInInventory", "PickUpStereo", "FirePit+PutAway", "ToggleGate" };
            string t = ""; int bad = 0, good = 0;
            foreach (string k in kinds)
            {
                GameObject o = null;
                foreach (GameObject x in home.GetObjects<GameObject>())
                    if (!x.InUse && (x.GetOwnerLot() == null || x.GetOwnerLot() == home) && SnhfOffers(s, x, k) > 0) { o = x; break; }
                if (o == null) { t += k + " none here, "; continue; }
                bool mine = SnhfAway<bool>(s.Household, home, true, delegate { return SnhfOffers(s, o, k) > 0; });
                SnhfControl(!SnhfAway<bool>(s.Household, home, false, delegate { return SnhfOffers(s, o, k) > 0; }), k + " offered in a house that is not theirs");
                SnhfControl(!SnhfAway<bool>(s.Household, home, true, delegate { return o.SimIsInOwnerHousehold(s); }), "the shared question changed for other callers");
                t += k + " " + mine + ", ";
                if (mine) good++; else bad++;
            }
            if (bad + good == 0) throw new McpException("setup: nothing at home that can be picked up, put away or switched");
            text = "offered in the second home: " + t.TrimEnd(' ', ',');
            return good == 0 ? -1 : bad == 0 ? 1 : 0;
        }

        static int SnhfBoat(Sim s, Lot home, out string text)
        {
            CarOwnable car = GlobalFunctions.CreateObjectOutOfWorld("CarHatchback") as CarOwnable;
            if (car == null) throw new McpException("setup: no car was made");
            bool use;
            try
            {
                car.SetOwnerLot(home);
                SnhfControl(s.CanUseVehicleRightNow(car, true, true), "the car of the home cannot be used");
                use = SnhfAway<bool>(s.Household, home, true, delegate { return s.CanUseVehicleRightNow(car, true, true); });
                SnhfControl(!SnhfAway<bool>(s.Household, home, false, delegate { return s.CanUseVehicleRightNow(car, true, true); }), "a car of somebody else's house can be used");
            }
            finally { car.Destroy(); }
            MooringPost post = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == home || l.IsWorldLot || l.Household != null) continue;
                foreach (MooringPost p in l.GetObjects<MooringPost>()) if (p.GetParkedBoat() == null) { post = p; break; }
                if (post != null) break;
            }
            text = "a car bought there can be used " + use + "; mooring post ";
            if (post == null) { text += "none in this world"; return use ? 1 : -1; }
            bool moored = SnhfSail(s, post.LotCurrent, true);
            SnhfControl(!SnhfSail(s, post.LotCurrent, false), "a boat was moored at a house that is not theirs");
            text += moored ? "taken" : "empty, boat in the inventory";
            return use && moored ? 1 : !use && !moored ? -1 : 0;
        }

        static bool SnhfSail(Sim s, Lot lot, bool owned)
        {
            BoatOwnable boat = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
            if (boat == null) throw new McpException("setup: no boat was made");
            try
            {
                boat.SetOwnerLot(s.LotHome);
                return SnhfAway<bool>(s.Household, lot, owned, delegate { boat.Park(lot, s, false); return boat.Parent is MooringPost; });
            }
            finally
            {
                if (s.Inventory.Contains(boat)) s.Inventory.RemoveByForce(boat);
                boat.UnParent();
                boat.Destroy();
            }
        }

        static ListenerAction SnhfHeard(Event e)
        {
            DisgracefulActionEvent d = e as DisgracefulActionEvent;
            if (d != null && d.DisgracefulActionType == DisgracefulActionType.WooHooInPublic) sSnhfScandals++;
            return ListenerAction.Keep;
        }

        static int SnhfScandal(Sim s)
        {
            sSnhfScandals = 0;
            CelebrityManager.WoohooDisgraceChecks(s, s);
            return sSnhfScandals;
        }

        // In a bed without its animation: EA's sitting posture needs a running state machine. The Sim has it only within one call.
        sealed class SnhfInBed : Posture
        {
            readonly IGameObject mBed;
            public SnhfInBed(IGameObject bed) { mBed = bed; }
            public override IGameObject Container { get { return mBed; } }
            public override string Name { get { return "SnhfInBed"; } }
            public override bool PerformIdleLogic { get { return false; } }
            protected override void PopulateInteractions() { }
            public override float Satisfaction(CommodityKind condition, IGameObject target) { return 0f; }
            public override InteractionInstance GetStandingTransition() { return null; }
            public override Sims3.SimIFace.Enums.ScriptPosture GetSacsPostureParameter() { return Sims3.SimIFace.Enums.ScriptPosture.Standing; }
            public override void Shoo(bool yield, List<Sim> shooedSims) { }
            public override Posture OnReset(IGameObject objectBeingReset) { return null; }
            public override bool AllowsReactionOverlay() { return false; }
            public override bool AllowsNormalSocials() { return false; }
            public override bool AllowsRouting() { return false; }
        }

        static int SnhfPrivate(Sim s, Lot home, out string text)
        {
            // a bed in a room that one door shuts off from the outside
            GameObject bed = null; CommonDoor door = null;
            foreach (IBed b in home.GetObjects<IBed>())
            {
                if (bed == null) bed = b as GameObject;
                List<CommonDoor> doors = home.GetObjectsInRoom<CommonDoor>(b.RoomId);
                if (b.RoomId != 0 && doors.Count == 1 && home.GetObjectsInRoom<IPortalConnectionObject>(b.RoomId).Count == 1) { bed = b as GameObject; door = doors[0]; break; }
            }
            if (bed == null) throw new McpException("setup: no bed at home");
            FieldInfo fp = SnhfField(typeof(Sim), "mPosture"), ft = SnhfField(typeof(Lot), "mLotType"), fs = SnhfField(typeof(Lot), "mCommercialSubType");
            object wp = fp.GetValue(s), wt = ft.GetValue(home), ws = fs.GetValue(home);
            ResortManager wr = home.ResortManager;
            Posture inBed = new SnhfInBed(bed);
            EventListener ear = EventTracker.AddListener(EventTypeId.kSimCommittedDisgracefulAction, SnhfHeard);
            int camp, gym, floor, rented = -1, free = -1;
            try
            {
                ft.SetValue(home, LotType.Commercial);
                fs.SetValue(home, CommercialLotSubType.kEP1_BaseCamp);
                fp.SetValue(s, new SnhfInBed(null));  // he may lie in his bed when the test comes
                floor = SnhfScandal(s);
                fp.SetValue(s, inBed);
                camp = SnhfScandal(s);
                fs.SetValue(home, CommercialLotSubType.kGym);
                gym = SnhfScandal(s);
                if (door != null)
                {
                    fs.SetValue(home, CommercialLotSubType.kEP10_Resort);
                    ResortManager m = new ResortManager(home);
                    home.ResortManager = m;
                    ulong id = s.SimDescription.SimDescriptionId, room = m.CreateNewVIPDoorGroup(0uL, door.ObjectId);
                    free = SnhfScandal(s);
                    m.FindVIPRoomData(room).SimDescriptionId = id;
                    m.CheckInSim(s, 3, room, new List<Sim>());
                    rented = SnhfScandal(s);
                }
            }
            finally
            {
                EventTracker.RemoveListener(ear);
                home.ResortManager = wr;
                fp.SetValue(s, wp); fs.SetValue(home, ws); ft.SetValue(home, wt);
            }
            SnhfControl(gym == 2, "a bed on a gym lot gave " + gym + " scandals, not 2");
            SnhfControl(floor == 2, "the base camp outside a bed gave " + floor + " scandals, not 2");
            SnhfControl(door == null || free == 2, "a resort room nobody rented gave " + free + " scandals, not 2");
            text = "scandals per WooHoo: own bed at the base camp " + camp + ", rented resort room " + (door == null ? "not tested (no bedroom with one door)" : rented.ToString()) + ", gym 2";
            return camp == 2 && (door == null || rented == 2) ? -1 : camp == 0 && (door == null || rented == 0) ? 1 : 0;
        }
    }
}
