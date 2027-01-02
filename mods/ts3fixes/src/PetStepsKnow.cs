using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using IgnoreRoom = Sims3.Gameplay.Interactions.IIgnoreIsAllowedInRoomCheck;

namespace Ts3Fixes
{
    // petstepsknow (docs/12782), ON by default. [verified, decompiled] Puppies, kittens, horses, foals and wild animals may not use steps
    // (Stairs.IsAllowedThrough). The game's question "may I get into this room" (Sim.RecalculateAllowedRooms) goes by room number, and yard,
    // porch and deck are all room 0: once the porch is reached through the front door, the whole yard counts as reached, and the other way round.
    // So these animals choose things they cannot walk to, again and again.
    // Here a lot is cut into places: a room, or for room 0 one floor of the outdoors. Which places are joined for one kind of animal is worked
    // out once from the doors, steps and lifts of the lot and kept until they change. Locks are left out (every door counts as open): what the
    // game itself says about locks and rooms stays, this only adds the steps. The place of the animal and of the thing are read each time, so a
    // carried animal is right at once, and a birthday changes the kind.
    // Asked after InteractionDefinitionUtilities.CommonTests said yes, for free will only. That test runs on home lots too, where
    // Autonomy.CheckAvailabilityOnLot is not asked. Not asked on the background scorer: its picks are tested again on the Sim's own thread.
    // Where a floor outdoors runs level into the ground (a deck on a slope, a ramp of earth) the two are one place for the walk: PflMeets.
    // A walk that works to a place called out of reach joins the two until the doors, steps or lifts of the lot change.
    // A startled animal shies or flees and does not walk to what startled it: Sim.PetStartle is let through, except for the curious cat or dog.
    // Counters: would (off) / done (on) / errors / lots worked out / joined by a walk / failures at steps counted by autonomyfailcooldown [125800-125805].
    public static partial class Fixes
    {
        const int kPfl = 125800, kPflNone = int.MinValue, kPflOut = 32, kPflKeep = 60, kPflKeepBlind = 10;

        // One lot for one kind of animal: the places with the part each belongs to, and the ways (pairs of places).
        class PflLot
        {
            public int Version;
            public long At;
            public Dictionary<int, int> Part = new Dictionary<int, int>();
            public List<int> Ways = new List<int>();
            public List<int> Learned = new List<int>();  // pairs joined by a walk that worked

            public void Learn(int a, int b)
            {
                Learned.Add(a);
                Learned.Add(b);
                Join(a, b);
            }

            public void Add(int place) { if (!Part.ContainsKey(place)) Part[place] = place; }

            public void Join(int a, int b)
            {
                Add(a);
                Add(b);
                Ways.Add(a);
                Ways.Add(b);
                int keep = Part[a], gone = Part[b];
                if (keep == gone) return;
                foreach (int k in new List<int>(Part.Keys)) if (Part[k] == gone) Part[k] = keep;
            }

            public bool Apart(int a, int b)
            {
                int x, y;
                return Part.TryGetValue(a, out x) && Part.TryGetValue(b, out y) && x != y;  // a place no way ends at: no opinion
            }

            // Is there a way from one place to the other that leaves out a third?
            public bool Leads(int from, int to, int without)
            {
                if (from == without || to == without) return false;
                Dictionary<int, bool> seen = new Dictionary<int, bool>();
                seen[from] = true;
                for (bool more = true; more && !seen.ContainsKey(to);)
                {
                    more = false;
                    for (int i = 0; i + 1 < Ways.Count; i += 2)
                    {
                        int a = Ways[i], b = Ways[i + 1];
                        if (a == without || b == without || seen.ContainsKey(a) == seen.ContainsKey(b)) continue;
                        seen[a] = seen[b] = true;
                        more = true;
                    }
                }
                return seen.ContainsKey(to);
            }
        }

        // The floors outdoors of one lot that run level into the ground somewhere (the same for every kind of animal).
        class PflFlat
        {
            public int Version;
            public long At;
            public List<int> Places = new List<int>();
            public Vector3 High, Low;  // the two ends of the last such tile, for the check
        }

