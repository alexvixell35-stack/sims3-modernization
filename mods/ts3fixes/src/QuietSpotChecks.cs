using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    public static partial class Fixes
    {
        // Harness (reflect_call): the game's spot and quietspot's for a guitar player, started at every toilet and at every door of the lots
        // with a house. Nothing is placed. "OK" = no spot of ours is in a bathroom or nearer to a doorway than the game's.
        public static string QuietSpotCheck(int maxLots)
        {
            BandInstrument.Jig jig = GlobalFunctions.CreateObjectOutOfWorld("GuitarJig") as BandInstrument.Jig;
            if (jig == null) return "ran: no GuitarJig";
            int lots = 0, baths = 0, left = 0, stayed = 0, bad = 0, doors = 0, eaNear = 0, moved = 0, kept = 0, worst = 0;
            string first = "";
            try
            {
                JdBox box;
                JdBig(jig, out box);
                if (box.HalfX <= 0f) box.HalfX = box.HalfZ = 0.35f;
                Vector3 off = QsOffset(jig);
                foreach (Lot lot in LotManager.AllLots)
                {
                    if (lot == null || lot.IsWorldLot || lots >= maxLots) continue;
                    IToiletOrUrinal[] toilets = lot.GetObjects<IToiletOrUrinal>();
                    if (toilets.Length == 0) continue;
                    lots++;
                    foreach (IToiletOrUrinal t in toilets)
                    {
                        if (t.RoomId <= 0 || !QsBathroom(lot, t.RoomId)) continue;
                        baths++;
                        Vector3 p, f;
                        int ms = System.Environment.TickCount;
                        LotLocation at = LotLocation.Invalid;
                        World.GetLotLocation(t.Position, ref at);
                        int from = World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
                        bool ok = QsFind(jig, null, FindGoodLocationBooleans.PreferEmptyTiles, box, off, lot, from, JdPoints(lot, at, from), true, 0f, t.Position, out p, out f);
                        worst = Math.Max(worst, System.Environment.TickCount - ms);
                        if (!ok) { stayed++; continue; }
                        int room = World.GetRoomId(QsStand(off, p, f));
                        if (room == t.RoomId || room < 0 || (room > 0 && QsBathroom(lot, room))) { bad++; if (first.Length == 0) first = ", first bad: " + JdSpot(p) + " room " + room; } else left++;
                    }
                    foreach (CommonDoor d in lot.GetObjects<CommonDoor>())
                        foreach (Slot slot in d.GetRoutingSlotsOnSide(CommonDoor.tSide.Front))
                        {
                            Vector3 ep = d.GetPositionOfSlot(slot), ef = d.ForwardVector, p, f;
                            if (!FibNearbyHook.NearbyChain(jig, null, ref ep, ref ef, 0f, GlobalFunctions.FindGoodLocationStrategies.All, FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.Routable)) continue;
                            LotLocation at = LotLocation.Invalid;
                            if (World.GetLotLocation(QsStand(off, ep, ef), ref at) != lot.LotId) continue;
                            int room = World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
                            if (room < 0) continue;
                            doors++;
                            List<Vector3> here = JdPoints(lot, at, room);
                            float ea = JdNear(box, ep, ef, here);
                            if (ea >= kJdMargin) continue;
                            eaNear++;
                            int ms = System.Environment.TickCount;
                            bool ok = QsFind(jig, null, FindGoodLocationBooleans.PreferEmptyTiles, box, off, lot, room, here, false, ea, ep, out p, out f);
                            worst = Math.Max(worst, System.Environment.TickCount - ms);
                            if (!ok) { kept++; continue; }
                            float us = JdNear(box, p, f, here);
                            if (us <= ea || QsRoom(lot, QsStand(off, p, f)) != room) { bad++; if (first.Length == 0) first = ", first bad: " + JdSpot(p) + " " + us + " m, the game " + ea + " m"; } else moved++;
                        }
                    if (MayYield()) Simulator.Sleep(0u);
                }
            }
            finally { jig.Destroy(); }
            return (bad == 0 && left > 0 && moved > 0 ? "OK" : "ran") + ": " + lots + " lots; " + baths + " toilets in bathrooms: " + left + " spots in another room, " + stayed + " none; "
                + doors + " doors: the game's spot in the doorway " + eaNear + ", moved " + moved + ", no other " + kept + "; bad " + bad + first + "; slowest search " + worst + " ms";
        }

        // Harness (reflect_call): the selected Sim, put beside a toilet of its lot, sketches (0), plays the guitar (1) or uses a laptop (2) as its
        // own pick, or on the player's order. QuietSpotWhere tells the room it is in afterwards.
        public static string QuietSpotPush(int kind, bool ordered)
        {
            Sim s = PlumbBob.SelectedActor;
            Lot lot = s != null ? s.LotCurrent : null;
            if (lot == null || lot.IsWorldLot) return "ran: the selected Sim is on no lot";
            IToiletOrUrinal toilet = null;
            foreach (IToiletOrUrinal t in lot.GetObjects<IToiletOrUrinal>()) if (t.RoomId > 0 && QsBathroom(lot, t.RoomId)) { toilet = t; break; }
            if (toilet == null) return "ran: no bathroom on " + lot.Name;
            GameObject o = kind == 0 ? (GameObject)s.Inventory.Find<SketchBook>() : kind == 1 ? (GameObject)s.Inventory.Find<Guitar>() : s.Inventory.Find<ComputerLaptop>();
            if (o == null)
            {
                o = GlobalFunctions.CreateObjectOutOfWorld(kind == 0 ? "sketchBook" : kind == 1 ? "musicalInstrumentGuitar" : "ComputerLaptop",
                    kind == 0 ? ProductVersion.EP9 : ProductVersion.BaseGame) as GameObject;
                if (o == null || !s.Inventory.TryToAdd(o)) return "ran: no object of kind " + kind;
            }
            InteractionDefinition def = kind == 0 ? SketchBook.PracticeSketching.Singleton : kind == 2 ? Sim.UseLaptopHere.Singleton
                : (InteractionDefinition)typeof(Guitar).GetNestedType("Play", System.Reflection.BindingFlags.NonPublic).GetField("Singleton").GetValue(null);
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(toilet.Position + toilet.ForwardVector * 0.9f);
            InteractionInstance ia = def.CreateInstance(o, s, new InteractionPriority(ordered ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.Autonomous), !ordered && kind != 2, true);
            return (s.InteractionQueue.Add(ia) ? "OK" : "ran: not queued") + ": " + s.FullName + ", " + ia.GetType().Name + " in room " + toilet.RoomId + " at " + JdSpot(s.Position);
        }

        public static string QuietSpotWhere()
        {
            Sim s = PlumbBob.SelectedActor;
            InteractionInstance ia = s.CurrentInteraction;
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocation(s.Position, ref at);
            float near = float.MaxValue;
            if (s.RoomId >= 0) foreach (Vector3 q in JdPoints(s.LotCurrent, at, QsRoom(s.LotCurrent, s.Position))) near = Math.Min(near, (float)Math.Sqrt((q.x - s.Position.x) * (q.x - s.Position.x) + (q.z - s.Position.z) * (q.z - s.Position.z)));
            return s.FullName + " at " + JdSpot(s.Position) + ", room " + s.RoomId + (s.RoomId > 0 && QsBathroom(s.LotCurrent, s.RoomId) ? " (bathroom)" : "") + ", " + near.ToString("0.0") + " m from a doorway, "
                + (ia != null ? ia.GetType().Name + (s.IsRouting ? ", walking" : "") : "idle") + ", fwd " + JdSpot(s.ForwardVector);
        }

        static int QsRoom(Lot lot, Vector3 p)
        {
            LotLocation at = LotLocation.Invalid;
            return World.GetLotLocation(p, ref at) != lot.LotId ? -1 : World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
        }
    }
}
