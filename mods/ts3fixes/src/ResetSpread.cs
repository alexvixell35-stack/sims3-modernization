using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // docs/2089. What a player's save showed after a household was split during school hours, all EA code.
    //
    // holeresetone (kHoleResetOne): a Sim inside a rabbit hole has the building as the container of its posture. Sim.DoReset resets that
    //    container, and RabbitHole.DoReset resets every Sim in it: one reset pupil (household split or merge, a reset by a mod) threw
    //    twelve out of the school, each with homework and a search for a safe spot. Now only the Sims that are being reset leave the
    //    building's lists. EA's body still runs when the building itself is reset, when nobody else is inside, and while a door is open
    //    or a reset Sim holds an entrance (the state that EA's body repairs).
    // workafterreset (kWorkAfterReset): EA sends a Sim to school or work once, at the start of the day. A Sim that is reset there stays away
    //    for the day. Now EA's own "time to go" call runs again five Sim minutes later if the shift lasts at least another hour.
    // laddertoddler (kLadderToddler): Sim.IsPointInLotSafelyRoutable plans the way off the lot as an adult, for babies and toddlers too. A
    //    platform of a fire escape passes, because an adult climbs down its ladder. A toddler cannot, so one that a reset puts there stays
    //    for good. Now such a place is not safe for them, and one who already sits at a ladder is put in a safe place after the load.
    public static partial class Fixes
    {
        static readonly int kSwHoleOne = SwSlot("holeresetone"), kSwWorkBack = SwSlot("workafterreset"), kSwLadderTod = SwSlot("laddertoddler");
        const float kRspWaitMin = 5f, kRspMinShiftHours = 1f;
        static FieldInfo sRspDone, sRspDoors;
        static MethodInfo sRspGo;
        static int sRspOnly, sRspWhole, sRspSent, sRspLadder, sRspRescued, sRspErrors;

        static void ApplyResetSpread()
        {
            Type ri = typeof(GameObject).GetNestedType("ResetInformation", kInstAll);
            sRspDone = ri == null ? null : ri.GetField("mResetObjects", kInstAll);
            sRspDoors = typeof(RabbitHole).GetField("mDoorOpenCounts", kInstAll);
            sRspGo = typeof(Career).GetMethod("RegularWorkDayGoToWorkHandle", kInstAll, null, Type.EmptyTypes, null);
            if (sRspDone == null || sRspDoors == null || sRspGo == null) AppliedLog().Add("holeresetone, workafterreset: EA's reset or career members not found, not patched");
            else Patch(typeof(RabbitHole), "DoReset", new Type[] { ri }, typeof(RspHoleHook), "ResetHook", "ResetOrig");
            World.OnWorldLoadFinishedEventHandler -= RspWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += RspWorldLoaded;
        }

        // ---- holeresetone, workafterreset -----------------------------------------------------------------------------------

        public class RspHoleHook
        {
            public void ResetHook(object resetInformation)
            {
                bool done = false;
                try { done = RspReset((RabbitHole)(object)this, resetInformation); }
                catch (ResetException) { throw; }
                catch (Exception x) { if (sRspErrors++ == 0) DiagLine("holeresetone: " + x); }
                if (!done) ResetOrig(resetInformation);
            }
            public void ResetOrig(object resetInformation) { }  // receives RabbitHole.DoReset's original body
        }

        // True = the reset Sims are off this building's lists and nothing else has to happen to it.
        static bool RspReset(RabbitHole hole, object info)
        {
            List<Sim> gone = new List<Sim>();
            foreach (ObjectGuid id in ((Dictionary<ObjectGuid, bool>)sRspDone.GetValue(info)).Keys)
            {
                Sim s = GameObject.GetObject(id) as Sim;
                if (s != null) gone.Add(s);
            }
            bool one = SwOn(kSwHoleOne) && gone.Count > 0 && RspOthers(hole, gone) && !RspAtDoor(hole, gone);
            if (SwOn(kSwWorkBack)) RspPlanWork(hole, one ? gone : new List<Sim>(hole.ActorsUsingMe), gone);
            if (!one) { sRspWhole++; return false; }
            foreach (Sim s in gone)
            {
                if (hole.IsActorUsingMe(s)) hole.RemoveFromUseList(s);
                while (hole.ReferenceList.Remove(s)) { }
                if (hole.RoutingReferenceList != null) while (hole.RoutingReferenceList.Remove(s)) { }
            }
            sRspOnly++;
            return true;
        }

        static bool RspOthers(RabbitHole hole, List<Sim> gone)
        {
            foreach (Sim s in hole.ActorsUsingMe) if (s != null && !s.HasBeenDestroyed && !gone.Contains(s)) return true;
            return false;
        }

        static bool RspAtDoor(RabbitHole hole, List<Sim> gone)
        {
            foreach (int open in (int[])sRspDoors.GetValue(hole)) if (open > 0) return true;
            RabbitHole p = hole.RabbitHoleProxy ?? hole;
            foreach (Sim s in gone)
            {
                if (p.ReservedEnterSlotsPerPerson.ContainsValue(s.ObjectId)) return true;
                foreach (List<ObjectGuid> line in p.WaitingToEnterSims.Values) if (line.Contains(s.ObjectId)) return true;
            }
            return false;
        }

        // The Sims whose shift or school day in this building goes on: their time to go comes again in a few minutes.
        static void RspPlanWork(RabbitHole hole, List<Sim> inside, List<Sim> gone)
        {
            foreach (Sim s in gone) if (!inside.Contains(s)) inside.Add(s);
            List<Career> back = new List<Career>();
            foreach (Sim s in inside)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                foreach (Career c in new Career[] { s.Occupation as Career, s.School }) if (RspOnShift(c) && RspSameHole(c.CareerLoc, hole)) back.Add(c);
            }
            if (back.Count > 0) AlarmManager.Global.AddAlarm(kRspWaitMin, TimeUnit.Minutes, delegate { RspSend(back); }, "Ts3Fixes.WorkAfterReset", AlarmType.NeverPersisted, null);
        }

        static bool RspSameHole(CareerLocation at, RabbitHole hole)
        {
            return at != null && at.Owner != null && (at.Owner.RabbitHoleProxy ?? at.Owner) == (hole.RabbitHoleProxy ?? hole);
        }

        static bool RspOnShift(Career c)
        {
            return c != null && c.ShouldBeAtWork() && c.HoursUntilEndOfRegularWorkDay() >= kRspMinShiftHours;
        }

        static void RspSend(List<Career> back)
        {
            foreach (Career c in back)
            {
                try
                {
                    Sim s = c.OwnerDescription == null ? null : c.OwnerDescription.CreatedSim;
                    if (s == null || s.HasBeenDestroyed || !SwOn(kSwWorkBack) || (c != s.Occupation && c != s.School)) continue;  // moved away or quit
                    if (!RspOnShift(c) || c.IsAtWork || c.IsSimGoingToWork()) continue;
                    ((Sims3.Gameplay.Function)Bind(typeof(Sims3.Gameplay.Function), c, BodyOn(c.GetType(), sRspGo)))();  // EA's own rules: autonomy level, party hosts, one order at a time
                    sRspSent++;
                }
                catch (ResetException) { throw; }
                catch (Exception x) { if (sRspErrors++ == 0) DiagLine("workafterreset: " + x); }
            }
        }

        // ---- laddertoddler ----------------------------------------------------------------------------------------------------

        // The verdicts for babies and toddlers differ from an adult's, so ProfileOf gives them their own cache key.
        internal static bool RspSmall(Sim s) { return SwOn(kSwLadderTod) && s.IsHuman && s.SimDescription != null && s.SimDescription.ToddlerOrBelow; }

        // SemRoutable (EA's test, true) asks this last: false = the way off the lot goes over a ladder.
        internal static bool RspOffLadder(Sim s, Lot lot, Vector3 pos)
        {
            if (!RspSmall(s) || lot == null || lot.IsWorldLot || lot.CountObjects<Ladder>() == 0 || !RspOverLadder(s.SimRoutingComponent.CreateRouteAsAdult(), lot, pos)) return true;
            sRspLadder++;
            return false;
        }

        // Plans EA's route (IsPointInLotSafelyRoutable: the lot's corners and the middles of its edges) and looks for a ladder in it.
        static bool RspOverLadder(Route r, Lot lot, Vector3 pos)
        {
            r.SetOption(Route.RouteOption.EnableWaterPlanning, true);
            for (int i = 0; i < 4; i++)
                foreach (Vector3 to in new Vector3[] { lot.Corners[i], (lot.Corners[i] + lot.Corners[(i + 1) % 4]) * 0.5f })
                {
                    RadialRangeDestination d = new RadialRangeDestination();
                    d.mCenterPoint = to;
                    d.mfMinRadius = 0f;
                    d.mfMaxRadius = lot.IsHouseboatLot() ? 2f : 1f;
                    r.AddDestination(d);
                }
            r.PlanFromPoint(pos);
            if (r.PlanResult.mType != RoutePlanResultType.Succeeded) return false;
            for (uint i = 0; i < r.GetNumPaths(); i++) if (GameObject.GetObject(r.GetPathData(i).ObjectId) is Ladder) return true;
            return false;
        }

        static void RspWorldLoaded(object sender, EventArgs e)
        {
            try
            {
                if (SwOn(kSwLadderTod)) AlarmManager.Global.AddAlarm(kRspWaitMin, TimeUnit.Minutes, delegate { RspRescue(); }, "Ts3Fixes.LadderToddler", AlarmType.NeverPersisted, null);
            }
            catch (Exception x) { DiagLine("laddertoddler: at load: " + x); }
        }

        // Babies and toddlers who sit at a ladder and cannot leave that place without it.
        static void RspRescue()
        {
            foreach (Ladder l in Sims3.Gameplay.Queries.GetObjects<Ladder>())
            {
                Lot lot = l.LotCurrent;
                if (lot == null) continue;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>(l.Position, 4f))
                {
                    try
                    {
                        if (!s.SimDescription.ToddlerOrBelow || !s.IsHuman || s.Parent != null || s.LotCurrent != lot || s.IsPointInLotSafelyRoutable(lot, s.Position)) continue;
                        if (s.AttemptToPutInSafeLocation(false)) sRspRescued++;
                    }
                    catch (ResetException) { throw; }
                    catch (Exception x) { if (sRspErrors++ == 0) DiagLine("laddertoddler: " + x); }
                }
            }
            if (sRspRescued > 0) DiagLine("laddertoddler: toddlers taken away from a ladder " + sRspRescued);
        }
    }
}