        const float kPflStep = 0.35f;  // less than this above the ground is the ground
        const float kPflCorner = 0.499f;
        static readonly Dictionary<ulong, PflFlat> sPflFlats = new Dictionary<ulong, PflFlat>();
        static readonly Dictionary<ulong, PflLot>[] sPflLots = { new Dictionary<ulong, PflLot>(), new Dictionary<ulong, PflLot>(), new Dictionary<ulong, PflLot>(), new Dictionary<ulong, PflLot>(), new Dictionary<ulong, PflLot>() };
        static WorldName sPflWorld;
        static uint sPflUs;      // what the last lot cost to work out, without its floor tiles
        static uint sPflTileUs;  // what the last pass over floor tiles cost
        static int sPflTiles;    // and how many tiles had a floor
        static int sPflPortals;  // and its doors, steps and lifts

        static void ApplyPetStepsKnow()
        {
            Patch(typeof(InteractionDefinitionUtilities), "CommonTests", new Type[] { typeof(InteractionDefinition), typeof(Sim), typeof(IGameObject), typeof(InteractionInstanceParameters) }, typeof(PflTestHook), "TestsHook", "TestsOrig");
            Patch(typeof(SimRoutingComponent), "OnAboutToStartFollowingRoute", new Type[] { typeof(Route) }, typeof(PflWalkHook), "FollowHook", "FollowOrig");
        }

        // 0 puppy or kitten, 1 horse or foal, 2 deer, 3 raccoon; 4 a grown cat or dog (petdoorreact only); -1 a person.
        static int PflKind(Sim s)
        {
            SimDescription d = s == null ? null : s.SimDescription;
            if (d == null || d.IsHuman) return -1;
            return d.IsPuppy || d.IsKitten ? 0 : d.IsHorse ? 1 : d.IsDeer ? 2 : d.IsWildAnimal ? 3 : 4;
        }

        static bool PflNoSteps(int kind) { return kind >= 0 && kind < 4; }

        // A room, or for the outdoors its floor. A floor that lies on the ground (no step between) is the ground.
        static int PflPlace(int room, int level, Vector3 at)
        {
            if (room > 0) return room == 36863 ? kPflNone : room * 64;
            if (level == int.MaxValue || level < -kPflOut / 2 || level > kPflOut / 2) return kPflNone;
            if (level != 0 && PflUp(at, level) < kPflStep) level = 0;
            return level + kPflOut;
        }

        // How far the floor itself (not the thing on it) is from the ground there: up for a porch, down for a sunken yard.
        static float PflUp(Vector3 at, int level)
        {
            float up = World.GetLevelHeight(at.x, at.z, level) - World.GetTerrainHeight(at.x, at.z);
            return level > 0 ? up : -up;
        }

        static bool PflFresh(int version, long at, int nowVersion, long now)
        {
            return version == nowVersion && now >= at && now - at < SimClock.ConvertToTicks(version < 0 ? kPflKeepBlind : kPflKeep, TimeUnit.Minutes);
        }

