using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // quietspot (tuning kQuietSpot, docs/2082): playing an instrument, sketching, using a laptop on the spot and performing do not start in a
    // bathroom or in a doorway.
    //
    // [verified, decompiled] All four ask the game for the first free spot around the Sim (BandInstrument.MoveJigToGoodSpot,
    // Sim.UseLaptopHere.Run, PerformanceCareer.CareerRouteToPerformanceJig: GlobalFunctions.FindGoodLocationNearby;
    // SketchBook.PracticeSketching.RunCommon: World.FindGoodLocation, same room first), so a Sim who picks one of them up in the
    // bathroom stays there for hours, and one who stands in a doorway closes it.
    //
    // When the game has its spot: a Sim who chose the action alone and is in a bathroom gets the nearest spot in another room of the lot
    // (else outdoors); in every case the spot keeps kJdMargin (else kJdTight) from doors, arches, gates and gaps, as jigdoor measures it
    // (SocialJigDoor.cs). No better spot = the game's spot. An action the player ordered stays in its room. A bathroom = a room with a
    // toilet, shower or tub and no bed, fridge or stove. Instruments that are played where they stand are not asked for.
    //
    // PracticeSketching hands PlaceJig a direction where it wants a point to face; the hook gives the point.
    // Counters: 2100 spots looked at, 2101 moved out of a bathroom, 2119 moved off a doorway, 2174 no better spot.
    public static partial class Fixes
    {
        static readonly int kSwQuietSpot = SwSlot("quietspot");
        const int kQsSeen = 2100, kQsBath = 2101, kQsDoor = 2119, kQsNone = 2174;
        const float kQsRadius = 15f;
        static readonly LineCapCore sQsCap = new LineCapCore(20, 60000, 300);
        static int sQsErrorLines;

        static void ApplyQuietSpot()
        {
            Patch(typeof(SocialJigOnePerson), "PlaceJig", new Type[] { typeof(Vector3), typeof(Vector3) }, typeof(QsPlaceHook), "PlaceHook", "PlaceOrig");
        }

        public abstract class QsPlaceHook : SocialJigOnePerson
        {
            public bool PlaceHook(Vector3 placePos, Vector3 facePos)
            {
                Sim s = SwOn(kSwQuietSpot) ? FibTaskSim() : null;
                if (s != null && s.CurrentInteraction is SketchBook.PracticeSketching)
                {
                    QsMove(this, null, FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable, ref placePos, ref facePos);
                    facePos = placePos + facePos;
                }
                return PlaceOrig(placePos, facePos);
            }
            public bool PlaceOrig(Vector3 placePos, Vector3 facePos) { return false; } // receives SocialJigOnePerson.PlaceJig
        }

        static bool QsAction(SocialJigOnePerson jig, InteractionInstance ia)
        {
            if (jig is BandInstrument.Jig || ia is SketchBook.PracticeSketching) return true;
            Type t = ia.GetType(), outer = t.DeclaringType;
            if (t.Name.StartsWith("UseLaptopHere", StringComparison.Ordinal)) return true;   // by name: Sim.UseLaptopHere is sealed, mods put their own class in its place
            return outer != null && typeof(PerformanceCareer).IsAssignableFrom(outer);
        }

        // Not ia.Autonomous alone: Sim.UseLaptopHereSolo queues a Sim's own pick with autonomous priority but the flag off.
        static bool QsOrdered(InteractionInstance ia) { return !ia.Autonomous && ia.GetPriority().Level == InteractionPriorityLevel.UserDirected; }

        // room: the number objects are listed under (GameObject.RoomId). The rooms doors connect (eRoomDefinition.LightBlocking) are counted
        // apart: the same number is another room there.
        static bool QsBathroom(Lot lot, int room)
        {
            return room > 0 && (lot.GetObjectsInRoom<IToiletOrUrinal>(room).Count > 0 || lot.GetObjectsInRoom<IShowerable>(room).Count > 0 || lot.GetObjectsInRoom<Bathtub>(room).Count > 0
                    || lot.GetObjectsInRoom<AllInOneBathroom>(room).Count > 0 || lot.GetObjectsInRoom<SonicShower>(room).Count > 0)
                && lot.GetObjectsInRoom<Bed>(room).Count == 0 && lot.GetObjectsInRoom<Fridge>(room).Count == 0 && lot.GetObjectsInRoom<Stove>(room).Count == 0;
        }

        // Where the Sim is when the jig stands at p, facing f; off: seen from the jig. The laptop jig's own position is the laptop, 0.85 m in
        // front of the Sim, and can lie on the other side of a doorway.
        static Vector3 QsStand(Vector3 off, Vector3 p, Vector3 f)
        {
            return new Vector3(p.x + off.x * f.z + off.z * f.x, p.y, p.z - off.x * f.x + off.z * f.z);
        }
        static Vector3 QsOffset(SocialJigOnePerson jig)
        {
            Vector3 d = jig.GetPositionOfSlot(SocialJigOnePerson.RoutingSlots.SimA) - jig.Position, f = jig.ForwardVector;
            Vector3 off = new Vector3(d.x * f.z - d.z * f.x, 0f, d.x * f.x + d.z * f.z);
            return off.x * off.x + off.z * off.z < 9f ? off : Vector3.Zero;   // (a jig without that slot)
        }

        delegate bool QsGood(Vector3 position, Vector3 forward);

        // The nearest spot from the given one that keeps the wanted distance from doorways: in the same room, or (leave) in a room that is no
        // bathroom, indoors first.
        static bool QsFind(SocialJig jig, ObjectGuid[] ids, FindGoodLocationBooleans bools, JdBox box, Vector3 off, Lot lot, int room, List<Vector3> here, bool leave, float near, Vector3 from,
            out Vector3 position, out Vector3 forward)
        {
            position = forward = Vector3.Invalid;
            Dictionary<int, List<Vector3>> rooms = new Dictionary<int, List<Vector3>>();
            Dictionary<int, bool> baths = new Dictionary<int, bool>();
            rooms[room] = here;
            for (int stage = 0; stage < (leave ? 3 : 2); stage++)
            {
                float want = stage == 1 ? kJdTight : kJdMargin;
                bool outdoors = stage == 2;
                if (!leave && want < near + 0.2f) break;
                World.FindGoodLocationParams prm = new World.FindGoodLocationParams(from, bools | FindGoodLocationBooleans.Routable);
                if (leave) prm.BooleanConstraints &= ~FindGoodLocationBooleans.StayInRoom; else prm.BooleanConstraints |= FindGoodLocationBooleans.StayInRoom;
                prm.MaximumSearchRadius = kQsRadius;
                QsGood good = delegate(Vector3 p, Vector3 f)
                {
                    LotLocation at = LotLocation.Invalid;
                    if (World.GetLotLocation(QsStand(off, p, f), ref at) != lot.LotId) return false;
                    int r = World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
                    if (leave ? (r <= 0) != outdoors : r != room) return false;
                    if (leave && r > 0)
                    {
                        int own = World.GetRoomId(lot.LotId, at);
                        bool bath;
                        if (!baths.TryGetValue(own, out bath)) baths[own] = bath = QsBathroom(lot, own);
                        if (bath) return false;
                    }
                    List<Vector3> points;
                    if (!rooms.TryGetValue(r, out points)) rooms[r] = points = JdPoints(lot, at, r);
                    return JdNear(box, p, f, points) >= want;
                };
                prm.PlacementCheckFunc = delegate(float x, float y, float z, float angle)
                {
                    // the angle as World.FindGoodLocation turns it into a direction
                    return good(new Vector3(x, y, z), Quaternion.MakeFromEulerAngles(0f, 0f - angle, 0f).ToMatrix().TransformVector(Vector3.UnitZ));
                };
                // (asked again: 4 answers of 130 were not one of the spots the check had let through)
                if (World.FindGoodLocation(jig.ObjectId, prm, ids, out position, out forward) && good(position, forward)) return true;
            }
            return false;
        }

        // position / forward: the game's spot; changed only when a better one was found. False = not one of the actions.
        static bool QsMove(SocialJigOnePerson jig, ObjectGuid[] ids, FindGoodLocationBooleans bools, ref Vector3 position, ref Vector3 forward)
        {
            try
            {
                Sim s = OnWorker() ? null : FibTaskSim();
                InteractionInstance ia = s != null ? s.CurrentInteraction : null;
                if (ia == null || !QsAction(jig, ia)) return false;
                int[] c = PatchCounters();
                c[kQsSeen]++;
                LotLocation at = LotLocation.Invalid;
                JdBox box;
                JdBig(jig, out box);
                if (box.HalfX <= 0f) box.HalfX = box.HalfZ = 0.35f;
                Vector3 off = QsOffset(jig);
                Lot lot = LotManager.GetLot(World.GetLotLocation(QsStand(off, position, forward), ref at));
                if (lot == null || lot.IsWorldLot) return true;
                int room = World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
                if (room < 0) return true;
                bool leave = !QsOrdered(ia) && QsBathroom(lot, World.GetRoomId(lot.LotId, at));
                List<Vector3> here = JdPoints(lot, at, room);
                float near = JdNear(box, position, forward, here);
                if (!leave && near >= kJdMargin) return true;
                Vector3 p, f;
                bool found = QsFind(jig, ids, bools, box, off, lot, room, here, leave, near, position, out p, out f);
                c[!found ? kQsNone : leave ? kQsBath : kQsDoor]++;
                if (sQsCap.Take(System.Environment.TickCount))
                    DiagLine("quietspot: " + s.FullName + ", " + ia.GetType().Name + (QsOrdered(ia) ? " (ordered)" : "") + " at " + JdSpot(position) + ", room " + room + (leave ? " in a bathroom" : "")
                        + (near < kJdMargin ? " " + near.ToString("0.00") + " m from a doorway" : "") + ": " + (found ? "moved to " + JdSpot(p) : "no other spot"));
                if (found) { position = p; forward = f; }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { if (sQsErrorLines++ < 3) DiagLine("quietspot: error: " + e.GetType().Name + ": " + e.Message); return true; }
        }
    }
}
