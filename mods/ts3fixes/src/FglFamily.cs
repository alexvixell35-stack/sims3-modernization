using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The FindGoodLocation family, managed layer (docs/931). Three switches on GlobalFunctions.FindGoodLocationNearby (one
    // swap, FglInBound.cs's FibNearbyHook, which calls FgfNearby first) and one census. Order: census > memo > sane > adjroom > chain. All default off.
    //
    // fglcensus (measurement only): per gameplay caller (first two frames above GlobalFunctions and our hooks) of
    // FindGoodLocationNearby and PlaceAtGoodLocation: calls, failures, total / max ms, calls >= 50 ms, memo answers.
    // reflect_call Ts3Fixes.Fixes.FglFamilyCheck result|reset.
    //
    // fglnmemo / fglnmemohh (spot cache and failure memo, NPC tasks; hh = household, selected and unknown Sims too):
    // FindGoodLocationNearby's stages after the probes at the position (same room, adjoining rooms, the lot-wide stages)
    // are native searches from the start TILE: the same object, ignore list, lot, start tile, strategies and constraints
    // give the same scan. A failed call walks the whole lot two or three times (s1401 arm b: a jig, 4 calls of 232-246 ms
    // in a row, "0 spots passed, EA's anywhere stage failed"; docs/671: UseLaptopHere 4 x 51-58 ms from one start).
    // On: the probes at the position always run (EA's body, SamePosition only). Then a stored answer for the key:
    //   - a spot found less than kFgfSpotMinutes ago: one World.TestObjectPlacement of that spot and facing with the call's
    //     own constraints (EA's probe test, FGLN_TestLocation); it passes -> that spot; else the entry goes and the search runs;
    //   - a failure less than kFgfFailMinutes ago: false at once.
    // An entry dies on any build/buy enter (Fixes.sBbEpoch, GameSpeed78.cs) or a lot move. Seen by the player: a Sim may use
    // the spot an earlier Sim got for the same start where EA's scan could now find an earlier tile; a spot freed inside a
    // failure's window is found up to kFgfFailMinutes later. Never a spot that fails the game's placement test now.
    // fglnmemodrop (own switch, off): a failure also dies as soon as an object within kFgfNearRadius of the start (Sims left
    // out) was added, removed or moved (FgfNearStamp, counter 8784), at the price of one object query of that radius per
    // failure stored or used. A failure stored while the switch was off carries no stamp and is judged as without it.
    // [measured, s2782 L4795-4855 / L6727-6790] the same Jig request failed four times in two frames ("0 spots passed, EA's
    // anywhere stage failed", ~230 ms each); the key holds for those repeats.
    //
    // fglnadjroom / fglnadjroomhh (EA bug): the adjoining-rooms stage reads GameObject.RoomId of the object being placed.
    // That is -1 for an object never placed (every jig made with CreateObjectOutOfWorld), so the stage never runs for jigs,
    // and for a reused object it searches the rooms next to where the object last stood. On: when the two rooms differ,
    // the stage runs here with the start's room, word for word EA's loop otherwise (doors of the lot, adjoining room by
    // PlacementBlocking, search from the door with RequiredRoomID). Seen: a social or activity jig that does not fit in
    // the Sims' room goes to the next room through a door, as EA wrote it, instead of the nearest free tile of the lot.
    //
    // fglnsaneany / fglnsaneanyhh (relaxed but sane fallback): EA's last "anywhere" stage clears every constraint, Routable
    // included, so a jig that fits nowhere on the lot under the caller's rules lands on a spot the Sim may not reach
    // (logs: SocialJigOnePerson / Jig "0 spots passed, no spot on the lot, EA's anywhere stage found one"). On: first one
    // lot search with the caller's constraints minus PreferEmptyTiles and StayInRoom (the footprint test and Routable stay),
    // then EA's stage if that fails too. Seen: the jig on a free, reachable spot, possibly on a tile with a small object.
    //
    // fglsocialmid / fglsocialmidhh (EA bug, outdoor socials): SocialInteraction.SetupTwoPersonSocial places a two-person
    // jig from the partner's feet (step 0), the starter's feet (step 1), both kept only within kSocialJigPlacementLimit
    // (6 m) of the partner, then outdoors (step 2) from the lot's MAILBOX, SameLot: a lot with no mailbox (most community
    // lots, the street) ends the social there, and with one the Sims walk to the mailbox to talk. On (both Sims NPCs, or
    // hh): step 1 tries the Sims' midpoint (same lot, outdoors) after EA's search from the starter fails or lands past the
    // limit; step 2 tries the midpoint before the mailbox. Seen: the outdoor chat happens between the two Sims instead of
    // failing or moving to the mailbox. Calls are told apart by the jig's registered Sims and the exact start (feet /
    // mailbox position); SetupTwoPersonSocial itself is not swapped here (SocialReach.cs wraps it).
    //
    // fglropfloor / fglropfloorhh (EA bug): GlobalFunctions.PlaceObjectOnLot (CreateObjectOnLot) with outdoor-only
    // RandomObjectPlacementParams and no ValidFloors draws each start's level from 0-4 (Lot.GetRandomPosition); outdoors
    // is room 0 on every level, so most starts hang in the air above the yard and the search from them fails or lands
    // on a roof or balcony level. EA's other outdoor callers pass { 0 }; PlayCatchObject.TryCreateJig (Play Catch),
    // HelpTimeTravelerOpportunity1, MeteoriteObject, BurialGround, Wildflower and AlienSituation do not. On (NPC task, not
    // the active household's lot, or hh): floor 0 only for that shape. The census (fglcensus) adds a "POOL" row per
    // caller (lot kind) and start-level counters 6128-6133, which is the in-game proof of the cause.
    //
    // Counters 6100-6135, 8784, 27362 and 27363 (FgfCounters).
    public static partial class Fixes
    {
        const int kFgfMemoFail = 6100, kFgfMemoSpot = 6101, kFgfSpotStale = 6102, kFgfFailStored = 6103, kFgfSpotStored = 6104,
            kFgfMemoExempt = 6105, kFgfErrors = 6106, kFgfSavedMs = 6107, kFgfAdjRuns = 6108, kFgfAdjFound = 6109, kFgfAdjExempt = 6110,
            kFgfAdjStale = 6111, kFgfCensusCalls = 6112, kFgfAdjNone = 6113, kFgfProbeFound = 6114,
            kFgfSaneRuns = 6115, kFgfSaneFound = 6116, kFgfSaneExempt = 6117, kFgfSaneEa = 6118,
            kFgfSaneSame = 27362, kFgfSaneWould = 27363, kFgfNearMoved = 8784;
        internal static float kFgfFailMinutes = 10f;
        internal static float kFgfSpotMinutes = 60f;
        const float kFgfNearRadius = 6f;  // metres around the start whose objects a stored failure depends on (FgfNearStamp)
        internal static int sBbEpoch;   // build/buy enters since start (GameSpeed78.cs BbLockHook.EnterHook)

        class FgfEntry
        {
            public bool Found; public Vector3 Pos, Fwd; public long At; public int Epoch; public Vector3 LotPos; public uint Us; public bool HasNear; public ulong Near;
        }
        static readonly Dictionary<string, FgfEntry> sFgfMemo = new Dictionary<string, FgfEntry>();

        // world load: lot ids and the clock belong to the world just left
        public static void FglFamilyWorldLoad() { sFgfMemo.Clear(); }

        // Called by FibNearbyHook.NearbyHook. Returns EA's (or the chain's) answer.
        internal static bool FgfNearby(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools)
        {
            bool census = ShortcutOn("fglcensus");
            uint t0 = census ? SrcNowUs() : 0u;
            int how = 0;   // 0 searched, 1 failure memo, 2 spot memo, 3 adjoining room (ours), 4 sane lot spot, 5 social midpoint
            bool handled;
            bool r = FgsSocial(obj, ids, ref position, ref forward, offset, searches, bools, ref how, out handled);
            if (!handled) r = FgfMemo(obj, ids, ref position, ref forward, offset, searches, bools, ref how);
            if (census) FgcNote("FGLN", obj, unchecked(SrcNowUs() - t0), r, how);
            return r;
        }

        static bool FgfMemo(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools, ref int how)
        {
            int s = (int)searches;
            int[] c = PatchCounters();
            string key = null;
            Vector3 p0 = position, f0 = forward;
            Lot lot = null;
            try
            {
                if (obj != null && FglFamilyCore.Memoable(s) && ShortcutOn("fglnmemo"))
                {
                    if (HouseholdExempt(FibTaskSim()) && !ShortcutOn("fglnmemohh")) c[kFgfMemoExempt]++;
                    else key = FgfKey(obj, ids, p0, offset, s, bools, out lot);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; key = null; }
            if (key == null) return FgfSane(obj, ids, ref position, ref forward, offset, searches, bools, ref how);

            FgfEntry e;
            bool have = sFgfMemo.TryGetValue(key, out e);
            long now = SimClock.CurrentTicks;
            int ans = FglFamilyCore.kMiss;
            if (have)
            {
                long failTtl = SimClock.ConvertToTicks(kFgfFailMinutes, TimeUnit.Minutes), spotTtl = SimClock.ConvertToTicks(kFgfSpotMinutes, TimeUnit.Minutes);
                bool epochSame = e.Epoch == sBbEpoch, lotSame = (lot.Position - e.LotPos).Length() < 0.5f;
                ans = FglFamilyCore.Answer(true, e.Found, now - e.At, failTtl, spotTtl, epochSame, lotSame);
                // fglnmemodrop: a stored failure holds only while nothing near the start moved (the stamp is built only for that case)
                ulong stamp;
                if (ans == FglFamilyCore.kFail && e.HasNear && ShortcutOn("fglnmemodrop") && (!FgfNearStamp(obj, ids, p0, out stamp) || stamp != e.Near))
                {
                    ans = FglFamilyCore.Answer(true, false, now - e.At, failTtl, spotTtl, epochSame, lotSame, false);
                    c[kFgfNearMoved]++;
                }
            }
            int rest = s;
            if (ans != FglFamilyCore.kMiss)
            {
                // EA's probes at the position first, as EA orders them (they depend on the exact point and facing)
                if ((s & FglFamilyCore.kSamePosition) != 0)
                {
                    if (FibNearbyHook.NearbyOrig(obj, ids, ref position, ref forward, offset, GlobalFunctions.FindGoodLocationStrategies.SamePosition, bools))
                    { c[kFgfProbeFound]++; return true; }
                    position = p0; forward = f0;
                    rest = s & ~FglFamilyCore.kSamePosition;
                }
                if (ans == FglFamilyCore.kFail)
                {
                    c[kFgfMemoFail]++; c[kFgfSavedMs] += (int)(e.Us / 1000);
                    how = 1;
                    return false;
                }
                bool ok = false;
                try
                {
                    // EA's probe test (GlobalFunctions.FGLN_TestLocation): the call's constraints without bit 4
                    TestObjectPlacementBooleans top = (TestObjectPlacementBooleans)bools & (TestObjectPlacementBooleans)(-5);
                    ok = World.TestObjectPlacement(obj.ObjectId, top, ids, e.Pos, e.Fwd);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFgfErrors]++; }
                if (ok)
                {
                    c[kFgfMemoSpot]++; c[kFgfSavedMs] += (int)(e.Us / 1000);
                    position = e.Pos; forward = e.Fwd;
                    how = 2;
                    return true;
                }
                c[kFgfSpotStale]++;
                sFgfMemo.Remove(key);
            }
            uint t0 = SrcNowUs();
            bool found = FgfSane(obj, ids, ref position, ref forward, offset, (GlobalFunctions.FindGoodLocationStrategies)rest, bools, ref how);
            uint us = unchecked(SrcNowUs() - t0);
            try
            {
                if (sFgfMemo.Count >= 512) sFgfMemo.Clear();  // bounded
                FgfEntry n = new FgfEntry();
                n.Found = found; n.Pos = position; n.Fwd = forward; n.At = now; n.Epoch = sBbEpoch; n.LotPos = lot.Position; n.Us = us;
                if (!found && ShortcutOn("fglnmemodrop"))
                {
                    n.HasNear = FgfNearStamp(obj, ids, p0, out n.Near);
                    if (!n.HasNear) n = null;  // no stamp, no stored failure
                }
                if (n != null)
                {
                    sFgfMemo[key] = n;
                    c[found ? kFgfSpotStored : kFgfFailStored]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; }
            return found;
        }

        // The objects within kFgfNearRadius of the start (Sims, the object placed and the ignore list left out): ids, tiles and
        // levels summed into one stamp (fglnmemodrop only). A stored failure is used only while the stamp is unchanged, so an object put down,
        // picked up, moved or destroyed near the start (another jig leaving, a chair pulled out) ends it at once.
        static bool FgfNearStamp(IGameObject obj, ObjectGuid[] ids, Vector3 p, out ulong sum)
        {
            sum = 0;
            try
            {
                ulong self = obj.ObjectId.Value;
                foreach (GameObject o in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, kFgfNearRadius))
                {
                    if (o == null || o is Sim || o.HasBeenDestroyed) continue;
                    ulong id = o.ObjectId.Value;
                    if (id == self) continue;
                    bool ignored = false;
                    if (ids != null) for (int i = 0; i < ids.Length && !ignored; i++) ignored = ids[i].Value == id;
                    if (ignored) continue;
                    Vector3 q = o.Position;
                    sum += FglFamilyCore.NearPart(id, q.x, q.z, o.Level);
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgfErrors]++; return false; }
        }

        // null = not memo-able (no lot, the world lot)
        static string FgfKey(IGameObject obj, ObjectGuid[] ids, Vector3 p, float offset, int s, FindGoodLocationBooleans bools, out Lot lot)
        {
            lot = null;
            LotLocation loc = LotLocation.Invalid;
            ulong lotId = World.GetLotLocation(p, ref loc);
            if (lotId == 0) return null;
            lot = LotManager.GetLot(lotId);
            if (lot == null || lot.IsWorldLot) return null;
            StringBuilder sb = new StringBuilder(96);
            sb.Append(obj.GetType().FullName);
            try
            {
                ResourceKey rk = obj.Proxy != null ? obj.Proxy.GetResourceKey() : ResourceKey.kInvalidResourceKey;
                sb.Append(':').Append(rk.InstanceId.ToString("X"));
            }
            catch (ResetException) { throw; }
            catch (Exception) { }
            Sim sim = obj as Sim;
            if (sim != null && sim.SimDescription != null) sb.Append(':').Append((uint)sim.SimDescription.Species).Append('.').Append((uint)sim.SimDescription.Age);
            ulong ih = 0;
            if (ids != null) for (int i = 0; i < ids.Length; i++) ih = ih * 31 + ids[i].Value;
            sb.Append('|').Append(ih.ToString("X")).Append('|').Append(lotId.ToString("X")).Append('|').Append(loc.mX).Append(',').Append(loc.mZ).Append(',').Append(loc.mLevel)
              .Append('|').Append(s).Append('|').Append((uint)bools).Append('|').Append(offset.ToString("R"));
            return sb.ToString();
        }

        // fglnsaneany: before EA's "anywhere" stage (every constraint dropped, Routable too), one search of the lot from the
        // start with the caller's constraints minus PreferEmptyTiles and StayInRoom: the footprint test and Routable still
        // apply, so the spot is free and reachable; only "no other object on the tile" is relaxed. EA's stage runs if it fails.
        static bool FgfSane(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools, ref int how)
        {
            int s = (int)searches;
            if (obj == null || (s & FglFamilyCore.kAnywhere) == 0 || (bools & FindGoodLocationBooleans.Routable) == 0 || !ShortcutOn("fglnsaneany"))
                return FgfAdj(obj, ids, ref position, ref forward, offset, searches, bools, ref how);
            int[] c = PatchCounters();
            if (HouseholdExempt(FibTaskSim()) && !ShortcutOn("fglnsaneanyhh"))
            { c[kFgfSaneExempt]++; return FgfAdj(obj, ids, ref position, ref forward, offset, searches, bools, ref how); }
            Vector3 p0 = position, f0 = forward;
            int before = s & ~FglFamilyCore.kAnywhere;
            if (before != 0 && FgfAdj(obj, ids, ref position, ref forward, offset, (GlobalFunctions.FindGoodLocationStrategies)before, bools, ref how))
                return true;
            position = p0; forward = f0;
            c[kFgfSaneRuns]++;
            // fglnsaneskip: without PreferEmptyTiles this search is EA's same-lot stage again (or tighter), which just failed from
            // the same start: the same failure, one full lot walk saved (FglFamilyCore.SaneUseful)
            bool same = !FglFamilyCore.SaneUseful(s, (int)bools), skip = same && ShortcutOn("fglnsaneskip");
            if (same) c[skip ? kFgfSaneSame : kFgfSaneWould]++;
            if (!skip) try
            {
                LotLocation loc = LotLocation.Invalid;
                if (World.GetLotLocation(p0, ref loc) != 0)
                {
                    World.FindGoodLocationParams prm = new World.FindGoodLocationParams(p0, bools & ~(FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.StayInRoom));
                    prm.RequiredRoomID = -1;
                    prm.StartPosition = p0;
                    // EA's anywhere stage keeps "outdoors" when the caller asked for it (IsOutsideEvenOnWorldLot)
                    prm.PlacementCheckFunc = (s & FglFamilyCore.kOutdoors) != 0 ? new ValidatePlacementDelegate(GlobalFunctions.IsOutsideEvenOnWorldLot) : null;
                    Vector3 p, f;
                    if (World.FindGoodLocation(obj.ObjectId, prm, ids, out p, out f))
                    {
                        c[kFgfSaneFound]++;
                        position = p; forward = f;
                        how = 4;
                        return true;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; }
            c[kFgfSaneEa]++;
            position = p0; forward = f0;
            return FgfAdj(obj, ids, ref position, ref forward, offset, (GlobalFunctions.FindGoodLocationStrategies)FglFamilyCore.AnywhereFallback(s), bools, ref how);
        }

        // fglnadjroom: EA's adjoining-rooms stage with the start's room
        static bool FgfAdj(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools, ref int how)
        {
            int s = (int)searches;
            if (obj == null || (s & FglFamilyCore.kAdjacent) == 0 || !ShortcutOn("fglnadjroom"))
                return FibNearbyHook.NearbyChain(obj, ids, ref position, ref forward, offset, searches, bools);
            int[] c = PatchCounters();
            Vector3 p0 = position, f0 = forward;
            ulong lotId = 0;
            int startRoom = -1, objRoom = -1;
            bool fix = false;
            try
            {
                LotLocation loc = LotLocation.Invalid;
                lotId = World.GetLotLocation(p0, ref loc);
                int light = World.GetRoomId(lotId, loc, eRoomDefinition.LightBlocking);
                startRoom = World.GetRoomId(lotId, loc, eRoomDefinition.PlacementBlocking);
                objRoom = obj.RoomId;
                fix = FglFamilyCore.AdjFix(s, lotId != 0, light, objRoom, startRoom);
                if (fix && HouseholdExempt(FibTaskSim()) && !ShortcutOn("fglnadjroomhh")) { c[kFgfAdjExempt]++; fix = false; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; fix = false; }
            if (!fix) return FibNearbyHook.NearbyChain(obj, ids, ref position, ref forward, offset, searches, bools);

            c[kFgfAdjRuns]++;
            if (objRoom > 0) c[kFgfAdjStale]++;   // EA would have searched the rooms next to the object's old room
            // the probes and the same room: EA's body, those stages only
            int early = s & (FglFamilyCore.kSamePosition | FglFamilyCore.kSameRoom);
            if (early != 0 && FibNearbyHook.NearbyOrig(obj, ids, ref position, ref forward, offset, (GlobalFunctions.FindGoodLocationStrategies)early, bools))
                return true;
            position = p0; forward = f0;
            try
            {
                Lot lot = LotManager.GetLot(lotId);
                if (lot != null)
                {
                    // EA: fglParams = new FindGoodLocationParams(start, bools), StayInRoom cleared, RequiredRoomID / StartPosition per door
                    World.FindGoodLocationParams prm = new World.FindGoodLocationParams(p0, bools);
                    prm.BooleanConstraints &= ~FindGoodLocationBooleans.StayInRoom;
                    List<int> seen = new List<int>();
                    seen.Add(startRoom);
                    foreach (Door door in Sims3.Gameplay.Queries.GetObjects<Door>(lot))
                    {
                        int adj = door.GetAdjoiningRoom(startRoom, eRoomDefinition.PlacementBlocking);
                        if (!FglFamilyCore.AdjTake(adj, seen)) continue;
                        prm.RequiredRoomID = adj;
                        prm.StartPosition = door.Position;
                        Vector3 p, f;
                        if (World.FindGoodLocation(obj.ObjectId, prm, ids, out p, out f))
                        {
                            c[kFgfAdjFound]++;
                            position = p; forward = f;
                            how = 3;
                            return true;
                        }
                        seen.Add(adj);
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; }
            c[kFgfAdjNone]++;
            position = p0; forward = f0;
            int later = s & ~(FglFamilyCore.kSamePosition | FglFamilyCore.kSameRoom | FglFamilyCore.kAdjacent);
            if (later == 0) return false;
            return FibNearbyHook.NearbyChain(obj, ids, ref position, ref forward, offset, (GlobalFunctions.FindGoodLocationStrategies)later, bools);
        }

        // ---- fglsocialmid ----
        const int kFgsStep1 = 6119, kFgsStep1Mid = 6120, kFgsStep2 = 6121, kFgsStep2Mid = 6122, kFgsExempt = 6123, kFgsNoMailbox = 6124;
        static FieldInfo sFgsSimA, sFgsSimB, sFgsLimit;
        static bool sFgsInit;

        static void FgsInit()
        {
            if (sFgsInit) return;
            sFgsInit = true;
            const BindingFlags inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            sFgsSimA = typeof(SocialJig).GetField("SimA", inst);
            sFgsSimB = typeof(SocialJig).GetField("SimB", inst);
            sFgsLimit = typeof(SocialInteraction).GetField("kSocialJigPlacementLimit", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        }

        // handled = false: not a SetupTwoPersonSocial outdoor step (or off / exempt), the caller runs the usual chain.
        static bool FgsSocial(IGameObject obj, ObjectGuid[] ids, ref Vector3 position, ref Vector3 forward, float offset,
            GlobalFunctions.FindGoodLocationStrategies searches, FindGoodLocationBooleans bools, ref int how, out bool handled)
        {
            handled = false;
            int s = (int)searches;
            SocialJigTwoPerson jig = obj as SocialJigTwoPerson;
            if (jig == null || (s != (FglFamilyCore.kSamePosition | FglFamilyCore.kSameRoom) && s != FglFamilyCore.kSameLot) || !ShortcutOn("fglsocialmid"))
                return false;
            int[] c = PatchCounters();
            Sim a, b;
            Vector3 pa, pb, mid;
            Lot lot;
            int step;
            float limit = 6f;
            try
            {
                FgsInit();
                if (sFgsSimA == null || sFgsSimB == null) return false;
                a = sFgsSimA.GetValue(jig) as Sim;
                b = sFgsSimB.GetValue(jig) as Sim;
                if (a == null || b == null || a.HasBeenDestroyed || b.HasBeenDestroyed) return false;
                if (sFgsLimit != null) limit = (float)sFgsLimit.GetValue(null);
                bool outside = b.IsOutside;
                pa = a.PositionOnFloor; pb = b.PositionOnFloor;
                lot = b.LotCurrent;
                bool atMail = false;
                if (s == FglFamilyCore.kSameLot && outside && lot != null)
                {
                    Mailbox m = lot.FindMailbox();
                    atMail = m != null && (position - m.Position).LengthSqr() < 1e-4f;
                }
                step = FglFamilyCore.SocialStep(s, (int)bools, true, outside, (position - pa).LengthSqr() < 1e-4f, atMail);
                if (step == FglFamilyCore.kStepNone) return false;
                if ((HouseholdExempt(a) || HouseholdExempt(b)) && !ShortcutOn("fglsocialmidhh")) { c[kFgsExempt]++; return false; }
                // the midpoint, on the partner's lot and outdoors (StayInRoom keeps the search in that room)
                mid = new Vector3((pa.x + pb.x) * 0.5f, pb.y, (pa.z + pb.z) * 0.5f);
                LotLocation lb = LotLocation.Invalid, lm = LotLocation.Invalid;
                ulong idB = World.GetLotLocation(pb, ref lb), idM = World.GetLotLocation(mid, ref lm);
                if (idB == 0 || idM != idB || World.GetRoomId(idM, lm, eRoomDefinition.LightBlocking) != 0) return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFgfErrors]++; return false; }
            handled = true;
            Vector3 mp = mid, mf = forward;
            const GlobalFunctions.FindGoodLocationStrategies near = GlobalFunctions.FindGoodLocationStrategies.SamePosition | GlobalFunctions.FindGoodLocationStrategies.SameRoom;
            if (step == FglFamilyCore.kStepStarter)
            {
                c[kFgsStep1]++;
                bool r = FgfMemo(obj, ids, ref position, ref forward, offset, searches, bools, ref how);
                if (r && FglFamilyCore.WithinFlat(position.x, position.z, pb.x, pb.z, limit)) return true;   // EA keeps it
                int h = how;
                if (FgfMemo(obj, ids, ref mp, ref mf, offset, near, bools, ref h) && FglFamilyCore.WithinFlat(mp.x, mp.z, pb.x, pb.z, limit))
                {
                    c[kFgsStep1Mid]++;
                    if (lot == null || lot.FindMailbox() == null) c[kFgsNoMailbox]++;   // EA's step 2 would have ended the social
                    position = mp; forward = mf; how = 5;
                    return true;
                }
                return r;   // EA's answer (step 1 rejects a spot past the limit itself)
            }
            c[kFgsStep2]++;
            int h2 = how;
            if (FgfMemo(obj, ids, ref mp, ref mf, offset, near | GlobalFunctions.FindGoodLocationStrategies.SameLot, bools, ref h2))
            {
                c[kFgsStep2Mid]++;
                position = mp; forward = mf; how = 5;
                return true;
            }
            return FgfMemo(obj, ids, ref position, ref forward, offset, searches, bools, ref how);   // EA's start, the mailbox
        }

        // ---- fglropfloor (and the POOL census rows) ----
        const int kFgpFloorFix = 6125, kFgpFloorExempt = 6126, kFgpCalls = 6127, kFgpStartUp = 6128, kFgpStartAir = 6129,
            kFgpOk0 = 6130, kFgpFail0 = 6131, kFgpOkUp = 6132, kFgpFailUp = 6133, kFgpWorldLot = 6134, kFgpPlaced = 6135;
        static ObjectGuid sFgpTask = ObjectGuid.InvalidObjectGuid;   // the task inside a census-timed PlaceObjectOnLot

        static void ApplyFglPool()
        {
            Patch(typeof(GlobalFunctions), "PlaceObjectOnLot", new Type[] { typeof(IGameObject), typeof(Lot), typeof(RandomObjectPlacementParams) },
                typeof(FgpPoolHook), "PoolHook", "PoolOrig");
        }

        // SpkPlaceHook.FglHook (PlaceAtGoodLocation) inside a census-timed PlaceObjectOnLot of this task: the start's level
        internal static void FgpStart(Vector3 start, bool ok)
        {
            if (sFgpTask == ObjectGuid.InvalidObjectGuid || Simulator.CurrentTask != sFgpTask) return;
            try
            {
                int[] c = PatchCounters();
                LotLocation loc = LotLocation.Invalid;
                ulong id = World.GetLotLocation(start, ref loc);
                if (loc.mLevel > 0)
                {
                    c[kFgpStartUp]++;
                    if (id != 0 && !World.HasSolidFloor(id, loc)) c[kFgpStartAir]++;
                    c[ok ? kFgpOkUp : kFgpFailUp]++;
                }
                else c[ok ? kFgpOk0 : kFgpFail0]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgfErrors]++; }
        }

        static bool FgpHouseholdLot(Lot lot)
        {
            Household h = Household.ActiveHousehold;
            return h == null || lot.Household == h;   // no active household known: counted as household
        }

        public class FgpPoolHook
        {
            public static bool PoolHook(IGameObject obj, Lot lot, RandomObjectPlacementParams ropParams)
            {
                bool fix = false;
                if (obj != null && lot != null && ShortcutOn("fglropfloor")
                    && FglFamilyCore.RopFloorFix(ropParams.InsideValid, ropParams.OutsideValid, ropParams.ValidFloors == null ? 0 : ropParams.ValidFloors.Length))
                {
                    int[] c = PatchCounters();
                    if ((HouseholdExempt(FibTaskSim()) || FgpHouseholdLot(lot)) && !ShortcutOn("fglropfloorhh")) c[kFgpFloorExempt]++;
                    else { ropParams.ValidFloors = new sbyte[1]; c[kFgpFloorFix]++; fix = true; }
                }
                if (obj == null || lot == null || !ShortcutOn("fglcensus")) return PoolOrig(obj, lot, ropParams);
                uint t0 = SrcNowUs();
                ObjectGuid was = sFgpTask;
                sFgpTask = Simulator.CurrentTask;
                bool r = false;
                try { r = PoolOrig(obj, lot, ropParams); }
                finally
                {
                    sFgpTask = was;
                    int[] c = PatchCounters();
                    c[kFgpCalls]++;
                    if (lot.IsWorldLot) c[kFgpWorldLot]++;
                    if (r) c[kFgpPlaced]++;
                    FgcNote("POOL" + (lot.IsWorldLot ? "/world" : lot.IsResidentialLot ? "/res" : "/com") + (fix ? "/floor0" : ""), obj, unchecked(SrcNowUs() - t0), r, 0);
                }
                return r;
            }
            public static bool PoolOrig(IGameObject obj, Lot lot, RandomObjectPlacementParams ropParams) { return false; } // receives GlobalFunctions.PlaceObjectOnLot(obj, lot, ropParams)
        }

        // ---- fglcensus ----
        class FgcRow { public int Calls, Fails, Slow, Memo; public long Us; public uint MaxUs; }
        static readonly Dictionary<string, FgcRow> sFgcRows = new Dictionary<string, FgcRow>();

        static bool FgcSkip(Type t)
        {
            if (t == null) return true;
            string n = t.FullName ?? t.Name;
            return n == "Sims3.Gameplay.GlobalFunctions" || n.StartsWith("Ts3Fixes.", StringComparison.Ordinal) || n.StartsWith("ScriptCore.", StringComparison.Ordinal)
                || n.StartsWith("Sims3.SimIFace.", StringComparison.Ordinal);
        }

        static string FgcShort(MethodBase m)
        {
            Type t = m.DeclaringType;
            string n = t == null ? "?" : t.FullName ?? t.Name;
            int plus = n.LastIndexOf('+');
            if (plus >= 0) n = n.Substring(plus + 1);
            int dot = n.LastIndexOf('.');
            if (dot >= 0) n = n.Substring(dot + 1);
            return n + "." + m.Name;
        }

        static string FgcCaller()
        {
            string c1 = null;
            for (int i = 2; i < 40; i++)
            {
                MethodBase m = new StackFrame(i, false).GetMethod();
                if (m == null) break;
                if (FgcSkip(m.DeclaringType)) continue;
                if (c1 == null) { c1 = FgcShort(m); continue; }
                return c1 + " < " + FgcShort(m);
            }
            return c1 ?? "(no managed caller)";
        }

        internal static void FgcNote(string kind, IGameObject obj, uint us, bool ok, int how)
        {
            try
            {
                int[] c = PatchCounters();
                c[kFgfCensusCalls]++;
                string key = kind + " " + (obj != null ? obj.GetType().Name : "null") + " | " + FgcCaller();
                FgcRow r;
                if (!sFgcRows.TryGetValue(key, out r))
                {
                    if (sFgcRows.Count >= 200) return;
                    sFgcRows[key] = r = new FgcRow();
                }
                r.Calls++; r.Us += us;
                if (us > r.MaxUs) r.MaxUs = us;
                if (!ok) r.Fails++;
                if (us >= 50000) r.Slow++;
                if (how == 1 || how == 2) r.Memo++;
                if (us >= 100000) HcLine("fglcensus: " + (us / 1000) + " ms " + (ok ? "found" : "FAILED") + " " + key);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFgfErrors]++; }
        }

        static string FgfCounters()
        {
            int[] c = PatchCounters();
            return "fglnmemo: failure answers " + kFgfMemoFail + "=" + c[kFgfMemoFail] + ", spot answers " + kFgfMemoSpot + "=" + c[kFgfMemoSpot]
                + ", stale spots " + kFgfSpotStale + "=" + c[kFgfSpotStale] + ", failures stored " + kFgfFailStored + "=" + c[kFgfFailStored]
                + ", spots stored " + kFgfSpotStored + "=" + c[kFgfSpotStored] + ", household exempt " + kFgfMemoExempt + "=" + c[kFgfMemoExempt]
                + ", probe found before a memo answer " + kFgfProbeFound + "=" + c[kFgfProbeFound] + ", failures dropped by fglnmemodrop (object moved near the start) " + kFgfNearMoved + "=" + c[kFgfNearMoved] + ", search ms saved " + kFgfSavedMs + "=" + c[kFgfSavedMs]
                + "; fglnadjroom: runs " + kFgfAdjRuns + "=" + c[kFgfAdjRuns] + ", found in an adjoining room " + kFgfAdjFound + "=" + c[kFgfAdjFound]
                + ", none " + kFgfAdjNone + "=" + c[kFgfAdjNone] + ", object in another room " + kFgfAdjStale + "=" + c[kFgfAdjStale]
                + ", household exempt " + kFgfAdjExempt + "=" + c[kFgfAdjExempt]
                + "; fglnsaneany: runs " + kFgfSaneRuns + "=" + c[kFgfSaneRuns] + ", routable spot found " + kFgfSaneFound + "=" + c[kFgfSaneFound] + ", EA anywhere stage after " + kFgfSaneEa + "=" + c[kFgfSaneEa] + ", search skipped by fglnsaneskip (same as EA's same-lot stage) " + kFgfSaneSame + "=" + c[kFgfSaneSame] + ", would " + kFgfSaneWould + "=" + c[kFgfSaneWould] + ", household exempt " + kFgfSaneExempt + "=" + c[kFgfSaneExempt]
                + "; fglsocialmid: step 1 runs " + kFgsStep1 + "=" + c[kFgsStep1] + ", midpoint kept " + kFgsStep1Mid + "=" + c[kFgsStep1Mid] + " (lot with no mailbox " + kFgsNoMailbox + "=" + c[kFgsNoMailbox]
                + "), step 2 runs " + kFgsStep2 + "=" + c[kFgsStep2] + ", midpoint before the mailbox " + kFgsStep2Mid + "=" + c[kFgsStep2Mid] + ", household exempt " + kFgsExempt + "=" + c[kFgsExempt]
                + "; fglropfloor: floor 0 set " + kFgpFloorFix + "=" + c[kFgpFloorFix] + ", household exempt " + kFgpFloorExempt + "=" + c[kFgpFloorExempt]
                + "; PlaceObjectOnLot (census): calls " + kFgpCalls + "=" + c[kFgpCalls] + ", placed " + kFgpPlaced + "=" + c[kFgpPlaced] + ", on the world lot " + kFgpWorldLot + "=" + c[kFgpWorldLot]
                + ", starts on an upper level " + kFgpStartUp + "=" + c[kFgpStartUp] + " (no solid floor " + kFgpStartAir + "=" + c[kFgpStartAir] + "; found " + kFgpOkUp + "=" + c[kFgpOkUp] + ", failed " + kFgpFailUp + "=" + c[kFgpFailUp]
                + "), level-0 starts found " + kFgpOk0 + "=" + c[kFgpOk0] + ", failed " + kFgpFail0 + "=" + c[kFgpFail0]
                + "; census calls " + kFgfCensusCalls + "=" + c[kFgfCensusCalls] + ", errors " + kFgfErrors + "=" + c[kFgfErrors] + ", memo entries " + sFgfMemo.Count;
        }

        // reflect_call Ts3Fixes.Fixes.FglFamilyCheck result | reset | fixes
        public static object FglFamilyCheck(string what)
        {
            if (what == "reset")
            {
                sFgcRows.Clear();
                int[] c = PatchCounters();
                for (int i = 6100; i < 6136; i++) c[i] = 0;
                c[kFgfSaneSame] = c[kFgfSaneWould] = c[kFgfNearMoved] = 0;
                return "fglfamily: census and counters reset";
            }
            if (what == "fixes") return FgfCounters();
            List<KeyValuePair<string, FgcRow>> rows = new List<KeyValuePair<string, FgcRow>>(sFgcRows);
            rows.Sort(delegate (KeyValuePair<string, FgcRow> a, KeyValuePair<string, FgcRow> b) { return b.Value.Us.CompareTo(a.Value.Us); });
            StringBuilder sb = new StringBuilder();
            sb.Append("fglcensus (switch ").Append(ShortcutOn("fglcensus") ? "on" : "off").Append("): rows ").Append(rows.Count).Append("; ").Append(FgfCounters());
            sb.Append("\nfgc calls | fails | total ms | max ms | >=50ms | memo | key");
            for (int i = 0; i < rows.Count && i < 60; i++)
            {
                FgcRow r = rows[i].Value;
                sb.Append("\nfgc ").Append(r.Calls).Append(" | ").Append(r.Fails).Append(" | ").Append(r.Us / 1000).Append(" | ").Append(r.MaxUs / 1000)
                  .Append(" | ").Append(r.Slow).Append(" | ").Append(r.Memo).Append(" | ").Append(rows[i].Key);
            }
            return sb.ToString();
        }
    }
}
