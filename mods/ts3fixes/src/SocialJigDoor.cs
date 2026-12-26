using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // jigdoor (tuning kJigDoor, docs/2082): a big social jig is not put right behind a doorway.
    //
    // [verified, decompiled] Every managed placement of a two-Sim social jig (Sim.PillowFight.CreateAndPlaceJig, SocialJigTwoPerson.PlaceJig
    // and PlaceJigNearActorAFacingActorB) takes its spot from GlobalFunctions.FindGoodLocationNearby, and only the jig's own two Sims
    // may route through it. A pillow fight (2.1 x 2.3 m) took the first free spot near the bed, which closed the only way into the
    // room for as long as the fight went on.
    //
    // When the game has found its spot for a jig at least kJdWide wide and long, indoors: the slots in front of and behind the room's
    // doors, arches and gates, and the tiles at a gap of one or two tiles in a wall (no object there), must lie kJdMargin away from the
    // jig. If one is nearer, the game searches once more from that spot, in the same room, with a check that refuses such spots; then
    // once with half the distance, which still lets a Sim by. None = the game's spot. Smaller jigs (conversations) are never touched.
    // Called from FibNearbyHook (FglInBound.cs), the swap of FindGoodLocationNearby. Not covered: a corridor without a doorway near
    // the jig, gaps in diagonal walls, jigs placed natively by Route.PlaceSocialFootprint.
    public static partial class Fixes
    {
        static readonly int kSwJigDoor = SwSlot("jigdoor");
        const float kJdWide = 1.5f, kJdMargin = 1f, kJdTight = 0.5f;
        const int kJdHalf = 8, kJdSide = 2 * kJdHalf + 1;   // the tiles looked at for gaps, around the game's spot
        static readonly LineCapCore sJdCap = new LineCapCore(20, 60000, 300);
        static bool sJdNoSize;
        static int sJdErrorLines;

        // The jig's footprint as a box in its own axes: half sizes, and its middle seen from the object's position.
        struct JdBox { public float HalfX, HalfZ, MidX, MidZ; }

        static bool JdBig(SocialJig jig, out JdBox box)
        {
            box = new JdBox();
            Vector3 p = jig.Position, f = jig.ForwardVector;
            float c = Math.Abs(f.z), s = Math.Abs(f.x), det = c * c - s * s;
            // The game answers with a box along the world's axes. A new jig is not turned; for a used one that stands near 45 degrees
            // the sides cannot be worked out: left alone.
            if (Math.Abs(det) < 0.3f) return false;
            foreach (uint name in World.ObjectGetFootprintNameHashes(jig.ObjectId))
            {
                Vector2 lo, hi;
                sbyte level;
                if (!World.ObjectGetFootprintExtents(jig.ObjectId, name, out lo, out hi, out level)) continue;
                float w = (hi.x - lo.x) * 0.5f, d = (hi.y - lo.y) * 0.5f;
                float hx = (w * c - d * s) / det, hz = (d * c - w * s) / det;
                if (hx * hz <= box.HalfX * box.HalfZ) continue;
                float mx = (lo.x + hi.x) * 0.5f - p.x, mz = (lo.y + hi.y) * 0.5f - p.z;
                box.HalfX = hx; box.HalfZ = hz;
                box.MidX = mx * f.z - mz * f.x; box.MidZ = mx * f.x + mz * f.z;
            }
            if (box.HalfX <= 0f && !sJdNoSize) { sJdNoSize = true; DiagLine("jigdoor: the game gives no footprint size for " + jig.GetType().Name); }
            return Math.Min(box.HalfX, box.HalfZ) * 2f >= kJdWide;
        }

        // How far the nearest of the points is from the jig's footprint when it stands at p, facing f. 0 = inside.
        static float JdNear(JdBox box, Vector3 p, Vector3 f, List<Vector3> points)
        {
            float best = float.MaxValue;
            foreach (Vector3 q in points)
            {
                float x = q.x - p.x, z = q.z - p.z;
                float dx = Math.Max(Math.Abs(x * f.z - z * f.x - box.MidX) - box.HalfX, 0f);
                float dz = Math.Max(Math.Abs(x * f.x + z * f.z - box.MidZ) - box.HalfZ, 0f);
                best = Math.Min(best, (float)Math.Sqrt(dx * dx + dz * dz));
            }
            return best;
        }

        // The places of the room that must stay free: both sides of its doors, arches and gates, and of its gaps.
        static List<Vector3> JdPoints(Lot lot, LotLocation at, int room)
        {
            List<Vector3> points = new List<Vector3>();
            foreach (CommonDoor door in lot.GetObjects<CommonDoor>())
            {
                if (!door.ConnectsToRoom(room, eRoomDefinition.LightBlocking)) continue;
                foreach (Slot slot in door.GetRoutingSlotsOnSide(CommonDoor.tSide.Front)) points.Add(door.GetPositionOfSlot(slot));
                foreach (Slot slot in door.GetRoutingSlotsOnSide(CommonDoor.tSide.Back)) points.Add(door.GetPositionOfSlot(slot));
            }

            int[] rooms = new int[kJdSide * kJdSide];
            for (int i = 0; i < rooms.Length; i++)
            {
                LotLocation t = JdTile(at, i);
                rooms[i] = t.mX < 0 || t.mZ < 0 ? -1 : World.GetRoomId(lot.LotId, t, eRoomDefinition.LightBlocking);
            }
            for (int z = 1; z < kJdSide - 2; z++)
                for (int x = 1; x < kJdSide - 2; x++)
                {
                    int a = z * kJdSide + x;
                    if (rooms[a] != room) continue;
                    JdGap(lot.LotId, at, rooms, a, 1, kJdSide, points);
                    JdGap(lot.LotId, at, rooms, a, kJdSide, 1, points);
                }
            return points;
        }

        static LotLocation JdTile(LotLocation at, int i)
        {
            return new LotLocation(at.mX - kJdHalf + i % kJdSide, at.mZ - kJdHalf + i / kJdSide, at.mLevel, 0);
        }

        // Is there a wall between tile i and the tile across? The end of the lot counts as one (and the game is not asked about it).
        static bool JdWall(ulong lot, LotLocation at, int[] rooms, int i, int across)
        {
            return rooms[i] < 0 || rooms[i + across] < 0 || World.WallExistsBetween(lot, JdTile(at, i), JdTile(at, i + across));
        }

        // Tile a and the one across are open to each other, with a wall beside them on both sides: an opening of one tile, or of two.
        static void JdGap(ulong lot, LotLocation at, int[] rooms, int a, int across, int along, List<Vector3> points)
        {
            if (rooms[a + across] != rooms[a] || JdWall(lot, at, rooms, a, across) || !JdWall(lot, at, rooms, a - along, across)) return;
            int wide = JdWall(lot, at, rooms, a + along, across) ? 1 : JdWall(lot, at, rooms, a + 2 * along, across) ? 2 : 0;
            for (int k = 0; k < wide; k++)
                for (int side = 0; side <= across; side += across)
                {
                    Vector3 p = Vector3.Zero;
                    World.GetWorldPosition(lot, JdTile(at, a + k * along + side), ref p);
                    points.Add(p);
                }
        }

        static string JdName(SocialJig jig)
        {
            Sim sim = SjcField(jig, true);
            if (sim == null || sim.CurrentInteraction == null) return jig.GetType().Name;
            SocialInteractionA.Definition d = sim.CurrentInteraction.InteractionDefinition as SocialInteractionA.Definition;
            return d != null && !string.IsNullOrEmpty(d.ActionKey) ? d.ActionKey : sim.CurrentInteraction.GetType().Name;
        }

        static string JdSpot(Vector3 p) { return p.x.ToString("0.0") + "," + p.y.ToString("0.0") + "," + p.z.ToString("0.0"); }

        // position / forward: the game's spot; changed only when a better one was found.
        static void JdMove(SocialJig jig, ObjectGuid[] ids, FindGoodLocationBooleans bools, ref Vector3 position, ref Vector3 forward)
        {
            try
            {
                JdBox box;
                if (OnWorker() || !JdBig(jig, out box)) return;
                LotLocation at = LotLocation.Invalid;
                ulong lotId = World.GetLotLocation(position, ref at);
                int room = lotId != 0 ? World.GetRoomId(lotId, at, eRoomDefinition.LightBlocking) : 0;
                Lot lot = room > 0 ? LotManager.GetLot(lotId) : null;
                if (lot == null) return;
                List<Vector3> points = JdPoints(lot, at, room);
                float near = JdNear(box, position, forward, points);
                if (near >= kJdMargin) return;
                string head = null;
                if (sJdCap.Take(System.Environment.TickCount))
                    head = "jigdoor: " + JdName(jig) + " " + (box.HalfX * 2f).ToString("0.0") + " x " + (box.HalfZ * 2f).ToString("0.0") + " m, room " + room
                        + ", at " + JdSpot(position) + " only " + near.ToString("0.00") + " m from a doorway";
                for (float want = kJdMargin; want >= kJdTight && want > near; want -= kJdTight)
                {
                    float keep = want;
                    World.FindGoodLocationParams prm = new World.FindGoodLocationParams(position,
                        bools | FindGoodLocationBooleans.StayInRoom | FindGoodLocationBooleans.Routable);
                    prm.PlacementCheckFunc = delegate(float x, float y, float z, float angle)
                    {
                        // the angle as World.FindGoodLocation turns it into a direction
                        Vector3 dir = Quaternion.MakeFromEulerAngles(0f, 0f - angle, 0f).ToMatrix().TransformVector(Vector3.UnitZ);
                        return JdNear(box, new Vector3(x, y, z), dir, points) >= keep;
                    };
                    Vector3 p, f;
                    if (!World.FindGoodLocation(jig.ObjectId, prm, ids, out p, out f)) continue;
                    float now = JdNear(box, p, f, points);
                    if (now < want - 0.05f) continue;
                    if (head != null) DiagLine(head + ": moved to " + JdSpot(p) + ", " + now.ToString("0.00") + " m");
                    position = p; forward = f;
                    return;
                }
                if (head != null) DiagLine(head + ": no other spot");
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (sJdErrorLines++ < 3) DiagLine("jigdoor: error: " + e.GetType().Name + ": " + e.Message); }
        }
    }
}
