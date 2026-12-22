using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Subway and hover train (docs/7701). Five switches, all ON by default. No tuning value changes. [verified, decompiled] each.
    //   subwaydestgone    [66020-66022] a Sim who boards while the station at the other end is gone gets a script error inside the station. Now the
    //     ride ends where it began and the Sim plans again, as EA does for a station sold during the ride.
    //   stationunsub      [66023-66025] the "approach failed" handler of a subway or hover train station takes off the wrong handler, so it stays
    //     on the Sim and runs again at every later failed walk. It takes itself off.
    //   subwaycarry       [66026-66028] a parent with a child in the arms never drives the family car (EA hires a taxi), but the car still
    //     rules the subway out. EA's own distance rule now decides between subway and taxi.
    //   subwaywait        [66029-66031] "Travel with" waits in the station for every follower, without a limit. After EA's limit for groups on
    //     foot the ride starts without NPCs who are not there; they still follow. A household Sim is always waited for.
    //   stationcheckfast  [66032-66034] after every planned walk the Sim's car is looked up before the cheap tests that nearly always end the
    //     check. The cheap ones go first; the outcome is the same.
    // 66035-66059 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kStnGone = 66020, kStnUnsub = 66023, kStnCarry = 66026, kStnWait = 66029, kStnFast = 66032;
        const BindingFlags kStnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sStnEnds = typeof(RoutingComponent).GetField("OnRouteActionsFinished", kStnAll);
        static readonly Type sStnTravel = typeof(Subway).GetNestedType("TravelTo", kStnAll), sStnInfo = typeof(Subway).GetNestedType("TravelInfo", kStnAll);
        static readonly Type sStnItem = sStnTravel == null ? null : sStnTravel.GetNestedType("ItemDefinition", kStnAll);
        static readonly FieldInfo sStnItemInfo = sStnItem == null ? null : sStnItem.GetField("mTravelInfo", kStnAll), sStnStatus = sStnInfo == null ? null : sStnInfo.GetField("Status", kStnAll),
            sStnHere = sStnInfo == null ? null : sStnInfo.GetField("SimsArrivalState", kStnAll);
        static readonly FieldInfo sStnLimit = typeof(GoHereWithSituation).GetField("kMinutesToTimeout", kStnAll), sStnMummy = typeof(GoHereWithSituation).GetField("kMinutesToTimeoutMummyMultiplier", kStnAll);
        static Sim sStnHideFor;  // set only around EA's station check of a Sim with a child in the arms

        static bool StnAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: does EA's station check end without a change? npcChance = EA's chance for an NPC, sameLot = both ends on one lot, noLot = an end
        // on no lot, stations = how many the world has, detour = metres on foot to and from the nearest stations, walk = metres of the plan.
        internal static bool StnNoStation(bool selectable, float npcChance, bool noLot, bool sameLot, int stations, float detour, float walk, float save)
        {
            return (!selectable && npcChance <= 0f) || noLot || sameLot || stations < 2 || detour > walk + save;
        }

        // Pure: leave without this follower? EA's group limit in minutes, three times as long for a mummy (EA's multiplier).
        internal static bool StnLeave(bool here, bool household, bool mummy, float waited, float limit, float mummyTimes)
        {
            return !here && !household && waited >= (mummy ? limit * mummyTimes : limit);
        }

        static void ApplyStationFixes()
        {
            Type[] ended = { typeof(GameObject), typeof(bool) };
            if (ShortcutOn("subwaydestgone")) Patch(typeof(Subway.SubwayPortalComponent), "GetDestinationSubwayForSimWithPlannedRoute", new Type[] { typeof(Sim) }, typeof(StnGoneHook), "DestHook", "DestOrig");
            if (ShortcutOn("stationunsub"))
            {
                if (sStnEnds == null) AppliedLog().Add("stationunsub: RoutingComponent.OnRouteActionsFinished not found");
                else
                {
                    Patch(typeof(Subway.SubwayPortalComponent), "OnSubwayApproachCancelledAndFinished", ended, typeof(StnSubwayEndHook), "EndHook", "EndOrig");
                    Patch(typeof(HoverTrainStation.HoverTrainStationPortalComponent), "OnHoverTrainStationApproachCancelledAndFinished", ended, typeof(StnHoverEndHook), "EndHook", "EndOrig");
                }
            }
            if (ShortcutOn("subwaycarry")) Patch(typeof(Sim), "GetOwnedAndUsableVehicle", new Type[] { typeof(Lot) }, typeof(StnCarHook), "CarHook", "CarOrig");
            if (ShortcutOn("subwaywait"))
            {
                if (sStnItemInfo == null || sStnStatus == null || sStnHere == null || sStnLimit == null || sStnMummy == null) AppliedLog().Add("subwaywait: Subway.TravelTo members not found");
                else Patch(sStnTravel, "WaitForFellowTravellersLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(StnWaitHook), "WaitHook", "WaitOrig");
            }
        }

        // ---- subwaydestgone ----
        public class StnGoneHook
        {
            public Subway DestHook(Sim s)
            {
                Subway to = DestOrig(s);
                if (to != null || !StnAct("subwaydestgone", kStnGone)) return to;
                return ((Subway.SubwayPortalComponent)(object)this).Owner;
            }
            public Subway DestOrig(Sim s) { return null; }
        }

        // ---- stationunsub ----
        // Takes every handler of this station off the Sim: the approach one, and the exit one that EA's line means.
        static void StnUnsub(object station, GameObject routing)
        {
            try
            {
                Sim s = routing as Sim;
                RoutingComponent rc = s == null ? null : s.RoutingComponent;
                RoutingComponent.RouteActionsFinishedDelegate all = rc == null ? null : (RoutingComponent.RouteActionsFinishedDelegate)sStnEnds.GetValue(rc);
                if (all == null) return;
                bool seen = false;
                foreach (Delegate d in all.GetInvocationList())
                {
                    if (d.Target != station) continue;
                    if (!seen && !StnAct("stationunsub", kStnUnsub)) return;
                    seen = true;
                    rc.OnRouteActionsFinished -= (RoutingComponent.RouteActionsFinishedDelegate)d;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStnUnsub + 2]++; }
        }

        public class StnSubwayEndHook
        {
            public void EndHook(GameObject routing, bool ok) { StnUnsub(this, routing); EndOrig(routing, ok); }
            public void EndOrig(GameObject routing, bool ok) { }
        }

        public class StnHoverEndHook
        {
            public void EndHook(GameObject routing, bool ok) { StnUnsub(this, routing); EndOrig(routing, ok); }
            public void EndOrig(GameObject routing, bool ok) { }
        }

        // ---- subwaycarry ---- (with a core mod whose station check does not call GetOwnedAndUsableVehicle(Lot) nothing changes)
        public class StnCarHook
        {
            public Vehicle CarHook(Lot lot)
            {
                Vehicle v = CarOrig(lot);
                Sim s = (Sim)(object)this;
                if (sStnHideFor != s) return v;
                sStnHideFor = null;  // EA asks once, before it plans (planning can let other Sims run)
                return v != null && StnTaxiAnyway(s, v) && StnAct("subwaycarry", kStnCarry) ? null : v;
            }
            public Vehicle CarOrig(Lot lot) { return null; }
        }

        // Sim.GetVehicle takes the car of the running interaction before it looks at the hands; any other own car is refused with a child in
        // the arms. A car that EA's check destroys after the look must reach it.
        static bool StnTaxiAnyway(Sim s, Vehicle v)
        {
            if (v.DestroyOnRelease || v == s.GetReservedVehicle()) return false;
            StnCarFn now = (StnCarFn)Bind(typeof(StnCarFn), s, typeof(Sim).GetMethod("GetVehicleForCurrentInteraction", kStnAll));
            return now() == null;
        }
        delegate Vehicle StnCarFn();

        static bool StnCarries(Sim s) { return s != null && s.IsSelectable && s.CarryingChildPosture != null && s.GetObjectInRightHand() is Sim; }

        // ---- stationcheckfast ---- called by StationsHook (RouteFixes.cs) before EA's check. True = the check would change nothing.
        static bool StnCheckEnds(Route r, Sim s)
        {
            try
            {
                if (s == null || !r.PlanResult.Succeeded() || s.CurrentInteraction is IHoverTrainStationInteraction) return false;
                bool selectable = s.IsSelectable;
                float save = SimRoutingComponent.DistanceMustSaveInOrderToUseSubway, chance = SimRoutingComponent.NPCSubwayUseChance;
                if (StnNoStation(selectable, chance, false, false, 2, 0f, 0f, save)) return StnAct("stationcheckfast", kStnFast);
                LotLocation at = LotLocation.Invalid;
                Vector3 from = r.GetCurrentStartPoint(), to = r.GetDestPoint();
                ulong a = World.GetLotLocation(from, ref at), b = World.GetLotLocation(to, ref at);
                bool noLot = a == ulong.MaxValue || b == ulong.MaxValue, same = a == b && a != 0;
                if (noLot || same) return StnAct("stationcheckfast", kStnFast);
                IStation[] all = Sims3.Gameplay.Queries.GetObjects<IStation>();
                float near = float.MaxValue, far = float.MaxValue;
                foreach (IStation t in all)
                {
                    near = Math.Min(near, (t.Position - from).Length());
                    far = Math.Min(far, (t.Position - to).Length());
                }
                return StnNoStation(selectable, chance, false, false, all.Length, near + far, r.GetDistanceRemaining(), save) && StnAct("stationcheckfast", kStnFast);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStnFast + 2]++; return false; }
        }

        // ---- subwaywait ----
        public class StnWaitHook
        {
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                float limit = (float)sStnLimit.GetValue(null);
                if (ld.mLifeTime >= limit) StnGoWithout((InteractionInstance)(object)this, ld.mLifeTime, limit);
                WaitOrig(smc, ld);
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // Takes the late NPCs off the list the ride waits for. Their own trip goes on: when they arrive they put themselves back on it.
        static void StnGoWithout(InteractionInstance trip, float waited, float limit)
        {
            try
            {
                object info = sStnItemInfo.GetValue(trip.InteractionDefinition);
                if (sStnStatus.GetValue(info).ToString() != "Arriving") return;  // already on the way
                Dictionary<ObjectGuid, bool> here = (Dictionary<ObjectGuid, bool>)sStnHere.GetValue(info);
                List<ObjectGuid> late = null;
                foreach (KeyValuePair<ObjectGuid, bool> k in here)
                {
                    Sim s = k.Value ? null : GameObject.GetObject<Sim>(k.Key);
                    if (s == null || !StnLeave(k.Value, IsPlayerSim(s), s.SimDescription.IsMummy, waited, limit, (float)sStnMummy.GetValue(null))) continue;
                    if (late == null) late = new List<ObjectGuid>();
                    late.Add(k.Key);
                }
                if (late == null || !StnAct("subwaywait", kStnWait)) return;
                foreach (ObjectGuid g in late) here.Remove(g);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStnWait + 2]++; }
        }
    }
}
