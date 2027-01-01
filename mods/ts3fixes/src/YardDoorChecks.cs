using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of YardDoor.cs (docs/12688). make: a visitor of a family of her own at the mailbox. force: see below. clean: all of it taken away again.
    public static partial class Fixes
    {
        static SimDescription sYdrMade;
        static Household sYdrHome;
        static Lot sYdrLot;
        static ObjectGuid sYdrWas;   // the lot's own "Set As Front Door" before the check
        static bool sYdrSet;

        static void YdrClean()
        {
            if (sYdrSet)
            {
                sYdrLot.SetFrontDoor(GameObject.GetObject(sYdrWas) as Door, eFrontDoorType.kFrontDoorTypeOverride, false);
                sYdrSet = false;
            }
            if (sYdrMade != null)
            {
                if (sYdrMade.CreatedSim != null) sYdrMade.CreatedSim.Destroy();
                sYdrMade.Dispose();
            }
            if (sYdrHome != null && !sYdrHome.HasBeenDestroyed) sYdrHome.Destroy();
            sYdrMade = null; sYdrHome = null;
            sYdrLots.Clear();
        }

        static Sim YdrVisitor() { return sYdrMade == null ? null : sYdrMade.CreatedSim; }

        static string YdrMake(Sim me)
        {
            YdrClean();
            sYdrLot = me.LotHome;
            Mailbox box = Mailbox.GetMailboxOnLot(sYdrLot);
            if (box == null) return "the home has no mailbox; verdict: SETUP";
            sYdrMade = Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            sYdrMade.FirstName = "Vera"; sYdrMade.LastName = "Yardtest";
            sYdrHome = Household.Create();
            sYdrHome.SetName("Yardtest");
            sYdrHome.Add(sYdrMade);
            Vector3 at, facing;
            World.FindGoodLocationParams p = new World.FindGoodLocationParams(box.Position);
            if (!GlobalFunctions.FindGoodLocation(me, p, out at, out facing)) return "no free place at the mailbox; verdict: SETUP";
            Sim v = sYdrMade.Instantiate(at);
            if (v == null) return "no visitor could be made; verdict: SETUP";
            v.Autonomy.IncrementAutonomyDisabled();
            return "visitor made, " + at.ToString();
        }

        // Is there a way to one of the places on this side of the door?
        static bool YdrWay(Sim s, Door d, CommonDoor.tSide side)
        {
            foreach (Slot slot in d.GetRoutingSlotsOnSide(side))
            {
                Route r = s.CreateRoute();
                r.DoRouteFail = false;
                if (r.PlanToSlot(d, slot).Succeeded()) return true;
            }
            return false;
        }

        static string YdrRooms(Door d, eRoomDefinition by) { int[] r = d.GetRoomConnections(by); return r[0] + "/" + r[1]; }

        // Every plan is EA's own, from the mailbox: into the yard, into the house, and into the yard while its door is locked for everybody.
        static string YdrForce(Sim me)
        {
            Sim v = YdrVisitor();
            if (v == null || v.LotCurrent != me.LotHome) return "the visitor is not on the lot; verdict: SETUP";
            Lot lot = me.LotHome;
            sYdrLots.Clear();
            Door yard = null, house = null;
            string seen = "";
            foreach (Door d in lot.GetObjects<Door>())
            {
                if (d is IAmNotAFrontDoor || d is IElectronicGate) continue;
                int[] light = d.GetRoomConnections(eRoomDefinition.LightBlocking), walls = d.GetRoomConnections();
                seen += " [" + YdrRooms(d, eRoomDefinition.PlacementBlocking) + " light " + YdrRooms(d, eRoomDefinition.LightBlocking) + "]";
                if (YdrOpen(light) && (walls[0] == 0) != (walls[1] == 0)) yard = d;
                else if ((light[0] == 0) != (light[1] == 0) && d.Level == 0 && !d.IsLocked) house = house ?? d;
            }
            if (yard == null) return "no door of a yard with open air on both sides, doors:" + seen + "; verdict: SETUP";
            if (house == null) return "no open door of the house, doors:" + seen + "; verdict: SETUP";
            CommonDoor.tSide yardIn = yard.GetRoomIdOfDoorSide(CommonDoor.tSide.Front) != 0 ? CommonDoor.tSide.Front : CommonDoor.tSide.Back;
            CommonDoor.tSide houseIn = house.GetOutdoorSide() == CommonDoor.tSide.Front ? CommonDoor.tSide.Back : CommonDoor.tSide.Front;
            bool stranger = !v.IsGreetedOnLot(lot), family = YdrWay(me, yard, yardIn) && YdrWay(me, house, houseIn);
            string line = "yard door " + YdrRooms(yard, eRoomDefinition.PlacementBlocking) + " light " + YdrRooms(yard, eRoomDefinition.LightBlocking) + "; not greeted " + stranger + ", family gets in " + family;
            if (!stranger || !family || yard.IsLocked) return line + "; verdict: SETUP";
            bool into = YdrWay(v, yard, yardIn), inside = YdrWay(v, house, houseIn), locked;
            yard.SetLockType(CommonDoor.tLock.Nobody);
            try { locked = YdrWay(v, yard, yardIn); }
            finally { yard.SetLockType(CommonDoor.tLock.Anybody); }
            return line + "; visitor into the yard " + into + ", into the house " + inside + ", through a locked yard door " + locked + "; verdict: " + (inside || locked ? "WRONG" : into ? "FIXED" : "BROKEN");
        }

        public static object YardDoorCheck(string what) { return YdrCheck("yarddoor", what, kYdr, YdrForce); }

        // ---- doorfallback ------------------------------------------------------------------------------------------------

        // The home's front door is set to a door between two rooms, so its places cannot be walked to by a stranger. Then EA's own visit.
        static string DfbdokForce(Sim me)
        {
            Sim v = YdrVisitor();
            Lot lot = me.LotHome;
            if (v == null || v.LotCurrent != lot) return "the visitor is not on the lot; verdict: SETUP";
            Door inner = null;
            foreach (Door d in lot.GetObjects<Door>())
            {
                int[] walls = d.GetRoomConnections(), light = d.GetRoomConnections(eRoomDefinition.LightBlocking);
                if (!(d is IElectronicGate) && walls[0] != 0 && walls[1] != 0 && light[0] != 0 && light[1] != 0 && !d.IsLocked) inner = d;
            }
            if (inner == null) return "no door between two rooms; verdict: SETUP";
            sYdrWas = World.GetLotFrontDoor(lot.LotId, eFrontDoorType.kFrontDoorTypeOverride);
            sYdrSet = true;
            lot.SetFrontDoor(inner, eFrontDoorType.kFrontDoorTypeOverride, false);
            lot.FrontDoorOverrideValidated = true;
            bool way = YdrWay(v, inner, inner.GetOutdoorSide()), set = lot.FindFrontDoor() == inner, open = !DfbdokShut(lot, v, inner), callbox = lot.FindCallbox() != null, hosts = false;
            foreach (Sim s in lot.Household.Sims) if (s.LotCurrent == lot && s.IsHuman && s.SimDescription.ChildOrAbove) hosts = true;
            inner.SetLockType(CommonDoor.tLock.Nobody);
            bool shut;
            try { shut = DfbdokShut(lot, v, inner); }
            finally { inner.SetLockType(CommonDoor.tLock.Anybody); }
            string line = "front door set " + set + ", way to it " + way + ", unlocked " + open + ", locked one seen " + shut + ", host at home " + hosts + ", callbox " + callbox + ", not greeted " + !v.IsGreetedOnLot(lot);
            if (!set || way || !open || !shut || !hosts || callbox || v.IsGreetedOnLot(lot)) return line + "; verdict: SETUP";
            VisitLot.Definition def = new VisitLot.Definition();
            def.mShouldTestTimeOfLastVisit = false;
            VisitLot visit = def.CreateInstance(lot, v, new InteractionPriority(InteractionPriorityLevel.High), false, true) as VisitLot;
            if (visit == null) return line + ", no visit made; verdict: SETUP";
            visit.IgnoreOutdoorHosts = true;  // EA's own field: somebody in the yard would end the visit before the door
            v.InteractionQueue.CancelAllInteractions();
            return line + ", visit ordered " + v.InteractionQueue.Add(visit);
        }

        static string DfbdokLook(Sim me)
        {
            Sim v = YdrVisitor();
            int[] c = PatchCounters();
            if (v == null || v.HasBeenDestroyed) return "the visitor is out of the town; verdict: SETUP";
            foreach (InteractionInstance i in v.InteractionQueue.InteractionList) if (i is VisitLot) return "still on the way; verdict: SETUP";
            VisitSituation s = VisitSituation.FindVisitSituationInvolvingGuest(v);
            bool waits = VisitSituation.HasVisitorRungDoorbell(v), greeted = v.IsGreetedOnLot(sYdrLot);
            string line = "visit ended, waits to be let in " + waits + ", greeted " + greeted;
            if (greeted) return line + "; verdict: WRONG";
            if (c[kDfbdok] + c[kDfbdok + 1] == 0) return line + ", never came to the door, state " + (s == null || s.Child == null ? "none" : s.Child.GetType().Name) + "; verdict: SETUP";
            return line + "; verdict: " + (waits && c[kDfbdok + 1] > 0 ? "FIXED" : !waits && c[kDfbdok] > 0 ? "BROKEN" : "WRONG");
        }

        public static object DoorFallbackCheck(string what) { return YdrCheck("doorfallback", what, kDfbdok, DfbdokForce); }

        delegate string YdrStep(Sim me);

        static object YdrCheck(string sw, string what, int slot, YdrStep force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = null;  // a grown Sim at home, the selected one first
                if (Sim.ActiveActor != null)
                {
                    List<Sim> all = new List<Sim>(Sim.ActiveActor.Household.Sims);
                    all.Insert(0, Sim.ActiveActor);
                    foreach (Sim s in all) if (me == null && s.IsHuman && s.SimDescription.TeenOrAbove && s.LotCurrent == s.LotHome && s.LotHome != null) me = s;
                }
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { YdrClean(); line += "all taken away"; }
                else if (me == null) line += "no grown Sim of the family is at home; verdict: SETUP";
                else if (what == "make") line += YdrMake(me);
                else if (what == "look") line += DfbdokLook(me);
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
