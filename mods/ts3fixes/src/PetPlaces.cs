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
    //   petrug     Sim+PetPlayOnCarpet.Run and .CanGetCarpetLocation: the game sends the cat to the exact middle of a rug, under the table. Now the middle
    //              or a free place half way to an edge or corner, else another rug, else the carpet. The offer asks the same, kept 10 minutes per room.
    //   petcircle  GameObject.CreateCircularPath for a pet running about: the game draws one of four circles. Now one with the most points in the pet's own
    //              room, and with fewer than 3 of them a roaming run.
    //   petpond    Terrain.DrinkFromPondHelper.RouteToDrinkLocation for an order of the game's own, and the offer: the game tries 6 places around the first spot
    //              of the lot's water. Now up to three spots, nearest first, then 24 places around the nearest. None: no offer there to this animal for 3 hours.
    // carpetfailmemo (CarpetFailMemo.cs) keeps its own hook on GetCarpetLocation; it only speaks for rooms without a rug, and those go the game's way here.
    public static partial class Fixes
    {
        const int kPplcPuddle = 125840, kPplcRug = 125850, kPplcCircle = 125860, kPplcPond = 125870;
        const float kPplcShort = 10f, kPplcLong = 180f, kPplcStorey = 1.8f;
        const int kPplcPlans = 3, kPplcGoodMin = 3;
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

        sealed class PplcNote { public long Until; public int Doors, Count; public bool Good; }
        static readonly Dictionary<string, PplcNote> sPplcNotes = new Dictionary<string, PplcNote>();

        // Puddle and pond: "no way" is true for the one animal that tried (a shut paddock, a door locked for it), another one on the lot may stand next to the water.
        static string PplcPuddleKey(Sim s) { return "puddle:" + s.LotCurrent.LotId + ":" + s.RoomId + ":" + s.Level + ":" + s.SimDescription.SimDescriptionId; }
        static string PplcPondKey(Sim s) { return "pond:" + s.LotCurrent.LotId + ":" + s.SimDescription.SimDescriptionId; }
        // Rug: what is free of a room's rugs, the same for every pet of that kind in the room.
        static string PplcRugKey(Sim s) { return "rug:" + s.LotCurrent.LotId + ":" + s.RoomId + ":" + s.Level + ":" + s.SimDescription.Species + ":" + s.SimDescription.Age; }

        static void PplcNoteDown(string key, Lot lot, bool good, float minutes) { PplcNoteDown(key, lot, good, minutes, 0); }

        static void PplcNoteDown(string key, Lot lot, bool good, float minutes, int count)
        {
            if (sPplcNotes.Count >= 256) sPplcNotes.Clear();
            PplcNote n = new PplcNote();
            n.Until = SimClock.CurrentTicks + SimClock.ConvertToTicks(minutes, TimeUnit.Minutes);
            n.Doors = lot.GetObjectCacheVersion<IPortalConnectionObject>();
            n.Good = good;
            n.Count = count;
            sPplcNotes[key] = n;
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

        // The same goal as the order that is pushed (PuddleInteraction.RouteToPuddle).
        static bool PplcWayToPuddle(Sim s, Vector3 at)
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
            return r.Plan().Succeeded();
        }

        // This pet found no way from here a short while ago, and no puddle came or went since. The puddles are listed only when there is a note.
        static bool PplcPuddleRests(Sim s)
        {
            bool good;
            if (s == null || sPplcNotes.Count == 0 || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return false;
            string key = PplcPuddleKey(s);
            return PplcKnown(key, s.LotCurrent, out good) && sPplcNotes[key].Count == PplcPuddles(s.LotCurrent).Count;
        }

        // Up to three puddles to try, nearest first; null = nothing to choose from, key null = no note to write. off: only counts that the game's first one is not the nearest.
        static Vector3[] PplcPuddleChoice(Sim s, bool on, out string key, out int all)
        {
            key = null;
            all = 0;
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot) return null;
            List<Vector3> list = PplcPuddles(lot);
            if (list.Count == 0) return null;
            Vector3 first = list[0];
            all = list.Count;
            if (on && PplcSmall(s))
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    LotLocation l = default(LotLocation);
                    World.GetLotLocationAtFloor(list[i], ref l);
                    if (l.mLevel != s.Level && Math.Abs(list[i].y - s.Position.y) > kPplcStorey) list.RemoveAt(i);
                }
            PplcNearestFirst(list, s.Position);
            if (!on)
            {
                if (list[0] != first) PatchCounters()[kPplcPuddle]++;
                return null;
            }
            if (PplcPuddleRests(s)) { PatchCounters()[kPplcPuddle + 3]++; return new Vector3[0]; }   // the note keeps its end
            key = PplcPuddleKey(s);
            Vector3[] r = new Vector3[Math.Min(kPplcPlans, list.Count)];
            for (int i = 0; i < r.Length; i++) r[i] = list[i];
            if (r.Length > 0 && r[0] != first) PatchCounters()[kPplcPuddle + 4]++;
            return r;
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
        static bool PplcGoToPuddle(InteractionInstance order, Sim s, Vector3[] spots, string key, int all)
        {
            Lot lot = s.LotCurrent;
            ExitReason had = s.ExitReason;
            InteractionInstance head = s.InteractionQueue.GetHeadInteraction(), now;
            for (int i = 0; i < spots.Length; i++)
            {
                if (PplcWayToPuddle(s, spots[i]))
                {
                    PatchCounters()[kPplcPuddle + 1]++;
                    return PplcPushPuddle(order, s, spots[i]);
                }
                PatchCounters()[kPplcPuddle + 5]++;
                Simulator.Sleep(0u);   // not two plans in one tick
                if (s.HasBeenDestroyed || s.InteractionQueue == null || s.LotCurrent != lot || (s.ExitReason & ~had & ExitReason.CancelExternal) != ExitReason.None) return false;
                now = s.InteractionQueue.GetHeadInteraction();
                if (now != null && now != head) return false;
            }
            if (key != null) PplcNoteDown(key, lot, false, kPplcShort, all);
            return false;
        }

        public class PplcPuddleHook
        {
            public bool PoolHook()
            {
                Vector3[] spots = null;
                string key = null;
                int all = 0;
                Sim s = null;
                try { s = PplcActor(this); if (s != null) spots = PplcPuddleChoice(s, ShortcutOn("petpuddle"), out key, out all); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcPuddle + 2]++; spots = null; }
                if (spots == null) return PoolOrig();
                return PplcGoToPuddle((InteractionInstance)(object)this, s, spots, key, all);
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

        // The game's own circle: its radius, and how many points it has.
        static float PplcRadius(GameObject.RunAroundPathLengthTuning t, out int points, out float step)
        {
            float min, max;
            t.GetValidatedSubPathLengths(out min, out max);
            step = 180f - t.fSubPathDirectionChangeConeAngleDegrees;
            points = t.fSubPathDirectionChangeConeAngleDegrees > 0f ? (int)(360f / step) : 8;
            return (min + max) / 2f * 360f / ((float)Math.PI * 2f * step);
        }

        // Of the circle that leaves start towards one of the four sides: how many of its points lie in the room the pet is in.
        static int PplcGood(Lot lot, Vector3 start, int room, int way, float radius, int points, float step)
        {
            Vector3 mid = start - PplcTo(90f * way) * radius;
            int n = 0;
            for (int i = 1; i < points; i++)
            {
                LotLocation l = default(LotLocation);
                if (World.GetLotLocation(mid + PplcTo(90f * way + step * i) * radius, ref l) == lot.LotId && l.mRoom == room && !World.HasPool(lot.LotId, l)) n++;
            }
            return n;
        }

        // -1 = fewer than 3 good points each way, otherwise the way, drawn among the best. worst: the least good of the four.
        static int PplcWay(Sim s, GameObject.RunAroundPathLengthTuning t, Vector3 start, out float radius, out int best, out int worst)
        {
            int points, way = -1, same = 0;
            float step;
            LotLocation here = default(LotLocation);
            radius = PplcRadius(t, out points, out step);
            best = -1; worst = int.MaxValue;
            if (World.GetLotLocation(start, ref here) != s.LotCurrent.LotId) return -2;
            for (int i = 0; i < 4; i++)
            {
                int n = PplcGood(s.LotCurrent, start, here.mRoom, i, radius, points, step);
                if (n < worst) worst = n;
                if (n > best) { best = n; way = i; same = 1; }
                else if (n == best && RandomUtil.GetInt(same++) == 0) way = i;
            }
            return best < Math.Min(kPplcGoodMin, points - 1) ? -1 : way;
        }

        static bool PplcRunsAbout(object o, Vector3 startDirection, int[] rooms, ulong options, ulong options2, bool smooth)
        {
            Sim s = o as Sim;
            return s != null && s.IsPet && rooms == null && options == 0 && options2 == 0 && !smooth && startDirection == Vector3.Invalid && s.LotCurrent != null && !s.LotCurrent.IsWorldLot;
        }

        static Route PplcRoam(Sim s, Vector3 start)
        {
            PatchCounters()[kPplcCircle + 1]++;
            PatchCounters()[kPplcCircle + 3]++;
            if (sPplcPet != null && s.SimDescription == sPplcPet) sPplcRoams++;   // for the check: its own pet only
            return s.CreateRoamingPath((GameObject.RunAroundPathLengthTuning)sPplcRoaming.GetValue(null), null, 0uL, 0uL, start, Vector3.Invalid, s.ForwardVector, Vector3.Invalid);
        }

        public class PplcCircleHook
        {
            public Route CircleHook(GameObject.RunAroundPathLengthTuning tuning, int[] validRooms, ulong routeOptionAddFlags, ulong routeOption2AddFlags, Vector3 startPosition, Vector3 startDirection,
                Vector3 endPosition, Vector3 endDir, int nLoops, float minDepth, bool bForceSmoothen, bool counterClockwise)
            {
                int way = -2;
                float radius = 0f;
                try
                {
                    if (PplcRunsAbout(this, startDirection, validRooms, routeOptionAddFlags, routeOption2AddFlags, bForceSmoothen))
                    {
                        int best, worst;
                        way = PplcWay((Sim)(object)this, tuning, startPosition, out radius, out best, out worst);
                        if (!ShortcutOn("petcircle")) { if (way == -1 || way >= 0 && worst < best) PatchCounters()[kPplcCircle]++; way = -2; }
                        else if (way == -1 && sPplcRoaming == null) way = -2;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPplcCircle + 2]++; way = -2; }
                if (way == -1) return PplcRoam((Sim)(object)this, startPosition);
                if (way >= 0)
                {
                    PatchCounters()[kPplcCircle + 1]++;
                    startDirection = PplcTo(90f * way);   // with a direction given the game takes the start as the middle of the circle
                    startPosition = startPosition - startDirection * radius;
                }
                return CircleOrig(tuning, validRooms, routeOptionAddFlags, routeOption2AddFlags, startPosition, startDirection, endPosition, endDir, nLoops, minDepth, bForceSmoothen, counterClockwise);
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
