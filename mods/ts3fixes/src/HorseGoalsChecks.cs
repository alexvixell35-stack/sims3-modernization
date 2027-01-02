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
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Harness checks of HorseGoals.cs (docs/12779). Real: EA's orders VisitCommunityLot, HorseNap and HorseInvestigate, from the queue to their end.
    // Forced: the Sims and horses, the list with the horse, the sleeping spot and its chance at 100 %, a pickup between two others and a chair beside the horse, a smaller search circle.
    // "make" sets up, "force" gives the order, "look" waits for its end, "clean" takes all away. "homes" only measures (petlonghome).
    public static partial class Fixes
    {
        delegate string HsgStep(string what);

        static readonly List<SimDescription> sHsgMade = new List<SimDescription>();
        static readonly List<GameObject> sHsgThings = new List<GameObject>();
        static readonly List<Lot[]> sHsgPairs = new List<Lot[]>();
        static readonly List<Lot> sHsgHomeLots = new List<Lot>();
        static Household sHsgFamily;
        static Sim sHsgRider, sHsgMount, sHsgNapper, sHsgSniffer;  // the hooks count these Sims only for the checks
        static Lot sHsgStart, sHsgVenue;
        static InteractionInstance sHsgOrder;
        static int sHsgInside, sHsgTrips, sHsgNapCut, sHsgGiven, sHsgAll, sHsgIdeas, sHsgGood, sHsgFailed, sHsgFailedShut, sHsgCut, sHsgBig, sHsgBigFailed;
        static bool sHsgTripOk, sHsgTripMounted, sHsgTieUp, sHsgBusy, sHsgWasOut, sHsgSlept;
        static Vector3 sHsgStand;
        static string sHsgSaid = "", sHsgAsked = "", sHsgFailedAt = "", sHsgHomes;
        static object sHsgRadius, sHsgChance;
        static SpotVerdicts sHsgSpots;  // what petlonghome knew of a lot before the measurement
        static readonly FieldInfo sHsgRadiusF = typeof(GameObject).GetField("kRadiusForCommonInteractionObjects", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sHsgVisitList = typeof(VisitCommunityLot).GetField("mFollowers", kInstAll);

        // The test rider's first trip: did it end well, and was she on the horse at its end?
        static void HsgTripSeen(Sim rider, bool good)
        {
            if (rider != null && rider == sHsgRider && sHsgInside > 0 && sHsgTrips++ == 0) { sHsgTripOk = good; sHsgTripMounted = rider.IsInRidingPosture; }
        }

        // ---- shared ------------------------------------------------------------------------------------------------------

        static object HsgCheck(string sw, string what, int slot, HsgStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                return head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            }
            if (sHsgBusy) return head + "running";
            if (what == "homes" && sHsgHomes != null) return head + sHsgHomes;  // measured once a game
            if (what != "clean" && sHsgSaid.Length > 0 && sHsgAsked == key) return head + sHsgSaid;
            if (what == "look" || what == "clean") return HsgRun(head, key, what, step);
            sHsgBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { HsgRun(head, key, what, step); }
                finally { sHsgBusy = false; }
            }));
            return head + "running";
        }

        static string HsgRun(string head, string key, string what, HsgStep step)
        {
            string r;
            try { r = what == "clean" ? HsgClean() : step(what); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP"; }
            if (what != "clean" && r.IndexOf("verdict: WAIT", StringComparison.Ordinal) < 0) { sHsgSaid = r; sHsgAsked = key; }
            DiagLine(head + r);
            return head + r;
        }

        static void HsgZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 4; i++) c[slot + i] = 0; }

        static bool HsgQueued(Sim s, InteractionInstance i) { return i != null && (s.InteractionQueue.HasInteraction(i) || s.CurrentInteraction == i); }

        static bool HsgGone(Sim s) { return s == null || s.HasBeenDestroyed; }

        static Lot HsgHome()
        {
            Sim me = Sim.ActiveActor;
            return me == null || me.SimDescription == null ? null : me.SimDescription.LotHome;
        }

        // A free place outside on the lot for this Sim or thing, near 'near'.
        static bool HsgSpot(Sims3.Gameplay.Interfaces.IGameObject s, Lot l, Vector3 near, float far, out Vector3 at, out Vector3 facing)
        {
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(near);
            f.RequiredRoomID = 0;
            f.MaximumSearchRadius = far;
            return GlobalFunctions.FindGoodLocation(s, f, out at, out facing) && LotManager.GetLotAtPoint(at) == l && World.GetTerrainType(at) != TerrainType.WorldSea;
        }

        static Sim HsgMake(SimDescription d, string name, Household into, Vector3 at)
        {
            if (d == null) return null;
            d.FirstName = name;
            d.LastName = "Hsggoal";
            into.Add(d);
            sHsgMade.Add(d);
            Sim s = d.Instantiate(at);
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return s;
        }

        // A grown horse of the played family on its home lot, outside. Null and the reason when there is no room.
        static Sim HsgHomeHorse(string name, out string why)
        {
            Lot home = HsgHome();
            why = "ready True";
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) { why = "needs Pets"; return null; }
            if (home == null) { why = "the played Sim has no home"; return null; }
            Sim s = HsgMake(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse), name, Sim.ActiveActor.Household, home.EntryPoint());
            if (s == null) { why = "no horse made"; return null; }
            for (int r = 4; r <= 40; r += 4)
                for (int k = 0; k < 8; k++)
                {
                    Vector3 at, facing, p = home.EntryPoint() + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home || !HsgSpot(s, home, p, 4f, out at, out facing)) continue;
                    s.SetPosition(at);
                    s.SetForward(facing);
                    sHsgStand = at;
                    return s;
                }
            why = "no free place outside at home";
            return null;
        }

        static string HsgClean()
        {
            string bad = "";
            int n = sHsgMade.Count + sHsgThings.Count;
            if (sHsgRadius != null) sHsgRadiusF.SetValue(null, sHsgRadius);
            if (sHsgChance != null) PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = (float)sHsgChance;
            sHsgRadius = sHsgChance = null;
            try { if (!HsgGone(sHsgRider) && !HsgGone(sHsgMount) && sHsgRider.Posture is RidingPosture) { sHsgRider.UnParent(); RidingPosture.PostDismount(sHsgRider, sHsgMount); } }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " dismount " + e.GetType().Name; }
            foreach (SimDescription d in sHsgMade)
                try
                {
                    Sim s = d.CreatedSim;
                    HsgJigsAway(s);
                    HsgUntie(s);
                    if (s != null) s.InteractionQueue.CancelAllInteractions();
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                    d.Dispose();  // the relationships and the family tree go too
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            foreach (GameObject o in sHsgThings)
                try { if (o != null && !o.HasBeenDestroyed) o.Destroy(); }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " thing " + e.GetType().Name; }
            sHsgMade.Clear(); sHsgThings.Clear(); sHsgPairs.Clear(); sHsgHomeLots.Clear();
            sHsgFamily = null; sHsgRider = sHsgMount = sHsgNapper = sHsgSniffer = null; sHsgStart = sHsgVenue = null; sHsgOrder = null;
            sHsgInside = sHsgTrips = sHsgNapCut = sHsgGiven = sHsgAll = sHsgIdeas = sHsgGood = sHsgFailed = sHsgFailedShut = sHsgCut = sHsgBig = sHsgBigFailed = 0;
            sHsgTripOk = sHsgTripMounted = sHsgTieUp = sHsgWasOut = sHsgSlept = false;
            sHsgSaid = sHsgAsked = sHsgFailedAt = "";
            return "cleaned " + n + " test Sims and things" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // A horse taken away in its sleep leaves the nap's jig behind: only the running code knows it.
        static void HsgJigsAway(Sim s)
        {
            FieldInfo a = typeof(SocialJig).GetField("SimA", kInstAll);
            if (s == null || a == null) return;
            foreach (SocialJigOnePerson j in Sims3.Gameplay.Queries.GetObjects<SocialJigOnePerson>()) if (a.GetValue(j) == s && !j.HasBeenDestroyed) j.Destroy();
        }

        // The rider may have tied the test horse to a post of the venue: free it again.
        static Sims3.Gameplay.Interfaces.IHitchingPost HsgTiedTo(Sim s)
        {
            if (HsgGone(s) || !s.IsHorse || sHsgVenue == null) return null;
            foreach (Sims3.Gameplay.Interfaces.IHitchingPost p in sHsgVenue.GetObjects<Sims3.Gameplay.Interfaces.IHitchingPost>())
                if (p.PartComponent.GetPartSimIsIn(s) != null) return p;
            return null;
        }

        static void HsgUntie(Sim s)
        {
            Sims3.Gameplay.Interfaces.IHitchingPost p = HsgTiedTo(s);
            if (p != null) p.RemoveHorseFromPost(s);
        }

        // ---- ridetothedoor: make (rider and horse near an open venue), homes (measures, while the horse is free), force (the visit), look, clean ---

        static bool HsgPlain(Lot l)
        {
            if (l == null || l.IsWorldLot || !l.IsCommunityLot || l.IsHouseboatLot()) return false;
            string kind = l.CommercialLotSubType.ToString();
            return kind != "kEP10_Resort" && kind != "kEP10_Diving" && kind != "kEP10_Port" && kind != "kEP6_BigShow";
        }

        static int HsgNearer(Lot[] a, Lot[] b) { return (a[0].Position - a[1].Position).LengthSqr().CompareTo((b[0].Position - b[1].Position).LengthSqr()); }

        // Start lot and venue, the shortest way first. The venue is open now and has a front door.
        static void HsgFindPairs()
        {
            sHsgPairs.Clear();
            List<Lot> plain = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (HsgPlain(l)) plain.Add(l);
            foreach (Lot v in plain)
                if (v.IsOpenVenue() && v.FindFrontDoor() != null)
                    foreach (Lot s in plain) if (s != v) sHsgPairs.Add(new Lot[] { s, v });
            sHsgPairs.Sort(HsgNearer);
        }

        static VisitCommunityLot HsgVisit(Sim rider, Lot l)
        {
            return VisitCommunityLot.Singleton.CreateInstance(l, rider, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), true, true) as VisitCommunityLot;
        }

        // Both on the start lot, some metres apart.
        static bool HsgPut(Lot l)
        {
            Vector3 at, facing, beside;
            if (!HsgSpot(sHsgMount, l, l.EntryPoint(), 20f, out at, out facing)) return false;
            sHsgMount.SetPosition(at);
            for (int k = 0; k < 8; k++)
            {
                if (!HsgSpot(sHsgRider, l, at + new Vector3(6f * (float)Math.Cos(k * Math.PI / 4), 0f, 6f * (float)Math.Sin(k * Math.PI / 4)), 2f, out beside, out facing) || (beside - at).LengthSqr() < 16f) continue;
                sHsgRider.SetPosition(beside);
                return true;
            }
            return false;
        }

        // EA's own way in, as VisitCommunityLot plans it. What is right here: "" or the reason why this pair is no case.
        static string HsgCase(Lot venue)
        {
            if (!HsgWay(sHsgMount, sHsgRider.Position, 2f)) return "horse cannot walk to her";
            VisitCommunityLot v = HsgVisit(sHsgRider, venue);
            if (v == null || !v.Test()) return "no visit now";
            Door door = null;
            Route r = null;
            Vector3 goal;
            venue.RouteToFrontDoor(sHsgRider, Sim.MinDistanceFromDoorWhenVisiting, Sim.MaxDistanceFromDoorWhenGoingInside, ref door, false, ref r, false);
            if (r == null || !r.PlanResult.Succeeded()) return "no way in";
            if (!HsgInside(r, venue, out goal)) return "door leads to no room";
            if (HsgWay(sHsgMount, goal, 5f)) return "the horse can go in";
            return "";
        }

        static string HsgRideStep(string what)
        {
            if (what == "make") return HsgRideMake();
            if (what == "force") return HsgRideForce();
            if (what == "homes") return HsgMeasure();
            return what == "look" ? HsgRideLook() : "unknown word; verdict: SETUP";
        }

        static string HsgRideMake()
        {
            HsgClean();
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "needs Pets; verdict: SETUP";
            HsgFindPairs();
            if (sHsgPairs.Count == 0) return "no open venue with a front door in this town; verdict: SETUP";
            sHsgFamily = Household.Create();
            sHsgFamily.Name = "Hsggoal";
            Vector3 mid = sHsgPairs[0][0].EntryPoint();
            sHsgRider = HsgMake(Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue), "Dora", sHsgFamily, mid);
            sHsgMount = HsgMake(GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Horse), "Dash", sHsgFamily, mid);
            if (sHsgRider == null || sHsgMount == null) return "no rider or horse made; verdict: SETUP";
            sHsgMount.TraitManager.RemoveAllElements();  // an untrained horse is not ridden
            Skill riding = sHsgRider.SkillManager.AddElement(SkillNames.Riding);
            if (riding == null) return "no riding skill; verdict: SETUP";
            riding.ForceSkillLevelUp(6);
            Relationship.Get(sHsgRider, sHsgMount, true).LTR.UpdateLiking(90f);
            string why = "";
            for (int i = 0; i < sHsgPairs.Count && i < 14; i++)
            {
                if (!HsgPut(sHsgPairs[i][0])) { why += ", no room"; continue; }
                Simulator.Sleep(10);  // the lots of the two are known a moment later
                string no = HsgCase(sHsgPairs[i][1]);
                if (no.Length > 0) { why += ", " + no; continue; }
                sHsgStart = sHsgPairs[i][0];
                sHsgVenue = sHsgPairs[i][1];
                return "ready True, from " + sHsgStart.Name + " to " + sHsgVenue.Name + " (" + sHsgVenue.CommercialLotSubType + "), " + (int)(sHsgStart.Position - sHsgVenue.Position).Length() + " m, passed over" + why;
            }
            return "no case among the nearest pairs" + why + "; verdict: SETUP";
        }

        static string HsgRideForce()
        {
            if (HsgGone(sHsgRider) || HsgGone(sHsgMount) || sHsgVenue == null) return "make first; verdict: SETUP";
            if (!HsgPut(sHsgStart)) return "no room on the start lot any more; verdict: SETUP";
            Simulator.Sleep(10);
            Sim asked;
            bool rides = HorseManager.NpcShouldRideHorse(sHsgRider, out asked) && asked == sHsgMount;
            string no = HsgCase(sHsgVenue);
            string premise = "EA takes the horse along " + rides + ", goal inside without a way for the horse " + (no.Length == 0 ? "True" : "False (" + no + ")");
            if (!rides || no.Length > 0) return premise + "; verdict: SETUP";
            // EA's own list for a trip with a horse. Given beforehand, because townspeople without company may be helped along unseen by our other fixes.
            List<Sim> with = new List<Sim>();
            with.Add(sHsgMount);
            sHsgOrder = HsgVisit(sHsgRider, sHsgVenue);
            sHsgVisitList.SetValue(sHsgOrder, with);
            HsgZero(kHsgRide);
            sHsgInside = sHsgTrips = 0;
            sHsgTripOk = sHsgTripMounted = sHsgTieUp = false;
            return premise + ", order given " + sHsgRider.InteractionQueue.Add(sHsgOrder);
        }

        // A tie-up order is running or waits. It has several parts: the ride to the post, getting off, the bridle, the rope.
        static bool HsgTying(Sim s)
        {
            if (s.CurrentInteraction is Sims3.Gameplay.Interfaces.ITieUpInteractionInstance) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList) if (i is Sims3.Gameplay.Interfaces.ITieUpInteractionInstance) return true;
            return false;
        }

        static string HsgRideLook()
        {
            if (HsgGone(sHsgRider) || HsgGone(sHsgMount) || sHsgOrder == null) return "make first; verdict: SETUP";
            bool on = ShortcutOn("ridetothedoor"), over = !HsgQueued(sHsgRider, sHsgOrder), there = sHsgMount.LotCurrent == sHsgVenue && sHsgRider.LotCurrent == sHsgVenue;
            if (sHsgTrips == 0) return "trip with a goal inside begun " + (sHsgInside > 0) + ", order over " + over + (over ? "; verdict: SETUP" : "; verdict: WAIT");
            string r = "trip with a goal inside begun True, first trip ended well " + sHsgTripOk + ", on the horse at its end " + sHsgTripMounted;
            if (!on) return r + (sHsgTripOk ? "; verdict: NOBUG" : sHsgTripMounted ? "; verdict: BROKEN" : ", she never mounted; verdict: SETUP");
            if (!sHsgTripOk) return r + "; verdict: WRONG";
            bool walks = !sHsgRider.IsInRidingPosture, tying = HsgTying(sHsgRider) || HsgTying(sHsgMount), tied = HsgTiedTo(sHsgMount) != null;
            r += ", both at the venue " + there + ", dismounted " + walks + ", tie-up ordered " + sHsgTieUp + ", horse tied to a post " + tied;
            if (!walks || !over || tying) return r + ", tie-up going on " + tying + "; verdict: WAIT";
            // The verdict is about the ride. What it says of the tie-up is only what was seen.
            return r + (tied ? " (tie-up proven)" : " (tie-up not proven)") + (there ? "; verdict: FIXED" : "; verdict: WRONG");
        }

        // petlonghome: what SafeSpot answers for a horse from one start, without the spots it knows of the lot already. Nobody is moved.
        static string HsgSafe(Lot l, Vector3 from)
        {
            if (!sSpotVerdicts.TryGetValue(l.LotId, out sHsgSpots)) sHsgSpots = null;
            try { return HsgSafeFresh(l, from); }
            finally
            {
                if (sHsgSpots == null) sSpotVerdicts.Remove(l.LotId); else sSpotVerdicts[l.LotId] = sHsgSpots;
                sHsgSpots = null;
            }
        }

        static string HsgSafeFresh(Lot l, Vector3 from)
        {
            Vector3 pos, facing;
            for (int i = 0; i < 3; i++)
            {
                sSpotVerdicts.Remove(l.LotId);  // SafeSpot tries known spots before 'from': every answer here is a search from 'from'
                if (SafeSpot(sHsgMount, l, from, out pos, out facing, "horsegoals", false))
                {
                    LotLocation at = default(LotLocation);
                    World.GetLotLocation(pos, ref at);
                    return "yes (room " + at.mRoom + ", level " + at.mLevel + ", " + (int)(pos - from).Length() + " m from this start)";
                }
                Simulator.Sleep(5);
            }
            return "no";
        }

        static string HsgRoomOf(Vector3 p)
        {
            LotLocation at = default(LotLocation);
            World.GetLotLocation(p, ref at);
            return "room " + at.mRoom + ", " + Math.Round(p.y - World.GetTerrainHeight(p.x, p.z), 1) + " m above ground";
        }

        static bool HsgHorseHome(Lot l)
        {
            foreach (SimDescription d in l.Household.AllSimDescriptions) if (d.IsHorse) return true;
            return false;
        }

        // Homes with horses first, a dozen in all.
        static int HsgFindHomes()
        {
            int horses = 0;
            sHsgHomeLots.Clear();
            for (int round = 0; round < 2; round++)
                foreach (Lot l in LotManager.AllLots)
                {
                    if (l.IsWorldLot || !l.IsResidentialLot || l.Household == null || l.Household == Household.ActiveHousehold || l.IsHouseboatLot() || l.HasVirtualResidentialSlots || sHsgHomeLots.Count >= 12) continue;
                    if (HsgHorseHome(l) != (round == 0)) continue;
                    sHsgHomeLots.Add(l);
                    if (round == 0) horses++;
                }
            return horses;
        }

        static string HsgMeasure()
        {
            if (HsgGone(sHsgMount)) return "make first; verdict: SETUP";
            if (sHsgMount.IsInBeingRiddenPosture || HsgQueued(sHsgRider, sHsgOrder)) return "the horse is not free, ask before the ride; verdict: SETUP";
            int horses = HsgFindHomes(), door = 0, box = 0, onlyBox = 0, onlyDoor = 0;
            for (int i = 0; i < sHsgHomeLots.Count; i++)
            {
                Lot l = sHsgHomeLots[i];
                Mailbox m = l.FindMailbox();
                string a = HsgSafe(l, l.EntryPoint()), b = m == null ? "no mailbox" : HsgSafe(l, m.Position);
                bool da = a.StartsWith("yes", StringComparison.Ordinal), db = b.StartsWith("yes", StringComparison.Ordinal);
                if (da) door++;
                if (db) box++;
                if (da && !db) onlyDoor++;
                if (db && !da) onlyBox++;
                DiagLine("petlonghome start: " + l.Name + (i < horses ? " (horses live here)" : "") + ": front door (" + HsgRoomOf(l.EntryPoint()) + ") " + a + "; mailbox " + b);
            }
            return sHsgHomes = "homes measured " + sHsgHomeLots.Count + ", with horses " + horses + "; safe spot for a horse from the front door " + door + ", from the mailbox " + box
                + ", only from the mailbox " + onlyBox + ", only from the door " + onlyDoor;
        }

        public static object RideToTheDoorCheck(string what) { return HsgCheck("ridetothedoor", what, kHsgRide, HsgRideStep); }

        // ---- horsenapspot: make (a horse at home), force (the spot in the house, the nap), look, clean ---------------------

        // A bed of the family inside the house, else any thing there, that the horse cannot get to.
        static GameObject HsgBed(Lot home)
        {
            Sim[] family = Sim.ActiveActor.Household.Sims.ToArray();
            for (int i = 0; i < family.Length; i++)
            {
                GameObject b = family[i].Bed as GameObject;
                if (b != null && b.LotCurrent == home && b.RoomId != 0 && !HsgWay(sHsgNapper, b.Position, 3f)) return b;
            }
            int tries = 0;
            foreach (GameObject o in home.GetObjects<GameObject>())
                if (!(o is Sim) && o.InWorld && o.Level == 0 && o.RoomId != 0 && tries++ < 10 && !HsgWay(sHsgNapper, o.Position, 3f)) return o;
            return null;
        }

        static string HsgNapStep(string what)
        {
            if (what == "make")
            {
                string why;
                HsgClean();
                sHsgNapper = HsgHomeHorse("Doze", out why);
                return why + (sHsgNapper == null ? "; verdict: SETUP" : "");
            }
            if (HsgGone(sHsgNapper)) return "make first; verdict: SETUP";
            bool on = ShortcutOn("horsenapspot");
            if (what == "force")
            {
                Lot home = HsgHome();
                sHsgNapper.SetPosition(sHsgStand);
                GameObject bed = HsgBed(home);
                bool stays = HsgNapSpot(sHsgNapper, sHsgStand) == sHsgStand;  // the control: a place outside is left alone in both arms
                string premise = "horse at home outside " + (sHsgNapper.LotCurrent == home && sHsgNapper.IsOutside) + ", place in the house without a way for her " + (bed != null)
                    + ", a place outside stays " + stays;
                if (bed == null || !stays || sHsgNapper.LotCurrent != home) return premise + "; verdict: SETUP";
                if (sHsgChance == null) sHsgChance = PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot;
                PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = 100f;
                sHsgNapper.SimDescription.PetManager.ChangeSleepingSpot(null, bed.Position);
                sHsgNapper.Motives.SetValue(CommodityKind.Energy, -50f);
                HsgZero(kHsgNap);
                sHsgNapCut = 0;
                sHsgSlept = false;
                sHsgOrder = Sim.HorseNap.Singleton.CreateInstance(sHsgNapper, sHsgNapper, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                return premise + ", nap ordered " + sHsgNapper.InteractionQueue.Add(sHsgOrder);
            }
            if (what != "look" || sHsgOrder == null) return "force first; verdict: SETUP";
            bool over = !HsgQueued(sHsgNapper, sHsgOrder);
            if (sHsgNapper.IsSleeping) { sHsgSlept = true; sHsgWasOut = sHsgNapper.IsOutside; }
            if (!sHsgSlept && !over) return "the nap has not begun; verdict: WAIT";
            if (sHsgChance != null) { PetManager.kChanceToUseFavoriteSurfaceOrFloorSpot = (float)sHsgChance; sHsgChance = null; }
            string r = "place without a way offered " + (sHsgNapCut > 0) + ", horse asleep " + sHsgSlept + ", outside " + sHsgWasOut;
            if (sHsgNapCut == 0) return r + "; verdict: SETUP";
            return r + "; verdict: " + (sHsgSlept ? (!on ? "NOBUG" : sHsgWasOut ? "FIXED" : "WRONG") : on ? "WRONG" : "BROKEN");
        }

        public static object HorseNapSpotCheck(string what) { return HsgCheck("horsenapspot", what, kHsgNap, HsgNapStep); }

        // ---- horsesniff: make (horse, three pickups and a chair at home), force (the first idea), look (the next ideas), clean -----

        static bool HsgTestCar(GameObject thing) { return thing != null && sHsgThings.Count > 0 && thing == sHsgThings[0]; }

        // Things the horse could draw within 'far' metres of where it stands.
        static int HsgCount(float far)
        {
            object was = sHsgRadiusF.GetValue(null);
            sHsgRadiusF.SetValue(null, far);
            try { return HsgAround(sHsgSniffer).Length; }
            finally { sHsgRadiusF.SetValue(null, was); }
        }

        // All the unchanged game draws from (GetObjectForCommonInteraction with HorseInvestigate.ObjectTest): things in use and things the horse carries too.
        static List<GameObject> HsgDrawn(Sim horse)
        {
            List<GameObject> found = new List<GameObject>();
            HsgFind find = (HsgFind)Bind(typeof(HsgFind), null, sHsgFindM);
            find(horse.Position, delegate(GameObject o)
            {
                if (o.IsOutside && o.Level == 0 && o.LotCurrent == horse.LotCurrent) found.Add(o);
                return false;
            });
            return found;
        }

        // The emptiest place outside at home, so that the pickup is drawn soon.
        static void HsgQuietStand()
        {
            Lot home = HsgHome();
            Vector3 best = sHsgStand;
            int least = HsgCount(9f);
            for (int r = 4; r <= 40 && least > 0; r += 4)
            {
                for (int k = 0; k < 8 && least > 0; k++)
                {
                    Vector3 at, facing, p = home.EntryPoint() + new Vector3(r * (float)Math.Cos(k * Math.PI / 4), 0f, r * (float)Math.Sin(k * Math.PI / 4));
                    if (LotManager.GetLotAtPoint(p) != home || !HsgSpot(sHsgSniffer, home, p, 2f, out at, out facing)) continue;
                    sHsgSniffer.SetPosition(at);
                    int n = HsgCount(9f);
                    if (n < least) { least = n; best = at; }
                }
                Simulator.Sleep(0);
            }
            sHsgStand = best;
            sHsgSniffer.SetPosition(best);
        }

        // The pickup some 6 m from the horse, on the first side with room. Its front points at the horse.
        static GameObject HsgPickup()
        {
            for (int k = 0; k < 8; k++)
            {
                GameObject car = HsgThing("CarPickup2door", HsgHome(), sHsgStand + new Vector3(6f * (float)Math.Cos(k * Math.PI / 4), 0f, 6f * (float)Math.Sin(k * Math.PI / 4)), 2f);
                if (car == null) continue;
                Vector3 to = sHsgStand - car.Position;
                to.y = 0f;
                car.SetForward(to.Normalize());
                return car;
            }
            return null;
        }

        static GameObject HsgThing(string name, Lot home, Vector3 near, float far)
        {
            Vector3 at, facing;
            GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
            if (o == null) return null;
            if (o is FailureObject || !HsgSpot(o, home, near, far, out at, out facing)) { o.Destroy(); return null; }
            sHsgThings.Add(o);
            o.SetPosition(at);
            o.SetForward(facing);
            o.AddToWorld();
            return o;
        }

        // A pickup close on each side, as in a full parking row: EA's circle of 2 m around the middle one then lies under the three.
        // The gap is made smaller until no way is left. False: there is still a way.
        static bool HsgHemIn(GameObject car, out string how)
        {
            Vector3 front = car.ForwardVector, side = new Vector3(front.z, 0f, -front.x);
            bool free = HsgBeside(sHsgSniffer, car);
            GameObject[] next = new GameObject[2];
            how = "a neighbour pickup could not be made";
            for (int i = 0; i < 2; i++)
            {
                next[i] = GlobalFunctions.CreateObjectOutOfWorld("CarPickup2door") as GameObject;
                if (next[i] == null || next[i] is FailureObject) { if (next[i] != null) next[i].Destroy(); return false; }
                sHsgThings.Add(next[i]);
            }
            for (float gap = 2.8f; ; gap -= 0.2f)
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector3 at = car.Position + side * (i == 0 ? gap : -gap);
                    at.y = World.GetTerrainHeight(at.x, at.z);
                    next[i].SetPosition(at);
                    next[i].SetForward(front);
                    if (!next[i].InWorld) next[i].AddToWorld();
                }
                Simulator.Sleep(30);  // the planner sees the new places a moment later
                bool way = HsgBeside(sHsgSniffer, car);
                how = "way before the neighbours came " + free + ", with them " + gap.ToString("F1") + " m away " + way;
                if (!way || gap < 2.3f) return !way;
            }
        }

        static bool HsgIdea()
        {
            sHsgSniffer.SetPosition(sHsgStand);  // every idea starts from the same place
            sHsgOrder = Sim.HorseInvestigate.Singleton.CreateInstance(sHsgSniffer, sHsgSniffer, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            sHsgGiven++;
            return sHsgSniffer.InteractionQueue.Add(sHsgOrder);
        }

        static string HsgSniffStep(string what)
        {
            if (what == "make")
            {
                string why;
                HsgClean();
                sHsgSniffer = HsgHomeHorse("Nosy", out why);
                if (sHsgSniffer == null) return why + "; verdict: SETUP";
                if (sHsgRadiusF == null || sHsgThing == null || sHsgFindM == null) return "the search circle or the thing not found in the game; verdict: SETUP";
                HsgQuietStand();
                GameObject car = HsgPickup(), chair = car == null ? null : HsgThing("ChairDiningPatioPlastic", HsgHome(), sHsgStand - (car.Position - sHsgStand) * 0.6f, 5f);
                string how = "no room for the pickup or the chair";
                bool ok = car != null && chair != null && HsgHemIn(car, out how);
                return "horse, pickup and chair ready " + ok + ", " + how + (car == null ? "" : ", " + HsgShutBy(car)) + (ok ? "" : "; verdict: SETUP");
            }
            if (HsgGone(sHsgSniffer) || sHsgThings.Count < 2 || sHsgThings[0].HasBeenDestroyed || sHsgThings[1].HasBeenDestroyed) return "make first; verdict: SETUP";
            bool on = ShortcutOn("horsesniff");
            if (what == "force")
            {
                sHsgSniffer.SetPosition(sHsgStand);
                if (sHsgRadius == null) sHsgRadius = sHsgRadiusF.GetValue(null);
                float need = Math.Max((sHsgThings[0].Position - sHsgStand).Length(), (sHsgThings[1].Position - sHsgStand).Length()) + 0.4f;
                sHsgRadiusF.SetValue(null, need);
                GameObject[] all = HsgAround(sHsgSniffer);
                bool car = HsgBeside(sHsgSniffer, sHsgThings[0]), chair = HsgBeside(sHsgSniffer, sHsgThings[1]);
                string premise = "way to the hemmed-in pickup " + car + ", to the chair " + chair + ", things in reach " + all.Length;
                List<GameObject> drawn = HsgDrawn(sHsgSniffer);
                premise += ", the game draws from " + drawn.Count;
                foreach (GameObject o in drawn) if (Array.IndexOf(all, o) < 0) premise += " +" + o.GetType().Name + (o.InUse ? " in use" : "");
                if (car || !chair || Array.IndexOf(all, sHsgThings[0]) < 0 || Array.IndexOf(all, sHsgThings[1]) < 0) return premise + "; verdict: SETUP";
                if (all.Length > 6 || drawn.Count > 10) return premise + ", too many for the draw; verdict: SETUP";
                HsgZero(kHsgSniff);
                sHsgAll = drawn.Count;
                sHsgFailedAt = "";
                sHsgGiven = sHsgIdeas = sHsgGood = sHsgFailed = sHsgFailedShut = sHsgCut = sHsgBig = sHsgBigFailed = 0;
                return premise + ", idea given " + HsgIdea();
            }
            if (what != "look" || sHsgOrder == null) return "force first; verdict: SETUP";
            if (HsgQueued(sHsgSniffer, sHsgOrder)) return "an idea is running; verdict: WAIT";
            string r = "ideas at the hemmed-in pickup " + sHsgBig + ", failed there " + sHsgBigFailed + ", pickup left out " + sHsgCut + ", ended well " + sHsgGood + ", failed " + sHsgFailed + (sHsgFailed > 0 ? " (last at " + sHsgFailedAt + ", without a way " + sHsgFailedShut + ")" : "")
                + ", ideas " + sHsgIdeas + ", given " + sHsgGiven;
            if (!on && sHsgBigFailed > 0) return r + (PatchCounters()[kHsgSniff] > 0 ? "; verdict: BROKEN" : ", but a way was there afterwards; verdict: SETUP");
            if (!on && sHsgBig >= 3) return r + "; verdict: NOBUG";  // three times there and never a failure
            if (on && (sHsgBig > 0 || sHsgFailedShut > 0)) return r + "; verdict: WRONG";
            if (on && sHsgCut > 0 && sHsgGood > 0 && sHsgIdeas >= 4) return r + "; verdict: FIXED";
            // The game draws evenly: with n things the pickup is missed in 3n ideas about once in 20 tests at most, with four or fewer in 14 ideas once in 50.
            if (sHsgGiven >= Math.Max(14, 3 * sHsgAll))
                return r + (!on ? ", the pickup was drawn too seldom; verdict: SETUP"
                    : sHsgCut == 0 ? ", the pickup was never drawn; verdict: SETUP" : "; verdict: WRONG");
            if (!HsgIdea()) return r + ", the next idea was refused; verdict: SETUP";
            return r + "; verdict: WAIT";
        }

        public static object HorseSniffCheck(string what) { return HsgCheck("horsesniff", what, kHsgSniff, HsgSniffStep); }
    }
}