        // Where does a raised floor outdoors run level into the ground? One floor tile with one corner at the ground and another above it is enough.
        // Measured at the corners themselves, 1 mm inside the tile, so that two neighbours see the same height at their shared edge and no end is missed between them.
        static PflFlat PflMeets(Lot lot, PflLot g, int version, long now)
        {
            PflFlat f;
            if (sPflFlats.TryGetValue(lot.LotId, out f) && PflFresh(f.Version, f.At, version, now)) return f;
            f = new PflFlat();
            f.Version = version;
            f.At = now;
            uint t0 = SrcNowUs();
            int tiles = 0;
            ulong id = lot.LotId;
            Vector3 p = Vector3.Zero, ex = Vector3.Zero, ez = Vector3.Zero;
            World.GetWorldPosition(id, new LotLocation(0, 0, 0, 0), ref p);
            World.GetWorldPosition(id, new LotLocation(1, 0, 0, 0), ref ex);
            World.GetWorldPosition(id, new LotLocation(0, 1, 0, 0), ref ez);
            ex = ex - p;
            ez = ez - p;
            ex.y = ez.y = 0f;
            // p is taken as the middle of the first tile. Should it be the tile's low corner, three quarters further on is still that tile: then go to the middle.
            Vector3 far = p + (ex + ez) * 0.75f;
            far.y = World.GetTerrainHeight(far.x, far.z) + 0.3f;
            LotLocation back = LotLocation.Invalid;
            if (World.GetLotLocation(far, ref back) == id && back.mX == 0 && back.mZ == 0) p += (ex + ez) * 0.5f;
            LotCorners c = World.LotGetCorners(id);
            Vector3[] corner = { c.mCorner0 - p, c.mCorner1 - p, c.mCorner2 - p, c.mCorner3 - p };
            float w = 0f, d = 0f;
            for (int i = 0; i < 4; i++)
            {
                w = Math.Max(w, corner[i].x * ex.x + corner[i].z * ex.z);
                d = Math.Max(d, corner[i].x * ez.x + corner[i].z * ez.z);
            }
            int wide = Math.Min(64, (int)(w + 1f)), deep = Math.Min(64, (int)(d + 1f));  // from the middle of the first tile to the edge: half a tile less than the lot
            foreach (int place in g.Part.Keys)
            {
                if (place >= 64 || place == kPflOut) continue;
                int level = place - kPflOut;
                bool met = false;
                for (int x = 0; x < wide && !met; x++)
                    for (int z = 0; z < deep && !met; z++)
                    {
                        if (!World.HasSolidFloor(id, new LotLocation(x, z, (sbyte)level, 0))) continue;
                        tiles++;
                        Vector3 mid = p + ex * x + ez * z, high = mid, low = mid;
                        float top = float.MinValue, bottom = float.MaxValue;
                        for (int n = 0; n < 4; n++)
                        {
                            Vector3 at = mid + ex * ((n & 1) == 0 ? -kPflCorner : kPflCorner) + ez * ((n & 2) == 0 ? -kPflCorner : kPflCorner);
                            float up = PflUp(at, level);
                            if (up > top) { top = up; high = at; }
                            if (up < bottom) { bottom = up; low = at; }
                        }
                        if (top < kPflStep || bottom >= kPflStep + 0.01f) continue;  // the centimetre: a corner right at the limit belongs to both
                        high = mid + (high - mid) * 0.9f;  // a little off the edge, to stand there
                        low = mid + (low - mid) * 0.9f;
                        if (!PflOutdoors(id, mid, level) && !PflOutdoors(id, low, level)) continue;  // a slanting wall may cut the tile in two
                        met = true;
                        high.y = World.GetLevelHeight(high.x, high.z, level);
                        low.y = World.GetLevelHeight(low.x, low.z, level);
                        f.High = high;
                        f.Low = low;
                        f.Places.Add(place);
                    }
            }
            sPflFlats[id] = f;
            sPflTileUs = unchecked(SrcNowUs() - t0);
            sPflTiles = tiles;
            return f;
        }

        static bool PflOutdoors(ulong lot, Vector3 at, int level)
        {
            LotLocation l = LotLocation.Invalid;
            at.y = World.GetLevelHeight(at.x, at.z, level) + 0.3f;
            return World.GetLotLocation(at, ref l) == lot && l.mRoom <= 0;
        }

        static int PflPlace(IGameObject o) { return PflPlace(o.RoomId, o.Level, o.Position); }

        // The places a door, steps or a lift joins. The rooms are the game's; the floor of an outdoor end is read at the end itself.
        static int[] PflEnds(IPortalConnectionObject p)
        {
            int[] rooms = p.GetRoomConnections();
            Vector3[] at = p.GetPortalOpenings();
            int[] ends = new int[rooms.Length];
            for (int i = 0; i < rooms.Length; i++)
            {
                if (rooms[i] > 0) { ends[i] = PflPlace(rooms[i], 0, Vector3.Zero); continue; }
                ends[i] = PflPlace(0, p.Level, p.Position);
                if (at == null || at.Length == 0) continue;
                int first = i == 0 ? 0 : at.Length == 3 ? 2 : Math.Min(i, at.Length - 1);  // a ladder names three points, the last is the other end
                for (int n = 0; n < at.Length; n++)
                {
                    Vector3 pt = at[(first + n) % at.Length];
                    LotLocation l = LotLocation.Invalid;
                    World.GetLotLocation(new Vector3(pt.x, pt.y + 0.3f, pt.z), ref l);
                    if (l.mRoom > 0) continue;
                    int place = PflPlace(0, l.mLevel, pt);
                    if (place != kPflNone) { ends[i] = place; break; }
                }
            }
            return ends;
        }

