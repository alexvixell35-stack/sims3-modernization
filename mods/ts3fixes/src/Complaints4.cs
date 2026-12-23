using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Scenarios;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Three complaints of players that no fix covered (docs/12244). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   roachunreachable  [115020-115022] ON  a roach no one can get to is removed after EA's own number of failed tries
    //   snackpaid         [115023-115025] ON  the price of a snack comes back when the Sim did not get it
    //   famekeep          [115026-115028] OFF EA's story progression does not take a fame level from families the player has played
    public static partial class Fixes
    {
        const int kCmfRoach = 115020, kCmfSnack = 115023, kCmfFame = 115026;
        const BindingFlags kCmfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CmfDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CmfTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CmfDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CmfHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        static readonly Dictionary<ObjectGuid, int> sCmfTries = new Dictionary<ObjectGuid, int>();  // roach -> failed tries, this session
        static readonly Dictionary<Sim, int> sCmfFunds = new Dictionary<Sim, int>();                // customer -> funds before EA's shopping dialog
        static FieldInfo sCmfSim, sCmfType;

        static void ApplyComplaints4()
        {
            if (ShortcutOn("roachunreachable"))
            {
                Type stomp = typeof(ScenarioRoach).GetNestedType("StompInsect", kCmfAll);
                if (CmfHave("roachunreachable", stomp, "ScenarioRoach.StompInsect"))
                    Patch(stomp, "Run", Type.EmptyTypes, typeof(CmfStompHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("snackpaid"))
            {
                Patch(typeof(BaseFoodStand), "BuyAndEatFoodStandFood", new Type[] { typeof(Sim), typeof(bool) }, typeof(CmfBuyHook), "BuyHook", "BuyOrig");
                Patch(typeof(BaseFoodStand), "CreateFoodAndPushConsumeOnSim", new Type[] { typeof(ushort), typeof(Sim) }, typeof(CmfFoodHook), "FoodHook", "FoodOrig");
            }
            if (ShortcutOn("famekeep"))
            {
                Type level = typeof(ScenarioRoach).Assembly.GetType("Sims3.Gameplay.StoryProgression.CelebrityLevelModification", false);
                if (!CmfHave("famekeep", level, "CelebrityLevelModification")) return;
                sCmfSim = level.GetField("mSimDescriptionId", kCmfAll);
                sCmfType = level.GetField("mType", kCmfAll);
                if (CmfHave("famekeep", sCmfSim, "mSimDescriptionId") && CmfHave("famekeep", sCmfType, "mType"))
                    Patch(level, "IsValid", Type.EmptyTypes, typeof(CmfFameHook), "ValidHook", "ValidOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // EA's own limit for things to clean: Lot.FindNearestObjectToClean offers a thing while its count of tries is 4 or less.
        internal static bool CmfGiveUp(int tries) { return tries > 4; }

        // What the customer paid: the drop in funds over EA's dialog, never more than EA's price for this Sim.
        internal static int CmfPaid(int before, int now, int price) { return Math.Max(0, Math.Min(before - now, price)); }

        // ---- roachunreachable --------------------------------------------------------------------------------------------

        // Can this Sim plan a way to the roach now? The same two plans as StompInsect.Run, without walking.
        static bool CmfCanReach(Sim a, GameObject roach)
        {
            Route near = a.CreateRoute();
            if (near.PlanToPoint(roach.Position).Succeeded()) return true;
            near = a.CreateRoute();
            near.SetOption(Route.RouteOption.DoLineOfSightCheckUserOverride, true);
            return near.PlanToPointRadialRange(roach, roach.Position, 1.5f, -1f, RouteDistancePreference.PreferNearestToRouteDestination, RouteOrientationPreference.TowardsObject,
                roach.LotCurrent == null ? 0uL : roach.LotCurrent.LotId, new int[] { roach.RoomId }).Succeeded();
        }

        static int CmfCountTry(ObjectGuid roach)
        {
            List<ObjectGuid> gone = new List<ObjectGuid>();
            foreach (ObjectGuid id in sCmfTries.Keys) if (!(GameObject.GetObject(id) is ScenarioRoach)) gone.Add(id);
            foreach (ObjectGuid id in gone) sCmfTries.Remove(id);
            int n;
            sCmfTries.TryGetValue(roach, out n);
            return sCmfTries[roach] = n + 1;
        }

        public class CmfStompHook
        {
            public bool RunHook()
            {
                bool done = RunOrig();
                try
                {
                    InteractionInstance it = (InteractionInstance)(object)this;
                    Sim a = it.InstanceActor;
                    ScenarioRoach roach = it.Target as ScenarioRoach;
                    // The player's own Sims are left to EA: a door he has locked is no reason to take a roach away.
                    if (done || a == null || a.HasBeenDestroyed || a.IsSelectable || roach == null || roach.HasBeenDestroyed || roach.InUse || CmfCanReach(a, roach)) return done;
                    if (!CmfGiveUp(CmfCountTry(roach.ObjectId)) || !CmfTry("roachunreachable", kCmfRoach)) return done;
                    roach.Destroy();  // as EA does with a new roach that has no place a Sim can walk to
                    CmfDone(true, kCmfRoach);  // the game takes the object away at the end of this tick, so HasBeenDestroyed is still false here
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmfRoach + 2]++; }
                return done;
            }
            public bool RunOrig() { return false; }
        }

        // ---- snackpaid ---------------------------------------------------------------------------------------------------

        public class CmfBuyHook
        {
            public bool BuyHook(Sim sim, bool autonomous)
            {
                if (sim == null || autonomous) return BuyOrig(sim, autonomous);  // nothing is charged on this way
                sCmfFunds[sim] = sim.FamilyFunds;
                try { return BuyOrig(sim, autonomous); }
                finally { sCmfFunds.Remove(sim); }
            }
            public bool BuyOrig(Sim sim, bool autonomous) { return false; }
        }

        public class CmfFoodHook
        {
            public bool FoodHook(ushort guid, Sim sim)
            {
                int paid = 0;
                GameObject held = null;
                try
                {
                    int before;
                    BaseFoodStand stand = (BaseFoodStand)(object)this;
                    BaseFoodStand.BaseFoodData data;
                    if (sim != null && sCmfFunds.TryGetValue(sim, out before) && stand.FoodStandData.TryGetValue(guid, out data))
                    {
                        paid = CmfPaid(before, sim.FamilyFunds, stand.GetPriceOfFoodForSim(data, sim));
                        held = sim.GetObjectInRightHand();
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmfSnack + 2]++; }
                bool done = FoodOrig(guid, sim);
                try
                {
                    if (done || paid <= 0) return done;
                    GameObject now = sim.GetObjectInRightHand();
                    if (now != null && now != held) return done;  // he has the snack, only the order to eat it was refused
                    if (!CmfTry("snackpaid", kCmfSnack)) return done;
                    int funds = sim.FamilyFunds;
                    sim.ModifyFunds(paid);
                    CmfDone(sim.FamilyFunds == funds + paid, kCmfSnack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmfSnack + 2]++; }
                return done;
            }
            public bool FoodOrig(ushort guid, Sim sim) { return false; }
        }

        // ---- famekeep ----------------------------------------------------------------------------------------------------

        public class CmfFameHook
        {
            public bool ValidHook()
            {
                bool valid = ValidOrig();
                try
                {
                    if (!valid || sCmfType.GetValue(this).ToString() != "LevelDown") return valid;
                    SimDescription d = SimDescription.Find((ulong)sCmfSim.GetValue(this));
                    if (d == null || !HouseholdPlayed(d.Household) || !CmfTry("famekeep", kCmfFame)) return valid;
                    CmfDone(true, kCmfFame);
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCmfFame + 2]++; }
                return valid;
            }
            public bool ValidOrig() { return false; }
        }
    }
}
