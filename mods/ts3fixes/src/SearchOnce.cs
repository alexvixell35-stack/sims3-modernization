using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A place search that finds nothing does not ask the same again (docs/12762). Two switches, both ON. Counters 125180-125199.
    //
    //   fglnonce     [125180-125184] OUR OWN fault. fglnsaneany (FglFamily.cs) runs every stage but EA's last, then a search for a routable spot, and then EA's body with
    //                Outdoors and Anywhere. That body walks the lot for an outdoor spot again, which has just failed. Now EA's last stage is asked alone.
    //                The second half is a memory for the length of one FindGoodLocationNearby call: the same search of the engine (object, start, constraints, room, check,
    //                ignore list) that failed once in it is answered "no" at once. So a hook that enters the same call again from inside costs nothing.
    //                The answer stays the same: nothing moves during the call, and a search tries every allowed facing of a tile. Only which facing it tries first is random.
    //   passoutonce  [125190-125192] EA: BuffExhausted.PassOut looks for room, and when there is none it looks again from the same tile before it walks a few metres; then twice
    //                more. Now the second look from the tile that has just failed is answered "no", and the Sim goes straight to the walk.
    public static partial class Fixes
    {
        const int kFgoWould = 125180, kFgoDone = 125181, kFgoErrors = 125182, kFgoRemembered = 125183, kFgoSearches = 125184;
        const int kFgqWould = 125190, kFgqDone = 125191, kFgqErrors = 125192;
        const int kFgoMax = 32;         // failed searches kept for one call
        const float kFgqMin = 0.25f;    // sim-minutes: the second look follows the first without a pause

        // one failed search of the engine
        sealed class FgoMiss
        {
            public ObjectGuid Obj; public World.FindGoodLocationParams P; public ObjectGuid[] Ids;
        }
        static readonly List<FgoMiss> sFgoMisses = new List<FgoMiss>();
        static bool sFgoIn, sFgoOn;         // a FindGoodLocationNearby call runs; the switch as it was when that call began
        static ObjectGuid sFgoTask;
        static bool sFgoReady;              // the engine search is swapped
        internal static int sFgoNative;     // searches of the engine, for the check
        static bool sFgoAsBefore, sFgoDeaf; // set by the check only: as with the switch off; every spot refused

        static void ApplySearchOnce()
        {
            Patch(typeof(World), "FindGoodLocation", new Type[] { typeof(ObjectGuid), typeof(World.FindGoodLocationParams), typeof(ObjectGuid[]),
                typeof(Vector3).MakeByRefType(), typeof(Vector3).MakeByRefType() }, typeof(FgoSearchHook), "SearchHook", "SearchOrig");
            sFgoReady = EpSwapCount(typeof(FgoSearchHook)) > 0;
        }

        // FibNearbyHook.NearbyHook (FglInBound.cs) calls this.
        internal static bool FgfNearby(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools)
        {
            if (FgqSkip(obj, position, (int)searches, bools))
            {
                position = Vector3.Invalid; forward = Vector3.Invalid;  // as a failed search of the engine leaves them
                return false;
            }
            Vector3 p0 = position;
            bool r, top = FgoEnter();
            try { r = !FgqForced() && FgfNearbyIn(obj, ids, ref position, ref forward, offset, searches, bools); }
            finally { if (top) FgoLeave(); }
            if (top) FgqNote(obj, p0, (int)searches, bools, r);
            return r;
        }

        // ---- fglnonce ------------------------------------------------------------------------------------------------------

        // True: this is the outer call.
        static bool FgoEnter()
        {
            ObjectGuid task = Simulator.CurrentTask;
            if (sFgoIn && task == sFgoTask) return false;
            sFgoIn = true;
            sFgoTask = task;
            sFgoOn = !sFgoAsBefore && FgoSearchHook.On();
            sFgoMisses.Clear();
            return true;
        }

        static void FgoLeave() { sFgoIn = false; sFgoOn = false; sFgoMisses.Clear(); }

        // FgfSane (FglFamily.cs), when the stages before EA's last and the routable spot have all failed: EA's last stage alone, word for word. 1 found, 0 nothing, -1 as before.
        static int FgoLast(IGameObject obj, ObjectGuid[] ids, Vector3 p0, int s, FindGoodLocationBooleans bools, ref Vector3 position, ref Vector3 forward)
        {
            if ((s & FglFamilyCore.kOutdoors) == 0) return -1;  // EA's body has only the last stage left: nothing is repeated
            int[] c = PatchCounters();
            if (!sFgoOn) { c[kFgoWould]++; return -1; }
            try
            {
                World.FindGoodLocationParams any = new World.FindGoodLocationParams(p0, bools);
                any.BooleanConstraints = FindGoodLocationBooleans.None;
                any.RequiredRoomID = -1;
                any.PlacementCheckFunc = GlobalFunctions.IsOutsideEvenOnWorldLot;
                Vector3 p, f;
                bool found = World.FindGoodLocation(obj.ObjectId, any, ids, out p, out f);
                position = p; forward = f;
                c[kFgoDone]++;
                return found ? 1 : 0;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgoErrors]++; return -1; }
        }

        static bool FgoSame(FgoMiss m, ObjectGuid obj, ref World.FindGoodLocationParams p, ObjectGuid[] ids)
        {
            if (m.Obj != obj || m.P.BooleanConstraints != p.BooleanConstraints || m.P.RequiredRoomID != p.RequiredRoomID || m.P.RequiredPlatformRoomID != p.RequiredPlatformRoomID
                || m.P.DirectionToSelect != p.DirectionToSelect || m.P.InitialSearchDirection != p.InitialSearchDirection || m.P.FacingMask != p.FacingMask
                || m.P.OffsetScale != p.OffsetScale || m.P.MaximumSearchRadius != p.MaximumSearchRadius) return false;
            if (m.P.StartPosition.x != p.StartPosition.x || m.P.StartPosition.y != p.StartPosition.y || m.P.StartPosition.z != p.StartPosition.z) return false;
            ValidatePlacementDelegate a = m.P.PlacementCheckFunc, b = p.PlacementCheckFunc;
            if (a == null ? b != null : b == null || !a.Equals(b)) return false;
            int n = ids == null ? 0 : ids.Length;
            if ((m.Ids == null ? 0 : m.Ids.Length) != n) return false;
            for (int i = 0; i < n; i++) if (m.Ids[i] != ids[i]) return false;
            return true;
        }

        static bool FgoKnown(ObjectGuid obj, ref World.FindGoodLocationParams p, ObjectGuid[] ids)
        {
            if (!sFgoOn || sFgoMisses.Count == 0) return false;
            try
            {
                if (Simulator.CurrentTask != sFgoTask) return false;
                for (int i = 0; i < sFgoMisses.Count; i++)
                    if (FgoSame(sFgoMisses[i], obj, ref p, ids)) { PatchCounters()[kFgoRemembered]++; return true; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgoErrors]++; }
            return false;
        }

        static void FgoNote(ObjectGuid obj, ref World.FindGoodLocationParams p, ObjectGuid[] ids, bool found)
        {
            sFgoNative++;
            if (!sFgoIn) return;
            PatchCounters()[kFgoSearches]++;
            if (found || !sFgoOn || sFgoMisses.Count >= kFgoMax) return;
            FgoMiss m = new FgoMiss();
            m.Obj = obj; m.P = p; m.Ids = ids;
            sFgoMisses.Add(m);
        }

        static bool FgoRefuse(float x, float y, float z, float absAngle) { return false; }

        // Every search for a place on a lot goes through here. Outside of FindGoodLocationNearby only a number is counted.
        public class FgoSearchHook
        {
            internal static bool On() { return ShortcutOn("fglnonce"); }  // asked when the outer call begins
            public static bool SearchHook(ObjectGuid objGuid, World.FindGoodLocationParams fglParams, ObjectGuid[] objIdsToIgnore, out Vector3 outPos, out Vector3 outFwd)
            {
                if (FgoKnown(objGuid, ref fglParams, objIdsToIgnore)) { outPos = Vector3.Invalid; outFwd = Vector3.Invalid; return false; }
                World.FindGoodLocationParams asked = fglParams;
                if (sFgoDeaf) asked.PlacementCheckFunc = FgoRefuse;
                bool r = SearchOrig(objGuid, asked, objIdsToIgnore, out outPos, out outFwd);
                FgoNote(objGuid, ref fglParams, objIdsToIgnore, r);
                return r;
            }
            public static bool SearchOrig(ObjectGuid objGuid, World.FindGoodLocationParams fglParams, ObjectGuid[] objIdsToIgnore, out Vector3 outPos, out Vector3 outFwd)
            { outPos = Vector3.Invalid; outFwd = Vector3.Invalid; return false; }  // receives World.FindGoodLocation (5 arguments)
        }

        // ---- passoutonce ---------------------------------------------------------------------------------------------------

        static ObjectGuid sFgqJig = ObjectGuid.InvalidObjectGuid;   // the helper object of the last collapse that found no room, with the start and the moment
        static Vector3 sFgqAt;
        static long sFgqTicks;
        static int sFgqHow;
        static FindGoodLocationBooleans sFgqBools;
        static Sim sFgqTest;                // set by the check only: this Sim finds no room
        static int sFgqAsked, sFgqAgain;    // for the check: searches refused to that Sim, and how many of them repeated the one before

        static bool FgqForced() { return sFgqTest != null && Simulator.CurrentTask == sFgqTest.ObjectId; }

        // The same look as the one that has just failed: same helper object, same start, no time in between.
        static bool FgqSkip(IGameObject obj, Vector3 at, int s, FindGoodLocationBooleans bools)
        {
            if (obj == null || !sFgqJig.IsValid || obj.ObjectId != sFgqJig) return false;
            try
            {
                long gone = SimClock.CurrentTicks - sFgqTicks;
                if (at.x != sFgqAt.x || at.y != sFgqAt.y || at.z != sFgqAt.z || s != sFgqHow || bools != sFgqBools || gone < 0 || gone > SimClock.ConvertToTicks(kFgqMin, TimeUnit.Minutes)) return false;
                if (!FibNearbyHook.PassOutOnce())
                {
                    PatchCounters()[kFgqWould]++;
                    if (FgqForced()) sFgqAgain++;
                    return false;
                }
                PatchCounters()[kFgqDone]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgqErrors]++; return false; }
        }

        static void FgqNote(IGameObject obj, Vector3 at, int s, FindGoodLocationBooleans bools, bool found)
        {
            try
            {
                if (!(obj is SocialJigOnePerson)) return;
                if (found) { if (obj.ObjectId == sFgqJig) sFgqJig = ObjectGuid.InvalidObjectGuid; return; }
                Sim a = FibTaskSim();
                if (a == null || !(a.CurrentInteraction is BuffExhausted.PassOut)) return;
                sFgqJig = obj.ObjectId; sFgqAt = at; sFgqHow = s; sFgqBools = bools;
                sFgqTicks = SimClock.CurrentTicks;
                if (FgqForced()) sFgqAsked++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgqErrors]++; }
        }
    }
}
