using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of HomeAndName.cs (docs/12771). Each makes a family of three of its own ("make"), does everything in one step ("force") and takes them away ("clean").
    // SIMULATED for roomiestays: no trip. The name of the town is made up for the one call (the game's own GameUtils.CheatOverrideCurrentWorld), and GameStates.ReturnFromVacationWorld
    // is called with the switch of this check that stops before EA's body, so nobody travels. SIMULATED for showname: the shows are not watched, the reviews are put on the
    // journalist's list as ShowVenue.AttendShow.Run does it, for places of the town that need not be race tracks. The menu is the game's own.
    public static partial class Fixes
    {
        delegate string HnmStep();

        static readonly List<SimDescription> sHnmMade = new List<SimDescription>();
        static readonly FieldInfo sHnmLevel = typeof(Career).GetField("mCurLevel", kHnmAll);
        static string sHnmSaid = "", sHnmAsked = "";
        static bool sHnmBusy;

        static object HnmCheck(string sw, string what, int slot, HnmStep force)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sHnmBusy) return head + "running";
            if (what != "result" && sHnmSaid.Length > 0 && sHnmAsked == key) return head + sHnmSaid;  // asked again: the same answer
            if (what == "result")
            {
                int[] c = PatchCounters();
                string line = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(line);
                return line;
            }
            sHnmBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { HnmRun(head, key, what, slot, force); }
                finally { sHnmBusy = false; }
            }));
            return head + "running";
        }

        static void HnmRun(string head, string key, string what, int slot, HnmStep force)
        {
            string said;
            try
            {
                if (what == "clean") said = HnmClean();
                else if (what == "make") { HnmClean(); said = HnmMake(); }
                else if (what != "force") said = "unknown step";
                else if (!HnmThere()) said = "three test Sims False; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0;
                    said = force();
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { said = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            sHnmSaid = said;
            sHnmAsked = key;
            DiagLine(head + said);
        }

        static bool HnmThere()
        {
            if (sHnmMade.Count != 3) return false;
            foreach (SimDescription d in sHnmMade) if (d.CreatedSim == null || d.CreatedSim.HasBeenDestroyed || d.Household == null) return false;
            return true;
        }

        static string HnmMake()
        {
            Sim me = Sim.ActiveActor;
            if (me == null || me.LotHome == null) return "ready False: no selected Sim with a home";
            Household h = Household.Create();
            h.Name = "Hnmtest";
            string[] names = { "Roomie", "Forgood", "Writer" };
            for (int i = 0; i < 3; i++) HnmPerson(h, names[i], me.LotHome);
            return "ready " + HnmThere();
        }

        static void HnmPerson(Household h, string first, Lot lot)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Hnmtest";
            h.Add(d);
            sHnmMade.Add(d);
            Sim s = d.Instantiate(lot);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
        }

        static string HnmClean()
        {
            int n = sHnmMade.Count;
            string bad = "";
            foreach (SimDescription d in new List<SimDescription>(sHnmMade)) bad += HnmTake(d);
            sHnmMade.Clear();
            sHnmHold = false;
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static string HnmTake(SimDescription d)
        {
            try
            {
                Sim s = d.CreatedSim;
                ulong id = d.SimDescriptionId;
                MovedSims().Remove(d.FirstName + " " + d.LastName);
                if (d.Household != null) d.Household.Remove(d);
                if (s != null && !s.HasBeenDestroyed) s.Destroy();
                d.Dispose();
                MiniSimDescription.RemoveMSD(id);
                return "";
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return " " + d.FirstName + " " + e.GetType().Name; }
        }

        // ---- roomiestays ----

        static bool HnmInstalled()
        {
            MethodInfo m = typeof(GameStates).GetMethod("ReturnFromVacationWorld", kHnmAll, null, Type.EmptyTypes, null);
            List<Type> on;
            return m != null && sHooksOn.TryGetValue(m.MethodHandle.Value, out on) && on.Contains(typeof(HnmHomeHook));
        }

        // The start of the way home from "world". The hook stops before EA's body.
        static void HnmGoHome(WorldName world)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            sHnmHold = true;
            GameUtils.CheatOverrideCurrentWorld = world;
            try { GameStates.ReturnFromVacationWorld(); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; sHnmHold = false; }
        }

        // partytripend (TripEdges.cs), where it is installed, hooks the same method outside ours and ends a party of the family that goes home. Its listener on
        // GameStates.TravelComplete stays after the check; without notes it has nothing to do, and it takes itself off at the next trip.
        static bool HnmHosts(Household h)
        {
            foreach (HouseParty p in Situation.GetSituations<HouseParty>()) if (p != null && p.Host != null && p.Host.Household == h) return true;
            return false;
        }

        static bool HnmOffered(Household h, WorldName world)
        {
            WorldName was = GameUtils.CheatOverrideCurrentWorld;
            GameUtils.CheatOverrideCurrentWorld = world;
            try { return RoommateManager.CanControlRoommateServices(h); }
            finally { GameUtils.CheatOverrideCurrentWorld = was; }
        }

        static bool HnmMember(Household h, SimDescription d) { return d.Household == h && h.Contains(d); }

        static string HnmRoomieForce()
        {
            Sim me = Sim.ActiveActor;
            Household h = me == null ? null : me.Household;
            RoommateManager rm = Household.RoommateManager;
            if (!HnmInstalled()) return "hook on the way home installed False; verdict: SETUP";  // without it the call would really travel
            if (h == null || h.LotHome == null || rm == null) return "played family with a home False; verdict: SETUP";
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "University Life installed False; verdict: SETUP";
            if (GameStates.IsTravelling || GameUtils.IsAnyTravelBasedWorld()) return "at home False; verdict: SETUP";
            if (HnmHosts(h)) return "the family gives a party, which the way home would end; verdict: SETUP";
            if (rm.AcceptingRoommates) return "the family looks for roommates already; verdict: SETUP";
            foreach (SimDescription d in h.AllSimDescriptions) if (rm.IsNPCRoommate(d)) return "the family has a roommate of its own; verdict: SETUP";
            int max = rm.MaxNumRoommates;
            RoommateManager.RoommateTypes type = rm.RoommateType;
            bool party = rm.mHasThrownWelcomeParty;
            try { return HnmRoomieRun(me, h, rm); }
            finally
            {
                HnmOut(h, rm, sHnmMade[0]);
                HnmOut(h, rm, sHnmMade[1]);
                rm.StopAcceptingRoommates(false);
                rm.SetMaxRoommateNumber(max);
                rm.SetRoommateType(type);
                rm.mHasThrownWelcomeParty = party;
            }
        }

        static void HnmOut(Household h, RoommateManager rm, SimDescription d)
        {
            if (rm.IsNPCRoommate(d)) rm.KickRoommate(d);
            else if (HnmMember(h, d)) { h.Remove(d); sHnmMade[2].Household.Add(d); }
        }

        static string HnmRoomieRun(Sim me, Household h, RoommateManager rm)
        {
            SimDescription a = sHnmMade[0], b = sHnmMade[1];
            int family = h.AllSimDescriptions.Count;
            string said = "";
            rm.StartAcceptingRoommates(2, h);
            // The one who stays for good came the same way and was then taken into the family, as EA does it after a wedding.
            bool came = rm.AddRoommate(b, h);
            rm.MakeRoommateSelectable(b);
            came = came && HnmMember(h, b) && !b.IsNeverSelectable && !rm.IsNPCRoommate(b);
            came = rm.AddRoommate(a, h) && came && HnmMember(h, a) && a.IsNeverSelectable && rm.IsNPCRoommate(a);
            said += "a roommate and one taken in for good in the family " + came;
            if (!came) return said + "; verdict: SETUP";
            bool offer = HnmOffered(h, WorldName.FutureWorld);
            said += "; order offered in Oasis Landing " + offer + ", in China " + HnmOffered(h, WorldName.China);

            HnmGoHome(WorldName.University);
            bool uni = HnmMember(h, a) && rm.IsNPCRoommate(a) && a.IsNeverSelectable && rm.AcceptingRoommates;
            said += "; from the university left to the game " + uni;

            HnmGoHome(WorldName.FutureWorld);
            bool still = HnmMember(h, a) && rm.IsNPCRoommate(a) && a.IsNeverSelectable;
            Relationship r = Relationship.Get(me.SimDescription, a, false);
            bool clean = !HnmMember(h, a) && !rm.IsNPCRoommate(a) && !a.IsNeverSelectable && a.Household != null && !rm.AcceptingRoommates && (r == null || !r.Roommates);
            said += "; from Oasis Landing: goes along " + still + ", stays behind in a household of the town " + clean;

            bool again = true;
            if (!still)
            {
                rm.StartAcceptingRoommates(2, h);
                again = rm.AddRoommate(a, h) && HnmMember(h, a);
            }
            HnmGoHome(WorldName.China);
            bool still2 = HnmMember(h, a) && rm.IsNPCRoommate(a);
            said += "; from China: a roommate again " + again + ", goes along " + still2;

            int now = h.AllSimDescriptions.Count - (HnmMember(h, a) ? 1 : 0) - (HnmMember(h, b) ? 1 : 0);
            bool good = HnmMember(h, b) && !b.IsNeverSelectable && now == family && me.Household == h;
            said += "; the one taken in for good and the family itself go home " + good;
            return said + "; verdict: " + (!offer || !again ? "SETUP" : !uni || !good ? "WRONG" : still && still2 ? "BROKEN" : clean && !still2 ? "FIXED" : "WRONG");
        }

        public static object RoomieStaysCheck(string what) { return HnmCheck("roomiestays", what, kHnmRoomie, HnmRoomieForce); }

        // ---- showname ----

        static CareerLevel HnmReviewLevel(Career job)
        {
            foreach (Dictionary<int, CareerLevel> branch in job.CareerLevels.Values)
                foreach (CareerLevel level in branch.Values)
                    foreach (PerfMetric m in level.Metrics)
                        if (m is Journalism.MetricStoriesAndReviews) return level;
            return null;
        }

        static Journalism HnmHire(Sim s)
        {
            Career job = CareerManager.GetStaticCareer(OccupationNames.Journalism);
            if (job == null || job.Locations.Count == 0) return null;
            AcquireOccupationParameters p = new AcquireOccupationParameters(job.Locations[0], false, false);
            p.ForceAutomaticChange = true;
            s.SimDescription.AcquireOccupation(p);
            Journalism mine = s.Occupation as Journalism;
            if (mine == null || sHnmLevel == null) return mine;
            CareerLevel level = HnmReviewLevel(mine);
            if (level != null) sHnmLevel.SetValue(mine, level);
            return mine;
        }

        // A computer with a chair, at home first. Only its menu is read, nobody goes there.
        static Computer HnmComputer(Sim s, Lot home)
        {
            foreach (Computer c in home.GetObjects<Computer>()) if (HnmUsable(c, s)) return c;
            foreach (Computer c in Sims3.Gameplay.Queries.GetObjects<Computer>()) if (HnmUsable(c, s)) return c;
            return null;
        }

        static bool HnmUsable(Computer c, Sim s) { return !c.InInventory && c.IsComputerUsable(s, true, false, false); }

        // Places with names of their own: the real race track, observatory and bot arena where the town has them, then others.
        static List<RabbitHole> HnmVenues()
        {
            List<RabbitHole> found = new List<RabbitHole>();
            List<string> names = new List<string>();
            RabbitHole[] all = Sims3.Gameplay.Queries.GetObjects<RabbitHole>();
            for (int turn = 0; turn < 2; turn++)
                foreach (RabbitHole r in all)
                {
                    if ((turn == 0) != (r is EquestrianCenter || r is StellarObservatory || r is ServoBotArena)) continue;
                    string n = r.CatalogName;
                    if (string.IsNullOrEmpty(n) || n == kHnmStars || names.Contains(n)) continue;
                    names.Add(n);
                    found.Add(r);
                }
            return found;
        }

        static string HnmNameForce()
        {
            Sim me = Sim.ActiveActor, s = sHnmMade[2].CreatedSim;
            if (me == null || me.LotHome == null) return "played family with a home False; verdict: SETUP";
            Journalism job = HnmHire(s);
            if (job == null) return "journalist False; verdict: SETUP";
            if (!job.CanInterview()) return "journalist True, level with reviews False; verdict: SETUP";
            Computer pc = HnmComputer(s, me.LotHome);
            if (pc == null) return "journalist True, computer with a chair in this town False; verdict: SETUP";
            List<RabbitHole> at = HnmVenues();
            if (at.Count < 2) return "journalist True, computer True, two places with names False; verdict: SETUP";

            ShowVenue.ShowTypes[] shows = { ShowVenue.ShowTypes.kEquestrianCenterRace, ShowVenue.ShowTypes.kEquestrianCenterRace, ShowVenue.ShowTypes.kPlanetariumShow, ShowVenue.ShowTypes.kBotCompetition,
                ShowVenue.ShowTypes.kPsychicConvention, ShowVenue.ShowTypes.kGameConvention,
                ShowVenue.ShowTypes.kMovie, ShowVenue.ShowTypes.kPlay, ShowVenue.ShowTypes.kSymphony, ShowVenue.ShowTypes.kConcert, ShowVenue.ShowTypes.kStadiumGame, ShowVenue.ShowTypes.kNoShow };
            const int known = 6;  // from here on EA has a name
            List<string> want = new List<string>();
            job.RabbitHolesReviewed.Clear();
            for (int i = 0; i < shows.Length; i++)
            {
                RabbitHole place = at[i % at.Count];
                job.RabbitHolesReviewed.Add(new Journalism.ReviewedRabbitHole(place, shows[i]));
                want.Add(i < known ? place.CatalogName : job.GetLocalizedEventName(shows[i]));
            }
            List<InteractionObjectPair> menu = new List<InteractionObjectPair>();
            InteractionDefinition def = Computer.WriteRabbitHoleReview.Singleton;
            def.AddInteractions(new InteractionObjectPair(def, pc), s, menu);
            job.RabbitHolesReviewed.Clear();

            int stars = 0, named = 0, same = 0;
            string show = "";
            for (int i = 0; i < menu.Count && i < 2 * shows.Length; i++)  // good and bad review of each, in the order of the list
            {
                string n = menu[i].InteractionDefinition.GetInteractionName(s, pc, menu[i]);
                if (i / 2 >= known) { if (n == want[i / 2]) same++; }
                else if (n == kHnmStars) stars++;
                else if (n == want[i / 2]) named++;
                if (i % 2 == 0 && i / 2 <= known) show += (i == 0 ? "" : " | ") + n;
            }
            bool all = menu.Count == 2 * shows.Length;
            return "journalist True, computer True, places " + at.Count + "; menu entries " + menu.Count + ", with three stars " + stars + ", with the name of the place " + named + ", other names as the game has them "
                + same + " of 12 (" + show + "); verdict: " + (!all ? "SETUP" : same != 12 ? "WRONG" : stars == 2 * known ? "BROKEN" : named == 2 * known ? (ShortcutOn("showname") ? "FIXED" : "NOBUG") : "WRONG");
        }

        public static object ShowNameCheck(string what) { return HnmCheck("showname", what, kHnmName, HnmNameForce); }
    }
}
