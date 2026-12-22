using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Fall (docs/11202): raking leaves and trick or treat. Three switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   rakeon     [99030-99032] raking goes on with the next leaves the Sim can reach
    //   treatfar   [99033-99035] the limit between two trick-or-treat houses is read as the distance it is
    //   treatgroup [99036-99038] a trick-or-treat group sets out although one of them is gone
    public static partial class Fixes
    {
        const int kFouRake = 99030, kFouFar = 99033, kFouGroup = 99036;
        // Our own number, no EA value: so many leaf tiles go into one route plan, the nearest first.
        const int kFouPerPlan = 40;

        const BindingFlags kFouAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FouDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FouTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FouDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FouHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate bool FouPlaceFn(Vector3 pos);
        delegate void FouChangedFn(Sim actor, float x);
        static readonly FieldInfo sFouJig = typeof(LeafPile.Rake).GetField("mJig", kFouAll), sFouLot = typeof(LeafPile.Rake).GetField("mCurrentPuddleLotID", kFouAll), sFouTile = typeof(LeafPile.Rake).GetField("mCurrentPuddleLotLoc", kFouAll);
        static readonly MethodInfo sFouPlace = typeof(LeafPile.Rake).GetMethod("TryPlaceJig", kFouAll, null, new Type[] { typeof(Vector3) }, null);
        static readonly FieldInfo sFouMaxWay = typeof(TrickOrTreatSituation).GetField("kTrickOrTreatMaxTravelDistance", kFouAll);
        // by Sim: his rake order and the leaf tiles it could not reach
        static readonly Dictionary<ulong, LeafPile.Rake> sFouOrder = new Dictionary<ulong, LeafPile.Rake>();
        static readonly Dictionary<ulong, List<LotLocation>> sFouBad = new Dictionary<ulong, List<LotLocation>>();
        static bool sFouWorld;

        static void ApplyFallOutings()
        {
            if (ShortcutOn("rakeon") && FouHave("rakeon", sFouJig, "Rake.mJig") && FouHave("rakeon", sFouLot, "Rake.mCurrentPuddleLotID") && FouHave("rakeon", sFouTile, "Rake.mCurrentPuddleLotLoc") && FouHave("rakeon", sFouPlace, "Rake.TryPlaceJig"))
            {
                Patch(typeof(LeafPile.Rake), "TryFindNextLeafPuddleAndRoute", Type.EmptyTypes, typeof(FouRakeHook), "NextHook", "NextOrig");
                if (!sFouWorld) { sFouWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sFouOrder.Clear(); sFouBad.Clear(); }; }
            }
            if (ShortcutOn("treatfar") && FouHave("treatfar", sFouMaxWay, "TrickOrTreatSituation.kTrickOrTreatMaxTravelDistance"))
                Patch(typeof(TrickOrTreatSituation), "GetNextLot", Type.EmptyTypes, typeof(FouLotHook), "NextHook", "NextOrig");
            if (ShortcutOn("treatgroup"))
                Patch(typeof(TrickOrTreatSituation), "OnParticipantDeleted", new Type[] { typeof(Sim) }, typeof(FouGoneHook), "GoneHook", "GoneOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Squared distance of two tiles, or -1 when EA would not go there (another room or level)
        internal static int FouWay(int x, int z, int room, int level, int fromX, int fromZ, int fromRoom, int fromLevel)
        {
            return room != fromRoom || level != fromLevel ? -1 : (x - fromX) * (x - fromX) + (z - fromZ) * (z - fromZ);
        }

        // Is this house within the limit? EA compares the squared distance with it.
        internal static bool FouNear(float squared, float limit) { return squared <= limit * limit; }

        // ---- rakeon ------------------------------------------------------------------------------------------------------

        static List<LotLocation> FouUnreached(LeafPile.Rake rake)
        {
            ulong id = rake.Actor.SimDescription.SimDescriptionId;
            LeafPile.Rake order;
            if (!sFouOrder.TryGetValue(id, out order) || order != rake) { sFouOrder[id] = rake; sFouBad[id] = new List<LotLocation>(); }
            return sFouBad[id];
        }

        static void FouForget(LeafPile.Rake rake)
        {
            ulong id = rake.Actor.SimDescription.SimDescriptionId;
            sFouOrder.Remove(id); sFouBad.Remove(id);
        }

        static Vector3 FouPoint(ulong lot, LotLocation tile)
        {
            Vector3 at = Vector3.Invalid;
            World.GetWorldPosition(lot, tile, ref at);
            return at;
        }

        // The leaf tiles EA would look at (same room and level), without the ones he could not reach, the nearest first
        static List<LotLocation> FouTiles(LeafPile.Rake rake, ulong lot, LotLocation from)
        {
            List<LotLocation> bad = FouUnreached(rake), l = new List<LotLocation>();
            foreach (LotLocation t in World.GetLeavesTiles(lot, from))
                if (FouWay(t.mX, t.mZ, t.mRoom, t.mLevel, from.mX, from.mZ, from.mRoom, from.mLevel) >= 0 && !bad.Contains(t)) l.Add(t);
            l.Sort(delegate(LotLocation a, LotLocation b)
            {
                return FouWay(a.mX, a.mZ, 0, 0, from.mX, from.mZ, 0, 0).CompareTo(FouWay(b.mX, b.mZ, 0, 0, from.mX, from.mZ, 0, 0));
            });
            return l;
        }

        static Route FouRoute(Sim s)
        {
            Route r = s.CreateRoute();
            r.DoRouteFail = false;  // no head shaking for leaves he simply leaves alone
            return r;
        }

        // The nearest leaves he can walk to: one plan with many places to go. What the plan refuses is not tried again.
        static LotLocation FouReachable(LeafPile.Rake rake, ulong lot, LotLocation from)
        {
            List<LotLocation> l = FouTiles(rake, lot, from), bad = FouUnreached(rake);
            for (int i = 0; i < l.Count; i += kFouPerPlan)
            {
                int n = Math.Min(kFouPerPlan, l.Count - i);
                Route r = FouRoute(rake.Actor);
                for (int k = 0; k < n; k++)
                {
                    RadialRangeDestination d = new RadialRangeDestination();
                    d.mCenterPoint = FouPoint(lot, l[i + k]);
                    d.mfMinRadius = 0f;
                    d.mfMaxRadius = 1f;  // one tile
                    r.AddDestination(d);
                }
                if (r.Plan().Succeeded())
                {
                    int best = i;
                    float way = float.MaxValue;
                    for (int k = 0; k < n; k++)
                    {
                        float w = (FouPoint(lot, l[i + k]) - r.PlanResult.mDestination).LengthSqr();
                        if (w < way) { way = w; best = i + k; }
                    }
                    return l[best];
                }
                bad.AddRange(l.GetRange(i, n));
            }
            return LotLocation.Invalid;
        }

        // EA's step for this tile: the spot beside the leaves, then the walk there. Quietly.
        static Route FouSpot(LeafPile.Rake rake, ulong lot, LotLocation tile)
        {
            sFouLot.SetValue(rake, lot);
            sFouTile.SetValue(rake, tile);
            if (!((FouPlaceFn)Bind(typeof(FouPlaceFn), rake, sFouPlace))(FouPoint(lot, tile))) return null;
            Jig jig = (Jig)sFouJig.GetValue(rake);
            Route r = FouRoute(rake.Actor);
            r.AddObjectToIgnoreForRoute(jig.ObjectId);
            r.PlanToSlot(jig, Slot.RoutingSlot_0);
            return r.PlanResult.Succeeded() ? r : null;
        }

        // The walk waits; the loop ends because each round takes one tile off the list or ends the order
        static bool FouNext(LeafPile.Rake rake)
        {
            bool skipped = false;
            while (true)
            {
                LotLocation from = LotLocation.Invalid;
                ulong lot = World.GetLotLocationAtFloor(rake.Actor.Position, ref from);
                LotLocation tile = skipped || FouUnreached(rake).Count > 0 ? FouReachable(rake, lot, from) : LeafPile.Rake.GetClosestLeafPuddle(lot, from);
                if (tile == LotLocation.Invalid) { FouForget(rake); return false; }
                Route r = FouSpot(rake, lot, tile);
                if (r != null && rake.Actor.DoRoute(r))
                {
                    if (skipped || FouUnreached(rake).Count > 0) PatchCounters()[kFouRake + 1]++;
                    return true;
                }
                rake.Actor.RemoveExitReason(ExitReason.RouteFailed);
                if (rake.Actor.HasExitReason()) { FouForget(rake); return false; }  // the player, or something else, ended it
                FouUnreached(rake).Add(tile);
                skipped = true;
                Simulator.Sleep(0u);
            }
        }

        // Switch off: did EA give up although there are leaves left?
        static void FouLeft(LeafPile.Rake rake)
        {
            try
            {
                if (rake.Actor.HasExitReason(~ExitReason.RouteFailed)) return;
                LotLocation from = LotLocation.Invalid;
                ulong lot = World.GetLotLocationAtFloor(rake.Actor.Position, ref from);
                if (LeafPile.Rake.GetClosestLeafPuddle(lot, from) != LotLocation.Invalid) PatchCounters()[kFouRake]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFouRake + 2]++; }
        }

        public class FouRakeHook
        {
            public bool NextHook()
            {
                if (ShortcutOn("rakeon")) return FouNext((LeafPile.Rake)(object)this);
                if (NextOrig()) return true;
                FouLeft((LeafPile.Rake)(object)this);
                return false;
            }
            public bool NextOrig() { return false; }
        }

        // ---- treatfar ----------------------------------------------------------------------------------------------------

        // EA found none within its squared limit: the nearest house within the limit as a distance, by EA's other conditions
        static Lot FouNextLot(TrickOrTreatSituation t)
        {
            if (t.IsNPC || t.DestinationLot == null || Household.ActiveHousehold == null) return null;
            float limit = Convert.ToSingle(sFouMaxWay.GetValue(null)), best = 0f;
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!l.IsResidentialLot || l.Household == null || t.VisitedLots.Contains(l) || l == Household.ActiveHousehold.LotHome) continue;
                float way = l.GetDistanceToObjectSquared(t.DestinationLot);
                if (FouNear(way, limit) && (lot == null || way < best)) { lot = l; best = way; }
            }
            return lot;
        }

        public class FouLotHook
        {
            public Lot NextHook()
            {
                Lot lot = NextOrig();
                if (lot != null) return lot;
                try
                {
                    Lot far = FouNextLot((TrickOrTreatSituation)(object)this);
                    if (far == null || !FouTry("treatfar", kFouFar)) return null;
                    PatchCounters()[kFouFar + 1]++;
                    return far;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFouFar + 2]++; }
                return null;
            }
            public Lot NextOrig() { return null; }
        }

        // ---- treatgroup --------------------------------------------------------------------------------------------------

        // The step that waits until everybody has changed, or stands at the mailbox: the list of those who have
        static List<Sim> FouReady(TrickOrTreatSituation t, out Situation step)
        {
            step = t.Child;
            if (step == null) return null;
            Type s = step.GetType();
            FieldInfo f = s.Name == "ChangeIntoCostumes" ? s.GetField("SimsChanged", kFouAll) : s.Name == "MeetAtMailbox" ? s.GetField("SimsAtMailbox", kFouAll) : null;
            return f == null ? null : f.GetValue(step) as List<Sim>;
        }

        // EA goes on when the number is right at the moment somebody reports. If the one who is gone was the last one missing, nobody
        // reports any more: the last of the others does it once again.
        static void FouGoOn(TrickOrTreatSituation t, List<Sim> ready, Situation step)
        {
            if (t.Child != step || ready.Count == 0 || t.TrickOrTreaters.Count == 0 || ready.Count != t.TrickOrTreaters.Count + (step.GetType().Name == "MeetAtMailbox" ? t.Chaperons.Count : 0)) return;
            MethodInfo m = step.GetType().GetMethod("OnChanged", kFouAll);
            Sim last = ready[ready.Count - 1];
            ready.RemoveAt(ready.Count - 1);
            ((FouChangedFn)Bind(typeof(FouChangedFn), step, m))(last, 0f);
            FouDone(t.Child != step, kFouGroup);
        }

        public class FouGoneHook
        {
            public void GoneHook(Sim participant)
            {
                TrickOrTreatSituation t = (TrickOrTreatSituation)(object)this;
                Situation step = null;
                List<Sim> ready = null;
                try
                {
                    ready = FouReady(t, out step);
                    // he had reported: his place in the count goes with him, or it never fits again
                    if (ready != null && ready.Contains(participant) && FouTry("treatgroup", kFouGroup)) { ready.Remove(participant); PatchCounters()[kFouGroup + 1]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFouGroup + 2]++; }
                GoneOrig(participant);
                if (ready == null || !ShortcutOn("treatgroup")) return;
                try { FouGoOn(t, ready, step); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFouGroup + 2]++; }
            }
            public void GoneOrig(Sim participant) { }
        }
    }
}
