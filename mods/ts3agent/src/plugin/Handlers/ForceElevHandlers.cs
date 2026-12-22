using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Services;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros for docs/7702 (one agent step per switch; ops setup|trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger).
    //   elevatorslots_force:  five NPCs enter an empty car, the first leaves, a large dog enters and leaves; BROKEN = a spot that somebody
    //                         stands on is listed as free (or a spot is listed twice).
    //   elevatordelete_force: EA's delete callback of a middle elevator door, which is not really deleted; BROKEN = the floors above and below
    //                         are still linked to its car. undo links the lot again.
    //   floornumbers_force:   EA's floor number for a height of exactly one storey and for a millimetre more; BROKEN = they differ.
    //   butlerkeep_force:     a butler at the active household's home and EA's "somebody moved out" call for the lot; BROKEN = he leaves.
    //   highrisemail_force:   a neighbour household of a high-rise moves out and in again the way Edit Town does it; BROKEN = its mail slot
    //                         counts as one of a real household.
    //   residentdoor_force:   a resident at home is called to another lot; BROKEN = he does not come out of his own door.
    // Bridgeport has the elevators and high-rises. undo takes riders out, sends the butler away and removes the dog and the resident.
    public static partial class Handlers
    {
        static void RegisterForceElev()
        {
            Dispatcher.Register("elevatorslots_force", delegate (Args a) { return WelRun(a, 0); });
            Dispatcher.Register("elevatordelete_force", delegate (Args a) { return WelRun(a, 1); });
            Dispatcher.Register("floornumbers_force", delegate (Args a) { return WelRun(a, 2); });
            Dispatcher.Register("butlerkeep_force", delegate (Args a) { return WelRun(a, 3); });
            Dispatcher.Register("highrisemail_force", delegate (Args a) { return WelRun(a, 4); });
            Dispatcher.Register("residentdoor_force", delegate (Args a) { return WelRun(a, 5); });
        }

        static readonly string[] kWelSwitch = { "elevatorslots", "elevatordelete", "floornumbers", "butlerkeep", "highrisemail", "residentdoor" };
        static readonly int[] kWelWould = { 66060, 66063, 66066, 66069, 66072, 66075 };
        const BindingFlags kWelAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sWelBase;
        static bool sWelSet;
        // An idle adult human NPC on a lot, not in the list; his actions are cancelled.
        static Sim WelPick(params Sim[] not)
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

        // An object of this class: a new one out of the world, else one that is in town already.
        static T WelObj<T>(params string[] names) where T : GameObject
        {
            foreach (string n in names)
            {
                GameObject g = GlobalFunctions.CreateObjectOutOfWorld(n) as GameObject;
                T t = g as T;
                if (t != null) { sWelMade.Add(t); return t; }
                if (g != null) g.Destroy();
            }
            foreach (T t in Sims3.Gameplay.Queries.GetObjects<T>()) if (t != null && !t.HasBeenDestroyed && !t.InUse) return t;
            throw new McpException("no object of class " + typeof(T).Name + " (put one on a lot, or the pack is not installed)");
        }

        static readonly List<GameObject> sWelMade = new List<GameObject>();
        delegate void WelVoidFn();
        static object WelGet(object o, Type t, string f) { return t.GetField(f, kWelAll).GetValue(o); }
        static void WelSet(object o, Type t, string f, object v) { t.GetField(f, kWelAll).SetValue(o, v); }
        static Delegate WelFn(Type d, object o, Type t, string m) { return Delegate.CreateDelegate(d, o, t.GetMethod(m, kWelAll)); }  // bind-ok: EA's concrete methods
        static InteractionInstance WelMake(Type t, IGameObject target, Sim actor)
        {
            InteractionDefinition d = (InteractionDefinition)t.GetField("Singleton", kWelAll | BindingFlags.DeclaredOnly).GetValue(null);
            return d.CreateInstance(target, actor, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
        }
        static readonly List<Sim> sWelSims = new List<Sim>();
        static readonly Type sWelCarType = typeof(ElevatorInterior.ElevatorPortalComponent);
        static ElevatorInterior sWelCar;
        static ElevatorDoors sWelDoors;
        static Sim sWelNew;
        static Lot sWelLot;
        static Household sWelHh;
        static SimDescription sWelDesc;
        static Vector3 sWelDoorAt;
        static bool sWelBug;
        static string sWelWhat;

        // Spots on the free list that a rider holds, plus spots listed twice.
        static int WelBadSpots()
        {
            List<Slot> free = (List<Slot>)WelGet(sWelCar.ElevatorPortal, sWelCarType, "mAvailableSlots");
            System.Collections.IDictionary riders = (System.Collections.IDictionary)WelGet(sWelCar.ElevatorPortal, sWelCarType, "mAssignedSims");
            List<Slot> held = new List<Slot>();
            foreach (object e in riders.Values) held.Add((Slot)WelGet(e, e.GetType(), "mSlotAssignment"));
            int bad = 0;
            for (int i = 0; i < free.Count; i++) if (held.Contains(free[i]) || free.IndexOf(free[i]) != i) bad++;
            return bad;
        }

        static ServiceSituation WelButler()
        {
            foreach (Sim s in Butler.Instance.GetSimsAssignedToLot(sWelLot)) { ServiceSituation b = ServiceSituation.FindServiceSituationInvolving(s); if (b != null) return b; }
            return null;
        }

        static string WelState(Situation s) { object c = s == null ? null : WelGet(s, typeof(Situation), "mChild"); return c == null ? "none" : c.GetType().Name; }

        // A resident without a Sim whose door EA would use, were it asked about the right lot.
        static bool WelResident(Lot home, SimDescription d)
        {
            Sims3.Gameplay.Abstracts.Door door = d == null || d.CreatedSim != null ? null : home.GetAssociatedNPCDoor(d);
            if (door == null) return false;
            for (uint n = 0; n < door.PortalComponent.GetNumLanes(); n++)
                foreach (Slot s in door.PortalComponent.GetSlotsForLaneIndex(n))
                {
                    Vector3 at = door.GetPositionOfSlot(s);
                    LotLocation loc = LotLocation.Invalid;
                    if (home.IsRoomHidden(door.GetRoomIdOfSlot(s)) || !PlumbBob.SelectedActor.IsPointInLotSafelyRoutable(home, at)) continue;
                    World.GetLotLocation(at, ref loc);
                    if (!home.LotLocationIsPublicResidential(loc)) continue;
                    sWelLot = home; sWelDesc = d; sWelDoorAt = at;
                    return true;
                }
            return false;
        }

        static object WelRun(Args a, int part)
        {
            RequireLive();
            string sw = kWelSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { WelUndo(); sWelSet = true; WelSetup(part, r); return r; }
            if (op == "undo") { r["undone"] = sWelSet; WelUndo(); return r; }
            if (!sWelSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 66077) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sWelBase = (int[])c.Clone(); WelTrigger(part, r); return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sWelBase == null) throw new McpException(sw + "_force: run op trigger before read");
            int ws = kWelWould[part];
            int would = c[ws] - sWelBase[ws], fixd = c[ws + 1] - sWelBase[ws + 1], err = c[ws + 2] - sWelBase[ws + 2];
            bool bug;
            string detail = WelRead(part, out bug);
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bug ? "BROKEN" : fixd > 0 && would == 0 && !bug ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + detail + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        static void WelSetup(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                foreach (ElevatorInterior e in Sims3.Gameplay.Queries.GetObjects<ElevatorInterior>()) if (e != null && e.ElevatorPortal != null && e.DoorsObj != null && !e.InUse && e.ElevatorPortal.IsElevatorEmpty()) { sWelCar = e; break; }
                if (sWelCar == null) throw new McpException("no empty elevator in this world");
                for (int i = 0; i < 5; i++) sWelSims.Add(WelPick(sWelSims.ToArray()));
                SimDescription dog = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                if (dog == null) throw new McpException("no dog (Pets is not installed)");
                Household.PetHousehold.Add(dog);
                sWelNew = dog.Instantiate(sWelSims[0].Position);
            }
            else if (part == 1)
            {
                foreach (ElevatorDoors d in Sims3.Gameplay.Queries.GetObjects<ElevatorDoors>()) if (d != null && d.InteriorObj != null && !d.InUse && d.InteriorObj.ElevatorInteriorAbove != null && d.InteriorObj.ElevatorInteriorBelow != null) { sWelDoors = d; break; }
                if (sWelDoors == null) throw new McpException("no elevator with a floor above and below");
                r["lot"] = sWelDoors.LotCurrent.Name;
            }
            else if (part == 3)
            {
                sWelLot = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
                if (sWelLot == null || Butler.Instance == null) throw new McpException("no home, or no butler service (Late Night is not installed)");
                Butler.Instance.MakeServiceRequest(sWelLot, true, PlumbBob.SelectedActor.ObjectId, true);
            }
            else if (part == 4)
            {
                foreach (Lot l in LotManager.AllLots) if (l != null && l.VirtualSlotHouseholds != null && l.VirtualSlotHouseholds.Count > 0 && l.VirtualSlotHouseholds[0] != null && l.FindMailbox() is MailboxWall) { sWelLot = l; break; }
                if (sWelLot == null) throw new McpException("no high-rise with neighbours and a wall of mailboxes");
                sWelHh = sWelLot.VirtualSlotHouseholds[0];
                r["lot"] = sWelLot.Name;
            }
            else if (part == 5)
            {
                bool found = false;
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l == null || !l.HasVirtualResidentialSlots) continue;
                    if (l.VirtualSlotSims != null) foreach (SimDescription d in l.VirtualSlotSims) if (WelResident(l, d)) { found = true; break; }
                    if (!found && l.VirtualSlotHouseholds != null) foreach (Household h in l.VirtualSlotHouseholds) { if (h != null) foreach (SimDescription d in h.SimDescriptions) if (WelResident(l, d)) { found = true; break; } if (found) break; }
                    if (found) break;
                }
                if (!found) throw new McpException("no resident at home behind a door that the selected Sim can reach");
                r["sim"] = sWelDesc.FullName;
            }
        }

        static void WelTrigger(int part, Dictionary<string, object> r)
        {
            if (part == 0)
            {
                ElevatorInterior.ElevatorPortalComponent p = sWelCar.ElevatorPortal;
                foreach (Sim s in sWelSims) p.RegisterSim(s, Slot.None, false, 60f);
                p.UnregisterSim(sWelSims[0]);
                p.RegisterSim(sWelNew, Slot.None, false, 60f);
                p.UnregisterSim(sWelNew);
                int bad = WelBadSpots();
                sWelBug = bad > 0;
                sWelWhat = "after a large dog has left the car: spots listed as free that are not " + bad;
            }
            else if (part == 1)
            {
                ElevatorInterior car = sWelDoors.InteriorObj, up = car.ElevatorInteriorAbove, down = car.ElevatorInteriorBelow;
                sWelDoors.OnHandToolDeleted();
                sWelBug = up.ElevatorInteriorBelow == car || down.ElevatorInteriorAbove == car;
                sWelWhat = "floors still linked to the deleted elevator " + sWelBug;
            }
            else if (part == 2)
            {
                Vector3 at = PlumbBob.SelectedActor.Position;
                at.y = World.GetLevelHeight(at.x, at.z, 0) + 3f;
                int one = MailboxWall.GetFloorNumberFromPos(at);
                at.y += 0.001f;
                int more = MailboxWall.GetFloorNumberFromPos(at);
                sWelBug = one != 2 || more != 2;
                sWelWhat = "one storey up is floor " + one + ", a millimetre higher floor " + more;
            }
            else if (part == 3)
            {
                ServiceSituation b = WelButler();
                if (b == null) throw new McpException("butlerkeep_force: no butler has come to the lot");
                string before = WelState(b);
                if (before.StartsWith("LeaveLot")) throw new McpException("butlerkeep_force: the butler is leaving already");
                Service.OnMoveOut(sWelLot);
                string after = WelState(b);
                sWelBug = after != before;
                sWelWhat = "a neighbour moves out, butler " + before + " then " + after;
            }
            else if (part == 4)
            {
                List<Household> l = new List<Household>();
                l.Add(sWelHh);
                sWelLot.VirtualMoveOut(sWelHh);
                sWelLot.VirtualMoveIn(l);
                object map = WelGet(sWelLot.FindMailbox(), typeof(MailboxWall), "mAssignedDoors");
                MailboxDoor slot = null;
                foreach (ulong k in (IEnumerable<ulong>)map.GetType().GetProperty("Keys").GetValue(map, null)) if (k == sWelHh.HouseholdId) slot = ((PairedListDictionary<ulong, MailboxDoor>)map)[k];
                if (slot == null) throw new McpException("highrisemail_force: the household got no mail slot");
                sWelBug = !(bool)WelGet(slot, typeof(MailboxDoor), "mIsVirtual");
                sWelWhat = "mail slot of a neighbour counts as a real household's " + sWelBug;
            }
            else
            {
                Lot other = PlumbBob.SelectedActor.LotHome;
                foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.IsCommunityLot) { other = l; break; }
                sWelNew = sWelDesc.Instantiate(other);
                float d = sWelNew == null ? -1f : (sWelNew.Position - sWelDoorAt).Length();
                sWelBug = d < 0f || d > 2f;
                sWelWhat = "resident called to another lot appears " + d.ToString("0.0") + " m from the own door";
            }
        }

        static string WelRead(int part, out bool bug)
        {
            bug = sWelBug;
            return sWelWhat;
        }

        static void WelUndo()
        {
            if (sWelCar != null && sWelCar.ElevatorPortal != null)
            {
                foreach (Sim s in sWelSims) if (s != null && !s.HasBeenDestroyed) sWelCar.ElevatorPortal.UnregisterSim(s);
                sWelCar.SetObjectToReset();
            }
            if (sWelDoors != null) ElevatorInterior.ElevatorPortalComponent.UpdateAllElevatorPortalsOnLot(sWelDoors.LotCurrent);
            if (sWelLot != null && sWelHh == null && sWelDesc == null && Butler.Instance != null)
            {
                Butler.Instance.MakeServiceRequest(sWelLot, false, ObjectGuid.InvalidObjectGuid);
                ServiceSituation b = WelButler();
                if (b != null) b.SetToLeave();
            }
            if (sWelNew != null && !sWelNew.HasBeenDestroyed)
            {
                SimDescription d = sWelNew.SimDescription;
                sWelNew.Destroy();
                if (sWelDesc == null && d != null && d.Household != null) d.Household.Remove(d);
            }
            sWelSims.Clear();
            sWelCar = null; sWelDoors = null; sWelNew = null; sWelLot = null; sWelHh = null; sWelDesc = null; sWelBug = false; sWelWhat = null;
            sWelSet = false; sWelBase = null;
        }
    }
}
