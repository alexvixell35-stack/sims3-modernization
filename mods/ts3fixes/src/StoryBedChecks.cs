using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of StoryBed.cs (docs/12706). The set-up steps build a closed room of 4x4 tiles without a roof and buy a double bed.
    // make: the bed and the two Sims are chosen, both reset (the arm before may have left the child in the bed). bed: the empty bed into that
    // room. place: child inside, parent outside. go: the plans are asked, the parent gets EA's
    // own story order (it waits for the child). child: the child gets its half. look: how the story went on. clean: orders and book away.
    // A double bed: with one sleeper's place readwalk knows the child's side at once and EA's 3-5 m walk is never asked.
    public static partial class Fixes
    {
        static BedDouble sStbBed;
        static Door sStbDoor;
        static Sim sStbParent, sStbChild;
        static Book sStbBook;
        static InteractionInstance sStbStory, sStbHalf;
        static Vector3 sStbMid, sStbOut, sStbFwd;   // the room's middle, the parent's place, the way from the bed to the door
        static string sStbEnd = "";   // EA's own callback of the parent's order: completed or failed
        static string sStbEnds = "", sStbFirst = "";   // both halves in the order of their callbacks, with the exit reasons; the one that ended by itself
        static bool sStbRead;   // a look saw the parent read: that stays true when the story is over
        static bool sStbHeld;

        static void StbClean()
        {
            foreach (Sim s in new Sim[] { sStbParent, sStbChild })
            {
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                if (sStbHeld) s.Autonomy.DecrementAutonomyDisabled();
                s.SetObjectToReset();   // a cancel leaves the child in the bed, and the bed in use
            }
            sStbHeld = false;
            if (sStbBook != null && !sStbBook.HasBeenDestroyed) sStbBook.Destroy();
            sStbParent = sStbChild = null; sStbBook = null; sStbStory = sStbHalf = null; StbForget();
        }

        static void StbForget() { sStbEnd = sStbEnds = sStbFirst = ""; sStbRead = false; sStbPlan = default(RoutePlanResult); }

        // EA's callback of one half. EA cancels the other half before it calls back, so the order alone does not say who ended first:
        // the half that nobody cancelled did.
        static void StbEnded(bool parent, InteractionInstance half, Sim s, bool ok)
        {
            if (half == null || half != (parent ? sStbStory : sStbHalf)) return;   // a story of the arm before
            string who = parent ? "parent" : "child";
            if (parent) sStbEnd = ok ? "completed" : "failed";
            sStbEnds += (sStbEnds.Length > 0 ? ", " : "") + who + (ok ? " completed" : " failed") + " at " + SimClock.HoursPassedOfDay.ToString("0.00") + " h, exit " + s.ExitReason
                + (half.Cancelled ? ", cancelled by " + half.CancelledReason : "");
            if (!half.Cancelled && sStbFirst.Length == 0) sStbFirst = who;
        }

        // How the 3-5 m plan ended and what the engine names as the blocker.
        static string StbPlanSays()
        {
            string t = sStbPlan.mType + ", candidates " + sStbPlan.mNumCandidatePointsGenerated;
            GameObject o = sStbPlan.mBlockerObjectId == 0 ? null : GameObject.GetObject(new ObjectGuid(sStbPlan.mBlockerObjectId));
            if (o == null) return t + ", blocker " + (sStbPlan.mBlockerObjectId == 0 ? "none" : "gone");
            Sim s = o as Sim;
            return t + ", blocker " + (s != null ? s.FullName : o.GetType().Name) + ", now " + (o.Position - sStbBed.Position).Length().ToString("0.0") + " m from the bed in room " + o.RoomId;
        }

        static string StbDoes(Sim s)
        {
            InteractionInstance i = s.InteractionQueue.GetCurrentInteraction(), t = s.InteractionQueue.TransitionInteraction;
            return (i == null ? "nothing" : i.GetType().Name) + (t == null ? "" : " by " + t.GetType().Name) + " in room " + s.RoomId + ", " + (s.Position - sStbBed.Position).Length().ToString("0.0") + " m from the bed";
        }

        // The room behind a door to the outside, as the set-up step built it: its number and middle. The points lie 0.25 m off the wall
        // lines, in the door's own directions, so a room of 4x4 tiles has 64 of them and their middle is the room's. The game's light rooms
        // are not asked: right after the building a room without a roof still counts as indoors (seen 1 Jan 2027 with yarddoor-force).
        static int StbRoom(Lot lot, out Door door, out Vector3 mid, out string seen)
        {
            door = null; mid = Vector3.Zero; seen = "";
            int room = 0;
            foreach (Door d in lot.GetObjects<Door>())
            {
                int[] walls = d.GetRoomConnections();
                if (walls.Length < 2 || (walls[0] == 0) == (walls[1] == 0)) { seen += " [" + (walls.Length < 2 ? "?" : walls[0] + "/" + walls[1]) + "]"; continue; }
                int r = walls[0] != 0 ? walls[0] : walls[1], n = 0;
                Vector3 f = d.ForwardVector, sum = Vector3.Zero;
                for (float a = -5.75f; a < 6f; a += 0.5f) for (float b = -5.75f; b < 6f; b += 0.5f)
                {
                    Vector3 p = d.Position + new Vector3(f.x * a + f.z * b, 0f, f.z * a - f.x * b);
                    if (World.GetRoomId(lot.LotId, p, eRoomDefinition.PlacementBlocking) != r) continue;
                    sum = sum + p; n++;
                }
                seen += " " + n;
                if (n != 64) continue;
                door = d; room = r; mid = new Vector3(sum.x / n, d.Position.y, sum.z / n);
            }
            return room;
        }

        static string StbMake(Sim me)
        {
            StbClean();
            Lot lot = me.LotHome;
            string seen;
            if (StbRoom(lot, out sStbDoor, out sStbMid, out seen) == 0) return "no closed test room of 4x4 tiles (64 quarter tiles) on the home lot " + lot.LotId + " of the family " + me.Household.Name + ", seen:" + seen + "; verdict: SETUP";
            Bed kept = sStbBed;   // the other arm's bed stays the test bed, also when it is still in use
            sStbBed = null;
            foreach (BedDouble b in lot.GetObjects<BedDouble>())   // the bought one: empty; the newest id
            {
                if (b == kept) { sStbBed = b; break; }
                if (b.TestReadToSleep() && b.PartComp != null && b.PartComp.PartDataList.Count == 2 && b.UseCount == 0 && (sStbBed == null || b.ObjectId.Value > sStbBed.ObjectId.Value)) sStbBed = b;
            }
            if (sStbBed == null) return "no free double bed with two places; verdict: SETUP";
            foreach (Sim s in me.Household.Sims)
            {
                if (!s.IsHuman) continue;   // wherever they are: place puts both where the story needs them
                if (s.SimDescription.Child && sStbChild == null) sStbChild = s;
                if (s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsPregnant && (sStbParent == null || s == me)) sStbParent = s;
            }
            if (sStbParent == null || sStbChild == null) return "in the family: grown Sim " + (sStbParent != null) + ", child " + (sStbChild != null) + "; verdict: SETUP";
            sStbFwd = sStbDoor.ForwardVector;
            if (sStbFwd.x * (sStbDoor.Position.x - sStbMid.x) + sStbFwd.z * (sStbDoor.Position.z - sStbMid.z) < 0f) sStbFwd = new Vector3(-sStbFwd.x, 0f, -sStbFwd.z);
            sStbOut = sStbDoor.Position + sStbFwd * 5f;
            foreach (Sim s in new Sim[] { sStbParent, sStbChild })
            {
                s.InteractionQueue.CancelAllInteractions();
                s.Autonomy.IncrementAutonomyDisabled();   // a reset does not touch this count
                s.SetObjectToReset();
                s.Motives.MaxEverything();
            }
            sStbHeld = true;
            return "room, bed and Sims chosen; ready True";
        }

        // 0.2 m behind the room's middle: its farthest corner is 2.97 m away, so no floor lies 3 m from the bed, and the way past its foot is wider.
        static string StbBedIn()
        {
            if (sStbParent == null || sStbChild == null) return "no make before; verdict: SETUP";
            if (sStbBed.UseCount != 0) return "the bed is still in use by " + sStbBed.UseCount + "; verdict: SETUP";
            sStbBed.SetForward(sStbFwd);
            sStbBed.SetPosition(sStbMid - sStbFwd * 0.2f);
            sStbBed.AddToWorld();
            return "empty bed put into the room True";
        }

        static string StbPlace()
        {
            if (sStbParent == null || sStbChild == null) return "no make before; verdict: SETUP";
            foreach (BookGeneralData d in BookData.BookGeneralDataList.Values) { sStbBook = BookGeneral.CreateOutOfWorld(d); break; }
            if (sStbBook == null || !sStbParent.Inventory.TryToAdd(sStbBook)) return "no book for the parent; verdict: SETUP";
            Vector3 at, facing;
            if (!GlobalFunctions.FindGoodLocation(sStbParent, new World.FindGoodLocationParams(sStbOut), out at, out facing)) return "no free ground outside the door; verdict: SETUP";
            sStbParent.SetPosition(at);
            sStbChild.SetPosition(sStbMid + sStbFwd * 1.5f);   // between bed and door
            return "both placed True";
        }

        static string StbGo()
        {
            if (sStbParent == null || sStbChild == null || sStbBook == null) return "no make before; verdict: SETUP";
            sStbTold = false;
            float far = (sStbParent.Position - sStbBed.Position).Length();
            Route ring = StbPlan(sStbParent, sStbBed, 3f, 5f);
            bool none = ring != null && StbNoFloor(ring), way = false, childWay = false, inRoom = sStbBed.RoomId == sStbChild.RoomId && sStbBed.RoomId != sStbParent.RoomId;
            int seats = 0;
            foreach (BedData p in sStbBed.PartComp.PartDataList.Values)
            {
                if (p.RoutingSlot == null || p.RoutingSlot.Length == 0) continue;
                seats++;
                Route r = sStbParent.CreateRoute();
                r.DoRouteFail = false;
                if (r.PlanToSlot(p.RouteTarget, p.RoutingSlotForSit).Succeeded()) way = true;
                r = sStbChild.CreateRoute();
                r.DoRouteFail = false;
                if (r.PlanToSlot(p.RouteTarget, p.RoutingSlot[0]).Succeeded()) childWay = true;
            }
            string line = "parent far away " + (far > 5f) + ", bed and child in the room " + inRoom + ", no floor 3-5 m from the bed " + none + ", way to the bed: parent " + way + ", child " + childWay;
            if (far <= 5f || !inRoom || !none || !way || !childWay)
                return line + " (distance " + far.ToString("0.0") + ", plan " + StbPlanSays() + ", places " + seats + ", rooms " + sStbBed.RoomId + "/" + sStbChild.RoomId + "/" + sStbParent.RoomId + "); verdict: SETUP";
            string asked = " (plan for 3-5 m: " + StbPlanSays() + ")";
            StbForget();
            InteractionPriority order = new InteractionPriority(InteractionPriorityLevel.UserDirected);
            InteractionInstance half = null, story = null;
            half = sStbBed.GetBeReadToSleepSingleton().CreateInstanceWithCallbacks(sStbParent, sStbChild, order, false, true, null,
                delegate(Sim s, float x) { StbEnded(false, half, s, true); }, delegate(Sim s, float x) { StbEnded(false, half, s, false); });
            sStbHalf = half;
            story = sStbBed.GetReadToSleepSingleton().CreateInstanceWithCallbacks(sStbChild, sStbParent, order, false, true, null,
                delegate(Sim s, float x) { StbEnded(true, story, s, true); }, delegate(Sim s, float x) { StbEnded(true, story, s, false); });
            sStbStory = story;
            sStbStory.LinkedInteractionInstance = sStbHalf;
            ((IReadToSleepInteraction)sStbStory).ReservedBook = sStbBook;
            return line + ", story ordered " + sStbParent.InteractionQueue.Add(sStbStory) + asked;
        }

        static bool sStbTold;

        static string StbChildGoes()
        {
            if (sStbStory == null) return "no go before; verdict: SETUP";
            if (sStbTold) return "parent waits for the child True, child told True";   // asked again by the harness
            InteractionInstance now = sStbParent.InteractionQueue.GetCurrentInteraction();
            if (now != sStbStory)
            {
                string line = "the parent's story does not run, still in the queue " + sStbParent.InteractionQueue.HasInteraction(sStbStory) + ", he does " + (now == null ? "nothing" : now.GetType().Name)
                    + ", orders " + sStbParent.InteractionQueue.Count + ", ended: " + sStbEnds;
                if (!sStbParent.InteractionQueue.HasInteraction(sStbStory)) return line + "; verdict: SETUP";
                if (now != null) sStbParent.InteractionQueue.CancelInteraction(now, false);   // something the reset or the placing gave him
                return "waiting: " + line;
            }
            sStbTold = sStbChild.InteractionQueue.Add(sStbHalf);
            return "parent waits for the child True, child told " + sStbTold;
        }

        static string StbLook()
        {
            if (sStbStory == null) return "no go before; verdict: SETUP";
            int[] c = PatchCounters();
            bool runs = sStbParent.InteractionQueue.HasInteraction(sStbStory), childIn = sStbChild.Posture != null && sStbChild.Posture.Container == sStbBed;
            if (sStbEnd == "completed" || runs && childIn && !StbFar(sStbParent, sStbBed) && (sStbParent.Position - sStbBed.Position).Length() < 2.3f
                && sStbParent.InteractionQueue.RunningInteraction is ReadBook) sStbRead = true;
            bool reads = sStbRead;
            string line = "asked for a place 3-5 m away " + (c[kStb] + c[kStb + 1] > 0) + ", story given up " + (sStbEnd == "failed" && !reads) + ", parent reads at the bed " + reads;
            line += " (ended first by itself: " + (sStbFirst.Length > 0 ? sStbFirst : "nobody") + "; ends: " + (sStbEnds.Length > 0 ? sStbEnds : "none") + "; plan for 3-5 m: " + StbPlanSays()
                + "; child in the bed " + childIn + ", does " + StbDoes(sStbChild) + "; parent does " + StbDoes(sStbParent) + "; readwalk: " + (sRwLast.IndexOf(sStbChild.FullName, StringComparison.Ordinal) >= 0 ? sRwLast : "nothing") + ")";
            if (c[kStb] + c[kStb + 1] == 0) return line + "; verdict: SETUP";
            if (!reads && sStbEnd.Length == 0) return line + ", still on the way; verdict: SETUP";
            return line + "; verdict: " + (reads && c[kStb + 1] > 0 ? "FIXED" : !reads && c[kStb] > 0 ? "BROKEN" : "WRONG");
        }

        public static object StoryBedCheck(string what)
        {
            string line = "storybed " + what + " (switch " + (ShortcutOn("storybed") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + kStb + "=" + c[kStb] + ", done " + (kStb + 1) + "=" + c[kStb + 1] + ", errors " + (kStb + 2) + "=" + c[kStb + 2];
                else if (what == "clean") { StbClean(); line += "orders and book taken away"; }
                else if (me == null || me.Household == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (what == "make") { for (int i = 0; i < 3; i++) c[kStb + i] = 0; line += StbMake(me); }
                else if (what == "bed") line += StbBedIn();
                else if (what == "place") line += StbPlace();
                else if (what == "go") line += StbGo();
                else if (what == "child") line += StbChildGoes();
                else if (what == "look") line += StbLook();
                else line += "words: make, bed, place, go, child, look, clean, result";
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
