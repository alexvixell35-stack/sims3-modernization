using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // readlane-force aids (TEST-ONLY setup of the readlane fix's forced repro): a Read to Sleep whose parent idles on the bedroom door's lane end.
    // [verified, decompiled Sim.Sim_ReadToSleep_GetBook.Run / Sim_ReadToSleep_PickBook.FindBooks / Bed.Bed_ReadToSleep.Run]
    // The story's bed is the first IReadToSleepObject of the child's lot that passes TestReadToSleep(parent, child). The book
    // pick takes the parent's own inventory books first; a book the parent carries means no walk to a shelf. While the child
    // walks to the bed the parent idles where it stands, unless it is farther than 5 m from the bed or on the bed's routing
    // slot footprints (then RouteToObjectRadialRange 3-5 m).
    public static partial class Handlers
    {
        static void RegisterReadLane()
        {
            Dispatcher.Register("give_books", GiveBooks);
            Dispatcher.Register("lane_end_stage", LaneEndStage);
        }

        // give_books {sim}: every book of the Sim's lot (bookshelf inventories, loose books, other inventories) moved into the
        // Sim's inventory (Inventory.TryToMove), so the book pick finds only books it carries. Error when it carries none after.
        static object GiveBooks(Args a)
        {
            RequireLive();
            Sim s = Util.FindSim(a, "sim");
            Lot lot = s.LotCurrent;
            if (lot == null || lot.IsWorldLot) throw new McpException("give_books: " + s.FullName + " is not on a home lot");
            int moved = 0, refused = 0, shelves = 0;
            foreach (Bookshelf b in lot.GetObjects<Bookshelf>())
            {
                if (b == null || b.Inventory == null) continue;
                shelves++;
                foreach (Book k in b.Inventory.FindAll<Book>(false))
                    if (s.Inventory.TryToMove(k)) moved++; else refused++;
            }
            foreach (Book k in lot.GetObjects<Book>())
            {
                if (k == null || k.HasBeenDestroyed || s.Inventory.Contains(k)) continue;
                if (s.Inventory.TryToMove(k)) moved++; else refused++;
            }
            // the books FindBooks' TestBook accepts for a story: no recipe, sheet music or one-shot book (rlf1211b: the one book
            // the parent carried was none of the lot's shelves', and the story never started)
            int carried = 0, valid = 0;
            foreach (Book k in s.Inventory.FindAll<Book>(false))
            {
                carried++;
                if (!k.IsOneShotDelete && !(k is BookRecipe) && !(k is SheetMusic)) valid++;
            }
            if (valid == 0) throw new McpException("give_books: " + s.FullName + " carries no story book (" + carried + " books, " + shelves + " shelves, " + refused + " refused)");
            Dictionary<string, object> r = Util.Obj();
            r["sim"] = s.FullName; r["valid"] = valid; r["moved"] = moved; r["refused"] = refused; r["shelves"] = shelves; r["carried"] = carried;
            return r;
        }

        static readonly Dictionary<ulong, Vector3> sLaneEndSpot = new Dictionary<ulong, Vector3>();

        // lane_end_stage {parent, child, back?: 1.5, maxBed?: 4.8}: the story's bed (EA's pick, above); of the doors on the bed's
        // level, the lane end in the bed's room nearest the bed whose other end lies in another room, within maxBed of the bed
        // and off its routing slot footprints. The parent stands on that lane end, the child `back` m beyond the other end
        // (shorter if that is not routable), both standing with empty queues. staged true or an error.
        // {parent, check: true}: on_end (the parent within 0.5 m of its staged lane end, readlane's kLaneEnd) and the distance.
        static object LaneEndStage(Args a)
        {
            RequireLive();
            Sim parent = Util.FindSim(a, "parent");
            ulong pid = parent.SimDescription.SimDescriptionId;
            Dictionary<string, object> r = Util.Obj();
            if (a.Bool("check", false))
            {
                Vector3 spot;
                if (!sLaneEndSpot.TryGetValue(pid, out spot)) throw new McpException("lane_end_stage check: " + parent.FullName + " was not staged");
                float d = (parent.Position - spot).Length();
                r["sim"] = parent.FullName; r["dist"] = Math.Round(d, 2); r["on_end"] = d <= 0.5f;
                r["routing"] = parent.RoutingComponent != null && parent.RoutingComponent.IsRouting;
                return r;
            }
            Sim child = Util.FindSim(a, "child");
            // a Child only (rlf1211c: Martina Collins read as a toddler, EA's pick was CribCheap and the toddler story needs a
            // BookToddler, so the story never started)
            if (!child.SimDescription.Child) throw new McpException("lane_end_stage: " + child.FullName + " is " + child.SimDescription.Age + ", not a Child");
            Lot lot = child.LotCurrent;
            if (lot == null || lot.IsWorldLot) throw new McpException("lane_end_stage: " + child.FullName + " is not on a home lot");
            GameObject bed = null;
            foreach (IReadToSleepObject o in lot.GetObjects<IReadToSleepObject>())
                if (o != null && o.TestReadToSleep(parent, child)) { bed = o as GameObject; break; }
            if (bed == null) throw new McpException("lane_end_stage: no bed on " + lot.Name + " passes TestReadToSleep(" + parent.FullName + ", " + child.FullName + ")");
            float back = (float)a.Double("back", 1.5), maxBed = (float)a.Double("maxBed", 4.8);
            Vector3 bp = bed.Position;
            int bedRoom = bed.RoomId;
            Slot[] bedSlots = bed.GetRoutingSlots();
            CommonDoor door = null;
            Vector3 end = Vector3.Invalid, other = Vector3.Invalid;
            float best = float.MaxValue;
            int doors = 0, lanes = 0;
            foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
            {
                if (d == null || d.Level != bed.Level || d.PortalComponent == null) continue;
                doors++;
                uint n = Math.Min(d.PortalComponent.GetNumLanes(), 8u);
                for (uint i = 0; i < n; i++)
                {
                    Slot[] sl = d.PortalComponent.GetSlotsForLaneIndex(i);
                    if (sl == null || sl.Length < 2) continue;
                    lanes++;
                    Vector3 e0 = d.GetPositionOfSlot(sl[0]), e1 = d.GetPositionOfSlot(sl[1]);
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 e = k == 0 ? e0 : e1, o = k == 0 ? e1 : e0;
                        if (World.GetRoomId(e) != bedRoom || World.GetRoomId(o) == bedRoom) continue;
                        float dist = (e - bp).Length();
                        if (dist > maxBed || dist >= best || LaneOnSlot(bed, bedSlots, e)) continue;
                        best = dist; door = d; end = e; other = o;
                    }
                }
            }
            if (door == null) throw new McpException("lane_end_stage: no door lane end in " + bed.GetType().Name + "'s room " + bedRoom + " within " + maxBed + " m of it and off its slots (" + doors + " doors, " + lanes + " lanes on level " + bed.Level + ")");
            Vector3 dir = other - end;
            dir.y = 0f;
            dir.Normalize();
            Vector3 cs = other;
            Route probe = child.CreateRoute();
            for (float b = back; b >= 0f; b -= 0.5f)
            {
                Vector3 c = new Vector3(other.x + dir.x * b, other.y, other.z + dir.z * b);
                if (probe.IsPointRoutable(c) && World.GetRoomId(c) != bedRoom) { cs = c; break; }
            }
            LaneStand(parent, end);
            LaneStand(child, cs);
            sLaneEndSpot[pid] = end;
            r["staged"] = true;  // first: until lines print only the first characters
            r["bed"] = bed.GetType().Name; r["bed_room"] = bedRoom; r["bed_dist"] = Math.Round(best, 2);
            r["door"] = door.GetType().Name; r["door_pos"] = Pos(door.Position);
            r["parent"] = parent.FullName; r["lane_end"] = Pos(end);
            r["child"] = child.FullName; r["child_at"] = Pos(cs); r["child_room"] = World.GetRoomId(cs); r["other_end"] = Pos(other);
            r["doors"] = doors; r["lanes"] = lanes;
            return r;
        }

        static void LaneStand(Sim s, Vector3 p)
        {
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(p);
            if (s.Posture != s.Standing) s.Posture = s.Standing;
        }

        static bool LaneOnSlot(GameObject bed, Slot[] slots, Vector3 at)
        {
            for (int i = 0; slots != null && i < slots.Length; i++)
                if (World.ObjectFootprintContainsPoint(bed.ObjectId, (uint)slots[i], at)) return true;
            return false;
        }
    }
}
