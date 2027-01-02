using System;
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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // docs/12783: a pet on its own account picks a place it can get to. Four switches, all on. Only orders the game gave by itself; no order of the player
    // comes through here except the far side of a check that says so. Nobody is moved, no route option of the game is loosened.
    //   petpuddle  Sim+PetPuddleInteraction.Run (drink from / play in a puddle): the game takes the first puddle of the engine's list. Now the nearest one with
    //              a way, at most three plans; a puddle a storey away is left out for puppies and kittens. None with a way: no plan of this pet for 10 minutes, and playing
    //              is not offered to it (Sim+PlayInPuddle+Definition.Test). Drinking stays offered: its test lies in a generic base class, which we do not swap.
    //              One search at a time for a pet. A room that answers "door shut for you" is asked once; the note keeps such rooms. A stray that the
    //              lot has not greeted is let through no door (CommonDoor.IsAllowedThrough), so puddles in other rooms are left out for it without a plan.
    //   petrug     Sim+PetPlayOnCarpet.Run and .CanGetCarpetLocation: the game sends the cat to the exact middle of a rug, under the table. Now the middle
    //              or a free place half way to an edge or corner, else another rug, else the carpet. The offer asks the same, kept 10 minutes per room.
    //   petcircle  GameObject.CreateCircularPath for a pet running about: the game leaves out the points of its circle it finds no way to, and when none
    //              is left the pet gives up. Only then: the same circle half the size, else a roaming run. A circle the game finds is never touched.
    //   petpond    Terrain.DrinkFromPondHelper.RouteToDrinkLocation for an order of the game's own, and the offer: the game tries 6 places around the first spot
    //              of the lot's water. Now up to three spots, nearest first, then 24 places around the nearest. None: no offer there to this animal for 3 hours.
    // carpetfailmemo (CarpetFailMemo.cs) keeps its own hook on GetCarpetLocation; it only speaks for rooms without a rug, and those go the game's way here.
    public static partial class Fixes
    {
        const int kPplcPuddle = 125840, kPplcRug = 125850, kPplcCircle = 125860, kPplcPond = 125870;
        const float kPplcShort = 10f, kPplcLong = 180f, kPplcStorey = 1.8f;
        const int kPplcPlans = 3;
        const BindingFlags kPplcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static FieldInfo sPplcRoaming, sPplcRugChance;

        static void ApplyPetPlaces()
        {
            Type puddle = typeof(Sim).GetNestedType("PetPuddleInteraction", kPplcAll), pond = typeof(Sim.DrinkFromPondAutonomously).GetNestedType("Definition", kPplcAll);
            sPplcRoaming = typeof(Sim.RunAround).GetField("kPathLengthTuningRoaming", kPplcAll);
            sPplcRugChance = typeof(Sim.PetPlayOnCarpet).GetField("kRugChance", kPplcAll);
            if (puddle == null) AppliedLog().Add("petpuddle: Sim+PetPuddleInteraction not found");
            else Patch(puddle, "Run", typeof(PplcPuddleHook), "PoolHook", "PoolOrig");
            Type play = typeof(Sim).GetNestedType("PlayInPuddle", kPplcAll), playTest = play == null ? null : play.GetNestedType("Definition", kPplcAll);
            if (playTest == null) AppliedLog().Add("petpuddle: Sim+PlayInPuddle+Definition not found");
            else Patch(playTest, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PplcPuddleOfferHook), "PlayHook", "PlayOrig");
            Patch(typeof(Sim.PetPlayOnCarpet), "Run", typeof(PplcRugHook), "RugHook", "RugOrig");
            Patch(typeof(Sim.PetPlayOnCarpet), "CanGetCarpetLocation", new Type[] { typeof(Sim) }, typeof(PplcRugOfferHook), "OfferHook", "OfferOrig");
            Patch(typeof(GameObject), "CreateCircularPath", new Type[] { typeof(GameObject.RunAroundPathLengthTuning), typeof(int[]), typeof(ulong), typeof(ulong), typeof(Vector3), typeof(Vector3),
                typeof(Vector3), typeof(Vector3), typeof(int), typeof(float), typeof(bool), typeof(bool) }, typeof(PplcCircleHook), "CircleHook", "CircleOrig");
            Patch(typeof(Terrain.DrinkFromPondHelper), "RouteToDrinkLocation", new Type[] { typeof(Vector3), typeof(Sim), typeof(GameObjectHitType), typeof(ulong) }, typeof(PplcPondHook), "WaterHook", "WaterOrig");
            if (pond == null) AppliedLog().Add("petpond: Sim+DrinkFromPondAutonomously+Definition not found");
            else Patch(pond, "Test", new Type[] { typeof(InteractionInstanceParameters).MakeByRefType(), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PplcPondOfferHook), "TestHook", "TestOrig");
        }

        // ---- the short memory of petpuddle, petrug and petpond; a door or gate of the lot that is set, moved, locked or unlocked ends it ----

        // All: no way to any puddle. Count: the puddles then, without those in the rooms of Shut (doors locked for this pet; null = none).
        sealed class PplcNote { public long Until; public int Doors, Count; public bool Good, All; public List<long> Shut; }
        static readonly Dictionary<string, PplcNote> sPplcNotes = new Dictionary<string, PplcNote>();

        // Puddle and pond: "no way" is true for the one animal that tried (a shut paddock, a door locked for it), another one on the lot may stand next to the water.
        // A stray that gets greeted starts anew: the doors open for it then, and no door changes.
        static string PplcPuddleKey(Sim s) { return "puddle:" + s.LotCurrent.LotId + ":" + s.RoomId + ":" + s.Level + ":" + s.SimDescription.SimDescriptionId + (PplcWild(s) ? ":wild" : ""); }
        static string PplcBusyKey(Sim s) { return "busy:" + s.SimDescription.SimDescriptionId; }
        static string PplcPondKey(Sim s) { return "pond:" + s.LotCurrent.LotId + ":" + s.SimDescription.SimDescriptionId; }
        // Rug: what is free of a room's rugs, the same for every pet of that kind in the room.
        static string PplcRugKey(Sim s) { return "rug:" + s.LotCurrent.LotId + ":" + s.RoomId + ":" + s.Level + ":" + s.SimDescription.Species + ":" + s.SimDescription.Age; }

        static PplcNote PplcNoteDown(string key, Lot lot, bool good, float minutes)
        {
            if (sPplcNotes.Count >= 256) sPplcNotes.Clear();
            PplcNote n = new PplcNote();
            n.Until = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            n.Doors = lot.GetObjectCacheVersion<IPortalConnectionObject>();
            n.Good = good;
            sPplcNotes[key] = n;
            return n;
        }

        // False = nothing known. A note from a clock that stood later (another town, another save) is dropped.
        static bool PplcKnown(string key, Lot lot, out bool good)
        {
            PplcNote n;
            good = false;
            if (sPplcNotes.Count == 0 || !sPplcNotes.TryGetValue(key, out n)) return false;
            long left = n.Until - SimClock.CurrentTicks;
            if (left <= 0 || left > SimClock.ConvertToTicks(kPplcLong, TimeUnit.Minutes) || n.Doors != lot.GetObjectCacheVersion<IPortalConnectionObject>()) { sPplcNotes.Remove(key); return false; }
            good = n.Good;
            return true;
        }

        static PplcNote PplcNoteOf(string key, Lot lot)
        {
            bool good;
            return PplcKnown(key, lot, out good) ? sPplcNotes[key] : null;
        }

        // Nearest first, in place; the list is short.
        static void PplcNearestFirst(List<Vector3> spots, Vector3 from)
        {
            for (int i = 1; i < spots.Count; i++)
            {
                Vector3 v = spots[i];
                float d = (v - from).LengthSqr();
                int j = i;
                for (; j > 0 && (spots[j - 1] - from).LengthSqr() > d; j--) spots[j] = spots[j - 1];
                spots[j] = v;
            }
        }

        static Sim PplcActor(object order) { return ((InteractionInstance)order).InstanceActor as Sim; }

        // ---- petpuddle ----

        // The puddles the game would take, in its order.
        static List<Vector3> PplcPuddles(Lot lot)
        {
            List<Vector3> all = World.GetRainPuddles(lot.LotId), good = new List<Vector3>();
            foreach (LotLocation l in Terrain.SplashInPuddle.GetNonRainPuddlesOnLot(lot.LotId))
            {
                Vector3 at = Vector3.Invalid;
                World.GetWorldPosition(lot.LotId, l, ref at);
                all.Add(at);
            }
            foreach (Vector3 v in all) if (Terrain.SplashInPuddle.IsPuddleValid(v, false, false)) good.Add(v);
            return good;
        }

        static bool PplcSmall(Sim s) { return s.SimDescription.Child; }

        static bool sPplcOldWay;   // only PetPlacesChecks.cs sets it, for the arm that shows the first version: no rooms, no "one at a time"

        static LotLocation PplcPlace(Vector3 at)
        {
            LotLocation l = default(LotLocation);
            World.GetLotLocationAtFloor(at, ref l);
            return l;
        }

        static long PplcRoom(LotLocation l) { return l.mLevel * 100000L + l.mRoom; }

        // Asked anew each time, so a greeting counts at once.
        static bool PplcWild(Sim s) { return s.IsStray && !s.IsGreetedOnLot(s.LotCurrent); }

        // Takes the puddles out that lie behind doors shut for this pet: for a stray nobody let in, every room but its own; else the rooms of the note.
        static List<Vector3> PplcOpen(Sim s, List<Vector3> list, List<long> shut)
        {
            bool wild = !sPplcOldWay && PplcWild(s);
            if (!wild && shut == null) return list;
            long own = PplcRoom(PplcPlace(s.Position));
            for (int i = list.Count - 1; i >= 0; i--)
            {
                LotLocation l = PplcPlace(list[i]);
                long room = PplcRoom(l);
                if ((wild && l.mRoom != 0 && room != own) || (shut != null && shut.Contains(room))) list.RemoveAt(i);
            }
            return list;
        }

        static bool PplcWayToPuddle(Sim s, Vector3 at) { return PplcPuddlePlan(s, at) == RoutePlanResultType.Succeeded; }

        // The same goal as the order that is pushed (PuddleInteraction.RouteToPuddle).
        static RoutePlanResultType PplcPuddlePlan(Sim s, Vector3 at)
        {
            LotLocation l = default(LotLocation);
            ulong lot = World.GetLotLocationAtFloor(at, ref l);
            Route r = s.CreateRoute();
            RadialRangeDestination d = new RadialRangeDestination();
            d.mCenterPoint = at;
            d.mFacingPreference = RouteOrientationPreference.NoPreference;
            d.mfMinRadius = 0f;
            d.mfMaxRadius = 0.3f;
            d.mfPreferredSpacing = 0.1f;
            r.AddDestination(d);
            r.SetValidRooms(lot, new int[] { l.mRoom });
            r.SetOption(Route.RouteOption.ConstrainGoalsToSingleLevel, true);
            return r.Plan().mType;
        }

        // This pet searches right now, or found no way from here a short while ago and no puddle it could get to came or went since, or all lie behind doors
        // shut for it. The puddles are listed only when there is a note, or for a stray nobody let in.
        static bool PplcPuddleRests(Sim s)
        {
            if (s == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return false;
            bool wild = !sPplcOldWay && PplcWild(s);
            if (!wild && sPplcNotes.Count == 0) return false;
            if (PplcNoteOf(PplcBusyKey(s), s.LotCurrent) != null) return true;
            PplcNote n = PplcNoteOf(PplcPuddleKey(s), s.LotCurrent);
            if (!wild && n == null) return false;
            List<Vector3> list = PplcPuddles(s.LotCurrent);
            if (list.Count == 0) return false;
            int open = PplcOpen(s, list, n == null ? null : n.Shut).Count;
            return open == 0 || (n != null && n.All && n.Count == open);
        }

        // The puddles to try, nearest first; null = the game's own way, none and key null = the order ends here. open: with those a storey away. off: only counts that the game's first one is not the nearest, or has no way.
        static List<Vector3> PplcPuddleChoice(Sim s, bool on, out string key, out List<Vector3> open)
        {
            key = null;
            open = null;
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            List<Vector3> list = PplcPuddles(lot);
            if (list.Count == 0) return null;
            Vector3 first = list[0];
            if (!on)
            {
                PplcNearestFirst(list, s.Position);
                if (list[0] != first || !PplcWayToPuddle(s, first)) PatchCounters()[kPplcPuddle]++;
                // that plan takes time: a pet that is gone by then must not reach the game's body, which reads its lot and queue
                return s.HasBeenDestroyed || s.InteractionQueue == null || s.LotCurrent != lot ? new List<Vector3>() : null;
            }
            if (PplcPuddleRests(s)) { PatchCounters()[kPplcPuddle + 3]++; return new List<Vector3>(); }   // the note keeps its end
            key = PplcPuddleKey(s);
            PplcNote known = PplcNoteOf(key, lot);
            int all = list.Count;
            PplcOpen(s, list, known == null ? null : known.Shut);
            if (list.Count < all) PatchCounters()[kPplcPuddle + 7]++;
            open = new List<Vector3>(list);
            if (PplcSmall(s))
                for (int i = list.Count - 1; i >= 0; i--)
                    if (PplcPlace(list[i]).mLevel != s.Level && Math.Abs(list[i].y - s.Position.y) > kPplcStorey) list.RemoveAt(i);
            PplcNearestFirst(list, s.Position);
            if (list.Count > 0 && list[0] != first) PatchCounters()[kPplcPuddle + 4]++;
            return list;
        }

        static bool PplcPushPuddle(InteractionInstance order, Sim s, Vector3 at)
        {
            Type t = order.GetType();   // InteractionToPush is abstract on the shared class: read it where it is written
            InteractionDefinition push = t.GetProperty("InteractionToPush", kPplcAll).GetValue(order, null) as InteractionDefinition;
            Terrain.PetPuddleInteraction next = push.CreateInstance(Terrain.Singleton, s, order.GetPriority(), order.Autonomous, order.CancellableByPlayer) as Terrain.PetPuddleInteraction;
            next.Hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            next.Hit.mPoint = at;
            next.SetDestination(at);
            return s.InteractionQueue.PushAsContinuation(next, false);
        }

        // This order runs in a task of its own (ImmediateInteractionTask), not as the head of the queue: the pet still carries the reasons its last order ended
        // with, so only reasons that come while we plan count. The pet can leave, be taken away or get another order between two plans.
        // The "busy" note holds off a second search of the same pet meanwhile; it runs out by itself, because a task that is killed never takes it back.
        static bool PplcGoToPuddle(InteractionInstance order, Sim s, List<Vector3> spots, string key, List<Vector3> open)
        {
            Lot lot = s.LotCurrent;
            ExitReason had = s.ExitReason;
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction(), now;
            string busyKey = PplcBusyKey(s);
            PplcNote before = PplcNoteOf(key, lot), busy = sPplcOldWay ? null : PplcNoteDown(busyKey, lot, false, kPplcShort);
            int doors = lot.GetObjectCacheVersion<IPortalConnectionObject>();   // a door that changes while we plan ends what we learn
            List<long> shut = new List<long>();
            try
            {
                int plans = 0, i = 0;
                for (; i < spots.Count && plans < kPplcPlans; i++)
                {
                    long room = PplcRoom(PplcPlace(spots[i]));
                    if (shut.Contains(room)) continue;
                    RoutePlanResultType got = PplcPuddlePlan(s, spots[i]);
                    plans++;
                    if (got == RoutePlanResultType.Succeeded)
                    {
                        PatchCounters()[kPplcPuddle + 1]++;
                        if (shut.Count > 0 && s.LotCurrent == lot) PplcLearn(key, lot, doors, before, shut, open, false);
                        else if (before != null && !sPplcOldWay) before.All = false;   // there is a way after all; the shut rooms of that note stay
                        return PplcPushPuddle(order, s, spots[i]);
                    }
                    PatchCounters()[kPplcPuddle + 5]++;
                    if (got == RoutePlanResultType.FailedBecauseDestinationPortalLocked && !sPplcOldWay) shut.Add(room);
                    PplcTried(s);
                    Simulator.Sleep(0u);   // not two plans in one tick
                    if (s.HasBeenDestroyed || s.InteractionQueue == null || s.LotCurrent != lot || (s.ExitReason & ~had & ExitReason.CancelExternal) != ExitReason.None) return false;
                    now = s.InteractionQueue.GetHeadInteraction();
                    if (now == null || now == head) continue;
                    // another order came: what was learned stays
                    if (!sPplcOldWay && (shut.Count > 0 || !PplcLeft(spots, i, shut))) PplcLearn(key, lot, doors, before, shut, open, !PplcLeft(spots, i, shut));
                    return false;
                }
                // three plans and still a puddle left: rest all the same, unless a shut room was found; then the next order goes on with the others
                PplcLearn(key, lot, doors, before, shut, open, shut.Count == 0 || !PplcLeft(spots, i - 1, shut));
                return false;
            }
            finally
            {
                PplcNote mine;
                if (busy != null && sPplcNotes.TryGetValue(busyKey, out mine) && mine == busy) sPplcNotes.Remove(busyKey);
            }
        }

        // Is there a puddle after number i that is not in a room found shut?
        static bool PplcLeft(List<Vector3> spots, int i, List<long> shut)
        {
            for (i++; i < spots.Count; i++) if (!shut.Contains(PplcRoom(PplcPlace(spots[i])))) return true;
            return false;
        }

        // all: no way to any puddle. Rooms known from an earlier note keep that note's end, so a room is asked again after 10 minutes at the latest.
        static void PplcLearn(string key, Lot lot, int doors, PplcNote before, List<long> shut, List<Vector3> open, bool all)
        {
            int n = 0;
            foreach (Vector3 v in open) if (shut.Count == 0 || !shut.Contains(PplcRoom(PplcPlace(v)))) n++;
            PplcNote note = PplcNoteDown(key, lot, false, kPplcShort);
            note.Doors = doors;
            note.All = all;
            note.Count = n;
            if (before != null && before.Shut != null)
            {
                note.Until = Math.Min(note.Until, before.Until);
                foreach (long room in before.Shut) if (!shut.Contains(room)) shut.Add(room);
            }
            if (shut.Count > 0) note.Shut = shut;
        }

        public class PplcPuddleHook
        {
            public bool PoolHook()
            {
                List<Vector3> spots = null, open = null;
                string key = null;
                Sim s = null;
                try { s = PplcActor(this); if (s != null) spots = PplcPuddleChoice(s, ShortcutOn("petpuddle"), out key, out open); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcPuddle + 2]++; spots = null; }
                if (spots == null) return PoolOrig();
                if (spots.Count == 0 && key == null) return false;   // the pet rests or is gone
                return PplcGoToPuddle((InteractionInstance)(object)this, s, spots, key, open);
            }
            public bool PoolOrig() { return false; } // receives Sim+PetPuddleInteraction.Run's original body
        }

        public class PplcPuddleOfferHook
        {
            public bool PlayHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    if (isAutonomous && ShortcutOn("petpuddle") && PplcPuddleRests(a)) { PatchCounters()[kPplcPuddle + 6]++; return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcPuddle + 2]++; }
                return PlayOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool PlayOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives Sim+PlayInPuddle+Definition.Test
        }

        // ---- petrug ----

        // Half the size of a rug along its side and its front. The box of an object can come around its own middle or in the town's own measure.
        static void PplcHalf(IGameObject rug, out float side, out float front)
        {
            BoundingBox b = Sims3.SimIFace.Objects.GetBoundingBox(rug.ObjectId);
            side = Math.Abs(b.max.x - b.min.x) * 0.5f;
            front = Math.Abs(b.max.z - b.min.z) * 0.5f;
            Vector3 f = rug.ForwardVector;
            if (((b.min + b.max) * 0.5f).LengthSqr() > 400f && Math.Abs(f.x) > Math.Abs(f.z)) { float t = side; side = front; front = t; }
        }

        // Nine places on a rug: the middle, half way to each edge, and towards the corners.
        static Vector3 PplcRugPlace(IGameObject rug, int i, float side, float front)
        {
            if (i == 0) return rug.Position;
            Vector3 f = rug.ForwardVector, r = new Vector3(f.z, 0f, -f.x);
            float a = i == 1 || i == 2 ? 0f : i == 3 || i == 4 ? 0.5f : 0.6f, b = i == 1 || i == 2 ? 0.5f : i == 3 || i == 4 ? 0f : 0.6f;
            if (i == 2 || i == 7 || i == 8) b = -b;
            if (i == 4 || i == 6 || i == 8) a = -a;
            return rug.Position + r * (side * a) + f * (front * b);
        }

        static List<IRug> PplcRugs(Sim s) { return s.LotCurrent.GetObjectsInRoom<IRug>(s.RoomId); }

        // A free place on one of the rugs, in random order, the middle first.
        static bool PplcRugPoint(Sim s, List<IRug> rugs, out Vector3 at)
        {
            Route r = s.CreateRoute();
            int n = rugs.Count, start = n > 1 ? RandomUtil.GetInt(n - 1) : 0;
            float side, front;
            for (int i = 0; i < n; i++)
            {
                IRug rug = rugs[(start + i) % n];
                if (rug == null || rug.HasBeenDestroyed) continue;
                PplcHalf(rug, out side, out front);
                int turn = RandomUtil.GetInt(7);
                for (int k = 0; k < 9; k++)
                {
                    at = PplcRugPlace(rug, k == 0 ? 0 : 1 + (k + turn) % 8, side, front);
                    if (r.IsPointRoutable(at)) return true;
                }
            }
            at = Vector3.Invalid;
            return false;
        }

        static bool PplcCarpet(Sim s)
        {
            return World.GetInformationAboutRoom(s.LotCurrent.LotId, s.RoomId, eRoomDefinition.PlacementBlocking).roomData.percentageOfCarpetedFloorTiles > 0f;
        }

        // 0 = the game's own way (no rug in the room), 1 = at is the place, 2 = nowhere.
        static int PplcRugChoice(Sim s, out Vector3 at)
        {
            at = Vector3.Invalid;
            if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) return 0;
            List<IRug> rugs = PplcRugs(s);
            if (rugs == null || rugs.Count == 0) return 0;
            bool carpet = PplcCarpet(s);
            float chance = sPplcRugChance == null ? 60f : (float)sPplcRugChance.GetValue(null);
            if (carpet && !RandomUtil.RandomChance(chance) && PplcCarpetPoint(s, out at)) return 1;
            if (PplcRugPoint(s, rugs, out at))
            {
                bool middle = false;
                foreach (IRug r in rugs) if (r.Position == at) middle = true;
                if (!middle) PatchCounters()[kPplcRug + 3]++;
                return 1;
            }
            if (carpet && PplcCarpetPoint(s, out at)) return 1;
            PplcNoteDown(PplcRugKey(s), s.LotCurrent, false, kPplcShort);
            return 2;
        }

        // The game's own search for a place on the carpet.
        static bool PplcCarpetPoint(Sim s, out Vector3 at)
        {
            at = s.Position;
            Vector3 f = s.ForwardVector;
            return GlobalFunctions.FindGoodLocationNearby(s, ref at, ref f, 0f, GlobalFunctions.FindGoodLocationStrategies.SamePosition | GlobalFunctions.FindGoodLocationStrategies.SameRoom,
                FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.LocatorMustBeOnCarpet);
        }

        // off: the cat may be sent to a rug whose middle is taken
        static void PplcRugWould(Sim s)
        {
            if (s.LotCurrent == null || s.LotCurrent.IsWorldLot) return;
            Route r = s.CreateRoute();
            foreach (IRug rug in PplcRugs(s)) if (!r.IsPointRoutable(rug.Position)) { PatchCounters()[kPplcRug]++; return; }
        }

        static bool PplcPushRug(InteractionInstance order, Sim s, Vector3 at)
        {
            Terrain.PlayOnCarpetInternal next = Terrain.PlayOnCarpetInternal.Singleton.CreateInstance(Terrain.Singleton, s, order.GetPriority(), order.Autonomous, order.CancellableByPlayer) as Terrain.PlayOnCarpetInternal;
            GameObjectHit hit = new GameObjectHit();
            hit.mPoint = at;
            next.Hit = hit;
            PatchCounters()[kPplcRug + 1]++;
            return s.InteractionQueue.TryPushAsContinuation(order, next);
        }

        public class PplcRugHook
        {
            public bool RugHook()
            {
                int how = 0;
                Vector3 at = Vector3.Invalid;
                Sim s = null;
                try
                {
                    s = PplcActor(this);
                    if (s != null) { if (ShortcutOn("petrug")) how = PplcRugChoice(s, out at); else PplcRugWould(s); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcRug + 2]++; how = 0; }
                return how == 0 ? RugOrig() : how == 1 && PplcPushRug((InteractionInstance)(object)this, s, at);
            }
            public bool RugOrig() { return false; } // receives Sim+PetPlayOnCarpet.Run's original body
        }

        // null = the game's own answer
        static bool? PplcRugOffer(Sim s)
        {
            if (s == null || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return null;
            string key = PplcRugKey(s);
            bool good;
            if (PplcKnown(key, s.LotCurrent, out good)) return good ? (bool?)null : false;
            List<IRug> rugs = PplcRugs(s);
            if (rugs == null || rugs.Count == 0) return null;
            Vector3 at;
            good = PplcCarpet(s) || PplcRugPoint(s, rugs, out at);
            PplcNoteDown(key, s.LotCurrent, good, kPplcShort);
            if (good) return null;
            PatchCounters()[kPplcRug + 4]++;
            return false;
        }

        public class PplcRugOfferHook
        {
            public static bool OfferHook(Sim actor)
            {
                bool? said = null;
                try { if (ShortcutOn("petrug")) said = PplcRugOffer(actor); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcRug + 2]++; }
                return said.HasValue ? said.Value : OfferOrig(actor);
            }
            public static bool OfferOrig(Sim actor) { return false; } // receives Sim+PetPlayOnCarpet.CanGetCarpetLocation's original header
        }

        // ---- petcircle ----

        static Vector3 PplcTo(float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            return new Vector3((float)Math.Cos(a), 0f, -(float)Math.Sin(a));
        }

        static bool PplcRunsAbout(object o, Vector3 startDirection, int[] rooms, ulong options, ulong options2, bool smooth)
        {
            Sim s = o as Sim;
            return s != null && s.IsPet && rooms == null && options == 0 && options2 == 0 && !smooth && startDirection == Vector3.Invalid && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static bool PplcHasWay(Route r) { return r != null && r.PlanResult.Succeeded(); }

        static GameObject.RunAroundPathLengthTuning PplcHalfSize(GameObject.RunAroundPathLengthTuning t)
        {
            GameObject.RunAroundPathLengthTuning h = new GameObject.RunAroundPathLengthTuning();
            h.fTotalLengthTarget = t.fTotalLengthTarget / 2f;
            h.fSubPathLengthMin = t.fSubPathLengthMin / 2f;
            h.fSubPathLengthMax = t.fSubPathLengthMax / 2f;
            h.fSubPathDirectionChangeConeAngleDegrees = t.fSubPathDirectionChangeConeAngleDegrees;
            return h;
        }

        // A run in place of the circle that had no way; counts it.
        static Route PplcRan(Sim s, Route r, bool roams)
        {
            PatchCounters()[kPplcCircle + 1]++;
            if (roams) PatchCounters()[kPplcCircle + 3]++;
            if (sPplcPet != null && s.SimDescription == sPplcPet) { if (roams) sPplcRoams++; else sPplcSmall++; }   // for the check: its own pet only
            return r;
        }

        public class PplcCircleHook
        {
            public Route CircleHook(GameObject.RunAroundPathLengthTuning tuning, int[] validRooms, ulong routeOptionAddFlags, ulong routeOption2AddFlags, Vector3 startPosition, Vector3 startDirection,
                Vector3 endPosition, Vector3 endDir, int nLoops, float minDepth, bool bForceSmoothen, bool counterClockwise)
            {
                Route r = CircleOrig(tuning, validRooms, routeOptionAddFlags, routeOption2AddFlags, startPosition, startDirection, endPosition, endDir, nLoops, minDepth, bForceSmoothen, counterClockwise);
                try
                {
                    if (PplcHasWay(r) || !PplcRunsAbout(this, startDirection, validRooms, routeOptionAddFlags, routeOption2AddFlags, bForceSmoothen)) return r;
                    if (!ShortcutOn("petcircle")) { PatchCounters()[kPplcCircle]++; return r; }
                    Sim s = (Sim)(object)this;
                    if (s.HasExitReason(ExitReason.Default)) return r;   // called away while the circle was planned
                    Route other = CircleOrig(PplcHalfSize(tuning), null, 0uL, 0uL, startPosition, startDirection, endPosition, endDir, nLoops, minDepth, false, counterClockwise);
                    if (PplcHasWay(other)) return PplcRan(s, other, false);
                    if (sPplcRoaming == null || s.HasExitReason(ExitReason.Default)) return r;
                    other = s.CreateRoamingPath((GameObject.RunAroundPathLengthTuning)sPplcRoaming.GetValue(null), null, 0uL, 0uL, startPosition, Vector3.Invalid, s.ForwardVector, Vector3.Invalid);
                    if (PplcHasWay(other)) return PplcRan(s, other, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcCircle + 2]++; }
                return r;
            }
            public Route CircleOrig(GameObject.RunAroundPathLengthTuning tuning, int[] validRooms, ulong routeOptionAddFlags, ulong routeOption2AddFlags, Vector3 startPosition, Vector3 startDirection,
                Vector3 endPosition, Vector3 endDir, int nLoops, float minDepth, bool bForceSmoothen, bool counterClockwise) { return null; } // receives GameObject.CreateCircularPath (12 arguments)
        }

        // ---- petpond ----

        static bool PplcOwnDrink(Sim s)
        {
            return s != null && s.IsPet && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && s.CurrentInteraction != null && s.CurrentInteraction.Autonomous && !(s.Posture is BeingRiddenPosture);
        }

        // The spots of this lot's water of the same kind, at most three, nearest first. The one the order names is sorted in like the others and may fall out.
        static Vector3[] PplcSpots(Sim s, Vector3 named, GameObjectHitType kind)
        {
            List<Vector3> list = new List<Vector3>();
            list.Add(named);
            Vector3[] all;
            if (World.FindPondRepresentativePositions(s.LotCurrent.LotId, out all) && all != null)
                foreach (Vector3 v in all) if (v != named && InteractionInstance.CreateFakeGameObjectHit(v).mType == kind) list.Add(v);
            PplcNearestFirst(list, s.Position);
            if (list.Count > kPplcPlans) list.RemoveRange(kPplcPlans, list.Count - kPplcPlans);
            return list.ToArray();
        }

        // The game's own way to the water, with as many places on the bank as asked. null = no bank found.
        static Route PplcBank(Sim s, Vector3 spot, uint places)
        {
            Vector3[] at;
            Quaternion[] facing;
            if (!World.FindPlacesOnShoreline(s.Proxy, spot, places, false, out at, out facing) || at == null || at.Length == 0) return null;
            Route r = s.CreateRoute();
            r.SetOption(Route.RouteOption.DisallowGoalsOnBridges, true);
            r.SetOption(Route.RouteOption.IgnoreFaceToDestinationTestForPets, true);
            r.SetOption(Route.RouteOption.OffsetDestinationForLongAnimals, false);
            LotLocation l = LotLocation.Invalid;
            ulong lot = World.GetLotLocation(spot, ref l);
            l.mLevel = 0;
            Route.CreateRouteToNaturalWaterBody(lot == 0, r, spot, at, lot, l, null);
            return r;
        }

        static bool PplcDrink(Sim s, Vector3 named, Vector3[] spots)
        {
            Route r = null;
            Vector3 at = spots[0];
            bool way = false, near = false;
            for (int i = 0; i < spots.Length && !way && !near; i++)
            {
                at = spots[i];
                near = World.IsSimNearShoreline(s.Proxy, at);
                if (near) break;
                r = PplcBank(s, at, 6u);
                way = r != null && r.Plan().Succeeded();
                if (way) break;
                PatchCounters()[kPplcPond + 3]++;
                if (s.HasExitReason(ExitReason.Default)) return false;
                Simulator.Sleep(0u);
            }
            if (!way && !near)
            {
                at = spots[0];
                r = PplcBank(s, at, 24u);
                way = r != null && r.Plan().Succeeded();
                if (way) PatchCounters()[kPplcPond + 4]++;
            }
            if (!way && !near)
            {
                if (s.LotCurrent != null && !s.LotCurrent.IsWorldLot) PplcNoteDown(PplcPondKey(s), s.LotCurrent, false, kPplcLong);
                PatchCounters()[kPplcPond + 5]++;
                if (r != null) s.DoRoute(r);   // says that there is no way, as the game does
                return false;
            }
            if (at != named) PatchCounters()[kPplcPond + 6]++;
            if (!near && !s.DoRoute(r)) return false;
            if (!s.RouteTurnToFace(at, 18014398509481984uL, 35184372088832uL)) return false;
            PatchCounters()[kPplcPond + 1]++;
            return true;
        }

        public class PplcPondHook
        {
            public static bool WaterHook(Vector3 trySpot, Sim Actor, GameObjectHitType hitType, ulong hitObjectId)
            {
                Vector3[] spots = null;
                bool own = false;
                try
                {
                    own = PplcOwnDrink(Actor);
                    if (own && ShortcutOn("petpond")) spots = PplcSpots(Actor, trySpot, hitType);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcPond + 2]++; spots = null; }
                if (spots != null) return PplcDrink(Actor, trySpot, spots);
                bool ok = WaterOrig(trySpot, Actor, hitType, hitObjectId);
                if (own && !ok) PatchCounters()[kPplcPond]++;
                return ok;
            }
            public static bool WaterOrig(Vector3 trySpot, Sim Actor, GameObjectHitType hitType, ulong hitObjectId) { return false; } // receives Terrain.DrinkFromPondHelper.RouteToDrinkLocation's original header
        }

        static bool PplcPondRests(Sim s)
        {
            bool good;
            return s != null && sPplcNotes.Count > 0 && s.LotCurrent != null && !s.LotCurrent.IsWorldLot && PplcKnown(PplcPondKey(s), s.LotCurrent, out good);
        }

        public class PplcPondOfferHook
        {
            public InteractionTestResult TestHook(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                try
                {
                    if (parameters.Autonomous && ShortcutOn("petpond") && PplcPondRests(parameters.Actor as Sim)) { PatchCounters()[kPplcPond + 7]++; return InteractionTestResult.GenericFail; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcPond + 2]++; }
                return TestOrig(ref parameters, ref greyedOutTooltipCallback);
            }
            public InteractionTestResult TestOrig(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return InteractionTestResult.GenericFail; } // receives Sim+DrinkFromPondAutonomously+Definition.Test
        }
    }
}