        // May this kind of animal ever go through? Locks do not count, and a door no horse fits through is shut for horses.
        static bool PflOpen(IPortalConnectionObject p, int a, int b, Sim s, int kind)
        {
            CommonDoor door = p as CommonDoor;
            if (door != null) return kind != 1 || door is IBarnDoor || (door is GateDouble || door is IElectronicGate) && door.CanLargeAnimalUse;
            if (p is ISlidingBookcase) return true;
            return p.IsAllowedThrough(a, b, s) == PortalRestriction.None || p.IsAllowedThrough(b, a, s) == PortalRestriction.None;
        }

        static PflLot PflOf(Lot lot, int kind, Sim s)
        {
            WorldName world = GameUtils.GetCurrentWorld();
            if (world != sPflWorld)
            {
                for (int i = 0; i < sPflLots.Length; i++) sPflLots[i].Clear();
                sPflFlats.Clear();
                sPflWorld = world;
            }
            Dictionary<ulong, PflLot> all = sPflLots[kind];
            PflLot g;
            long now = SimClock.CurrentTicks;
            int version = lot.GetObjectCacheVersion<IPortalConnectionObject>();  // the number the game's own room list is kept by
            if (all.TryGetValue(lot.LotId, out g) && PflFresh(g.Version, g.At, version, now)) return g;
            uint t0 = SrcNowUs();
            PflLot old = g;
            g = new PflLot();
            g.Version = version;
            g.At = now;
            IPortalConnectionObject[] portals = lot.GetObjects<IPortalConnectionObject>();
            for (int i = 0; i < portals.Length; i++)
            {
                int[] rooms = portals[i].GetRoomConnections(), ends = PflEnds(portals[i]);
                for (int n = 0; n < ends.Length; n++) if (ends[n] != kPflNone) g.Add(ends[n]);
                for (int n = 1; n < ends.Length; n++) if (ends[0] != kPflNone && ends[n] != kPflNone && PflOpen(portals[i], rooms[0], rooms[n], s, kind)) g.Join(ends[0], ends[n]);
            }
            if (old != null && old.Version == version)
                for (int i = 0; i + 1 < old.Learned.Count; i += 2) g.Learn(old.Learned[i], old.Learned[i + 1]);
            bool raised = PflRaised(g);
            sPflUs = unchecked(SrcNowUs() - t0);
            if (raised)
            {
                List<int> flat = PflMeets(lot, g, version, now).Places;
                for (int i = 0; i < flat.Count; i++) g.Join(kPflOut, flat[i]);
            }
            all[lot.LotId] = g;
            sPflPortals = portals.Length;
            PatchCounters()[kPfl + 3]++;
            return g;
        }

        // Is there a floor outdoors that no way joins to the ground?
        static bool PflRaised(PflLot g)
        {
            foreach (int place in g.Part.Keys) if (place < 64 && g.Apart(place, kPflOut)) return true;
            return false;
        }

        // Shying and fleeing need no way to the target. Of the startled ones only the curious cat or dog goes there (Sim.PetStartle.Run).
        static bool PflStays(InteractionDefinition def)
        {
            Sim.PetStartle.Definition d = def as Sim.PetStartle.Definition;
            return d != null && d.StartleReactionType != PetStartleReactionType.CatDogCurious;
        }

        // Do steps shut the way from the animal to the thing for good? Over two lots: out to the ground of the one, in from the ground of the other.
        static bool PflShut(Sim s, IGameObject to)
        {
            int kind = PflKind(s);
            if (!PflNoSteps(kind) || to == null || to == s || to is Lot || to is Terrain || to.InInventory) return false;
            Lot a = s.LotCurrent, b = to.LotCurrent;
            if (a == null || b == null) return false;
            return PflApart(a, b, kind, s, PflPlace(s), PflPlace(to));
        }

