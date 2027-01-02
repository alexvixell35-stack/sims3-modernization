using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Hud;
using CheckResult = Sims3.Gameplay.DreamsAndPromises.ActiveNodeBase.CheckResult;

namespace Ts3Fixes
{
    // Harness check of TrueWishes.cs (docs/12749). "make" makes the test Sims, "force" runs the game's own test and judge of each wish, "clean" takes the Sims away.
    // The wishes are made from the game's own wish list and never given to a Sim. SIMULATED: the front door of the home lot belongs to the test neighbour for one step.
    public static partial class Fixes
    {
        delegate string TrwStep(string what);

        const uint kTrwVisitId = 2500784724u, kTrwJoinId = 3772114438u, kTrwChangeId = 2555079064u, kTrwMomId = 500827928u, kTrwDadId = 3411797287u;
        static readonly List<SimDescription> sTrwMade = new List<SimDescription>();
        static readonly List<Household> sTrwFamilies = new List<Household>();
        static string sTrwSaid = "", sTrwAsked = "";
        static bool sTrwBusy;
        static Event sTrwHeard;

        // "make", "force" and "clean" run in a task of their own, because making a Sim and taking a job may wait. Ask the same step again until the answer is there.
        static object TrwCheck(string sw, string what, int slot, TrwStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sTrwBusy) return head + "running";
            if (what != "result" && sTrwSaid.Length > 0 && sTrwAsked == key) return head + sTrwSaid;  // asked again: the same answer
            if (what != "result")
            {
                sTrwBusy = true;
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { TrwRun(head, key, what, slot, step); }
                    finally { sTrwBusy = false; }
                }));
                return head + "running";
            }
            return TrwRun(head, key, what, slot, step);
        }

        static string TrwRun(string head, string key, string what, int slot, TrwStep step)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else
                {
                    if (what == "make") TrwClean();
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    string r = what == "clean" ? TrwClean() : step(what);
                    sTrwSaid = r;
                    sTrwAsked = key;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ") + "; verdict: SETUP";
                if (what != "result") { sTrwSaid = f; sTrwAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        // A grown member of the played family whose home lot is theirs. Only asked, never changed.
        static Sim TrwOwner()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null) return null;
            foreach (Sim s in h.Sims)
                if (s != null && !s.HasBeenDestroyed && s.SimDescription.IsHuman && s.SimDescription.YoungAdultOrAbove && !s.SimDescription.IsDead && s.SimDescription.LotHome == h.LotHome) return s;  // not LotHomeId: that asks the mini description, which can be older than the move
            return null;
        }

        static SimDescription TrwPerson(Household h, CASAgeGenderFlags age, CASAgeGenderFlags sex, string first)
        {
            SimDescription d = Genetics.MakeSim(age, sex, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Trwish";
            d.Contactable = true;
            h.Add(d);
            sTrwMade.Add(d);
            return d;
        }

        static Household TrwFamily()
        {
            Household h = Household.Create();
            h.Name = "Trwish";
            sTrwFamilies.Add(h);
            return h;
        }

        static bool TrwBorn(SimDescription d, Lot at)
        {
            Sim s = d.Instantiate(at);
            if (s == null) return false;
            s.Autonomy.IncrementAutonomyDisabled();
            return true;
        }

        static string TrwClean()
        {
            string bad = "";
            int n = sTrwMade.Count;
            foreach (SimDescription d in sTrwMade)
                try
                {
                    Sim s = d.CreatedSim;
                    while (d.Genealogy.Parents.Count > 0) d.Genealogy.RemoveDirectRelation(d.Genealogy.Parents[0]);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null && !s.HasBeenDestroyed) s.Destroy();
                    TrwMates(d);
                    d.Dispose();  // else the town goes on ageing them
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sTrwMade.Clear();
            sTrwFamilies.Clear();
            sTrwSaid = ""; sTrwAsked = ""; sTrwHeard = null;
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // One wish of the game for this Sim, listening to nothing.
        static ActiveDreamNode TrwWish(Sim s, uint id, ActiveNodeBase.NodeSubject about)
        {
            SocialNodeInstance i = DreamsAndPromisesManager.CreateOneOffDreamInstance(id, 1, 0f, SocialNodeInstance.SocialAction.kActor);
            if (i == null) throw new InvalidOperationException("no wish " + id);
            ActiveDreamNode n = new ActiveDreamNode(s, i, null, false, about);
            n.IsOneOffNode = true;
            n.SetSubject(about);
            return n;
        }

        // The game's whole test of a wish, as at every offer and at the retest every two hours.
        static string TrwAsk(ActiveDreamNode n)
        {
            CheckResult r = n.RunCheckFunction();
            return r == CheckResult.kBecomeActive ? "offered" : r == CheckResult.kBecomeActiveButNonVisible ? "hidden" : r == CheckResult.kThrowAway ? "dropped" : r.ToString();
        }

        // ---- visithomewish -----------------------------------------------------------------------------------------------

        static ActiveDreamNode TrwVisit(Sim me, SimDescription who) { return TrwWish(me, kTrwVisitId, ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Sim, who)); }

        static bool TrwKnock(Sim me, SimDescription who, GameObject at) { return TrwVisit(me, who).RunStandaloneFeedbackFunction(new Event(EventTypeId.kVisitLot, me, at)); }

        // Somebody with a house whom the game offers a visit to. Only looked at.
        static SimDescription TrwHoused(Sim me)
        {
            foreach (Lot l in LotManager.AllLots)
            {
                if (l.Household == null || l.Household == me.Household || l.Household.LotHome != l) continue;
                foreach (SimDescription d in l.Household.SimDescriptions)
                    if (d.YoungAdultOrAbove && d.IsHuman && !d.IsDead && TrwAsk(TrwVisit(me, d)) == "offered") return d;
            }
            return null;
        }

        static string TrwHomeStep(string what)
        {
            if (what == "make")
            {
                TrwPerson(TrwFamily(), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, "Nora");
                TrwPerson(TrwFamily(), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Male, "Otto");
                return "ready " + (sTrwMade.Count == 2);
            }
            Sim me = TrwOwner();
            if (me == null) return "no grown Sim of the played family with a home lot; verdict: SETUP";
            if (sTrwMade.Count != 2) return "test Sims missing; verdict: SETUP";
            MiniHomeLotSync(me.Household);  // a family played for the first time has mini records without a home, and then everybody without a home "lives with them"
            SimDescription nora = sTrwMade[0], otto = sTrwMade[1], housed = TrwHoused(me);
            if (housed == null) return "nobody with a house is offered a visit; verdict: SETUP";
            if (nora.LotHome != null || nora.VirtualLotHome != null || otto.LotHome != null || otto.VirtualLotHome != null) return "the test Sims have a home already; verdict: SETUP";

            string homeless = TrwAsk(TrwVisit(me, nora));
            ActiveDreamNode kept = TrwVisit(me, nora);
            kept.PromiseDream();
            string promised = TrwAsk(kept);

            Lot lot = me.LotHome;
            FieldInfo data = typeof(Lot).GetField("mSavedData", kInstAll), map = data == null ? null : data.FieldType.GetField("mDoorsToVirtualResidentDictionary", kInstAll);
            Dictionary<ObjectGuid, object> doors = map == null ? null : map.GetValue(data.GetValue(lot)) as Dictionary<ObjectGuid, object>;
            if (doors == null) return "the list of apartment doors was not found; verdict: SETUP";
            Door door = null;
            foreach (Door d in lot.GetObjects<Door>())
                if (d.LotCurrent == lot && !doors.ContainsKey(d.ObjectId)) { door = d; break; }
            if (door == null) return "no door on the home lot; verdict: SETUP";

            string flat;
            bool hers, his, single, singleHis, none;
            try
            {
                nora.Household.SetVirtualLot(lot);
                flat = nora.VirtualLotHome == lot ? TrwAsk(TrwVisit(me, nora)) : "no apartment";
                none = TrwKnock(me, nora, door);
                doors[door.ObjectId] = nora.Household;
                hers = TrwKnock(me, nora, door);
                his = TrwKnock(me, otto, door);
                doors[door.ObjectId] = nora;
                single = TrwKnock(me, nora, door);
                singleHis = TrwKnock(me, otto, door);
            }
            finally
            {
                doors.Remove(door.ObjectId);
                nora.Household.SetVirtualLot(null);
            }
            bool house = TrwKnock(me, housed, housed.LotHome), wrong = TrwKnock(me, housed, lot);
            bool right = flat == "offered" && promised == "offered" && !none && !his && !singleHis && house && !wrong;
            return "visit to a Sim without a home " + homeless + ", promised before: " + promised + ", with an apartment " + flat + "; knock at her own door counts " + hers + ", at the door of her alone " + single
                + ", somebody else's door " + (none || his || singleHis) + "; visit to a house counts " + house + ", to the wrong house " + wrong
                + "; verdict: " + (!right ? "WRONG" : homeless == "offered" && !hers && !single ? "BROKEN" : homeless == "hidden" && hers && single ? "FIXED" : "WRONG");
        }

        // ---- careerwish --------------------------------------------------------------------------------------------------

        static ListenerAction TrwHear(Event e)
        {
            if (sTrwHeard == null) sTrwHeard = e;
            return ListenerAction.Keep;
        }

        // Runs EA's way into a job and keeps the event it sends about it.
        static string TrwHire(SimDescription d, CareerLocation work)
        {
            sTrwHeard = null;
            EventListener ear = EventTracker.AddListener(EventTypeId.kEventCareerHired, TrwHear, d.CreatedSim);
            try
            {
                if (work == null) return AcademicCareer.EnrollSimInAcademicCareer(d, AcademicDegreeNames.Business, 1u).ToString();
                AcquireOccupationParameters p = new AcquireOccupationParameters(work, false, false);
                p.ForceAutomaticChange = true;
                return d.AcquireOccupation(p).ToString();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return e.GetType().Name; }  // the event comes before the lessons are planned
            finally { EventTracker.RemoveListener(ear); }
        }

        // A student without fellow students has no list of them, and EA's AcademicCareer.RemoveStudent fails on that when the student leaves. Not what is tested here.
        static void TrwMates(SimDescription d)
        {
            if (d.Occupation is AcademicCareer && d.Occupation.Coworkers == null) d.Occupation.Coworkers = new List<SimDescription>();
        }

        static bool TrwTicks(Sim s, uint id, ActiveNodeBase.NodeSubject about) { return TrwWish(s, id, about).RunStandaloneFeedbackFunction(sTrwHeard); }

        static ActiveNodeBase.NodeSubject TrwJobSubject(OccupationNames job) { return ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Career, (ulong)job); }

        static string TrwWork(Sim s, OccupationNames named)
        {
            return "a career " + TrwTicks(s, kTrwJoinId, ActiveNodeBase.NodeSubject.Create()) + ", any career " + TrwTicks(s, kTrwJoinId, TrwJobSubject(OccupationNames.Undefined))
                + ", change jobs " + TrwTicks(s, kTrwChangeId, ActiveNodeBase.NodeSubject.Create()) + ", that named career " + TrwTicks(s, kTrwJoinId, TrwJobSubject(named));
        }

        static CareerLocation TrwWorkplace()
        {
            foreach (OccupationNames n in new OccupationNames[] { OccupationNames.Medical, OccupationNames.Business, OccupationNames.Political, OccupationNames.Culinary })
            {
                Career k = CareerManager.GetStaticCareer(n);
                if (k != null && k.Locations.Count > 0) return k.Locations[0];
            }
            return null;
        }

        static string TrwCareerStep(string what)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP9)) return "University Life is not installed; verdict: SETUP";
            if (what == "make")
            {
                Sim me = TrwOwner();
                if (me == null) return "no home lot; verdict: SETUP";
                return "ready " + TrwBorn(TrwPerson(TrwFamily(), CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, "Cora"), me.LotHome);
            }
            SimDescription d = sTrwMade.Count == 1 ? sTrwMade[0] : null;
            if (d == null || d.CreatedSim == null || d.CareerManager == null) return "test Sim missing; verdict: SETUP";
            if (d.Occupation != null) return "the test Sim has a job already; verdict: SETUP";
            try { return TrwCareerForce(d); }
            finally { if (d.Occupation != null) d.Occupation.LeaveJob(false, Career.LeaveJobReason.kTransfered); }  // here, because leaving a job may wait
        }

        static string TrwCareerForce(SimDescription d)
        {
            CareerLocation work = TrwWorkplace();
            if (work == null) return "no workplace in this town; verdict: SETUP";
            OccupationNames named = work.Career.Guid;

            string went = TrwHire(d, null);
            TrwMates(d);
            CareerEvent heard = sTrwHeard as CareerEvent;
            if (!(d.Occupation is AcademicCareer) || heard == null || heard.Guid != OccupationNames.AcademicCareer)
                return "enrolled " + went + ", student " + (d.Occupation is AcademicCareer) + ", event heard " + (heard != null) + "; verdict: SETUP";
            string school = TrwWork(d.CreatedSim, named);
            string hired = TrwHire(d, work);
            heard = sTrwHeard as CareerEvent;
            if (d.Occupation == null || d.Occupation.Guid != named || heard == null || heard.Guid != named) return "enrolled " + went + ", hired " + hired + ", event heard " + (heard != null) + "; verdict: SETUP";
            string job = TrwWork(d.CreatedSim, named);
            return "university fulfils: " + school + "; a real job afterwards fulfils: " + job + "; enrolled " + went
                + "; verdict: " + (job != "a career True, any career True, change jobs True, that named career True" ? "WRONG"
                    : school == "a career True, any career True, change jobs True, that named career False" ? "BROKEN"
                    : school == "a career False, any career False, change jobs False, that named career False" ? "FIXED" : "WRONG");
        }

        // ---- parentwish --------------------------------------------------------------------------------------------------

        static string TrwParentStep(string what)
        {
            if (what == "make")
            {
                Sim me = TrwOwner();
                if (me == null) return "no home lot; verdict: SETUP";
                Household h = TrwFamily();
                SimDescription kid = TrwPerson(h, CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, "Kim"), mom = TrwPerson(h, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, "Mona"),
                    dad = TrwPerson(h, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, "Dan");
                TrwPerson(h, CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, "Mia");
                mom.Genealogy.AddChild(kid.Genealogy);  // before they have bodies, so no birth is celebrated
                dad.Genealogy.AddChild(kid.Genealogy);
                bool born = TrwBorn(mom, me.LotHome);
                return "ready " + (TrwBorn(kid, me.LotHome) && born && kid.Genealogy.Parents.Count == 2);
            }
            if (sTrwMade.Count != 4 || sTrwMade[0].CreatedSim == null || sTrwMade[1].CreatedSim == null) return "test Sims missing; verdict: SETUP";
            Sim child = sTrwMade[0].CreatedSim;
            SimDescription mona = sTrwMade[1], dan = sTrwMade[2], mia = sTrwMade[3];
            string alive = TrwMom(child), lost = TrwMomBesideEmpty(child), dead, promised, dadToo, ghost, second;
            bool gone, plays, two;
            try
            {
                mona.SetDeathStyle(SimDescription.DeathType.OldAge, false);
                gone = mona.IsDead && !mona.IsPlayableGhost;
                dead = TrwMom(child);
                dadToo = TrwAsk(TrwWish(child, kTrwDadId, ActiveNodeBase.NodeSubject.Create()));
                ActiveDreamNode kept = TrwWish(child, kTrwMomId, ActiveNodeBase.NodeSubject.Create());
                kept.PromiseDream();
                promised = TrwAsk(kept);
                mona.IsGhost = true;
                plays = mona.IsPlayableGhost;
                ghost = TrwMom(child);
                mona.IsGhost = false;
                dan.Genealogy.RemoveDirectRelation(child.Genealogy);
                mia.Genealogy.AddChild(child.Genealogy);
                two = child.Genealogy.Parents.Count == 2;
                second = TrwMom(child);
            }
            finally
            {
                mona.IsGhost = false;
                mona.SetDeathStyle(SimDescription.DeathType.None, false);
                mia.Genealogy.RemoveDirectRelation(child.Genealogy);
                if (!child.Genealogy.Parents.Contains(dan.Genealogy)) dan.Genealogy.AddChild(child.Genealogy);
            }
            if (!gone || !plays || !two) return "dead " + gone + ", ghost who can be played " + plays + ", two mothers " + two + "; verdict: SETUP";
            bool right = alive == "offered" && dadToo == "offered" && promised == "offered" && ghost == "offered" && second == "offered";
            return "attention from Mom: living " + alive + ", living beside an entry without a Sim " + lost + ", dead " + dead + ", dead but promised before " + promised + ", ghost who can be played " + ghost + ", a dead and a living one " + second
                + "; from the living Dad " + dadToo + "; verdict: " + (!right ? "WRONG" : dead == "offered" ? "BROKEN" : dead == "dropped" && lost == "offered" ? "FIXED" : "WRONG");
        }

        // The living mother again, with a parent entry before her that has lost its Sim (as SimDescription.Dispose leaves it). Nothing else runs meanwhile.
        static string TrwMomBesideEmpty(Sim child)
        {
            Genealogy empty = new Genealogy(child.SimDescription);
            empty.ClearSimDescription();
            if (empty.IMiniSimDescription != null) return "not simulated";
            child.Genealogy.Parents.Insert(0, empty);
            try
            {
                // the test itself, past other fixes that catch its error (localwish)
                ActiveDreamNode n = TrwWish(child, kTrwMomId, ActiveNodeBase.NodeSubject.Create());
                CheckResult r = n.NodeInstance.CheckFunction(n);
                return r == CheckResult.kBecomeActive ? "offered" : r.ToString();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { return e.GetType().Name; }
            finally { child.Genealogy.Parents.RemoveAt(0); }
        }

        static string TrwMom(Sim child) { return TrwAsk(TrwWish(child, kTrwMomId, ActiveNodeBase.NodeSubject.Create())); }

        public static object VisitHomeWishCheck(string what) { return TrwCheck("visithomewish", what, kTrwHome, TrwHomeStep); }
        public static object CareerWishCheck(string what) { return TrwCheck("careerwish", what, kTrwCareer, TrwCareerStep); }
        public static object ParentWishCheck(string what) { return TrwCheck("parentwish", what, kTrwParent, TrwParentStep); }
    }
}
