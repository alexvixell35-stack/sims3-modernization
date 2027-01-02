using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // horsehomespot (ON, docs/12785). Our own petlonghome and petlongvisit (PetLongHome.cs) start the search for a landing place at Lot.EntryPoint, the slot in front
    // of the front door. On a house with steps that is the porch. The game's stair portals have no flag for horses, puppies and kittens (nor for wild
    // animals, which these two switches never place, wild horses apart; docs/987 §2). So for a horse Sim.IsPointInLotSafelyRoutable says no to every place on the porch, all fresh tries give the same place, and it
    // walks across the town. A kitten or puppy is tested with a grown animal's route, which may use stairs, so it would be set down on a porch it cannot leave. Now such an animal's search
    // starts at the mailbox, then at a lot entry point, then in the yard, and at the front door last. Every start and the place found have to be unseen. A lot where
    // all of them fail is left alone for an hour.
    // Counters: [125920] refused, switch off / [125921] places found from another start / [125922] errors / [125923] searches from another start / [125924] lots left alone.
    public static partial class Fixes
    {
        const int kHhsSpot = 125920;
        static readonly Dictionary<ulong, long> sHhsNone = new Dictionary<ulong, long>();
        static readonly string[] kHhsFrom = { "mailbox", "lot entry", "yard" };

        static bool HhsNoSteps(Sim s) { return s.IsHorse || s.IsPuppy || s.IsKitten || s.IsWildAnimal; }

        // Instead of SafeSpot in PlhBefore.
        static bool HhsSpot(Sim sim, Lot lot, Vector3 door, out Vector3 pos, out Vector3 fwd)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("horsehomespot"), noSteps = HhsNoSteps(sim);
            if (!on || !noSteps)
            {
                bool ok = SafeSpot(sim, lot, door, out pos, out fwd, "petlonghome", true);
                if (!ok && noSteps && TownieUnseen(sim, null)) c[kHhsSpot]++;
                return ok;
            }
            pos = fwd = Vector3.Invalid;
            ulong key = lot.LotId * 31uL + NoSpotKind(sim);
            if (HhsLeftAlone(key)) { c[kHhsSpot + 4]++; return false; }
            bool all = HhsTurn(sim);
            if (!TownieUnseen(sim, null) || !FarFromViewers(door)) return false;
            for (int i = 0; i < kHhsFrom.Length; i++)
            {
                Vector3 at = HhsStart(lot, i, door);
                if (at == Vector3.Invalid) continue;
                if (!FarFromViewers(at) || !UfGoalUnseen(at)) { all = false; continue; }
                c[kHhsSpot + 3]++;
                if (SafeSpot(sim, lot, at, out pos, out fwd, "petlonghome", true))
                {
                    c[kHhsSpot + 1]++;
                    PlhLog("place on " + lot.Name + " for " + sim.FullName + " found from the " + kHhsFrom[i]);
                    return true;
                }
                if (!TownieUnseen(sim, null)) return false;  // gone or seen meanwhile
                if (!HhsTurn(sim)) all = false;
                if (!TownieUnseen(sim, null) || !FarFromViewers(door)) return false;
            }
            if (SafeSpot(sim, lot, door, out pos, out fwd, "petlonghome", true)) return true;
            if (all && !HhsUsedUp() && TownieUnseen(sim, null))
            {
                if (sHhsNone.Count >= 128) sHhsNone.Clear();
                sHhsNone[key] = SimClock.CurrentTicks;
            }
            return false;
        }

        // The town checks only so many places a moment (SpotVerdict). A refusal after that says nothing about the lot.
        static bool HhsUsedUp() { return SimClock.CurrentTicks == sSpotCheckTick && sSpotChecks >= kMaxSpotChecksPerTick; }

        // Waits for the next moment when this one's checks are used up. False: it may not wait here.
        static bool HhsTurn(Sim sim)
        {
            for (int i = 0; i < 10 && HhsUsedUp(); i++)
            {
                if (!MayYield() || (Simulator.CurrentTask != sim.ObjectId && !sHhsBusy)) return false;
                Simulator.Sleep(1u);
                if (sim.HasBeenDestroyed) return false;
            }
            return !HhsUsedUp();
        }

        static bool HhsLeftAlone(ulong key)
        {
            long t;
            if (!sHhsNone.TryGetValue(key, out t)) return false;
            long gone = SimClock.CurrentTicks - t;
            if (gone >= 0 && gone < SimClock.ConvertToTicks(1f, TimeUnit.Hours)) return true;
            sHhsNone.Remove(key);
            return false;
        }

        // 0 mailbox, 1 the first lot entry point away from it, 2 the edge of the lot farthest from the door. Invalid: this lot has none.
        static Vector3 HhsStart(Lot lot, int which, Vector3 door)
        {
            try
            {
                Mailbox box = lot.FindMailbox();
                if (which == 0) return box == null ? Vector3.Invalid : HhsInside(lot, box.Position);
                if (which == 1)
                {
                    Vector3[] gates = lot.LotEntryPnts;
                    for (int i = 0; gates != null && i < gates.Length; i++)
                    {
                        Vector3 p = HhsInside(lot, gates[i]);
                        if (p != Vector3.Invalid && (box == null || HhsFlat(p, box.Position) > 4f)) return p;
                    }
                    return Vector3.Invalid;
                }
                Vector3 best = Vector3.Invalid;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = HhsEdge(lot, i);
                    if (p != Vector3.Invalid && (best == Vector3.Invalid || HhsFlat(p, door) > HhsFlat(best, door))) best = p;
                }
                return best;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHhsSpot + 2]++; return Vector3.Invalid; }
        }

        static Vector3 HhsEdge(Lot lot, int i) { return HhsInside(lot, (lot.Corners[i] + lot.Corners[(i + 1) % 4]) * 0.5f); }

        static float HhsFlat(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, 0f, a.z - b.z).Length(); }

        // Two metres towards the middle of the lot, on the ground. Invalid: not on this lot, in a building or in water.
        static Vector3 HhsInside(Lot lot, Vector3 p)
        {
            Vector3 way = (lot.Corners[0] + lot.Corners[2]) * 0.5f - p;
            way.y = 0f;
            if (way.Length() > 2f) p += way.Normalize() * 2f;
            p.y = World.GetTerrainHeight(p.x, p.z);
            if (LotManager.GetLotAtPoint(p) != lot || !World.IsPositionOutside(p) || BelowGroundOutdoors(p)) return Vector3.Invalid;
            TerrainType t = World.GetTerrainType(p);
            return t == TerrainType.WorldSea || t == TerrainType.WorldPond || t == TerrainType.LotPool || t == TerrainType.LotPond ? Vector3.Invalid : p;
        }

        // The place behind the front door, as Lot.PlanRouteIntoLot takes it.
        static Vector3 HhsBehind(Door door, out int level)
        {
            level = 0;
            foreach (Slot s in door.GetRoutingSlots())
            {
                Vector3 p = door.GetSlotPosition(s);
                LotLocation l = LotLocation.Invalid;
                World.GetLotLocation(p, ref l);
                if (!LotManager.RoomIdIsOutside(l.mRoom)) { level = l.mLevel; return p; }
            }
            return Vector3.Invalid;
        }

        // petarrivepoint: the room the game's first plan goes to, that of the noted spot, else the one behind the front door. 0: none.
        // "spot" is Invalid while the lot's note is not validated: the game then ignores an old spot and plans to the front door anew.
        static int PapRoom(Door door, Vector3 spot)
        {
            int level, room = spot == Vector3.Invalid ? 0 : World.GetRoomId(spot);
            if (!LotManager.RoomIdIsOutside(room)) return room;
            spot = HhsBehind(door, out level);
            return spot == Vector3.Invalid ? 0 : World.GetRoomId(spot);
        }

        // The door, stairs or other way by which this animal comes into that room, or null. It starts outside and goes from room to room through what the animal
        // may use, so a stable of its own or a pool is no way into the house. Steps up to a porch are not seen: the porch counts as outside.
        // "reached" gets the other rooms it may enter; "by", when given, what it enters each of them through.
        static IPortalConnectionObject PapWayInto(Lot lot, Sim actor, int target, List<int> reached, List<IPortalConnectionObject> by)
        {
            IPortalConnectionObject[] all = lot.GetObjects<IPortalConnectionObject>();
            int[][] rooms = new int[all.Length][];
            for (int n = 0; n < all.Length; n++) rooms[n] = all[n].GetRoomConnections();
            for (bool more = true; more; )  // each round adds a room or is the last one
            {
                more = false;
                for (int n = 0; n < all.Length; n++)
                    for (int i = 0; rooms[n] != null && i < rooms[n].Length; i++)
                        for (int j = 0; j < rooms[n].Length; j++)
                        {
                            int from = rooms[n][i], to = rooms[n][j];
                            if (from == kPapNoRoom || to == kPapNoRoom || LotManager.RoomIdIsOutside(to) || reached.Contains(to)) continue;
                            if (!LotManager.RoomIdIsOutside(from) && !reached.Contains(from)) continue;
                            if ((all[n].IsAllowedThrough(from, to, actor) & PortalRestriction.DoorRestriction) != 0) continue;
                            if (to == target) return all[n];
                            reached.Add(to);
                            if (by != null) by.Add(all[n]);
                            more = true;
                        }
            }
            return null;
        }

        const int kPapNoRoom = 36863;  // the game's number for "this side has no room"

        // Is there another way into the room behind the front door for this animal, such as a back door it may use? Then the game's own plan stays.
        static bool PapOtherWay(Lot lot, Sim actor, Door door, Vector3 spot)
        {
            int room = PapRoom(door, spot);
            return room == 0 || PapWayInto(lot, actor, room, new List<int>(), null) != null;
        }
    }
}
