using System;
using System.Collections;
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
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/12238 (one agent step per repair; ops setup|trigger|do|read|undo; read prints
    // "<repair> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    // Off = what v0.3.6 did: the repair's runtime name is turned off, the released switch it repairs stays on.
    public static partial class Handlers
    {
        static void RegisterForcePlayerOrders()
        {
            Dispatcher.Register("shuffleorder_force", delegate (Args a) { return FpoRun(a, 0); });
            Dispatcher.Register("toiletorder_force", delegate (Args a) { return FpoRun(a, 1); });
            Dispatcher.Register("facilityhhwait_force", delegate (Args a) { return FpoRun(a, 2); });
            Dispatcher.Register("slotretryend_force", delegate (Args a) { return FpoRun(a, 3); });
            Dispatcher.Register("trashorder_force", delegate (Args a) { return FpoRun(a, 4); });
            Dispatcher.Register("visitfamily_force", delegate (Args a) { return FpoRun(a, 5); });
        }

        static readonly string[] kFpoSwitch = { "shuffleorder", "toiletorder", "facilityhhwait", "slotretryend", "trashorder", "visitfamily" };
        static readonly int[] kFpoWould = { 114860, 114872, 114875, 114863, 114869, 114866 };
        // released switches that must be on, else the old fault cannot show
        static readonly string[][] kFpoNeeds = { new string[] { "shuffleboardnpccap" }, new string[] { "facilityplan", "facilityplanhh", "showerpeeplan", "showerpeeplanhh" },
            new string[] { "facilityplan", "facilityplanhh" }, new string[] { "slotretry" }, new string[] { "trashoutsidefallback" }, new string[] { "visit", "visitarrive" } };
        const BindingFlags kFpoAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const float kFpoStayMinutes = 4f;    // toiletorder: still in the line after this long = he keeps his order (the planner looks once a sim-minute)
        const float kFpoLineMinutes = 2f;    // toiletorder: he stands in the line this long before the planner may move him
        const float kFpoPauseMinutes = 20f;  // FacilityPlanCore.kCooldownMinutes: the planner's pause for a Sim it has moved
        const float kFpoEvictMinutes = 14f;  // facilityhhwait: EA ends the wait at a shower after 15 (shipped tuning)

        static int[] sFpoBase;
        static bool sFpoSet, sFpoDone, sFpoBug, sFpoBalloon, sFpoBlocked;
        static Vector3 sFpoHomeAt = Vector3.Invalid;
        static string sFpoWhat;
        static Type sFpoMod;
        static Sim sFpoSim, sFpoOther, sFpoHolder;
        static GameObject sFpoObj, sFpoTwin;
        static Lot sFpoLot;
        static InteractionInstance sFpoOrder, sFpoFirst;
        static long sFpoSince, sFpoBegan;
        static float sFpoChance = -1f;
        static int sFpoUnits;
        static float[] sFpoMean;
        static readonly List<GameObject> sFpoMade = new List<GameObject>(), sFpoHeld = new List<GameObject>();
        static readonly List<Sim> sFpoQuiet = new List<Sim>();

        static object FpoGet(Type t, object o, string f)
        {
            FieldInfo i = t.GetField(f, kFpoAll);
            if (i == null) throw new McpException("no field " + t.Name + "." + f);
            return i.GetValue(o);
        }

        static void FpoPut(Type t, object o, string f, object v)
        {
            FieldInfo i = t.GetField(f, kFpoAll);
            if (i == null) throw new McpException("no field " + t.Name + "." + f);
            i.SetValue(o, v);
        }

        static object FpoMod(string f) { return FpoGet(sFpoMod, null, f); }

        static object FpoCall(string m, params object[] args)
        {
            foreach (MethodInfo i in sFpoMod.GetMethods(kFpoAll))
                if (i.Name == m && i.GetParameters().Length == args.Length) return i.Invoke(null, args);  // our own mod's helper, not an EA method
            throw new McpException("no method Fixes." + m);
        }

        static void FpoForget(object core, string field, ulong key)
        {
            IDictionary d = FpoGet(core.GetType(), core, field) as IDictionary;
            if (d != null) d.Remove(key);
        }

        static float FpoMinutes(long since) { return since == 0 ? 0f : (SimClock.CurrentTicks - since) / (float)SimClock.ConvertToTicks(1f, TimeUnit.Minutes); }

        static InteractionInstance FpoOrder(InteractionDefinition d, IGameObject target, Sim s)
        {
            InteractionInstance ii = d.CreateInstance(target, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            if (ii == null) throw new McpException("the order could not be made");
            return ii;
        }

        static InteractionDefinition FpoDef(Type t) { return (InteractionDefinition)t.GetField("Singleton", kFpoAll | BindingFlags.DeclaredOnly).GetValue(null); }

        static Sim FpoActive()
        {
            Sim s = Sim.ActiveActor;
            if (s == null || s.LotHome == null || !s.IsHuman || !s.SimDescription.TeenOrAbove) throw new McpException("no active teen or adult with a home");
            return s;
        }

        static Sim FpoMate(Sim not)
        {
            foreach (Sim s in not.Household.Sims) if (s != not && s.IsHuman && s.SimDescription.TeenOrAbove && s.InWorld && !s.IsSleeping) return s;
            return null;
        }

        static Sim FpoNpc(params Sim[] not)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && Array.IndexOf(not, s) < 0 && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.Elder && !s.SimDescription.IsPregnant
                    && !s.SimDescription.IsGhost && !s.SimDescription.IsRobot && !s.SimDescription.IsMummy && s.Service == null && s.SimDescription.AssignedRole == null && s.LotCurrent != null && !s.IsSleeping && s.Household != null && s.Parent == null)
                    return s;
            throw new McpException("no idle adult NPC");
        }

        static Vector3 FpoSpot(GameObject o, Vector3 near)
        {
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, new World.FindGoodLocationParams(near), out pos, out fwd)) throw new McpException("no room for a test object or Sim");
            return pos;
        }

        static void FpoStep(Sim s, GameObject o)
        {
            s.InteractionQueue.CancelAllInteractions();
            if (s.LotCurrent != o.LotCurrent || (s.Position - o.Position).Length() > 6f) s.SetPosition(FpoSpot(s, o.PositionOnFloor));
        }

        static GameObject FpoCopy(GameObject like)
        {
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(like.GetResourceKey()) as GameObject;
            if (o == null) throw new McpException("no copy of " + like.GetType().Name);
            sFpoMade.Add(o);
            return o;
        }

        static void FpoPlace(GameObject o, Vector3 at) { o.SetPosition(at); o.AddToWorld(); }

        static bool FpoHas(Sim s, InteractionInstance ii) { return s.InteractionQueue.HasInteraction(ii); }

        static bool FpoFree(GameObject o) { return !o.InUse && (o.Repairable == null || !o.Repairable.Broken); }

        static object FpoRun(Args a, int part)
        {
            RequireLive();
            string sw = kFpoSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFpoSet; FpoUndo(); return r; }
            if (op == "setup")
            {
                FpoUndo();
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) { sFpoMod = asm.GetType("Ts3Fixes.Fixes", false); if (sFpoMod != null) break; }
                if (sFpoMod == null) throw new McpException("ts3fixes is not loaded");
                foreach (string n in kFpoNeeds[part]) if (ModOn(n) != true) throw new McpException("the released switch " + n + " is off");
                sFpoSet = true;
                FpoSetup(part, r);
                return r;
            }
            if (!sFpoSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 114877) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpoBase = (int[])c.Clone(); FpoTrigger(part, r); sFpoSince = SimClock.CurrentTicks; return r; }
            if (op == "do") { FpoDo(part, a.Str("what"), r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|do|read|undo");
            if (sFpoBase == null || !sFpoDone) throw new McpException(sw + "_force: the case has not come to its end yet");
            int ws = kFpoWould[part];
            int would = c[ws] - sFpoBase[ws], fixd = c[ws + 1] - sFpoBase[ws + 1], err = c[ws + 2] - sFpoBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 || sFpoWhat.StartsWith("NOSETUP") ? "NOBUG" : would > 0 && fixd == 0 && sFpoBug ? "BROKEN" : fixd > 0 && would == 0 && !sFpoBug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + sFpoWhat + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void FpoSetup(int part, Dictionary<string, object> r)
        {
            switch (part)
            {
                case 0:
                    foreach (Shuffleboard b in Sims3.Gameplay.Queries.GetObjects<Shuffleboard>()) if (!b.InUse && b.ReferenceList.Count == 0) { sFpoObj = b; break; }
                    if (sFpoObj == null) throw new McpException("no idle shuffleboard in this world");
                    // the order stays the player's when he has switched to another Sim: a Sim of the household who isn't the active one, if there is one
                    sFpoSim = FpoMate(FpoActive()) ?? FpoActive();
                    r["activeSim"] = sFpoSim == Sim.ActiveActor;
                    break;
                case 1: FpoLineSetup(true); break;
                case 2: FpoLineSetup(false); break;
                case 3: FpoSeatSetup(r); break;
                case 4:
                    sFpoSim = FpoActive();
                    FpoTrashSetup(r);
                    break;
                case 5: FpoVisitSetup(r); break;
            }
        }

        // A lot with an outdoor can that takes rubbish and without a waste chute, home first (a tower has a chute, and EA goes to the
        // nearest of the two). An indoor can is put down beside the Sim, nearer than the outdoor one: v0.3.6 takes the nearest can.
        static void FpoTrashSetup(Dictionary<string, object> r)
        {
            GameObject indoor = null;
            foreach (TrashcanIndoor t in Sims3.Gameplay.Queries.GetObjects<TrashcanIndoor>()) if (t.InWorld && !t.InUse) { indoor = t; break; }
            if (indoor == null) throw new McpException("no indoor can in this world to copy");
            List<Lot> lots = new List<Lot>();
            lots.Add(sFpoSim.LotHome);
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && !lots.Contains(l)) lots.Add(l);
            GameObject can = FpoCopy(indoor);
            Vector3 stand = Vector3.Invalid, spot = Vector3.Invalid;
            foreach (Lot l in lots)
            {
                if (l.IsHouseboatLot() || l.CountObjects<WasteChute>() != 0) continue;
                foreach (TrashcanOutside t in l.GetObjects<TrashcanOutside>())
                {
                    if (!t.InWorld || t.InUse || t.IsCanFull() || !FpoFree(t) || t.BoobyTrapComponent != null && t.BoobyTrapComponent.CanTriggerTrap(sFpoSim.SimDescription)) continue;
                    if (!FpoTrashSpots(l, t, can, out stand, out spot)) continue;
                    sFpoObj = t;
                    sFpoLot = l;
                    break;
                }
                if (sFpoObj != null) break;
            }
            if (sFpoObj == null) throw new McpException("no lot with a free outdoor can, room beside it and no waste chute");
            sFpoSim.InteractionQueue.CancelAllInteractions();
            sFpoHomeAt = sFpoSim.Position;
            sFpoSim.SetPosition(stand);
            FpoPlace(can, spot);
            r["lot"] = sFpoLot.Name; r["home"] = sFpoLot == sFpoSim.LotHome; r["indoor"] = Math.Round((spot - stand).Length(), 1); r["outdoor"] = Math.Round((sFpoObj.Position - stand).Length(), 1);
            sFpoUnits = ((Trashcan)sFpoObj).TrashUnitsUsed;
        }

        // On the lot, some metres from the outdoor can: a place for the Sim, and beside it one for the indoor can, nearer to him than the other.
        static bool FpoTrashSpots(Lot l, GameObject outdoor, GameObject indoor, out Vector3 stand, out Vector3 spot)
        {
            Vector3 fwd, side = outdoor.ForwardVector;
            stand = spot = Vector3.Invalid;
            for (int i = 0; i < 4; i++)
            {
                side = new Vector3(side.z, 0f, -side.x);
                if (!GlobalFunctions.FindGoodLocation(sFpoSim, new World.FindGoodLocationParams(outdoor.PositionOnFloor + side * 5f), out stand, out fwd) || LotManager.GetLotAtPoint(stand) != l) continue;
                if (!GlobalFunctions.FindGoodLocation(indoor, new World.FindGoodLocationParams(stand), out spot, out fwd) || LotManager.GetLotAtPoint(spot) != l) continue;
                if ((spot - stand).Length() + 1f < (outdoor.Position - stand).Length()) return true;
            }
            return false;
        }

        // One Sim of the household is ordered to the toilet (shower) first; a free shower stands in the open, so that no locked
        // bathroom door hides it. The learned length of a use is set back for the test: the planner then predicts from its start value.
        static void FpoLineSetup(bool toilet)
        {
            sFpoSim = FpoActive();
            sFpoLot = sFpoSim.LotHome;
            GameObject shower = null;
            foreach (Shower o in sFpoLot.GetObjects<Shower>()) if (FpoFree(o)) { shower = o; break; }
            if (shower == null) throw new McpException("no free shower at home");
            sFpoObj = shower;
            if (toilet)
            {
                sFpoObj = null;
                foreach (Toilet o in sFpoLot.GetObjects<Toilet>()) if (FpoFree(o)) { sFpoObj = o; break; }
                if (sFpoObj == null) throw new McpException("no free toilet at home");
            }
            sFpoOther = FpoMate(sFpoSim) ?? FpoNpc(sFpoSim);
            sFpoHolder = FpoNpc(sFpoSim, sFpoOther);
            if (toilet) foreach (Toilet o in sFpoLot.GetObjects<Toilet>()) if (o != sFpoObj && !o.InUse) { o.AddToUseList(sFpoHolder); sFpoHeld.Add(o); }
            sFpoTwin = FpoCopy(shower);
            FpoPlace(sFpoTwin, FpoSpot(sFpoTwin, sFpoLot.EntryPoint()));
            float[] mean = (float[])FpoMod("sFpMean");
            sFpoMean = (float[])mean.Clone();
            for (int i = 0; i < mean.Length; i++) mean[i] = 0f;
            foreach (Sim s in new Sim[] { sFpoSim, sFpoOther }) ((IDictionary)FpoMod("sFpCool")).Remove(s.ObjectId.Value);  // no pause left from the other arm
            FpoStep(sFpoOther, sFpoObj);
            FpoNeeds();
            sFpoFirst = FpoOrder(toilet ? FpoDef(typeof(Toilet).GetNestedType("UseToilet", kFpoAll)) : Shower.TakeShower.Singleton, sFpoObj, sFpoOther);
            if (!sFpoOther.InteractionQueue.Add(sFpoFirst)) throw new McpException("the first Sim refused");
            FpoStep(sFpoSim, sFpoObj);
        }

        // The first Sim's need is held low, so that his use lasts longer than the test.
        static void FpoNeeds()
        {
            sFpoOther.Motives.SetValue(CommodityKind.Bladder, -60f);
            sFpoOther.Motives.SetValue(CommodityKind.Hygiene, -60f);
            sFpoSim.Motives.SetValue(CommodityKind.Hygiene, 20f);
            sFpoSim.Motives.SetValue(CommodityKind.Bladder, 20f);
        }

        static bool FpoChair(GameObject o)
        {
            return o != null && o.InWorld && o.GetType().Name.IndexOf("Chair") >= 0 && o.Sittable is SittableComponent && FpoParts(o).Count == 1 && !(o is Sims3.Gameplay.Objects.Seating.IHasSeatingGroup);
        }

        // A copy of a single chair (from home, else from anywhere in the world), in the room where a Sim of the household stands. More
        // copies on its standing places follow in the next step: no walk to it can be planned then, although it is free.
        static void FpoSeatSetup(Dictionary<string, object> r)
        {
            sFpoSim = FpoActive();
            GameObject like = null;
            foreach (GameObject o in sFpoSim.LotHome.GetObjects<GameObject>()) if (FpoChair(o)) { like = o; break; }
            r["fromHome"] = like != null;
            if (like == null) foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>()) if (FpoChair(o)) { like = o; break; }
            if (like == null) throw new McpException("no single chair in this world to copy");
            sFpoSim.InteractionQueue.CancelAllInteractions();
            if (sFpoSim.LotCurrent != sFpoSim.LotHome) sFpoSim.SetPosition(FpoSpot(sFpoSim, sFpoSim.LotHome.EntryPoint()));
            GameObject seat = FpoCopy(like);
            foreach (Sim s in sFpoSim.Household.Sims)
            {
                if (s.LotCurrent != sFpoSim.LotHome || !s.InWorld) continue;
                World.FindGoodLocationParams f = new World.FindGoodLocationParams(s.PositionOnFloor);
                f.RequiredRoomID = s.RoomId;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(seat, f, out pos, out fwd)) continue;
                FpoPlace(seat, pos);
                sFpoObj = seat;
                break;
            }
            if (sFpoObj == null) throw new McpException("no room for a chair in a room where a Sim of the household stands");
            r["chair"] = like.GetType().Name; r["room"] = seat.RoomId;
        }

        // Asked in the step after FpoSeatSetup, when the chair stands in the world. true = the chair was ready before this call.
        static bool FpoSeatBlock()
        {
            if (sFpoBlocked) return true;
            List<PartData> parts = FpoParts(sFpoObj);
            if (!sFpoObj.InWorld || parts.Count == 0) return false;
            foreach (PartData p in parts)
                foreach (Slot k in p.RoutingSlot)
                    FpoPlace(FpoCopy(sFpoObj), sFpoObj.GetPositionOfSlot(k, sFpoSim.SimDescription.AgeGenderSpecies, false));
            sFpoBlocked = true;
            return false;
        }

        static List<PartData> FpoParts(GameObject seat)
        {
            List<PartData> l = new List<PartData>();
            foreach (PartData p in ((SittableComponent)seat.Sittable).PartDataList.Values) l.Add(p);
            return l;
        }

        // Two adults of one townie household, out of sight at home, with nothing to do; and a place far away that takes both.
        static void FpoVisitSetup(Dictionary<string, object> r)
        {
            sFpoChance = (float)FpoGet(typeof(Lot), null, "kChanceOfBringingOtherPeopleToCommunityLot");
            foreach (Household h in Household.GetHouseholdsLivingInWorld())
            {
                if (h == null || h == Household.ActiveHousehold || h.IsServiceNpcHousehold || h.LotHome == null || h.LotHome.IsHouseboatLot() || h.LotHome.BuildableShells.Length != 0 || h.Pets.Count != 0) continue;
                if (!(bool)FpoCall("FarFromViewers", h.LotHome.EntryPoint())) continue;
                List<Sim> two = new List<Sim>();
                foreach (Sim s in h.Sims)
                    if (s != null && s.IsNPC && s.InWorld && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsGhost && !s.SimDescription.HasActiveRole && !s.IsSleeping && s.Posture == s.Standing && (bool)FpoCall("TownieUnseen", s, null)) two.Add(s);
                if (two.Count < 2) continue;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || !l.IsCommunityLot || l.IsWorldLot || l.IsHouseboatLot() || l.BuildableShells.Length != 0 || (l.Position - h.LotHome.Position).Length() < 150f || !(bool)FpoCall("FarFromViewers", l.EntryPoint())) continue;
                    if (l.CommercialLotSubType == CommercialLotSubType.kEP10_Resort || l.CommercialLotSubType == CommercialLotSubType.kEP10_Diving) continue;
                    MetaAutonomyVenueType v = l.GetMetaAutonomyVenueType();
                    MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(v);
                    if (t == null || v == MetaAutonomyVenueType.FireStation || !t.AllowSimToFollow(two[1])) continue;
                    sFpoLot = l;
                    break;
                }
                if (sFpoLot == null) continue;
                sFpoSim = two[0]; sFpoOther = two[1];
                break;
            }
            if (sFpoSim == null) throw new McpException("no two unseen townies of one household, or no place far away for them");
            foreach (Sim s in new Sim[] { sFpoSim, sFpoOther })
            {
                s.Autonomy.IncrementAutonomyDisabled();
                sFpoQuiet.Add(s);
                s.InteractionQueue.CancelAllInteractions();
                if (s.LotCurrent != s.LotHome) s.SetPosition(FpoSpot(s, s.LotHome.EntryPoint()));
            }
            r["to"] = sFpoLot.GetMetaAutonomyVenueType().ToString();
        }

        static void FpoTrigger(int part, Dictionary<string, object> r)
        {
            switch (part)
            {
                case 0: FpoShuffle(); break;
                case 1:
                case 2:
                    if (!object.ReferenceEquals(sFpoObj.SimLine.FirstSim, sFpoOther) || !sFpoObj.InUse) throw new McpException("the first Sim is not there");
                    FpoNeeds();
                    sFpoOrder = FpoOrder(sFpoObj is Toilet ? FpoDef(typeof(Toilet).GetNestedType("UseToilet", kFpoAll)) : Shower.TakeShower.Singleton, sFpoObj, sFpoSim);
                    if (part == 1) FpoPause(kFpoPauseMinutes);
                    if (!sFpoSim.InteractionQueue.Add(sFpoOrder)) throw new McpException("the order was refused");
                    break;
                case 3:
                {
                    Route route = sFpoSim.CreateRoute();
                    bool close;
                    SimRoutingComponent.PlanToUnusedPart(route, FpoParts(sFpoObj), null, false, out close);
                    route.DoRouteFail = false;
                    route.Plan();
                    if (close || route.PlanResult.Succeeded()) throw new McpException("the test chair can be reached after all");
                    sFpoOrder = FpoOrder(Sit.Singleton, sFpoObj, sFpoSim);
                    if (!sFpoSim.InteractionQueue.Add(sFpoOrder)) throw new McpException("the order was refused");
                    break;
                }
                case 4:
                {
                    object core = FpoMod("sTof");
                    core.GetType().GetMethod("Note").Invoke(core, new object[] { sFpoLot.LotId, SimClock.CurrentTicks, FpoCall("TofSpan") });  // as after one failed walk to the can
                    Vector3 p = FpoSpot(sFpoSim, sFpoSim.PositionOnFloor);
                    TrashPile pile = GlobalFunctions.CreateObject("TrashPileIndoor", p, sFpoSim.Level, Vector3.UnitZ) as TrashPile;
                    if (pile == null) throw new McpException("no rubbish pile");
                    sFpoMade.Add(pile);
                    sFpoOrder = FpoOrder(TrashPile.DisposeOutside.Singleton, pile, sFpoSim);
                    if (!sFpoSim.InteractionQueue.Add(sFpoOrder)) throw new McpException("the order was refused");
                    break;
                }
                case 5:
                    if (sFpoOther.CurrentInteraction != null || sFpoOther.LotCurrent != sFpoSim.LotCurrent) throw new McpException("the housemate is not free");
                    FpoPut(typeof(Lot), null, "kChanceOfBringingOtherPeopleToCommunityLot", 100f);  // EA's roll is forced; undo puts the shipped value back
                    sFpoOrder = VisitCommunityLot.Singleton.CreateInstance(sFpoLot, sFpoSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    if (!sFpoSim.InteractionQueue.Add(sFpoOrder)) throw new McpException("the trip was refused");
                    break;
            }
        }

        // One step, nobody walks: the next throw of an ordered game stands in the Sim's queue, the board's streak is past the cap,
        // and the rule is asked. Control: the same Sim playing on his own is still sent away.
        static void FpoShuffle()
        {
            object core = FpoMod("sSnc");
            Type bt = typeof(Shuffleboard);
            ulong id = sFpoObj.ObjectId.Value;
            object restart = FpoGet(bt, sFpoObj, "mShouldRestart");
            object tun = FpoCall("SncTun");
            MethodInfo round = core.GetType().GetMethod("RoundStart");
            int v = 0, n = 0;
            while (v == 0 && n++ < 200) v = (int)round.Invoke(core, new object[] { id, SimClock.CurrentTicks, 12, tun, null });
            if (v == 0) throw new McpException("the board never reaches the cap");
            FpoPut(bt, sFpoObj, "mShouldRestart", true);
            IList queue = (IList)FpoGet(typeof(InteractionQueue), sFpoSim.InteractionQueue, "mInteractionList");
            InteractionDefinition def = FpoDef(bt.GetNestedType("Play", kFpoAll));
            bool ended, control;
            try
            {
                ended = FpoAskShuffle(queue, FpoOrder(def, sFpoObj, sFpoSim));
                int[] c = (int[])AppDomain.CurrentDomain.GetData("ts3fixes.counters");
                int w = c[114860], f = c[114861];
                control = FpoAskShuffle(queue, def.CreateInstance(sFpoObj, sFpoSim, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true));
                if (c[114860] != w || c[114861] != f) control = false;  // his own game was taken for an order
            }
            finally
            {
                FpoPut(bt, sFpoObj, "mShouldRestart", restart);
                FpoForget(core, "mBoards", id);
                FpoForget(core, "mCool", sFpoSim.ObjectId.Value);
            }
            sFpoBug = ended;
            sFpoWhat = (control ? "" : "NOSETUP ") + "after " + n + " rounds the cap is reached; the ordered game is ended " + ended + "; control, his own game: ended " + control;
            sFpoDone = true;
        }

        static bool FpoAskShuffle(IList queue, InteractionInstance play)
        {
            play.SetAsContinuation(play.InteractionDefinition.CreateInstance(play.Target, play.InstanceActor, play.GetPriority(), play.Autonomous, true), false);  // follows the last throw
            queue.Add(play);
            try { return (bool)FpoCall("SncBefore", play); }
            finally { queue.Remove(play); }
        }

        // Asked once a second: "first" = the start is reached, "end" = the case has come to its end.
        static void FpoDo(int part, string what, Dictionary<string, object> r)
        {
            bool line = part == 1 || part == 2;
            if (line) sFpoOther.Motives.SetValue(part == 1 ? CommodityKind.Bladder : CommodityKind.Hygiene, -60f);
            if (what == "first")
            {
                r["ready"] = line ? object.ReferenceEquals(sFpoObj.SimLine.FirstSim, sFpoOther) && sFpoObj.InUse && sFpoObj.ActorsUsingMe.Contains(sFpoOther)
                    : part == 5 ? sFpoOther.CurrentInteraction == null && sFpoSim.CurrentInteraction == null && sFpoSim.LotCurrent == sFpoSim.LotHome && sFpoOther.LotCurrent == sFpoSim.LotHome
                    : (part != 3 || FpoSeatBlock()) && sFpoSim.CurrentInteraction == null;
                return;
            }
            if (!sFpoDone && line) FpoLineEnd(part == 1);
            if (!sFpoDone && part == 3)
            {
                ThoughtBalloonManager.BalloonData b = sFpoSim.ThoughtBalloonManager == null ? null : sFpoSim.ThoughtBalloonManager.CurrentBalloon;
                if (b != null && (b.Icon + " " + b.LowIcon + " " + b.HighIcon).IndexOf("routefail") >= 0) sFpoBalloon = true;
                if (!FpoHas(sFpoSim, sFpoOrder))
                {
                    if (sFpoBegan == 0) sFpoBegan = SimClock.CurrentTicks;
                    if (sFpoBalloon || FpoMinutes(sFpoBegan) >= 2f)
                    {
                        sFpoBug = !sFpoBalloon;
                        sFpoWhat = "ordered to a chair nobody can reach: the \"can't get there\" balloon was seen " + sFpoBalloon;
                        sFpoDone = true;
                    }
                }
            }
            if (!sFpoDone && part == 4 && !FpoHas(sFpoSim, sFpoOrder))
            {
                int more = ((Trashcan)sFpoObj).TrashUnitsUsed - sFpoUnits;
                bool pile = !sFpoMade[sFpoMade.Count - 1].HasBeenDestroyed;
                sFpoBug = more <= 0;
                sFpoWhat = "ordered to take rubbish outside on a remembered lot: units more in the outdoor can " + more + ", the pile still there " + pile;
                sFpoDone = true;
            }
            if (!sFpoDone && part == 5)
            {
                if (sFpoSim.LotCurrent == sFpoLot && sFpoBegan == 0) sFpoBegan = SimClock.CurrentTicks;
                bool with = sFpoOther.LotCurrent == sFpoLot;
                if (sFpoBegan != 0 && (with || FpoMinutes(sFpoBegan) >= 5f) || !FpoHas(sFpoSim, sFpoOrder) && FpoMinutes(sFpoSince) >= 10f)
                {
                    sFpoBug = !with;
                    sFpoWhat = (sFpoBegan == 0 ? "NOSETUP " : "") + "an unseen townie visits a community lot, EA's roll for company forced to yes: he arrived " + (sFpoBegan != 0) + ", his housemate is there too " + with
                        + ", in a group " + (sFpoSim.GetSituationOfType<Sims3.Gameplay.Situations.GroupingSituation>() != null);
                    sFpoDone = true;
                }
            }
            r["ready"] = sFpoDone;
            if (sFpoDone) r["what"] = sFpoWhat;
        }

        // The planner's own pause for a Sim it has moved ends in this many sim-minutes (it asks at the first moment in the line).
        static void FpoPause(float left)
        {
            ((IDictionary)FpoMod("sFpCool"))[sFpoSim.ObjectId.Value] = SimClock.CurrentTicks - SimClock.ConvertToTicks(kFpoPauseMinutes - left, TimeUnit.Minutes);
        }

        static void FpoLineEnd(bool toilet)
        {
            bool inLine = sFpoObj.SimLine.SimsInQueue.Contains(sFpoSim);
            if (toilet && sFpoBegan == 0) FpoPause(inLine ? kFpoLineMinutes : kFpoPauseMinutes);
            if (inLine && sFpoBegan == 0) sFpoBegan = SimClock.CurrentTicks;
            InteractionInstance moved = null;
            foreach (InteractionInstance ii in sFpoSim.InteractionQueue.InteractionList)
                if (ii != null && ii != sFpoOrder && ii is Shower.TakeShower && ii.Target != sFpoObj) { moved = ii; break; }
            float min = FpoMinutes(sFpoBegan);
            bool has = FpoHas(sFpoSim, sFpoOrder);
            if (moved == null && has && (sFpoBegan == 0 || min < (toilet ? kFpoStayMinutes : kFpoEvictMinutes))) return;
            string lead = sFpoBegan == 0 ? "NOSETUP (never in the line) " : "";
            if (toilet)
            {
                sFpoBug = moved != null;
                if (moved == null && !has) lead = "NOSETUP (the order ended in another way) ";
                sFpoWhat = lead + "ordered to use the busy toilet, a shower is free: sent to the shower instead " + (moved != null) + ", still waiting for the toilet " + has + ", after " + min.ToString("0.0") + " sim-minutes in the line";
            }
            else
            {
                if (moved == null) lead = "NOSETUP (he never moved) ";
                else if (min >= 7f && min < 9f) lead = "NOSETUP (between the two) ";
                sFpoBug = min < 7f;  // the poll sees the start of the wait up to a sim-minute late, so 9 here is 10 there
                sFpoWhat = lead + "ordered to a busy shower, another one is free: moved over " + (moved != null) + ", after " + min.ToString("0.0") + " sim-minutes really waited";
            }
            sFpoDone = true;
        }

        static void FpoUndo()
        {
            if (sFpoChance >= 0f) FpoPut(typeof(Lot), null, "kChanceOfBringingOtherPeopleToCommunityLot", sFpoChance);
            if (sFpoMean != null) { float[] m = (float[])FpoMod("sFpMean"); for (int i = 0; i < m.Length; i++) m[i] = sFpoMean[i]; }
            foreach (Sim s in sFpoQuiet) if (s != null && !s.HasBeenDestroyed) s.Autonomy.DecrementAutonomyDisabled();
            foreach (GameObject o in sFpoHeld) if (o != null && !o.HasBeenDestroyed) o.RemoveFromUseList(sFpoHolder);
            if (sFpoFirst != null && !sFpoOther.HasBeenDestroyed) sFpoOther.InteractionQueue.CancelAllInteractions();
            if (sFpoOrder != null && !sFpoSim.HasBeenDestroyed) sFpoSim.InteractionQueue.CancelAllInteractions();
            if (sFpoObj is TrashcanOutside && sFpoLot != null)
            {
                FpoForget(FpoMod("sTof"), "mFrom", sFpoLot.LotId);
                if (sFpoOrder != null && !sFpoObj.HasBeenDestroyed) ((Trashcan)sFpoObj).TrashUnitsUsed = sFpoUnits;
            }
            foreach (GameObject o in sFpoMade) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            if (sFpoHomeAt != Vector3.Invalid && sFpoSim != null && !sFpoSim.HasBeenDestroyed) sFpoSim.SetPosition(sFpoHomeAt);
            sFpoQuiet.Clear(); sFpoHeld.Clear(); sFpoMade.Clear();
            sFpoSim = null; sFpoOther = null; sFpoHolder = null; sFpoObj = null; sFpoTwin = null; sFpoLot = null; sFpoOrder = null; sFpoFirst = null; sFpoMean = null;
            sFpoSince = 0; sFpoBegan = 0; sFpoChance = -1f; sFpoUnits = 0; sFpoWhat = null;
            sFpoSet = false; sFpoDone = false; sFpoBug = false; sFpoBalloon = false; sFpoBlocked = false; sFpoHomeAt = Vector3.Invalid; sFpoBase = null;
        }
    }
}
