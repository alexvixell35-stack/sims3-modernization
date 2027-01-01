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
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of Outings.cs (docs/12735). Real: EA's own start of the building and its score for a townsperson, EA's whole trip up to the dog walk, EA's
    // practice fight up to the meeting spot, a horse's failed way. Forced: the Sims (an unplayed family of their own, without free will), the building (outside the
    // world), the competition, the chances of taking the dog along, a place without a way. All of it is taken away again.
    public static partial class Fixes
    {
        delegate string OtgStep(string what, Sim me);
        delegate void OtgDo();

        static Household sOtgHome;
        static readonly List<SimDescription> sOtgMade = new List<SimDescription>();
        static Sim sOtgA, sOtgB, sOtgPet;
        static InteractionInstance sOtgOrder;
        static string sOtgSaid, sOtgSaidFor;  // a verdict once given is given again until the next other word

        static object OtgCheck(string sw, string what, int slot, OtgStep step)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { sOtgSaid = null; OtgAway(); line += "taken away"; }
                else if (me == null || me.LotHome == null) line += "no selected Sim with a home; verdict: SETUP";
                else if (sOtgSaid != null && sOtgSaidFor == sw + what) return sOtgSaid;
                else
                {
                    sOtgSaid = null;
                    line += step(what, me);
                    // every step that may be polled gives its answer again, also the set-up ones: a second order would spoil the first
                    if (line.IndexOf("verdict: SETUP", StringComparison.Ordinal) < 0 && line.IndexOf("not yet", StringComparison.Ordinal) < 0) { sOtgSaid = line; sOtgSaidFor = sw + what; }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        static void OtgZero(int slot) { int[] c = PatchCounters(); for (int i = 0; i < 4; i++) c[slot + i] = 0; }

        static string OtgVerdict(string sw, int slot, bool bad, bool good)
        {
            int[] c = PatchCounters();
            return "; verdict: " + (c[slot + 2] != 0 ? "WRONG" : bad && !ShortcutOn(sw) && c[slot] > 0 && c[slot + 1] == 0 ? "BROKEN"
                : good && ShortcutOn(sw) && c[slot + 1] > 0 && c[slot] == 0 ? "FIXED" : "WRONG");
        }

        // A free place outside near this one.
        static bool OtgPut(Sim s, Vector3 from, float radius)
        {
            from.y = World.GetTerrainHeight(from.x, from.z);
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(from);
            f.RequiredRoomID = 0;
            f.MaximumSearchRadius = radius;
            Vector3 pos, fwd;
            if (!World.FindGoodLocation(s.ObjectId, f, out pos, out fwd)) return false;
            s.SetPosition(pos);
            s.SetForward(fwd);
            return true;
        }

        static Sim OtgMake(Sim me, CASAgeGenderFlags species, string name)
        {
            SimDescription d = species == CASAgeGenderFlags.Human ? Genetics.MakeSim(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, species);
            if (d == null) return null;
            if (sOtgHome == null) { sOtgHome = Household.Create(); sOtgHome.Name = "Outing"; }
            d.FirstName = name; d.LastName = "Outing";
            sOtgHome.Add(d);
            sOtgMade.Add(d);
            Sim s = d.Instantiate(me.LotHome.EntryPoint());
            if (s == null) return null;
            s.Autonomy.IncrementAutonomyDisabled();
            s.Motives.MaxEverything();
            return OtgPut(s, me.LotHome.EntryPoint(), 20f) ? s : null;
        }

        static void OtgAway()
        {
            OtgChances(false);
            OtgUnwall();
            if (sOtgVenue != null && !sOtgVenue.HasBeenDestroyed)
            {
                OtgShowEnds();
                Autonomy.RemovePublicMetaObject(sOtgVenue);
                sOtgVenue.Destroy();
            }
            sOtgVenue = null;
            foreach (SimDescription d in sOtgMade)
            {
                Sim s = d.CreatedSim;
                if (s != null && !s.HasBeenDestroyed)
                {
                    s.InteractionQueue.CancelAllInteractions();
                    GroupingSituation.RemoveSimFromGroupSituation(s);
                    s.UnParent();
                    s.Destroy();
                }
                if (d.Household != null) d.Household.Remove(d);
                d.Dispose(true, false, false);
            }
            sOtgMade.Clear();
            sOtgHome = null;  // the last one takes the family with it
            sOtgA = sOtgB = sOtgPet = null;
            sOtgOrder = null;
            sOtgFar.Clear();
        }

        // On this lot, where there is room for her: a building wants nobody who stands on the same lot as itself (here the world's).
        static bool OtgOnLot(Sim s, Lot lot)
        {
            Vector3 from = lot.EntryPoint();
            for (int ring = 1; ring < 30; ring++)
                for (int k = 0; k < 16; k++)
                {
                    Vector3 v = new Vector3(from.x + ring * (float)Math.Cos(k * Math.PI / 8), 0f, from.z + ring * (float)Math.Sin(k * Math.PI / 8));
                    if (LotManager.GetLotAtPoint(v) != lot) continue;
                    v.y = World.GetTerrainHeight(v.x, v.z);
                    if (!World.TestObjectPlacement(s.ObjectId, TestObjectPlacementBooleans.Routable, v)) continue;
                    s.SetPosition(v);
                    return true;
                }
            return false;
        }

        static bool OtgIdle(Sim s) { return s.CurrentInteraction == null && s.InteractionQueue.Count == 0; }

        static bool OtgThere(Sim s) { return s != null && !s.HasBeenDestroyed; }
        static bool OtgWaits(Sim s) { return s.InteractionQueue.HasInteraction(sOtgOrder); }

        // ---- horseshowvisit: make, force, clean -----------------------------------------------------------------------------

        static EquestrianCenter sOtgVenue;

        // The building's script on another thing, out of the world: nobody walks there in this check.
        static void OtgBuilding()
        {
            IGameObject o = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson", ProductVersion.BaseGame, "Sims3.Gameplay.Objects.RabbitHoles.EquestrianCenter", null);
            sOtgVenue = o as EquestrianCenter;
            if (sOtgVenue == null && o != null) o.Destroy();
        }

        // What EA's offer of the theatre would be worth to her at this building, whether it is in the list or not.
        static float OtgWould(Sim s, InteractionObjectPair offer)
        {
            return offer.Tradeoff == null ? 0f : offer.TestAndCalculateScore(s.Autonomy, AutonomySearchType.Autonomy, s.Autonomy.GetInteractionFlagsForCurrentSearch());
        }

        static bool OtgShown() { return typeof(EquestrianCenter).GetField("mShowType", kInstAll).GetValue(sOtgVenue).ToString() != "kNoShow"; }

        static void OtgShowEnds()
        {
            typeof(EquestrianCenter).GetField("mPlayerHasParticipatedAndWon", kInstAll).SetValue(sOtgVenue, true);  // no story in the newspaper
            sOtgVenue.EndCompetition();
        }

        // EA's loop over the offers of a public place, for one townsperson.
        static float OtgWish(Sim s)
        {
            float best = 0f;
            foreach (object o in sOtgVenue.MetaAds) best = Math.Max(best, OtgWould(s, (InteractionObjectPair)o));
            return best;
        }

        static string OtgShowStep(string what, Sim me)
        {
            if (what == "make")
            {
                OtgAway();
                OtgZero(kOtgShow);
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
                sOtgA = OtgMake(me, CASAgeGenderFlags.Human, "Hanna");
                bool stands = sOtgA != null && OtgOnLot(sOtgA, me.LotHome);
                OtgBuilding();
                return "townsperson ready " + stands + ", Equestrian Center ready " + (sOtgVenue != null) + " (script only)";
            }
            if (what != "force") return "make|force|result|clean";
            if (!OtgThere(sOtgA) || sOtgVenue == null || sOtgVenue.HasBeenDestroyed) return "no Sim or no building; verdict: SETUP";
            if (MetaAutonomyManager.GetTuning(sOtgVenue.GetMetaAutonomyVenueType()) == null) return "no row in the venue table; verdict: SETUP";
            if (sOtgVenue.RabbitHoleProxy == null || sOtgA.LotCurrent != me.LotHome || sOtgA.LotCurrent == sOtgVenue.RabbitHoleProxy.LotCurrent) return "she does not stand on the home lot, or the building does; verdict: SETUP";
            InteractionObjectPair offer = new InteractionObjectPair(ShowVenue.AutonomouslyAttendShow.Singleton, sOtgVenue);
            OtgZero(kOtgShow);
            typeof(RabbitHole).GetField("mRandomChanceThatChangesOnceADay", kInstAll).SetValue(sOtgVenue, 0f);  // the day's luck for a wish below one visitor
            sOtgVenue.MetaAds.Clear();  // as after a load: the list is not saved
            sOtgVenue.OnStartupRabbitHole();
            int first = OtgOffers(sOtgVenue);
            sOtgVenue.OnStartupRabbitHole();
            OtgLoaded(null, null);
            int again = OtgOffers(sOtgVenue);
            float before = OtgWish(sOtgA);
            sOtgVenue.ForceCompetition();
            bool open = sOtgVenue.IsShowHappening();
            float during = OtgWish(sOtgA), wanted = sOtgVenue.HowMuchItWantsSimToCome(sOtgA, SimClock.HoursPassedOfDay), could = OtgWould(sOtgA, offer);
            InteractionInstanceParameters ask = new InteractionInstanceParameters(offer, sOtgA, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
            GreyedOutTooltipCallback why = null;
            InteractionTestResult test = offer.InteractionDefinition.Test(ref ask, ref why);
            ((OtgDo)Bind(typeof(OtgDo), sOtgVenue, typeof(EquestrianCenter).GetMethod("CloseDoors", kInstAll)))();
            bool shut = !sOtgVenue.IsShowHappening() && OtgShown();
            float late = OtgWish(sOtgA), lateCould = OtgWould(sOtgA, offer);
            OtgShowEnds();
            if (!open || !shut) return "competition on " + open + ", doors closed during it " + shut + "; verdict: SETUP";
            if (wanted <= 0f || could <= 0f) return "even with the theatre's offer she would not come: the building wants her " + wanted + ", tuning found " + (offer.Tradeoff != null) + ", test " + test + ", worth " + could + "; verdict: SETUP";
            return "offers after a start " + first + ", after another one " + again + "; a townsperson wants to come: before the competition " + (before > 0f) + ", during it " + (during > 0f)
                + ", after the doors closed " + (late > 0f) + "; with an offer she would: during it True, after the doors closed " + (lateCould > 0f)
                + OtgVerdict("horseshowvisit", kOtgShow, first == 0 && again == 0 && during == 0f && lateCould > 0f, first == 1 && again == 1 && before == 0f && during > 0f && late == 0f && lateCould == 0f);
        }

        public static object HorseShowVisitCheck(string what) { return OtgCheck("horseshowvisit", what, kOtgShow, OtgShowStep); }

        // ---- dogwalkfar: make, near, nearlook, far, farlook, clean ------------------------------------------------------------

        static readonly FieldInfo sOtgPets = typeof(Lot).GetField("kChanceOfBringingPetsToCommunityLot", BindingFlags.Static | BindingFlags.NonPublic),
            sOtgPeople = typeof(Lot).GetField("kChanceOfBringingOtherPeopleToCommunityLot", BindingFlags.Static | BindingFlags.NonPublic),
            sOtgCars = typeof(Lot).GetField("kChanceOfGoingToCommunityLotByCar", BindingFlags.Static | BindingFlags.NonPublic);
        static object sOtgPetsWas, sOtgPeopleWas, sOtgCarsWas;
        static float sOtgWalkWas;
        static string sOtgNear, sOtgEnded;  // why a look found nothing to judge, said again when asked again

        // The dog always comes along, nobody else does, every such trip may become a walk, and the draw for the car is lost; until the look.
        static void OtgChances(bool force)
        {
            if (force && sOtgPetsWas == null)
            {
                sOtgPetsWas = sOtgPets.GetValue(null);
                sOtgPeopleWas = sOtgPeople.GetValue(null);
                sOtgWalkWas = Sim.GoForWalkWithDog.kChanceOfAutonomousDogWalk;
                sOtgCarsWas = sOtgCars.GetValue(null);
                sOtgCars.SetValue(null, 0f);
                sOtgPets.SetValue(null, 100f);
                sOtgPeople.SetValue(null, 0f);
                Sim.GoForWalkWithDog.kChanceOfAutonomousDogWalk = 1f;
            }
            else if (!force && sOtgPetsWas != null)
            {
                sOtgPets.SetValue(null, sOtgPetsWas);
                sOtgPeople.SetValue(null, sOtgPeopleWas);
                sOtgCars.SetValue(null, sOtgCarsWas);
                Sim.GoForWalkWithDog.kChanceOfAutonomousDogWalk = sOtgWalkWas;
                sOtgPetsWas = null;
            }
        }

        // A park or beach at this distance from her, after she and the dog were put there.
        static string OtgTrip(Sim me, float least, float most)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (!l.IsCommunityLot || l.IsWorldLot || !((ICollection<CommercialLotSubType>)Sim.GoForWalkWithDog.kAcceptableCommercialLotSubTypes).Contains(l.CommercialLotSubType)) continue;
                MetaAutonomyTuning t = MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType());
                if (t == null || !t.AllowSimToFollow(sOtgPet) || l.FindFrontDoor() != null) continue;  // without a front door the way is planned where the car is drawn
                float aim = (least + most) / 2f;
                for (int k = 0; k < 16; k++)
                {
                    Vector3 v = l.EntryPoint() + new Vector3(aim * (float)Math.Cos(k * Math.PI / 8), 0f, aim * (float)Math.Sin(k * Math.PI / 8));
                    if (!OtgPut(sOtgA, v, 15f) || !OtgPut(sOtgPet, sOtgA.Position, 10f)) continue;
                    float way = (l.EntryPoint() - sOtgA.Position).Length();
                    if (way < least || way > most || sOtgA.LotCurrent == l || sOtgA.LotCurrent != sOtgPet.LotCurrent) continue;
                    OtgChances(true);
                    sOtgEnded = null;
                    sOtgOrder = VisitCommunityLot.Singleton.CreateInstance(l, sOtgA, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                    return "trip of " + (int)way + " m to " + l.CommercialLotSubType + " begun " + sOtgA.InteractionQueue.Add(sOtgOrder);
                }
            }
            return "no park or beach without a front door that dogs may visit, or no free ground " + least + " to " + most + " m from one; verdict: SETUP";
        }

        // A walk with the dog to this lot? It begins with showing the leash, an action of its own that holds the walk until it is done.
        static bool OtgWalks(InteractionInstance i, Lot to)
        {
            Sim.ShakeLeash leash = i as Sim.ShakeLeash;
            Sim.GoForWalkWithDog walk = (leash == null ? i : leash.WalkDogInteraction) as Sim.GoForWalkWithDog;
            return walk != null && walk.TargetLot == to;
        }

        // "on foot", "a trip" with the dog and the car, "alone", or null while it has not been decided
        static string OtgHow()
        {
            Lot to = (Lot)sOtgOrder.Target;
            if (OtgWalks(sOtgA.CurrentInteraction, to)) return "on foot";
            foreach (InteractionInstance i in sOtgA.InteractionQueue.InteractionList) if (OtgWalks(i, to)) return "on foot";
            List<Sim> with = sOtgCompany.GetValue(sOtgOrder) as List<Sim>;
            if (sOtgA.CurrentInteraction == sOtgOrder && with != null)
            {
                if (!with.Contains(sOtgPet)) return "alone";
                return sOtgA.IsRouting ? "a trip, dogs along 1, by car allowed " + (PatchCounters()[kOtgDog + 3] > 0) : null;
            }
            return OtgIdle(sOtgA) ? "over" : null;
        }

        static string OtgDogStep(string what, Sim me)
        {
            if (what == "make")
            {
                OtgAway();
                OtgZero(kOtgDog);
                sOtgNear = sOtgEnded = null;
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
                sOtgA = OtgMake(me, CASAgeGenderFlags.Human, "Dora");
                sOtgPet = OtgMake(me, CASAgeGenderFlags.Dog, "Wilma");
                return "woman with a dog ready " + (sOtgA != null && sOtgPet != null);
            }
            if (!OtgThere(sOtgA) || !OtgThere(sOtgPet)) return "no Sim or no dog; verdict: SETUP";
            if (what == "near") return OtgTrip(me, 120f, 220f);
            if (what == "far")
            {
                if (sOtgNear == null) return "nobody looked at the near trip; verdict: SETUP";
                if (!OtgIdle(sOtgA) || !OtgIdle(sOtgPet)) return "the near trip is not yet at an end";
                OtgZero(kOtgDog);
                return OtgTrip(me, 340f, 500f);
            }
            if (what != "nearlook" && what != "farlook") return "make|near|nearlook|far|farlook|result|clean";
            if (sOtgEnded != null) return sOtgEnded;
            if (sOtgOrder == null) return "no trip was begun; verdict: SETUP";
            string how = OtgHow();
            if (how == null) return "the trip has not yet begun";
            OtgChances(false);
            sOtgA.SetObjectToReset();  // a cancel does not do: after the leash the walk is pushed again whatever happened
            sOtgPet.SetObjectToReset();
            if (how == "over") return sOtgEnded = "the trip was over before the look; verdict: SETUP";
            if (how == "alone") return sOtgEnded = "the dog did not come along; verdict: SETUP";
            if (what == "nearlook") { sOtgNear = how; return "to the near park " + how; }
            return "to the near park " + (sOtgNear ?? "not looked") + ", to the far one " + how
                + OtgVerdict("dogwalkfar", kOtgDog, sOtgNear == "on foot" && how == "on foot", sOtgNear == "on foot" && how == "a trip, dogs along 1, by car allowed True");
        }

        public static object DogWalkFarCheck(string what) { return OtgCheck("dogwalkfar", what, kOtgDog, OtgDogStep); }

        // ---- wolfjig: make, start, look, clean ------------------------------------------------------------------------------

        static Vector3 sOtgStood;

        static string sOtgWhy;  // how many points fell out at which question, for the answer without a place

        // A place where she can stand but the jig for two has no room, and the game knows a better one nearby: on the home lot, else on
        // one of the next lots.
        static bool OtgTight(Sim s, Lot home)
        {
            SocialJigTwoPerson jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            if (jig == null) { sOtgWhy = "no jig"; return false; }
            int room = 0, her = 0, same = 0, lots = 0;
            try
            {
                jig.SetOpacity(0f, 0f);
                jig.SetForward(s.ForwardVector);
                jig.AddToWorld();
                List<Lot> where = new List<Lot>();
                foreach (Lot l in LotManager.AllLots) if (l != home && !l.IsWorldLot) where.Add(l);
                Vector3 h = home.EntryPoint();
                where.Sort(delegate(Lot a, Lot b) { return (a.EntryPoint() - h).LengthSqr().CompareTo((b.EntryPoint() - h).LengthSqr()); });
                where.Insert(0, home);
                foreach (Lot lot in where)
                {
                    if (++lots > 8) break;
                    Vector3 from = lot.EntryPoint(), away = s.Position;
                    for (int i = 0; i < 2401; i++)
                    {
                        Vector3 v = new Vector3(from.x + (i % 49) - 24, 0f, from.z + (i / 49) - 24);
                        if (LotManager.GetLotAtPoint(v) != lot) continue;
                        v.y = World.GetTerrainHeight(v.x, v.z);
                        jig.SetPosition(v);
                        if (World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, v)) { room++; continue; }
                        jig.SetPosition(away);  // the jig itself must not stand in her way
                        if (!World.TestObjectPlacement(s.ObjectId, TestObjectPlacementBooleans.Routable, v)) { her++; continue; }
                        jig.SetPosition(v);
                        Vector3 p = v, f = s.ForwardVector;
                        if (!GlobalFunctions.FindGoodLocationNearby(jig, ref p, ref f) || (p - v).Length() < 0.5f) { same++; continue; }
                        s.SetPosition(v);
                        sOtgStood = s.Position;
                        return true;
                    }
                }
                sOtgWhy = "room for two at " + room + " points, none for her at " + her + ", nothing better nearby at " + same;
                return false;
            }
            finally { jig.Destroy(); }
        }

        static readonly List<GameObject> sOtgWall = new List<GameObject>();
        static void OtgUnwall()
        {
            foreach (GameObject o in sOtgWall) if (o != null && !o.HasBeenDestroyed) o.Destroy();
            sOtgWall.Clear();
        }

        // No such place in reach: four things are put around a free point of the home lot, closer and closer, until she still fits between
        // them and the jig no longer does at any angle, while it has room a little further on. Taken away with the Sims.
        static bool OtgBox(Sim s, Lot home)
        {
            SocialJigTwoPerson jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            if (jig == null) return false;
            int open = 0, things = 0, fits = 0, her = 0, none = 0;
            try
            {
                jig.SetOpacity(0f, 0f);
                jig.SetForward(s.ForwardVector);
                jig.AddToWorld();
                Vector3 from = home.EntryPoint(), away = s.Position;
                for (int i = 0; i < 2401 && open < 12; i++)
                {
                    Vector3 v = new Vector3(from.x + (i % 49) - 24, 0f, from.z + (i / 49) - 24);
                    if (LotManager.GetLotAtPoint(v) != home) continue;
                    v.y = World.GetTerrainHeight(v.x, v.z);
                    jig.SetPosition(v);
                    if (!World.TestObjectPlacement(jig.ObjectId, TestObjectPlacementBooleans.Routable, v)) continue;
                    open++;
                    foreach (string name in new string[] { "tableBakeSale", "scrapPile", "WeatherStone", "magicGnomeSinger" })
                        for (float far = 1.6f; far > 0.5f; far -= 0.2f)
                        {
                            OtgUnwall();
                            jig.SetPosition(away);
                            for (int k = 0; k < 4; k++)
                            {
                                GameObject o = GlobalFunctions.CreateObjectOutOfWorld(name) as GameObject;
                                if (o == null || o is Sims3.Gameplay.Core.FailureObject) { if (o != null) o.Destroy(); break; }
                                sOtgWall.Add(o);
                                o.SetPosition(v + new Vector3(k == 0 ? far : k == 1 ? -far : 0f, 0f, k == 2 ? far : k == 3 ? -far : 0f));
                                o.SetForward(k < 2 ? new Vector3(1f, 0f, 0f) : new Vector3(0f, 0f, 1f));
                                o.AddToWorld();
                            }
                            if (sOtgWall.Count < 4) break;
                            things++;
                            if (!World.TestObjectPlacement(s.ObjectId, TestObjectPlacementBooleans.Routable, v)) { her++; continue; }
                            jig.SetPosition(v);
                            Vector3 p = v, f = s.ForwardVector;
                            if (!GlobalFunctions.FindGoodLocationNearby(jig, ref p, ref f)) { none++; continue; }
                            if ((p - v).Length() < 0.5f) { fits++; continue; }
                            s.SetPosition(v);
                            sOtgStood = s.Position;
                            return true;
                        }
                }
                sOtgWhy += "; boxed in " + things + " times at " + open + " free points: still room for two " + fits + ", none for her " + her + ", nothing nearby " + none;
                OtgUnwall();
                return false;
            }
            finally { jig.Destroy(); }
        }

        static string OtgWolfStep(string what, Sim me)
        {
            if (what == "make")
            {
                OtgAway();
                OtgZero(kOtgWolf);
                if (!GameUtils.IsInstalled(ProductVersion.EP7)) return "Supernatural is not installed; verdict: SETUP";
                sOtgA = OtgMake(me, CASAgeGenderFlags.Human, "Wanda");
                sOtgB = OtgMake(me, CASAgeGenderFlags.Human, "Lupa");
                if (sOtgA == null || sOtgB == null) return "no Sims; verdict: SETUP";
                foreach (Sim s in new Sim[] { sOtgA, sOtgB }) s.OccultManager.AddOccultType(Sims3.UI.Hud.OccultTypes.Werewolf, false, false, false);
                Relationship.Get(sOtgA, sOtgB, true).LTR.SetLiking(80f);
                return "two werewolves ready " + (sOtgA.SimDescription.IsWerewolf && sOtgB.SimDescription.IsWerewolf);
            }
            if (!OtgThere(sOtgA) || !OtgThere(sOtgB)) return "no Sims; verdict: SETUP";
            if (what == "start")
            {
                if (!OtgTight(sOtgA, me.LotHome) && !OtgBox(sOtgA, me.LotHome)) return "no narrow place on 8 lots (" + sOtgWhy + "); verdict: SETUP";
                OtgZero(kOtgWolf);
                sOtgSpot = sOtgStood;
                sOtgOrder = OccultWerewolf.PracticeFight.Singleton.CreateInstance(sOtgB, sOtgA, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                return "no room for two where she stands, fight ordered " + sOtgA.InteractionQueue.Add(sOtgOrder);
            }
            if (what != "look") return "make|start|look|result|clean";
            int[] c = PatchCounters();
            SocialJigTwoPerson jig = ((OccultWerewolf.PracticeFight)sOtgOrder).Jig;
            if (jig == null || c[kOtgWolf] + c[kOtgWolf + 1] + c[kOtgWolf + 2] == 0 || jig.HasBeenDestroyed)
                return OtgWaits(sOtgA) ? "the game has not yet looked for a place" : "the fight was over before the look, places found " + (c[kOtgWolf] + c[kOtgWolf + 1]) + "; verdict: SETUP";
            float moved = (jig.Position - sOtgStood).Length(), off = (jig.Position - sOtgSpot).Length(), way = (sOtgSpot - sOtgStood).Length();
            sOtgA.InteractionQueue.CancelAllInteractions();
            sOtgB.InteractionQueue.CancelAllInteractions();
            if (way < 0.3f) return "the free place is where she stands; verdict: SETUP";
            return "the free place is elsewhere True, the meeting spot is there " + (off < 0.1f) + ", still on the narrow place " + (moved < 0.1f)
                + OtgVerdict("wolfjig", kOtgWolf, moved < 0.1f, off < 0.1f);
        }

        public static object WolfJigCheck(string what) { return OtgCheck("wolfjig", what, kOtgWolf, OtgWolfStep); }

        // ---- horsereach: make, start, look, clean ---------------------------------------------------------------------------

        static readonly FieldInfo sOtgScored = typeof(Autonomy).GetField("mHasBeenScored", kInstAll), sOtgBest = typeof(Autonomy).GetField("mBestScores", kInstAll),
            sOtgSearch = typeof(Autonomy).GetField("mCurrentSearchType", kInstAll);

        // Does EA's own list of choices take "follow this person" in? It is made anew for the question.
        static bool OtgChooses(Sim horse, Sim person, AutonomySearchType how)
        {
            InteractionDefinition follow = (InteractionDefinition)typeof(Sim).GetNestedType("PetFollowSimAround", BindingFlags.NonPublic | BindingFlags.Public)
                .GetField("FollowSimSingleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
            Autonomy a = horse.Autonomy;
            object scored = sOtgScored.GetValue(a), best = sOtgBest.GetValue(a), search = sOtgSearch.GetValue(a);
            try
            {
                sOtgScored.SetValue(a, null);
                sOtgBest.SetValue(a, new BestScores());
                sOtgSearch.SetValue(a, how);
                a.CalculateScoreAndAddToCandidates(new InteractionObjectPair(follow, person));
                return sOtgScored.GetValue(a) != null;
            }
            finally
            {
                sOtgScored.SetValue(a, scored);
                sOtgBest.SetValue(a, best);
                sOtgSearch.SetValue(a, search);
            }
        }

        static bool OtgNoWayTo(Sim s, out Vector3 spot)
        {
            spot = s.Position;
            for (int i = 0; i < 48; i++)
            {
                float far = 100f + 60f * (i / 8);
                Vector3 v = new Vector3(s.Position.x + far * (float)Math.Cos(i * Math.PI / 4), 0f, s.Position.z + far * (float)Math.Sin(i * Math.PI / 4));
                v.y = World.GetTerrainHeight(v.x, v.z);
                Lot at = LotManager.GetLotAtPoint(v);
                if (at != null && !at.IsWorldLot) continue;  // on somebody's lot EA refuses a free choice before any way is planned
                Route r = s.CreateRoute();
                if (r.PlanToPointRadialRange(v, 1.2f, 2f).Succeeded()) continue;
                spot = v;
                return true;
            }
            return false;
        }

        static string OtgHorseStep(string what, Sim me)
        {
            if (what == "make")
            {
                OtgAway();
                OtgZero(kOtgHorse);
                if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed; verdict: SETUP";
                sOtgA = OtgMake(me, CASAgeGenderFlags.Human, "Petra");
                sOtgB = OtgMake(me, CASAgeGenderFlags.Human, "Gilda");
                sOtgPet = OtgMake(me, CASAgeGenderFlags.Horse, "Bramble");
                return "two women and a horse ready " + (sOtgA != null && sOtgB != null && sOtgPet != null);
            }
            if (!OtgThere(sOtgA) || !OtgThere(sOtgB) || !OtgThere(sOtgPet)) return "no Sims or no horse; verdict: SETUP";
            if (what == "start")
            {
                Vector3 spot;
                if (!OtgNoWayTo(sOtgPet, out spot)) return "the horse can walk everywhere; verdict: SETUP";
                sOtgFar.Clear();
                OtgZero(kOtgHorse);
                bool free = OtgChooses(sOtgPet, sOtgA, AutonomySearchType.Autonomy);
                sOtgA.SetPosition(spot);
                sOtgOrder = new Sim.PetFollow.Definition(1.2f, 2f, 60f, null, false, null).CreateInstance(sOtgA, sOtgPet, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                string test = sOtgOrder.Test() ? "" : " (the game's own test refuses it: lot of hers " + (sOtgA.LotCurrent == null ? "none" : sOtgA.LotCurrent.IsWorldLot ? "world" : "other") + ", room " + sOtgA.RoomId + ")";
                return "the horse may choose her before " + free + ", walk to her begun " + sOtgPet.InteractionQueue.Add(sOtgOrder) + test;
            }
            if (what != "look") return "make|start|look|result|clean";
            if (!sOtgFar.ContainsKey(OtgKey(sOtgPet, sOtgA)))
                return OtgWaits(sOtgPet) ? "the horse has not yet failed" : "the walk ended without a failed way; verdict: SETUP";
            sOtgPet.InteractionQueue.CancelAllInteractions();
            int cached = PatchCounters()[4830];  // reachcache (ReachCache.cs) is asked before this memory
            bool again = OtgChooses(sOtgPet, sOtgA, AutonomySearchType.Autonomy), other = OtgChooses(sOtgPet, sOtgB, AutonomySearchType.Autonomy),
                order = OtgChooses(sOtgPet, sOtgA, AutonomySearchType.Generic), person = OtgChooses(sOtgB, sOtgA, AutonomySearchType.Autonomy);
            if (!OtgPut(sOtgA, sOtgPet.Position, 20f)) return "no free ground beside the horse; verdict: SETUP";
            bool back = OtgChooses(sOtgPet, sOtgA, AutonomySearchType.Autonomy);
            if (PatchCounters()[4830] != cached) return "reachcache refused one of these choices first; verdict: SETUP";
            bool rest = other && order && person && back;
            return "no way to her True; chooses her again at once " + again + "; the other woman " + other + ", her when it is no free choice " + order + ", a person chooses her " + person + ", her when she came back " + back
                + OtgVerdict("horsereach", kOtgHorse, again && rest, !again && rest);
        }

        public static object HorseReachCheck(string what) { return OtgCheck("horsereach", what, kOtgHorse, OtgHorseStep); }
    }
}
