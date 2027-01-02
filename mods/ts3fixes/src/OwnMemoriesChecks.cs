using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.CelebritySystem;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Island;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness check of OwnMemories.cs (docs/12754). The events go to LifeEventManager.SendLifeEvent, so through the hooked method, and the pages are counted in
    // the book of the played family. Within one step the pages of that row are laid aside, the queue that shows new pages is switched off, and both are put back:
    // nobody sees or keeps a page of the test. Nothing else of the family is touched. The pet and its household are made here and taken away by "clean".
    public static partial class Fixes
    {
        delegate string OymStep(string what);

        static readonly FieldInfo sOymNodes = typeof(LifeEventManager).GetField("mActiveNodes", kOymAll), sOymQueue = typeof(LifeEventManager).GetField("sEventQueue", kOymAll),
            sOymNumber = OymRowField("mInputNumber"), sOymAged = typeof(BirthdayParty).GetField("mSimsWhoAgedUp", kOymAll),
            sOymPlace = typeof(RootSituation).GetField("mLot", kOymAll), sOymFound = typeof(UnchartedIslandMarker).GetField("sDiscoveredLots", kOymAll);

        static FieldInfo OymRowField(string name)
        {
            Type row = typeof(LifeEventManager).GetNestedType("LifeEventData", kOymAll);  // not sOymRow: the other file's fields may not be set yet
            return row == null ? null : row.GetField(name, kOymAll);
        }

        static SimDescription sOymDog;
        static string sOymSaid = "", sOymAsked = "";
        static bool sOymBusy;
        static int sOymHeard;

        // A birthday party that exists for one step only; the good outcome is given.
        public class OymParty : BirthdayParty
        {
            public override bool IsGreatParty { get { return true; } }
        }

        // The pages and half-done wishes of one row, for everybody of the family; laid aside and put back.
        sealed class OymShelf
        {
            readonly uint mRow;
            readonly List<IDictionary> mFrom = new List<IDictionary>();
            readonly List<object> mKept = new List<object>();
            readonly object mQueue = sOymQueue.GetValue(null);

            public OymShelf(uint row)
            {
                mRow = row;
                foreach (Sim s in Household.ActiveHousehold.AllActors)
                {
                    if (s.LifeEventManager == null) continue;
                    Take(sOymPages.GetValue(s.LifeEventManager) as IDictionary);
                    Take(sOymNodes.GetValue(s.LifeEventManager) as IDictionary);
                }
                sOymQueue.SetValue(null, null);
            }

            void Take(IDictionary d)
            {
                if (d == null) return;
                mFrom.Add(d);
                mKept.Add(d.Contains(mRow) ? d[mRow] : null);
                d.Remove(mRow);
            }

            public void Wipe() { foreach (IDictionary d in mFrom) d.Remove(mRow); }

            public void Back()
            {
                Wipe();
                for (int i = 0; i < mFrom.Count; i++) if (mKept[i] != null) mFrom[i][mRow] = mKept[i];
                sOymQueue.SetValue(null, mQueue);
            }
        }

        // Only "make" can wait (the builder of Sims), but all run in a task of their own, and the harness asks again until the answer is there.
        static object OymCheck(string sw, string what, int slot, OymStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sOymBusy) return head + "running";
            if (what != "result" && what != "clean" && sOymSaid.Length > 0 && sOymAsked == key) return head + sOymSaid;
            if (what != "make" && what != "force") return OymRun(head, key, what, slot, step);
            sOymBusy = true;
            Simulator.AddObject(new LoopTask(delegate
            {
                try { OymRun(head, key, what, slot, step); }
                finally { sOymBusy = false; }
            }));
            return head + "running";
        }

        static string OymRun(string head, string key, string what, int slot, OymStep step)
        {
            string r;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") r = "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") r = OymClean();
                else
                {
                    if (what == "make") OymClean();
                    else for (int i = 0; i < 10; i++) c[slot + i] = 0;
                    r = step(what);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { r = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            if (what == "make" || what == "force") { sOymSaid = r; sOymAsked = key; }
            DiagLine(head + r);
            return head + r;
        }

        static string OymClean()
        {
            string bad = "";
            int n = 0;
            if (sOymDog != null)
                try
                {
                    n++;
                    Sim s = sOymDog.CreatedSim;
                    if (sOymDog.Household != null) sOymDog.Household.Remove(sOymDog);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad = " " + e.GetType().Name + " " + e.Message; }
            sOymDog = null; sOymSaid = ""; sOymAsked = "";
            return "cleaned " + n + " test pets" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        // The n-th teen or older human of the played family, or null.
        static Sim OymGrown(int n)
        {
            if (Household.ActiveHousehold != null)
                foreach (Sim s in Household.ActiveHousehold.Sims)
                    if (s != null && s.SimDescription != null && s.SimDescription.TeenOrAbove && s.LifeEventManager != null && s.SimDescription.CreatedSim == s && n-- == 0) return s;
            return null;
        }

        // Anybody in town but this Sim: who it is does not matter for the page.
        static Sim OymOther(Sim not)
        {
            foreach (Sim s in LotManager.Actors) if (s != null && s != not && s.IsHuman && s.SimDescription != null) return s;
            return null;
        }

        static string OymMissing()
        {
            string m = "";
            if (!sOymHostIn) m += " per-Sim hook";
            if (sOymNodes == null) m += " mActiveNodes";
            if (sOymQueue == null) m += " sEventQueue";
            if (sOymNumber == null) m += " mInputNumber";
            if (sOymAged == null) m += " mSimsWhoAgedUp";
            if (sOymPlace == null) m += " mLot";
            if (sOymFound == null) m += " sDiscoveredLots";
            return m.Length == 0 ? null : "not found:" + m + "; verdict: SETUP";
        }

        // A situation made without arguments also waits for the end of a load; taken off there, so that no later load asks it.
        static void OymGone(Situation s)
        {
            LoadSaveManager.ObjectGroupsPostLoad -= s.PostLoad;
            s.Dispose();
        }

        static Event OymHostEvent(EventTypeId id, Sim by, BirthdayParty party)
        {
            return id == EventTypeId.kPartyOver ? new PartyEvent(id, by, by.SimDescription, party) : new Event(id, by);
        }

        // One row: pages of A when somebody else is the actor, when A is, and when A is once more; and of the housemate B when A is. Null = the row is not there.
        static int[] OymHostRow(EventTypeId id, Sim a, Sim b, Sim other, BirthdayParty party)
        {
            uint row = OymRowOf(id);
            object data = OymFindRow(id, row);
            if (data == null) return null;
            object number = sOymNumber.GetValue(data), found = sOymFound.GetValue(null);
            OymShelf shelf = new OymShelf(row);
            try
            {
                if (id == EventTypeId.kPutFishInFishbowl) sOymNumber.SetValue(data, 0);  // "13 perfect fish" becomes "0" for this step
                if (id == EventTypeId.kDiscoveredUnchartedIsland) sOymFound.SetValue(null, Activator.CreateInstance(sOymFound.FieldType));  // none left to find, none that somebody else owns
                int[] r = new int[4];
                LifeEventManager.SendLifeEvent(OymHostEvent(id, other, party));
                r[0] = OymPageCount(a, row);
                shelf.Wipe();
                LifeEventManager.SendLifeEvent(OymHostEvent(id, a, party));
                r[1] = OymPageCount(a, row);
                LifeEventManager.SendLifeEvent(OymHostEvent(id, a, party));
                r[2] = OymPageCount(a, row);
                r[3] = b == null ? -1 : OymPageCount(b, row);
                return r;
            }
            finally { sOymNumber.SetValue(data, number); sOymFound.SetValue(null, found); shelf.Back(); }
        }

        static string OymSay(int[] r) { return r == null ? "no such row" : "somebody else did it " + r[0] + ", did it alone " + r[1] + ", again " + r[2] + ", housemate " + (r[3] < 0 ? "none" : r[3].ToString()); }

        static string OymHostForce(string what)
        {
            string no = OymMissing();
            Sim a = OymGrown(0), b = OymGrown(1), other = a == null ? null : OymOther(a);
            if (no != null) return no;
            if (a == null || other == null) return "played Sim of teen age or older " + (a != null) + ", somebody else in town " + (other != null) + "; verdict: SETUP";
            int[] party, fish, isles;
            OymParty p = new OymParty();
            try
            {
                ((List<Sim>)sOymAged.GetValue(p)).Add(a);
                party = OymHostRow(EventTypeId.kPartyOver, a, b, other, p);
                fish = OymHostRow(EventTypeId.kPutFishInFishbowl, a, b, other, p);
                isles = OymHostRow(EventTypeId.kDiscoveredUnchartedIsland, a, b, other, p);
            }
            finally { OymGone(p); }
            string line = "pages of the host for the birthday party: " + OymSay(party) + "; for the perfect fish: " + OymSay(fish) + "; for the hidden islands: " + OymSay(isles);
            if (party == null || fish == null || party[0] != 1 || fish[0] != 1) return line + "; the page does not come even when somebody else did it; verdict: SETUP";
            bool isle = isles != null && isles[0] == 1;
            line += isle ? "" : " (not testable in this town)";
            bool good = party[1] == 1 && party[2] == 1 && fish[1] == 1 && fish[2] == 1 && party[3] <= 0 && (b == null || fish[3] == 1) && (!isle || (isles[1] == 1 && isles[2] == 1));
            bool bad = party[1] == 0 && fish[1] == 0;
            return line + "; verdict: " + OymVerdict("hostmemory", good, bad);
        }

        static string OymVerdict(string sw, bool good, bool bad) { return good ? ShortcutOn(sw) ? "FIXED" : "NOBUG" : bad ? "BROKEN" : "MIXED"; }

        // Every page of this row is about that one.
        static bool OymAbout(Sim s, uint row, SimDescription who)
        {
            IDictionary d = sOymPages.GetValue(s.LifeEventManager) as IDictionary;
            IEnumerable l = d != null && d.Contains(row) ? d[row] as IEnumerable : null;
            if (l == null) return false;
            foreach (object page in l)
            {
                ActiveNodeBase.NodeSubject n = page.GetType().GetProperty("Subject", kOymAll).GetValue(page, null) as ActiveNodeBase.NodeSubject;
                if (ReferenceEquals(n, null) || n.mSimDescriptionId != who.SimDescriptionId) return false;
            }
            return true;
        }

        static ListenerAction OymHear(Event e)
        {
            if (sOymDog != null && e != null && e.TargetObject != null && ReferenceEquals(e.TargetObject, sOymDog.CreatedSim)) sOymHeard++;
            return ListenerAction.Keep;
        }

        // The dog as a pregnant or ghost pet is when its turn comes: in no household, and the game has not looked it up before. Pages of A from the game's
        // own event (must be 0: nobody can find it), then from the step; and whether the page is about the dog and has its name.
        static string OymLostPet(SocialWorkerChildAbuseSituation visit, Sim a, Sim dog, OymShelf shelf, out int bare, out int pages)
        {
            SimDescription d = dog.SimDescription;
            Household h = d.Household;
            ActiveNodeBase.NodeSubject n = ActiveNodeBase.NodeSubject.Create(DreamNodePrimitive.InputSubjectType.Pet, d);
            bool gone, named;
            shelf.Wipe();
            h.RemoveTemporary(d);
            try
            {
                sOymKnown.SetValue(n, null);
                gone = SimDescription.Find(d.SimDescriptionId) == null && MiniSimDescription.Find(d.SimDescriptionId) == null;
                LifeEventManager.SendLifeEvent(new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, a, dog, DisgracefulActionType.ChildTaken));
                bare = OymPageCount(a, kOymPetTaken);
                shelf.Wipe();
                OymTake(visit, dog);
                pages = OymPageCount(a, kOymPetTaken);
                named = pages > 0 && OymAbout(a, kOymPetTaken, d) && n.NameProxy != null && n.NameProxy.FirstName == d.FirstName;
            }
            finally { h.AddTemporary(d); }
            return "; the dog in no household: not to be found " + gone + ", the game's own event gives pages " + bare + ", the dog is taken: pages " + pages + ", with its name " + named;
        }

        static string OymPetForce(string what)
        {
            Sim a = OymGrown(0), b = OymGrown(1);
            if (a == null || a.LotHome == null) return "played Sim of teen age or older with a home " + false + "; verdict: SETUP";
            if (what == "make")
            {
                SimDescription d = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Male, CASAgeGenderFlags.Dog);
                if (d == null) return "ready False: the game made no dog";
                d.FirstName = "Oymrex";
                Household h = Household.Create();
                h.Name = "Oymhound";
                h.Add(d);
                sOymDog = d;
                Sim s = d.Instantiate(a.LotHome.GetRandomPosition(false, true));
                if (s != null) s.Autonomy.IncrementAutonomyDisabled();
                return "ready " + (s != null);
            }
            string no = OymMissing();
            if (no != null) return no;
            if (sOymKnown == null) return "not found: NodeSubject.mMiniSimDescriptionCache; verdict: SETUP";
            Sim dog = sOymDog == null ? null : sOymDog.CreatedSim;
            if (dog == null || dog.HasBeenDestroyed) return "the test dog is there False; verdict: SETUP";
            if (a.LotHome.EffectiveHousehold != Household.ActiveHousehold) return "the home lot belongs to the played family False; verdict: SETUP";
            OymShelf shelf = new OymShelf(kOymPetTaken);
            SocialWorkerChildAbuseSituation visit = null;
            EventListener ear = null;
            try
            {
                LifeEventManager.SendLifeEvent(new DisgracefulActionEvent(EventTypeId.kSimCommittedDisgracefulAction, a, dog, DisgracefulActionType.ChildTaken));
                int can = OymPageCount(a, kOymPetTaken);
                shelf.Wipe();
                sOymHeard = 0;
                ear = EventTracker.AddListener(EventTypeId.kSimCommittedDisgracefulAction, OymHear);
                visit = (SocialWorkerChildAbuseSituation)Activator.CreateInstance(typeof(SocialWorkerChildAbuseSituation), true);
                sOymPlace.SetValue(visit, a.LotHome);
                bool end = OymTake(visit, dog);
                int first = OymPageCount(a, kOymPetTaken), mate = b == null ? -1 : OymPageCount(b, kOymPetTaken);
                OymTake(visit, dog);
                int again = OymPageCount(a, kOymPetTaken);
                bool text = StringTable.HasLocalizedString(OymTextKey(kOymPetTaken, "Name"));
                bool about = OymAbout(a, kOymPetTaken, sOymDog);
                int bare, lost;
                string second = OymLostPet(visit, a, dog, shelf, out bare, out lost);
                string line = "the game's own event gives a page " + can + ", its text is there " + text + "; the dog is taken: pages " + first + ", housemate " + (mate < 0 ? "none" : mate.ToString()) + ", about the dog "
                    + about + ", taken again " + again + "; disgraces sent " + sOymHeard + "; stopped at the missing social worker " + end + second;
                if (can != 1 || !text || bare != 0) return line + "; verdict: SETUP";
                return line + "; verdict: " + OymVerdict("petmemory", first == 1 && again == 1 && mate != 0 && mate <= 1 && sOymHeard == 0 && about && lost == 1 && second.EndsWith("True"), first == 0 && lost == 0);
            }
            finally
            {
                if (ear != null) EventTracker.RemoveListener(ear);
                if (visit != null) OymGone(visit);
                shelf.Back();
            }
        }

        // The game's own step "take this one". There is no social worker, so it ends where she would get her order: no order, no walk.
        static bool OymTake(SocialWorkerChildAbuseSituation visit, Sim dog)
        {
            try { new SocialWorkerChildAbuseSituation.GrabKidsRegularRouting(visit, dog).Init(visit); return false; }
            catch (NullReferenceException) { return true; }
        }

        static string OymWishForce(string what)
        {
            string no = OymMissing();
            if (no != null) return no;
            Sim a = OymGrown(0), back = null, mate = null;
            if (a == null) return "played Sim of teen age or older False; verdict: SETUP";
            foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && s != a && s.SimDescription != null) back = s;  // the last one: the grown ones come first
            if (back == null) return "a second person in the family False; verdict: SETUP";
            for (int i = 1; mate == null && OymGrown(i) != null; i++) if (OymGrown(i) != back) mate = OymGrown(i);
            OymShelf shelf = new OymShelf(kOymRevived);
            try
            {
                LifeEventManager.SendLifeEvent(new Event(EventTypeId.kResurrectedSim, back, back));
                int can = OymPageCount(a, kOymRevived);
                shelf.Wipe();
                LifeEventManager.SendLifeEvent(new Event(EventTypeId.kResurrectedSim, a, back));
                int first = OymPageCount(a, kOymRevived), other = mate == null ? -1 : OymPageCount(mate, kOymRevived), own = OymPageCount(back, kOymRevived);
                bool about = OymAbout(a, kOymRevived, back.SimDescription);
                LifeEventManager.SendLifeEvent(new Event(EventTypeId.kResurrectedSim, a, back));
                int again = OymPageCount(a, kOymRevived);
                string line = "a page is possible " + can + "; the wish: pages of the wisher " + first + ", about the revived Sim " + about + ", housemate " + (other < 0 ? "none" : other.ToString())
                    + ", the revived Sim " + own + ", again " + again;
                if (can != 1) return line + "; verdict: SETUP";
                return line + "; verdict: " + OymVerdict("wishmemory", first == 1 && about && again == 1 && other != 0 && own == 0, first == 0);
            }
            finally { shelf.Back(); }
        }

        public static object HostMemoryCheck(string what) { return OymCheck("hostmemory", what, kOymHost, OymHostForce); }
        public static object PetMemoryCheck(string what) { return OymCheck("petmemory", what, kOymPet, OymPetForce); }
        public static object WishMemoryCheck(string what) { return OymCheck("wishmemory", what, kOymWish, OymWishForce); }
    }
}
