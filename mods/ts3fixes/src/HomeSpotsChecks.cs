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
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of HomeSpots.cs (docs/12734): make, force, look (may be asked again and again, a given verdict stays), result, clean. Test Sims only.
    //   gohomeindoor, spotwait: a test family gets an empty house far from the camera and is sent home from a far community lot with EA's own order (Sim.MakeSimGoHome).
    //   burntchairout: 'before' notes the high chairs and cribs of the home lot, then the test buys one of each; 'gone' takes the bought ones away. A test parent, and a toddler; EA's own tests of the actions, the free-will mark set as in EA's own search.
    //   storybedfree: the real hang cannot be made on purpose. A test child is held in an action that IS the child's half of the story and ignores every wish to end, and the
    //   fix's clock for it is moved back by 61 minutes.
    public static partial class Fixes
    {
        delegate string HmsStep(string what, int slot);
        static readonly List<SimDescription> sHmsMade = new List<SimDescription>();
        static Lot sHmsLot;
        static Household sHmsHome;
        static string sHmsSaid = "";
        static int sHmsAt, sHmsPhase;
        static bool sHmsHold;
        static List<ObjectGuid> sHmsHad;  // high chairs and cribs of the home lot before the test bought its own; null = not noted

        static object HmsCheck(string sw, string what, int slot, HmsStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                // the switch on is the second and last arm: the bought things go too
                else if (what == "clean") line += HmsClean() + (slot == kHmsBurnt && ShortcutOn(sw) ? "; " + HmsGone() : "");
                else if (what == "gone") line += HmsGone();
                else if (Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) line += "no selected Sim with a home; ready False; verdict: SETUP";
                else if (what == "look" && sHmsSaid.Length > 0) line += sHmsSaid;
                else
                {
                    if (what == "make") HmsClean();
                    if (what == "force") { for (int i = 0; i < 10; i++) c[slot + i] = 0; sHmsSaid = ""; sHmsPhase = 0; sHmsAt = System.Environment.TickCount; }
                    string r = step(what, slot);
                    if (what == "look" && r.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) sHmsSaid = r;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static Sim HmsMake(CASAgeGenderFlags age, string first, Vector3 at)
        {
            if (sHmsHome == null) { sHmsHome = Household.Create(); sHmsHome.Name = "Hmspot"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Hmspot";
            sHmsHome.Add(d);
            sHmsMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static string HmsClean()
        {
            string bad = "";
            sHmsHold = false;
            try { if (sHmsLot != null && sHmsLot.Household != null && sHmsLot.Household == sHmsHome) sHmsLot.MoveOut(sHmsHome); }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " house " + e.GetType().Name; }
            foreach (SimDescription d in sHmsMade)
                try
                {
                    Sim s = d.CreatedSim;
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            if (sHmsLot != null) { sHmsHouses.Remove(sHmsLot.LotId); sSpotVerdicts.Remove(sHmsLot.LotId); }
            int n = sHmsMade.Count;
            sHmsMade.Clear();
            sHmsLot = null; sHmsHome = null; sHmsSaid = ""; sHmsPhase = 0;
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // ---- gohomeindoor, spotwait ----

        // Places for `need` Sims, 0.75 m apart, in the room behind the front door.
        static bool HmsFits(HmsHouse k, int need)
        {
            List<Vector3> at = new List<Vector3>();
            for (float x = -4.5f; x <= 4.5f; x += 1.5f)
                for (float z = -4.5f; z <= 4.5f; z += 1.5f)
                {
                    Vector3 from = k.Door + new Vector3(x, 0f, z), pos, fwd;
                    if (HmsRoom(from) != k.Room) continue;
                    World.FindGoodLocationParams p = new World.FindGoodLocationParams(from);
                    p.BooleanConstraints |= FindGoodLocationBooleans.StayInRoom;
                    p.RequiredRoomID = k.Room;
                    p.MaximumSearchRadius = 0.7f;
                    if (!GlobalFunctions.FindGoodLocation(Sim.ActiveActor, p, out pos, out fwd) || HmsRoom(pos) != k.Room) continue;
                    bool free = true;
                    foreach (Vector3 v in at) if ((v - pos).LengthSqr() < 0.5625f) free = false;
                    if (!free) continue;
                    at.Add(pos);
                    if (at.Count >= need) return true;
                }
            return false;
        }

        // A Sim in view gets no second spot (he may have come into view while the first search waited). The selected Sim is always in view; the plain search comes first
        // and must find a spot, its answer is kept for the day, so the second question could find the same one.
        static string HmsSeenAsk(out bool ok)
        {
            Sim me = Sim.ActiveActor;
            GameObject origin = sHmsLot.FindMailbox();
            if (origin == null) origin = sHmsLot.FindFrontDoor();
            Vector3 pos, fwd;
            bool plain = origin != null && SafeSpot_v037(me, sHmsLot, origin.Position, out pos, out fwd, "gohomespot2", false), second = GhSecondSpot(me, sHmsLot, out pos, out fwd), seen = !HmsUnseen(me, sHmsLot.Position);
            sSpotVerdicts.Remove(sHmsLot.LotId);
            ok = seen && !second;
            return "a Sim in view " + seen + ": a second spot there is " + plain + ", given " + second + (plain ? "" : " (proves nothing)");
        }

        static string HmsTown(int people, int indoors)
        {
            Lot start = null;
            List<Lot> houses = new List<Lot>();
            int empty = 0, doors = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.IsApartmentLot || l.IsHouseboatLot() || l.BuildableShells.Length > 0 || l.Household != null
                    || (l.VirtualSlotHouseholds != null && l.VirtualSlotHouseholds.Count > 0) || !FarFromViewers(l.Position)) continue;
                empty++;
                bool room = HmsHouseOf(l).Room != 0;
                sHmsHouses.Remove(l.LotId);
                if (!room) continue;
                doors++;
                houses.Add(l);
            }
            for (int i = houses.Count - 1; i >= 0 && sHmsLot == null; i--)
            {
                if (HmsFits(HmsHouseOf(houses[i]), indoors)) sHmsLot = houses[i];
                sHmsHouses.Remove(houses[i].LotId);
            }
            if (sHmsLot != null)
                foreach (Lot l in LotManager.AllLots)
                    if (start == null && l != null && !l.IsWorldLot && l.IsCommunityLot && !l.IsDivingLot && !l.IsHouseboatLot() && FarFromViewers(l.Position) && FarFromViewers(l.EntryPoint()) && (l.Position - sHmsLot.Position).Length() > 120f) start = l;
            if (sHmsLot == null || start == null) return "empty houses out of view " + empty + ", with a room behind the front door " + doors + ", one of them with room for " + indoors + " Sims there " + (sHmsLot != null) + ", far community lot " + (start != null) + "; ready False";
            int made = 0;
            for (int i = 0; i < people; i++) if (HmsMake(CASAgeGenderFlags.YoungAdult, "Spot" + i, start.EntryPoint() + new Vector3(1.2f * i, 0f, 0f)) != null) made++;
            sHmsLot.MoveIn(sHmsHome);
            return "house " + sHmsLot.Name + ", from " + start.Name + ", Sims " + made + " of " + people + ", their home " + (sHmsHome.LotHome == sHmsLot) + "; ready " + (made == people && sHmsHome.LotHome == sHmsLot);
        }

        static string HmsSend()
        {
            if (sHmsLot == null || sHmsMade.Count == 0) return "no test family; verdict: SETUP";
            int asked = 0, unseen = 0;
            sHmsHouses.Remove(sHmsLot.LotId);
            sSpotVerdicts.Remove(sHmsLot.LotId);  // the spots of this house are not known yet
            foreach (SimDescription d in sHmsMade)
            {
                Sim s = d.CreatedSim;
                if (s == null) continue;
                MovedSims().Remove(s.FullName);
                if (HmsUnseen(s, sHmsLot.Position) && s.LotCurrent != sHmsLot) unseen++;
                if (Sim.MakeSimGoHome(s, false)) asked++;
            }
            return "sent home " + asked + " of " + sHmsMade.Count + ", out of view " + unseen + "; started " + (asked == sHmsMade.Count && unseen == asked);
        }

        // Sims our trip has put down at home, and how many of these are in a room now
        static int HmsPlaced(out int inside)
        {
            int n = 0;
            inside = 0;
            foreach (SimDescription d in sHmsMade)
            {
                Sim s = d.CreatedSim;
                object o;
                if (s == null || !MovedSims().TryGetValue(s.FullName, out o) || !((string)o).StartsWith("home ", StringComparison.Ordinal) || s.LotCurrent != sHmsLot) continue;
                n++;
                if (!LotManager.RoomIdIsOutside(s.RoomId)) inside++;
            }
            return n;
        }

        static string HmsInStep(string what, int slot)
        {
            if (what == "make")
            {
                string t = HmsTown(2, 2);
                if (t.IndexOf("ready True", StringComparison.Ordinal) < 0) return t;
                bool ok;
                string s = HmsSeenAsk(out ok);
                return s + "; " + (ok ? t : t.Replace("ready True", "ready False"));
            }
            if (what == "force") return HmsSend();
            if (sHmsMade.Count == 0) return "no test family; verdict: SETUP";
            int inside, n = HmsPlaced(out inside), all = sHmsMade.Count;
            int[] c = PatchCounters();
            bool on = ShortcutOn("gohomeindoor");
            string r = "brought home unseen " + n + " of " + all + ", in a room " + inside + "; kept spot used " + c[slot + 3] + ", searches " + c[slot + 4] + " in " + c[slot + 5] + " ms, no front door " + c[slot + 6] + ", no spot " + c[slot + 7];
            int ms = unchecked(System.Environment.TickCount - sHmsAt);
            if (ms < 3000 || (n < all && ms < 30000) || (n == 0 && ms < 75000)) return r + "; verdict: WAIT";
            if (n < all) return r + "; verdict: SETUP, not all were brought home unseen";
            // the old search starts anywhere outdoors and now and then ends in a room: one of them in the garden shows the fault
            return r + "; verdict: " + (on ? inside == n && c[slot + 1] >= n ? "FIXED" : "WRONG" : inside < n && c[slot] >= 1 ? "BROKEN" : "WRONG");
        }

        static string HmsWaitStep(string what, int slot)
        {
            if (what == "make") return HmsTown(5, 1);
            if (what == "force") return HmsSend();
            if (sHmsMade.Count == 0) return "no test family; verdict: SETUP";
            int inside, n = HmsPlaced(out inside), all = sHmsMade.Count;
            int[] c = PatchCounters();
            bool on = ShortcutOn("spotwait");
            string r = "brought home unseen " + n + " of " + all + "; refused because the check of the tick was used up " + c[slot] + ", ticks waited " + c[slot + 3] + ", given up " + c[slot + 4] + ", came into view " + c[slot + 5];
            int ms = unchecked(System.Environment.TickCount - sHmsAt);
            if (ms < 3000 || n == 0) return r + "; verdict: WAIT";
            if (!on) return r + "; verdict: " + (c[slot] > 0 && n < all ? "BROKEN" : ms < 15000 ? "WAIT" : c[slot] == 0 ? "SETUP, no two of them asked in one tick" : "WRONG");
            return r + "; verdict: " + (n == all && c[slot + 3] > 0 && c[slot + 1] > 0 ? "FIXED" : ms < 15000 ? "WAIT" : c[slot + 3] == 0 ? "SETUP, no two of them asked in one tick" : "WRONG");
        }

        // ---- burntchairout ----

        static InteractionTestResult HmsAskEa(InteractionDefinition def, Sim who, GameObject target, bool free)
        {
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(def, target), who, new InteractionPriority(free ? InteractionPriorityLevel.Autonomous : InteractionPriorityLevel.UserDirected), free, true);
            GreyedOutTooltipCallback tip = null;
            return def.Test(ref p, ref tip);
        }

        static InteractionDefinition HmsDef(Type t)
        {
            return t == null ? null : (InteractionDefinition)t.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        }

        // One thing: the child in it (free will asks for Hold), and empty (the player asks to put the child in). Whole first, then burnt.
        static string HmsBurntOne(string name, GameObject thing, List<GameObject> same, Sim parent, Sim kid, InteractionDefinition hold, InteractionDefinition put, ref int bad, ref int good, ref int wrong)
        {
            FieldInfo search = typeof(Autonomy).GetField("mUseCachedValues", kInstAll);
            HighChairBase chair = thing as HighChairBase;
            object was = search.GetValue(parent.Autonomy);
            List<GameObject> marked = new List<GameObject>();
            InteractionTestResult outWhole, outBurnt, inWhole, inBurnt;
            try
            {
                inWhole = HmsAskEa(put, parent, kid, false);
                if (chair != null) chair.Toddler = kid; else thing.AddToUseList(kid);
                try
                {
                    parent.Autonomy.UpdateCacheIfNeeded(thing);
                    search.SetValue(parent.Autonomy, true);
                    outWhole = HmsAskEa(hold, parent, thing, true);
                    thing.AddFlags(GameObject.FlagField.Charred); marked.Add(thing);
                    outBurnt = HmsAskEa(hold, parent, thing, true);
                }
                finally
                {
                    search.SetValue(parent.Autonomy, was);
                    if (chair != null) chair.Toddler = null; else thing.RemoveFromUseList(kid);
                }
                // every other free one of the kind is burnt for this moment too, else the action is rightly offered for that one
                foreach (GameObject o in same) if (o != thing && !o.Charred) { o.AddFlags(GameObject.FlagField.Charred); marked.Add(o); }
                inBurnt = HmsAskEa(put, parent, kid, false);
            }
            finally { foreach (GameObject o in marked) o.RemoveFlags(GameObject.FlagField.Charred); }
            InteractionTestResult ok = InteractionTestResult.Pass;
            if (outWhole != ok || inWhole != ok) wrong++;
            else if (outBurnt == InteractionTestResult.Common_Charred && inBurnt == ok) bad++;
            else if (outBurnt == ok && inBurnt != ok) good++;
            else wrong++;
            return name + ": taken out when whole " + outWhole + ", when burnt " + outBurnt + "; put in when whole " + inWhole + ", when burnt " + inBurnt + "; ";
        }

        static List<GameObject> HmsThings(Lot lot)
        {
            List<GameObject> r = new List<GameObject>();
            foreach (HighChair o in Sims3.Gameplay.Queries.GetObjects<HighChair>(lot)) r.Add(o);
            foreach (Crib o in Sims3.Gameplay.Queries.GetObjects<Crib>(lot)) r.Add(o);
            return r;
        }

        // Takes away what the test bought: every high chair and crib of the home lot that was not there before.
        static string HmsGone()
        {
            if (sHmsHad == null || Sim.ActiveActor == null || Sim.ActiveActor.LotHome == null) return "nothing bought is noted, failed 0";
            int n = 0, bad = 0;
            foreach (GameObject o in HmsThings(Sim.ActiveActor.LotHome))
                if (!sHmsHad.Contains(o.ObjectId))
                    try { o.Destroy(); n++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { bad++; }
            sHmsHad = null;
            return "bought things taken away " + n + ", failed " + bad;
        }

        static string HmsBurntStep(string what, int slot)
        {
            Lot home = Sim.ActiveActor.LotHome;
            if (what == "before")
            {
                sHmsHad = new List<ObjectGuid>();
                foreach (GameObject o in HmsThings(home)) sHmsHad.Add(o.ObjectId);
                return "high chairs and cribs of the family " + sHmsHad.Count;
            }
            if (what == "make")
            {
                bool all = sHmsHad != null;
                Sim p = HmsMake(CASAgeGenderFlags.YoungAdult, "Parent", home.EntryPoint());
                all &= p != null;
                if (p != null) p.GreetSimOnLot(home);  // a guest at the door may use nothing indoors
                all &= HmsMake(CASAgeGenderFlags.Toddler, "Toddler", home.EntryPoint()) != null;
                return "things of the family noted " + (sHmsHad != null) + "; test parent and toddler; ready " + all;
            }
            if (sHmsMade.Count < 2) return "no test family; verdict: SETUP";
            Sim parent = sHmsMade[0].CreatedSim, kid = sHmsMade[1].CreatedSim;
            List<GameObject> chairs = new List<GameObject>(), cribs = new List<GameObject>();
            GameObject chair = null, crib = null;
            Lot lot = kid.LotCurrent;
            foreach (HighChair o in Sims3.Gameplay.Queries.GetObjects<HighChair>(lot)) { chairs.Add(o); if (o.Toddler == null && !o.InUse && !o.Charred && (chair == null || parent.IsAllowedInRoom(lot.LotId, o.RoomId))) chair = o; }
            foreach (Crib o in Sims3.Gameplay.Queries.GetObjects<Crib>(lot)) { cribs.Add(o); if (!o.InUse && !o.Charred && (crib == null || parent.IsAllowedInRoom(lot.LotId, o.RoomId))) crib = o; }
            Type feed = typeof(Sim).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.FeedToddlerInHighChair"), put = typeof(Sim).Assembly.GetType("Sims3.Gameplay.ActorSystems.Children.PutChildInCrib");
            if (chair == null || crib == null || feed == null || put == null || lot != home || parent.LotCurrent != home)
                return "free high chair " + (chair != null) + " of " + chairs.Count + ", free crib " + (crib != null) + " of " + cribs.Count + ", EA's actions " + (feed != null && put != null) + ", on the home lot " + (lot == home) + "; verdict: SETUP";
            int bad = 0, good = 0, wrong = 0;
            string r = HmsBurntOne("high chair", chair, chairs, parent, kid, HmsDef(HmsHoldDef(typeof(HighChairBase)).DeclaringType), HmsDef(feed), ref bad, ref good, ref wrong)
                + HmsBurntOne("crib", crib, cribs, parent, kid, HmsDef(HmsHoldDef(typeof(Crib)).DeclaringType), HmsDef(put), ref bad, ref good, ref wrong);
            return r + "verdict: " + (wrong > 0 ? "WRONG" : good == 0 ? "BROKEN" : bad == 0 ? "FIXED" : "WRONG");
        }

        // ---- storybedfree ----

        // The child's half of the story as far as the fix can see; it listens to nobody, as the one in the log.
        [DoesntRequireTuning]
        public class HmsStoryHeld : Bed.Bed_BeReadToSleep
        {
            public static readonly InteractionDefinition Held = new HeldDef();

            [DoesntRequireTuning]
            sealed class HeldDef : InteractionDefinition<Sim, Sim, HmsStoryHeld>
            {
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair iop) { return "Story check"; }
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return true; }
            }

            protected override bool Run()
            {
                while (sHmsHold) Simulator.Sleep(5u);
                return true;
            }
        }

        static void HmsBack(Sim kid)
        {
            HmsStory k;
            if (!sHmsStories.TryGetValue(kid.ObjectId.Value, out k)) return;
            k.First -= kHmsLong + SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
            if (k.Alone != 0) k.Alone = k.First;
        }

        static string HmsStoryStep(string what, int slot)
        {
            Lot home = Sim.ActiveActor.LotHome;
            if (what == "make")
            {
                bool all = HmsMake(CASAgeGenderFlags.Child, "Child", home.EntryPoint()) != null;
                all &= HmsMake(CASAgeGenderFlags.YoungAdult, "Reader", home.EntryPoint()) != null;
                return "test child and reader; ready " + all;
            }
            if (sHmsMade.Count < 2) return "no test family; verdict: SETUP";
            Sim kid = sHmsMade[0].CreatedSim, reader = sHmsMade[1].CreatedSim;
            if (what == "force")
            {
                sHmsHold = true;
                InteractionPriority p = new InteractionPriority(InteractionPriorityLevel.UserDirected);
                InteractionInstance a = HmsStoryHeld.Held.CreateInstance(reader, kid, p, false, true), b = HmsStoryHeld.Held.CreateInstance(kid, reader, p, false, true);
                bool added = kid.InteractionQueue.Add(a) & reader.InteractionQueue.Add(b);
                a.LinkedInteractionInstance = b;
                return "child held in the story, a reader with it; started " + added;
            }
            int[] c = PatchCounters();
            InteractionInstance now = kid.InteractionQueue.GetCurrentInteraction();
            bool held = now is HmsStoryHeld;
            int ms = unchecked(System.Environment.TickCount - sHmsAt);
            if (sHmsPhase == 0)
            {
                if (!held) return "the child has not begun; verdict: " + (ms < 20000 ? "WAIT" : "SETUP");
                HmsStoryPass();
                HmsBack(kid);
                HmsStoryPass();
                int read = c[slot] + c[slot + 1];      // over the time, but the reader is there
                now.LinkedInteractionInstance = null;  // the reader has gone
                HmsStoryPass();
                int fresh = c[slot] + c[slot + 1];     // over the time, alone for no minute yet
                HmsBack(kid);
                HmsStoryPass();
                sHmsPhase = read == 0 && fresh == 0 ? 1 : 9;
                sHmsAt = System.Environment.TickCount;
                return "the child with its reader and the one just left: let go " + read + " and " + fresh + "; 61 minutes alone: would " + c[slot] + ", let go " + c[slot + 1] + "; verdict: " + (sHmsPhase == 1 ? "WAIT" : "WRONG");
            }
            if (sHmsPhase == 9) return "a child was let go too soon; verdict: WRONG";
            if (ms < 2000) return "waiting for the exit reason; verdict: WAIT";
            if (sHmsPhase == 1)
            {
                if (held) HmsStoryPass();  // ten minutes later: still there
                sHmsPhase = 2;
                sHmsAt = System.Environment.TickCount;
                return "still in the story after the exit reason " + held + ", resets " + c[slot + 4] + "; verdict: WAIT";
            }
            bool on = ShortcutOn("storybedfree");
            return "left alone with a reader and right after; then in the story " + held + ", exit reasons given " + c[slot + 3] + ", resets " + c[slot + 4] + "; verdict: "
                + (held && !on && c[slot] == 1 ? "BROKEN" : !held && on && c[slot + 3] == 1 && c[slot + 4] >= 1 ? "FIXED" : "WRONG");
        }

        public static object GoHomeIndoorCheck(string what) { return HmsCheck("gohomeindoor", what, kHmsIn, HmsInStep); }
        public static object SpotWaitCheck(string what) { return HmsCheck("spotwait", what, kHmsWait, HmsWaitStep); }
        public static object BurntChairOutCheck(string what) { return HmsCheck("burntchairout", what, kHmsBurnt, HmsBurntStep); }
        public static object StorybedFreeCheck(string what) { return HmsCheck("storybedfree", what, kHmsStory, HmsStoryStep); }
    }
}