        static bool PflApart(Lot a, Lot b, int kind, Sim s, int from, int to)
        {
            if (from == kPflNone || to == kPflNone || a == b && from == to) return false;
            if (a == b) return !a.IsWorldLot && PflOf(a, kind, s).Apart(from, to);
            return !a.IsWorldLot && from != kPflOut && PflOf(a, kind, s).Apart(from, kPflOut) || !b.IsWorldLot && to != kPflOut && PflOf(b, kind, s).Apart(kPflOut, to);
        }

        // The game has said yes to a free choice. Who walks: the one who chooses, or for a few orders the one he asks.
        static bool PflRefuse(InteractionDefinition def, Sim actor, IGameObject target)
        {
            try
            {
                Sim other = def is IUseTargetForAutonomousIsAllowedInRoomCheck ? target as Sim : null;
                Sim walker = other ?? actor;
                if (!PflNoSteps(PflKind(walker)) || def is IgnoreRoom || PflStays(def) || OnWorker()) return false;
                if (!PflShut(walker, other != null ? actor : target)) return false;
                bool on = ShortcutOn("petstepsknow");
                PatchCounters()[on ? kPfl + 1 : kPfl]++;
                return on;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPfl + 2]++; return false; }
        }

        // A walk begins. When it leads to a place that was called out of reach, the two are joined.
        static void PflWalks(Sim s, Route r)
        {
            try
            {
                int kind = PflKind(s);
                if (!PflNoSteps(kind) || r == null || !r.PlanResult.Succeeded() || s.LotCurrent == null || s.LotCurrent.IsWorldLot) return;
                PflLot g;
                Vector3 pt;
                if (!sPflLots[kind].TryGetValue(s.LotCurrent.LotId, out g) || !r.GetDestPoint(out pt)) return;  // nothing was ever refused here
                LotLocation l = LotLocation.Invalid;
                if (World.GetLotLocation(new Vector3(pt.x, pt.y + 0.3f, pt.z), ref l) != s.LotCurrent.LotId) return;
                int from = PflPlace(s), to = PflPlace(l.mRoom, l.mLevel, pt);
                if (!g.Apart(from, to)) return;
                g.Learn(from, to);
                PatchCounters()[kPfl + 4]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPfl + 2]++; }
        }

        // AutonomyFailCooldown.cs: a walk failed at a way that is shut. Steps an animal may not use stay shut, unlike a lock for privacy.
        static bool PflForGood(Sim s)
        {
            try
            {
                if (!PflNoSteps(PflKind(s)) || !ShortcutOn("petstepsknow")) return false;
                InteractionInstance head = s.InteractionQueue != null ? s.InteractionQueue.GetHeadInteraction() : null;
                if (head == null || PflStays(head.InteractionDefinition) || !PflShut(s, head.Target)) return false;
                PatchCounters()[kPfl + 5]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPfl + 2]++; return false; }
        }

        public class PflTestHook
        {
            public static InteractionTestResult TestsHook(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters)
            {
                InteractionTestResult said = TestsOrig(interactionDefinition, actor, target, parameters);
                if (said != InteractionTestResult.Pass || !parameters.Autonomous || !PflRefuse(interactionDefinition, actor, target)) return said;
                return InteractionTestResult.Common_DisallowedInRoom;
            }
            public static InteractionTestResult TestsOrig(InteractionDefinition interactionDefinition, Sim actor, IGameObject target, InteractionInstanceParameters parameters) { return InteractionTestResult.Pass; } // receives InteractionDefinitionUtilities.CommonTests's body
        }

        public class PflWalkHook : SimRoutingComponent
        {
            public void FollowHook(Route r)
            {
                PflWalks(OwnerSim, r);
                FollowOrig(r);
            }
            public void FollowOrig(Route r) { } // receives SimRoutingComponent.OnAboutToStartFollowingRoute's body
        }
    }
}
