using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Harness checks of MoveMail.cs (docs/12691). Each "force" is one step and puts back what it changed. Test game only, never saved.
    //   movemail    EA's home move of the whole family to an empty house and back. Forced: the family's walk is called off, so nobody leaves the house.
    //   secondride  EA's list of who takes the ride home, asked four times. Forced: where the Sim is, and two cars in his pocket.
    //   topparty    EA's end of a party and EA's notice of a fundraiser. Forced: the scores and the chance (1, put back).
    //   bdayfamily  EA's party by phone and EA's invitation step. Forced: the age, and the age of the topic.
    public static partial class Fixes
    {
        delegate string MvmForceFn(Sim me);
        delegate List<Sim> MvmPickFn(Lot start, Lot dest, bool here, CASAgeGenderFlags age);
        delegate void MvmVoidFn();

        static object MvmCheck(string sw, string what, int slot, MvmForceFn force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            int[] c = PatchCounters();
            string counts = "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            if (what == "result") line += counts;
            else if (what != "force") line += "<force|result>";
            else
                try
                {
                    Sim me = null;  // the selected Sim can be a child
                    if (Sim.ActiveActor != null && Sim.ActiveActor.Household != null)
                        foreach (Sim s in Sim.ActiveActor.Household.Sims) if (s != null && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && (me == null || s == Sim.ActiveActor)) me = s;
                    for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    line += me == null || me.LotHome == null ? "no grown Sim of the family with a home; verdict: SETUP" : force(me);
                }
                catch (ResetException) { throw; }
                catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        public static object MoveMailCheck(string what) { return MvmCheck("movemail", what, kMvmMail, MvmForce); }
        public static object SecondRideCheck(string what) { return MvmCheck("secondride", what, kMvmRide, SecForce); }
        public static object TopPartyCheck(string what) { return MvmCheck("topparty", what, kTpy, TpyForce); }
        public static object BdayFamilyCheck(string what) { return MvmCheck("bdayfamily", what, kBdf, BdfForce); }

        // ---- movemail ----------------------------------------------------------------------------------------------------

        // How often each of the three is there: on show / hidden / bill.
        static string MvmCount(Mailbox b, IGameObject shown, IGameObject hidden, IGameObject bill)
        {
            int[] n = new int[3];
            foreach (IGameObject o in b.Inventory.FindAll<IGameObject>(false)) if (o == shown) n[0]++;
            foreach (IGameObject o in b.InvisibleObjectList) { if (o == hidden) n[1]++; if (o == bill) n[2]++; }
            return n[0] + "/" + n[1] + "/" + n[2];
        }

        static int MvmCallOff(Household h)
        {
            int n = 0;
            foreach (Situation x in new List<Situation>(Situation.sAllSituations)) if (x is MovingSituation && !x.SituationExited) { x.Exit(); n++; }
            foreach (Sim s in h.AllActors) s.InteractionQueue.CancelAllInteractions();
            return n;
        }

        static string MvmForce(Sim me)
        {
            Household h = me.Household;
            Lot home = me.LotHome, empty = null;
            Mailbox mine = home.FindMailbox();
            foreach (Lot l in LotManager.AllLots)
                if (l != home && l.IsResidentialLot && l.Household == null && !l.IsApartmentLot && !l.IsHouseboatLot() && l.FindMailbox() != null) { empty = l; break; }
            if (h != Household.ActiveHousehold || mine == null || empty == null || h.RealEstateManager == null)
                return "played family " + (h == Household.ActiveHousehold) + ", mailbox at home " + (mine != null) + ", empty house with a mailbox " + (empty != null) + "; verdict: SETUP";
            Mailbox other = empty.FindMailbox();
            GameObject a = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject, b = GlobalFunctions.CreateObjectOutOfWorld("Newspaper") as GameObject;
            Bill bill = GlobalFunctions.CreateObjectOutOfWorld("Bill") as Bill;
            string line = "";
            try
            {
                if (a == null || b == null || bill == null) return "newspapers " + (a != null && b != null) + ", bill " + (bill != null) + "; verdict: SETUP";
                mine.AddMail(a, true);
                mine.AddMail(b, false);
                bill.Amount = 1;
                bill.OriginatingHousehold = h;
                mine.AddMail(bill, false);
                string before = MvmCount(mine, a, b, bill);
                line = "before " + before;
                if (before != "1/1/1") return line + "; verdict: SETUP";
                bool moved, back;
                string old, now;
                int off;
                try
                {
                    h.RealEstateManager.MoveHomeLot(me, home, empty, false);
                    moved = h.LotHome == empty && home.Household == null;
                    old = MvmCount(mine, a, b, bill);
                    now = MvmCount(other, a, b, bill);
                }
                finally
                {
                    off = MvmCallOff(h);
                    if (h.LotHome != home) h.RealEstateManager.MoveHomeLot(me, h.LotHome, home, false);
                    MvmCallOff(h);
                }
                back = h.LotHome == home && empty.Household == null;
                line += ", moved " + moved + ": old mailbox " + old + ", new mailbox " + now + "; home again " + back + " " + MvmCount(mine, a, b, null);
                return line + "; verdict: " + (!moved || !back ? "SETUP" : old == "1/1/1" && now == "0/0/0" ? "BROKEN" : old == "0/0/1" && now == "1/1/0" ? "FIXED" : "WRONG");
            }
            finally
            {
                foreach (GameObject o in new GameObject[] { a, b, bill })
                {
                    if (o == null) continue;
                    foreach (Mailbox m in new Mailbox[] { mine, other }) { m.InvisibleObjectList.Remove(o); if (m.Inventory.Contains(o)) m.Inventory.RemoveByForce(o); }
                    if (!o.HasBeenDestroyed) o.Destroy();
                }
            }
        }

        // ---- secondride --------------------------------------------------------------------------------------------------

        static bool SecFree(Sim s)
        {
            return CprFirst(s) == null && s.GetReservedVehicle() == null && !CprBoarding(s) && !s.InteractionQueue.HasInteractionOfType(CarOwnable.GoHome.Singleton)
                && !s.InteractionQueue.HasInteractionOfType(Sims3.Gameplay.Core.GoHome.Singleton);
        }

        static string SecForce(Sim me)
        {
            School school = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>()) if (s.School != null) { school = s.School; break; }
            List<Lot> places = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (l != me.LotHome && !l.IsWorldLot && l.IsCommunityLot && places.Count < 2) places.Add(l);
            bool free = SecFree(me);
            foreach (Sim s in me.Household.Sims) if (!free && s != null && s.InWorld && s.IsHuman && s.SimDescription.YoungAdultOrAbove && SecFree(s)) { me = s; free = true; }
            if (!ShortcutOn("ridehomeveh") || school == null || places.Count < 2 || !free)
                return "ridehomeveh on " + ShortcutOn("ridehomeveh") + ", a school " + (school != null) + ", two lots " + (places.Count == 2) + ", no vehicle and no order home " + free + "; verdict: SETUP";
            FieldInfo at = typeof(GameObject).GetField("mLotCurrent", kInstAll);
            object was = at.GetValue(me);
            List<CarOwnable> cars = new List<CarOwnable>();
            try
            {
                for (int i = 0; i < 2; i++)  // the first belongs to somebody else, so he can't use it; the second is his
                {
                    CarOwnable car = GlobalFunctions.CreateObjectOutOfWorld("CarSedan") as CarOwnable;
                    if (car == null) return "no car; verdict: SETUP";
                    cars.Add(car);
                    me.Inventory.TryToAdd(car);
                    Lot owner = i == 0 ? places[0] : me.LotHome;
                    car.SetOwnerLot(owner);
                    car.LotHome = owner;
                }
                bool first = CprFirst(me) == cars[0], barred = !me.CanUseVehicleRightNow(cars[0], true, false), own = me.CanUseVehicleRightNow(cars[1], true, false);
                sCprSent.Remove(me);
                sMvmFrom.Remove(me);
                MvmPickFn pick = (MvmPickFn)Bind(typeof(MvmPickFn), school, typeof(School).GetMethod("PickUpYoungsters", kInstAll));
                string orders = "";
                bool there = true;
                foreach (int i in new int[] { 0, 0, 1, 1 })
                {
                    at.SetValue(me, places[i]);
                    there &= me.LotCurrent == places[i];
                    pick(places[i], me.LotHome, true, me.SimDescription.Age);
                    bool order = me.InteractionQueue.HasInteractionOfType(CarOwnable.GoHome.Singleton);
                    orders += (orders.Length == 0 ? "" : " ") + order;
                    me.InteractionQueue.CancelAllInteractionsByType(CarOwnable.GoHome.Singleton);
                    if (me.InteractionQueue.HasInteractionOfType(CarOwnable.GoHome.Singleton)) return "the order could not be taken back; verdict: SETUP";
                }
                string line = "first car his " + !barred + ", second " + own + ", there " + there + "; order home at the first place, there again, at the second place, there again: " + orders;
                return line + "; verdict: " + (!first || !barred || !own || !there ? "SETUP" : orders == "True False False False" ? "BROKEN" : orders == "True False True False" ? "FIXED" : "WRONG");
            }
            finally
            {
                at.SetValue(me, was);
                sCprSent.Remove(me);
                sMvmFrom.Remove(me);
                foreach (CarOwnable car in cars) { if (me.Inventory.Contains(car)) me.Inventory.RemoveByForce(car); car.Destroy(); }
            }
        }

        // ---- topparty ----------------------------------------------------------------------------------------------------

        static DateAndTime TpyTomorrow() { return SimClock.CurrentTime() + new DateAndTime(SimClock.ConvertToTicks(24f, TimeUnit.Hours)); }

        static List<StyledNotification> TpyNotices()
        {
            List<StyledNotification> all = new List<StyledNotification>();
            NotificationManager m = NotificationManager.Instance;
            if (m == null) return all;
            foreach (Notification n in (IEnumerable)typeof(NotificationManager).GetField("mNewPostNotifications", kInstAll).GetValue(m)) if (n is StyledNotification) all.Add((StyledNotification)n);
            foreach (IEnumerable l in ((IDictionary)typeof(NotificationManager).GetField("mNotifications", kInstAll).GetValue(m)).Values)
                foreach (Notification n in l) if (n is StyledNotification && !all.Contains((StyledNotification)n)) all.Add((StyledNotification)n);
            return all;
        }

        // Ends a party of this score with one guest, a celebrity of the second level (worth 4 points). Was the invitation drawn?
        static bool TpyInvites(Sim me, float score, out Party.PartyOutcomes outcome)
        {
            FieldInfo pending = typeof(NpcParty).GetField("sPendingRequestHighestCelebrityLevelForForcedNpcParty", kAnyAll);
            object was = pending.GetValue(null), chance = sTpyChance.GetValue(null);
            HouseParty p = new HouseParty(me.LotHome, me, new List<SimDescription>(), OutfitCategories.Everyday, TpyTomorrow(), false);
            try
            {
                typeof(HouseParty).GetField("mNumberOfGuests", kInstAll).SetValue(p, 1);
                typeof(HouseParty).GetField("mPartyMood", kInstAll).SetValue(p, score - 4f);
                sTpyStars.SetValue(p, new uint[] { 0, 1, 0, 0, 0 });
                outcome = p.GetPartyOutcome();
                pending.SetValue(null, 0u);
                sTpyChance.SetValue(null, 1f);
                ((MvmVoidFn)Bind(typeof(MvmVoidFn), p, typeof(HouseParty).GetMethod("OnStartedPartyFinishes", kInstAll)))();
                return (uint)pending.GetValue(null) == 3;
            }
            finally
            {
                pending.SetValue(null, was);
                sTpyChance.SetValue(null, chance);
                p.Exit();
                me.BuffManager.RemoveElement(BuffNames.ThrewAGreatParty);
                me.BuffManager.RemoveElement(BuffNames.ThrewAnAmazingParty);
            }
        }

        static string TpyForce(Sim me)
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP3) || !GameUtils.IsInstalled(ProductVersion.EP9) || NotificationManager.Instance == null)
                return "Late Night " + GameUtils.IsInstalled(ProductVersion.EP3) + ", University Life " + GameUtils.IsInstalled(ProductVersion.EP9) + ", notices " + (NotificationManager.Instance != null) + "; verdict: SETUP";
            Party.PartyOutcomes low, high;
            bool great = TpyInvites(me, 70f, out low), top = TpyInvites(me, 100f, out high);
            if (low != Party.PartyOutcomes.kGoodParty || high != Party.PartyOutcomes.kAmazingParty) return "results " + low + " and " + high + "; verdict: SETUP";
            bool core = TwmSimler();
            string told = "";
            int right = 0;
            CampaignFundraiser f = new CampaignFundraiser(me.LotHome, me, new List<SimDescription>(), OutfitCategories.Everyday, TpyTomorrow());
            try
            {
                Party.PartyOutcomes[] all = { Party.PartyOutcomes.kGoodParty, Party.PartyOutcomes.kAmazingParty, Party.PartyOutcomes.kKillerParty, Party.PartyOutcomes.kRagingParty };
                for (int i = 0; i < 4; i++)
                {
                    List<StyledNotification> before = TpyNotices();
                    f.ShowPartyEndTNS(all[i]);
                    StyledNotification n = TpyNotices().Find(delegate (StyledNotification x) { return !before.Contains(x); });
                    string text = BtnShown(n), own = i == 0 ? TpyText(me, "GoodParty") : TpyText(me, all[i]);
                    bool ok = text != null && text.StartsWith(own, StringComparison.Ordinal);
                    if (ok) right++;
                    told += (i == 0 ? "" : " ") + (text == null ? "none" : ok.ToString());
                }
            }
            finally { f.Exit(); }
            string line = "invitation after a great party " + great + ", after an amazing one " + top + " (answered by " + (core ? "simler90's core" : ShortcutOn("topparty") ? "the fix" : "the game")
                + "); right message for a great, amazing, killer and raging fundraiser: " + told;
            bool bad = told == "True False False False";
            return line + "; verdict: " + (!great || (core && !top) ? "WRONG" : bad && (core || !top) ? "BROKEN" : right == 4 && top ? "FIXED" : "WRONG");
        }

        // ---- bdayfamily --------------------------------------------------------------------------------------------------

        // A party by phone, then the invitations. early: the birthday is due at the call already, and ten hours pass until the invitations.
        static string BdfOne(Sim me, Sim s, bool early)
        {
            SimDescription d = s.SimDescription;
            float was = d.AgingYearsSinceLastAgeTransition;
            BirthdayParty p = null;
            bool live;
            try
            {
                float due = was + AgingManager.Singleton.SimDaysToAgingYears(AgingManager.NumDaysBeforeAging(d) + 0.5f);
                if (early) d.AgingYearsSinceLastAgeTransition = due;
                p = new BirthdayParty(me.LotHome, me, new List<SimDescription>(), OutfitCategories.Everyday, TpyTomorrow());
                ActiveTopic t = BdfTopic(s, out live);
                if (live != early || d.IsDueToAgeUp() != early) return "talk at the call " + live + " due " + d.IsDueToAgeUp();
                if (early) t.Recency -= 10f;
                else d.AgingYearsSinceLastAgeTransition = due;
                p.SetState(new HouseParty.Prepare(p));  // EA's next step, once the invitations are out
                HouseParty.Prepare wait = p.Child as HouseParty.Prepare;
                BdfTopic(s, out live);
                if (wait == null || live || !d.IsDueToAgeUp()) return "party waits " + (wait != null) + " talk " + live + " due " + d.IsDueToAgeUp();
                ((MvmVoidFn)Bind(typeof(MvmVoidFn), wait, typeof(HouseParty.Prepare).GetMethod("TimeToInviteGuests", kInstAll)))();
                BdfTopic(s, out live);
                return p.BirthdaySims.Contains(s) + "/" + live;
            }
            finally
            {
                d.AgingYearsSinceLastAgeTransition = was;
                ActiveTopic t = BdfTopic(s, out live);
                if (t != null) s.SocialComponent.RemoveEventTopic(t);
                if (p != null) p.Exit();
            }
        }

        static string BdfForce(Sim me)
        {
            Sim s = null;
            foreach (Sim x in me.Household.Sims)
            {
                bool live;
                if (x == null || !x.InWorld || !x.IsHuman || x.SimDescription.ToddlerOrBelow || x.SimDescription.Elder || x.SimDescription.IsPregnant || x.SimDescription.IsVampire || x.SimDescription.AgingState == null
                    || x.SimDescription.IsDueToAgeUp() || BdfTopic(x, out live) != null) continue;
                s = x;
                break;
            }
            if (!me.IsSelectable || s == null) return "played host " + me.IsSelectable + ", a family member whose birthday is not due " + (s != null) + "; verdict: SETUP";
            string late = BdfOne(me, s, false), early = BdfOne(me, s, true);
            return "birthday Sim/talk there once the guests are invited: due since the call " + late + ", due at the call " + early + "; verdict: "
                + (late == "False/False" && early == "True/False" ? "BROKEN" : late == "True/True" && early == "True/True" ? "FIXED" : "SETUP");
        }
    }
}
