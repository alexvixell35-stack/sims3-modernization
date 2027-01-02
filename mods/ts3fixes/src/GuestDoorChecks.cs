using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.RealEstate;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness check of GuestDoor.cs (docs/12746). Each makes its own Sims ("make"), runs the game's own code ("force") and takes everything away ("clean").
    // Stand-ins: a test Sim belongs to the played family for the length of one step; an empty house is put on the family's list of properties without a payment and taken off
    // again; the doctor "inside" has the game's own posture for it without the walk; the alien's order is the current one without its dance; the chance of an accident from
    // fright is 100 % for one step. The hours for "stay over" are all day for one step. The clock is not touched.
    public static partial class Fixes
    {
        delegate string GdrStep(string what);
        delegate void GdrThereFn(Sim sim, float f);
        delegate void GdrVoidFn();
        delegate void GdrDayFn(AgingState state, List<AgingState> graduates, ref bool silent, bool noSchools);

        static readonly List<SimDescription> sGdrMade = new List<SimDescription>();
        static Household sGdrFamily;
        static Lot sGdrLot, sGdrOther;
        static PropertyData sGdrOwned;
        static ResidentialLotSubType sGdrKind;
        static string sGdrSaid = "", sGdrAsked = "", sGdrCleaned = "";
        static bool sGdrBusy;
        static readonly FieldInfo sGdrQueue = typeof(InteractionQueue).GetField("mInteractionList", kInstAll), sGdrHead = typeof(InteractionQueue).GetField("mIsHeadInteractionActive", kInstAll),
            sGdrList = typeof(RealEstateManager).GetField("mAllProperties", kInstAll), sGdrPosture = typeof(Sim).GetField("mPosture", kInstAll),
            sGdrDoctors = typeof(MedicalEmergencySituation).GetField("mDoctors", kInstAll), sGdrRunning = typeof(MedicalEmergencySituation).GetField("sEmergencyInProgress", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic),
            sGdrFrom = typeof(VisitSituation).GetField("kAskToStayOverTimeStart", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic),
            sGdrGraduating = typeof(AgingState).GetField("ShouldBeGraduating", kInstAll),
            sGdrTo = typeof(VisitSituation).GetField("kAskToStayOverTimeEnd", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        // "make", "force" and "clean" run in a task of their own (a call through the harness may not wait). Ask the same step again until the answer is there.
        static object GdrCheck(string sw, string what, int slot, GdrStep step)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (sGdrBusy) return head + "running";
            if (what != "result" && what != "clean" && sGdrSaid.Length > 0 && sGdrAsked == key) return head + sGdrSaid;
            if (what == "clean" && sGdrCleaned.Length > 0) return head + sGdrCleaned;
            if (what == "make" || what == "force" || what == "clean")
            {
                sGdrBusy = true;
                sGdrCleaned = "";
                Simulator.AddObject(new LoopTask(delegate
                {
                    try { GdrRun(head, key, what, slot, step); }
                    finally { sGdrBusy = false; }
                }));
                return head + "running";
            }
            return GdrRun(head, key, what, slot, step);
        }

        static string GdrRun(string head, string key, string what, int slot, GdrStep step)
        {
            string line = head;
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (what == "clean") { sGdrCleaned = GdrClean(); line += sGdrCleaned; }
                else
                {
                    if (what == "make") GdrClean();
                    if (what == "force") for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    string r = step(what);
                    sGdrSaid = r; sGdrAsked = key;
                    line += r;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex)
            {
                string f = "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\r", "").Replace("\n", " < ");
                if (what == "clean") sGdrCleaned = f;
                else if (what != "result") { sGdrSaid = f; sGdrAsked = key; }
                line += f;
            }
            DiagLine(line);
            return line;
        }

        static string GdrVerdict(bool broken, bool good) { return " verdict: " + (good ? "FIXED" : broken ? "BROKEN" : "WRONG"); }

        static SimDescription GdrPerson(string first, CASAgeGenderFlags age)
        {
            if (sGdrFamily == null) { sGdrFamily = Household.Create(); sGdrFamily.Name = "Gdrguest"; }
            SimDescription d = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            d.FirstName = first;
            d.LastName = "Gdrguest";
            sGdrFamily.Add(d);
            sGdrMade.Add(d);
            d.TraitManager.RemoveAllElements();
            return d;
        }

        static Sim GdrBorn(SimDescription d, Vector3 at)
        {
            Sim s = d.Instantiate(at);
            if (s != null) s.Autonomy.IncrementAutonomyDisabled();
            return s;
        }

        static Sim GdrSim(int i) { return i < sGdrMade.Count ? sGdrMade[i].CreatedSim : null; }

        // Into the played family and out again, without moving house.
        static void GdrJoin(SimDescription d, bool join)
        {
            Household to = join ? Household.ActiveHousehold : sGdrFamily;
            if (d.Household == to) return;
            if (d.Household != null) d.Household.RemoveTemporary(d);
            to.AddTemporary(d);
        }

        static List<InteractionInstance> GdrOrders(Sim s) { return (List<InteractionInstance>)sGdrQueue.GetValue(s.InteractionQueue); }

        // Takes every order that has not begun off the list of a test Sim. Within one step none of them has.
        static void GdrEmpty(Sim s)
        {
            List<InteractionInstance> all = GdrOrders(s);
            for (int i = all.Count - 1; i >= ((bool)sGdrHead.GetValue(s.InteractionQueue) ? 1 : 0); i--) all.RemoveAt(i);
        }

        static bool GdrGoesHome(Sim s)
        {
            foreach (InteractionInstance i in GdrOrders(s)) if (i is Sim.GoToVirtualHome || i.GetType().Name.IndexOf("GoHome", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        static int GdrPeople(Lot l) { int n = 0; foreach (Sim s in l.GetSims()) n++; return n; }

        // Two empty homes nobody owns, without a Sim on them.
        static string GdrFindLots()
        {
            sGdrLot = null; sGdrOther = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (!RealEstateData.IsPurchaseablePrivateLot(l) || l.IsApartmentLot || l.IsHouseboatLot() || l.IsPortLot() || l == LotManager.ActiveLot || GdrPeople(l) > 0) continue;
                bool owned = false;
                foreach (PropertyData p in RealEstateManager.AllPropertiesFromAllHouseholds()) if (p.LotId == l.LotId) owned = true;
                if (owned) continue;
                if (sGdrLot == null) sGdrLot = l;
                else { sGdrOther = l; break; }
            }
            return "empty homes found " + (sGdrLot != null) + " " + (sGdrOther != null);
        }

        static bool GdrPut(Sim s, Lot lot)
        {
            Vector3 mid = lot.GetCenterPosition();
            for (int k = 0; k < 5; k++)
            {
                float x = k > 3 ? mid.x : mid.x * 0.3f + lot.Corners[k].x * 0.7f, z = k > 3 ? mid.z : mid.z * 0.3f + lot.Corners[k].z * 0.7f;
                Vector3 pos = new Vector3(x, World.GetTerrainHeight(x, z), z), fwd = Vector3.UnitZ;
                if (!GlobalFunctions.FindGoodLocationNearby(s, ref pos, ref fwd) || LotManager.GetLotAtPoint(pos) != lot) continue;
                s.SetPosition(pos);
                s.SetForward(fwd);
                for (int i = 0; i < 60 && s.LotCurrent != lot; i++) Simulator.Sleep(0u);
                Simulator.Sleep(0u);  // the game tells the Sim about the new lot
                return s.LotCurrent == lot;
            }
            return false;
        }

        static List<PropertyData> GdrProperties() { return (List<PropertyData>)sGdrList.GetValue(Household.ActiveHousehold.RealEstateManager); }

        static void GdrOwn(bool own)
        {
            if (own == (sGdrOwned != null)) return;
            if (own)
            {
                sGdrKind = sGdrLot.ResidentialLotSubType;
                sGdrOwned = new PropertyData.PrivateLot(sGdrLot, Household.ActiveHousehold.RealEstateManager);
                GdrProperties().Add(sGdrOwned);
                return;
            }
            GdrProperties().Remove(sGdrOwned);
            GC.SuppressFinalize(sGdrOwned);
            sGdrLot.ResidentialLotSubType = sGdrKind;
            sGdrOwned = null;
        }

        static string GdrClean()
        {
            string bad = "";
            int n = sGdrMade.Count;
            try { GdrOwn(false); }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " house " + e.GetType().Name; }
            foreach (SimDescription d in sGdrMade)
                try
                {
                    Sim s = d.CreatedSim;
                    GdrJoin(d, false);
                    if (d.CareerManager != null && d.CareerManager.Occupation != null) d.CareerManager.LeaveAllJobs(Career.LeaveJobReason.kDebug);
                    MovedSims().Remove(d.FirstName + " " + d.LastName);
                    if (d.Household != null) d.Household.Remove(d);
                    if (s != null) s.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + d.FirstName + " " + e.GetType().Name; }
            sGdrMade.Clear();
            try { if (sGdrFamily != null && !sGdrFamily.HasBeenDestroyed && Household.sHouseholdList.Contains(sGdrFamily) && sGdrFamily.NumMembers == 0) sGdrFamily.Destroy(); }
            catch (ResetException) { throw; }
            catch (Exception e) { bad += " family " + e.GetType().Name; }
            sGdrFamily = null; sGdrLot = null; sGdrOther = null; sGdrSaid = ""; sGdrAsked = "";
            return "cleaned " + n + " test Sims" + (bad.Length == 0 ? ", failed 0" : ", failed:" + bad);
        }

        static string GdrFamilyProblem()
        {
            Household h = Household.ActiveHousehold;
            return h == null || h.LotHome == null ? "no played family with a home" : h.RealEstateManager == null ? "the family has no list of properties" : null;
        }

        // ---- guestsecondhome ----

        // The phone order's own "he is there", for this host and guest.
        static void GdrCallDone(Sim host, Sim guest, Phone phone)
        {
            Type kind = sGdrCall.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
            object def = Activator.CreateInstance(kind);
            kind.GetField("TryStartGroupOnArrival").SetValue(def, false);  // the group is a case of its own below
            InteractionInstance call = ((InteractionDefinition)def).CreateInstance(phone, host, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            ((GdrThereFn)Bind(typeof(GdrThereFn), call, sGdrCall.GetMethod("GoToLotSuccess", kInstAll)))(guest, 0f);  // bind-ok
        }

        static bool GdrStay(Sim host, Sim guest)
        {
            GreyedOutTooltipCallback tip = null;
            return SocialTest.TestAskNPCToStayOver(host, guest, null, false, ref tip);
        }

        static bool GdrAllLeave(Sim host, Sim guest)
        {
            GreyedOutTooltipCallback tip = null;
            return SocialTest.TestAskEveryoneToLeave(host, guest, null, false, ref tip);
        }

        // Is this order in the menu the game builds for a click on the guest, and may it be given?
        static bool GdrOffered(Sim host, Sim guest, string order)
        {
            foreach (InteractionObjectPair p in guest.GetAllInteractionsForActor(host))
            {
                SocialInteractionA.Definition d = p.InteractionDefinition as SocialInteractionA.Definition;
                if (d == null || d.ActionKey != order) continue;
                InteractionInstanceParameters q = new InteractionInstanceParameters(p, host, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                GreyedOutTooltipCallback tip = null;
                if (IUtil.IsPass(d.Test(ref q, ref tip))) return true;
            }
            return false;
        }

        // A tired guest in the host's group, when the game looks the group over; then the guest leaves it in a bad mood. "in the group / sent home" after each.
        static string GdrTired(Sim host, Sim guest)
        {
            GroupingSituation g = new GroupingSituation(host, guest, false);
            try
            {
                if (!g.IsSimInGroup(guest)) return "no group";
                GdrEmpty(guest);
                guest.Motives.SetValue(CommodityKind.Energy, -60f);  // joining the group has just filled it up
                if (guest.Motives.GetValue(CommodityKind.Energy) > GroupingSituation.kMinEnergyBeforeLeavingGroup) return "not tired";
                ((GdrVoidFn)Bind(typeof(GdrVoidFn), g, typeof(GroupingSituation).GetMethod("ValidateGroupCallback", kInstAll)))();  // bind-ok
                bool still = guest.GetSituationOfType<GroupingSituation>() == g;
                string line = still + "/" + GdrGoesHome(guest);
                GdrEmpty(guest);
                if (!still) { g = new GroupingSituation(host, guest, false); GdrEmpty(guest); }
                g.LeaveGroup(guest, GroupingSituation.LeavingReasons.Mood);
                line += ", " + (guest.GetSituationOfType<GroupingSituation>() == g) + "/" + GdrGoesHome(guest);
                GdrEmpty(guest);
                return line;
            }
            finally { if (g.Participants != null) g.Exit(); }
        }

        static string GdrGuestStep(string what)
        {
            if (what == "make")
            {
                string no = GdrFamilyProblem();
                if (no != null) return "SKIP: " + no;
                string lots = GdrFindLots();
                if (sGdrOther == null) return "ready False: " + lots;
                string[] names = { "Host", "Phoned", "Grouped" };
                for (int i = 0; i < 3; i++) if (GdrBorn(GdrPerson(names[i], CASAgeGenderFlags.YoungAdult), (i < 2 ? sGdrLot : sGdrOther).EntryPoint()) == null) return "ready False: no body for " + names[i];
                bool a = GdrPut(GdrSim(0), sGdrLot), b = GdrPut(GdrSim(1), sGdrLot), c = GdrPut(GdrSim(2), sGdrOther);
                return "ready " + (a && b && c) + ", host there " + a + ", first guest there " + b + ", second guest on another lot " + c;
            }
            if (what != "force") return "unknown step";
            Sim host = GdrSim(0), guest = GdrSim(1), mate = GdrSim(2);
            if (sGdrLot == null || host == null || guest == null || mate == null) return "SKIP: not made";
            if (sGdrCall == null || sGdrQueue == null || sGdrHead == null || sGdrList == null || sGdrFrom == null || sGdrTo == null) return "SKIP: a field of the game was not found";
            bool on = ShortcutOn("guestsecondhome");
            Lot home = Household.ActiveHousehold.LotHome;
            object from = sGdrFrom.GetValue(null), to = sGdrTo.GetValue(null);
            PhoneCell own = null;
            string line;
            try
            {
                GdrJoin(host.SimDescription, true);
                Phone phone = host.Inventory.Find<IPhoneCell>() as Phone;
                if (phone == null) { own = GlobalFunctions.CreateObjectOutOfWorld("PhoneCell") as PhoneCell; phone = own; }
                if (phone == null) return "SKIP: no phone";
                sGdrFrom.SetValue(null, 0f);
                sGdrTo.SetValue(null, 24f);
                Relationship r = Relationship.Get(host, guest, true);
                r.LTR.ForceChangeState(Sims3.UI.Controller.LongTermRelationshipTypes.Friend);
                r.LTR.SetLiking(80f);
                line = "host can be played " + host.IsSelectable + ", both there " + (host.LotCurrent == sGdrLot && guest.LotCurrent == sGdrLot) + ", nobody lives there " + (sGdrLot.Household == null) + ", greeted before " + guest.IsGreetedOnLot(sGdrLot);
                bool sound = host.IsSelectable && host.LotCurrent == sGdrLot && guest.LotCurrent == sGdrLot && sGdrLot.Household == null && !guest.IsGreetedOnLot(sGdrLot);

                // A house the family does not own.
                GdrCallDone(host, guest, phone);
                bool g0 = guest.IsGreetedOnLot(sGdrLot), s0 = GdrStay(host, guest) || GdrOffered(host, guest, "Ask NPC To Stay Over"), l0 = GdrAllLeave(host, guest) || GdrOffered(host, guest, "Ask Everyone to Leave"), chat = GdrOffered(host, guest, "Chat");
                GdrEmpty(guest);
                SocialCallback.Goodbye(host, guest, "Goodbye", null, null);
                bool h0 = GdrGoesHome(guest);
                GdrEmpty(guest);
                line += "; not owned: menu there " + chat + ", greeted " + g0 + ", stay over " + s0 + ", ask all to leave " + l0 + ", goes home " + h0;
                sound = sound && chat && !g0 && !s0 && !l0 && !h0;

                // The same house as the second home.
                GdrOwn(true);
                bool owned = sGdrLot.CanSimTreatAsHome(host);
                GdrCallDone(host, guest, phone);
                bool g1 = guest.IsGreetedOnLot(sGdrLot);
                GdrEmpty(guest);
                GroupingSituation group = new GroupingSituation(host, mate, false);  // as StartGroupingSituation makes it, without its tests of who likes whom
                bool grouped = group != null && group.Leader == host && mate.GetSituationOfType<GroupingSituation>() == group, before = mate.IsGreetedOnLot(sGdrLot);
                // The second guest's family is the first one's, and a greeting counts for the whole family. Forget the first one for a moment.
                if (g1) { guest.RemoveSimGreetedOnLot(sGdrLot); sGdrFamily.RemoveGreetedLotForHousehold(sGdrLot, mate.ObjectId); before = mate.IsGreetedOnLot(sGdrLot); }
                bool came = GdrPut(mate, sGdrLot), g2 = mate.IsGreetedOnLot(sGdrLot);
                line += "; owned " + owned + ": phoned guest greeted " + g1 + "; in a group with the host " + grouped + ", greeted before " + before + ", came " + came + ", greeted " + g2;
                sound = sound && owned && grouped && !before && came;
                if (group != null) group.Exit();

                if (!guest.IsGreetedOnLot(sGdrLot)) guest.GreetSimOnLot(sGdrLot);  // off arm: the questions below need a guest who was let in
                bool s1 = GdrOffered(host, guest, "Ask NPC To Stay Over"), l1 = GdrOffered(host, guest, "Ask Everyone to Leave");
                guest.Motives.SetValue(CommodityKind.Energy, -60f);
                bool tired = guest.Motives.IsSleepy(), early = BedSleep.CanSleep(guest, true);
                GdrEmpty(guest);
                SocialCallback.OnStayOver(host, guest, false);
                bool away = false;
                foreach (InteractionInstance i in GdrOrders(guest)) if (i is GoInsideLot && i.Target == home) away = true;
                GdrEmpty(guest);
                bool sleeps = BedSleep.CanSleep(guest, true), calm = guest.IsSimInSituationWhichRulesOutMetaAutonomy;
                string group2 = GdrTired(host, guest);
                guest.Motives.SetValue(CommodityKind.Energy, 50f);
                SocialCallback.Goodbye(host, guest, "Goodbye", null, null);
                bool h1 = GdrGoesHome(guest);
                GdrEmpty(guest);
                line += "; stay over offered " + s1 + ", then sent to the first home " + away + "; tired " + tired + ", may sleep before " + early + ", after " + sleeps + ", stays without an order " + calm
                    + ", in the group/sent home when tired and when unhappy " + group2 + "; ask all to leave offered " + l1 + "; goodbye sends home " + h1;
                sound = sound && tired && !early;
                bool all = true;
                if (on)  // the order does not exist there without the fix, and EA's step would send home the real guests at the first home
                {
                    GdrEmpty(mate);
                    SocialCallback.EveryoneGoHome(host, guest, "Ask Everyone to Leave", null, null);
                    all = GdrGoesHome(guest) && GdrGoesHome(mate) && !GdrGoesHome(host);
                    line += "; all guests sent home " + all;
                }
                bool kept = Household.ActiveHousehold.LotHome == home;
                line += "; first home as before " + kept + ";";
                sound = sound && kept;
                return line + GdrVerdict(sound && !on && !g1 && !g2 && !s1 && !l1 && away && !sleeps && group2 == "False/True, False/True" && !h1, sound && g1 && g2 && s1 && l1 && !away && sleeps && calm && group2 == "True/False, False/False" && h1 && all);
            }
            finally
            {
                sGdrFrom.SetValue(null, from);
                sGdrTo.SetValue(null, to);
                GdrEmpty(guest);
                GdrEmpty(mate);
                GdrOwn(false);
                GdrJoin(host.SimDescription, false);
                if (own != null) own.Destroy();
            }
        }

        // ---- doctorinside ----

        static bool GdrHire(Sim s, int level)
        {
            CareerLocation loc = Career.FindClosestCareerLocation(s, OccupationNames.Medical);
            if (loc == null) return false;
            AcquireOccupationParameters p = new AcquireOccupationParameters(loc, false, false);
            p.ForceAutomaticChange = true;
            p.JumpStartJob = true;
            p.JumpStartLevel = loc.Career.CareerLevels["Base"][level];
            return s.CareerManager.AcquireOccupation(p) && s.Occupation is Medical && s.Occupation.CareerLevel >= Medical.kMinimumCareerLevelForEmergency;
        }

        // The alarm of this doctor goes off. Who was listed as a doctor there; null = no emergency.
        static List<Sim> GdrEmergency(Sim doctor)
        {
            ((GdrVoidFn)Bind(typeof(GdrVoidFn), doctor.Occupation, typeof(Medical).GetMethod("OnTriggerEmergency", kInstAll)))();  // bind-ok
            foreach (Sim s in doctor.LotCurrent.GetSims())
            {
                MedicalEmergencySituation m = MedicalEmergencySituation.GetMedicalEmergencySituation(s);
                if (m == null) continue;
                List<Sim> there = new List<Sim>((List<Sim>)sGdrDoctors.GetValue(m));
                m.Exit();
                for (int i = 0; i < 3; i++) GdrEmpty(GdrSim(i));
                return there;
            }
            return null;
        }

        static string GdrDoctorStep(string what)
        {
            if (what == "make")
            {
                string no = GdrFamilyProblem();
                if (no != null) return "SKIP: " + no;
                if (!GameUtils.IsInstalled(ProductVersion.EP2)) return "SKIP: Ambitions is not installed";
                string lots = GdrFindLots();
                if (sGdrLot == null) return "ready False: " + lots;
                string[] names = { "Doctor", "Second", "Patient" };
                bool put = true;
                for (int i = 0; i < 3; i++)
                {
                    if (GdrBorn(GdrPerson(names[i], CASAgeGenderFlags.YoungAdult), sGdrLot.EntryPoint()) == null) return "ready False: no body for " + names[i];
                    put = GdrPut(GdrSim(i), sGdrLot) && put;
                }
                bool a = GdrHire(GdrSim(0), 3), b = GdrHire(GdrSim(1), 3);
                return "ready " + (put && a && b) + ", all there " + put + ", doctors " + a + " " + b;
            }
            if (what != "force") return "unknown step";
            Sim one = GdrSim(0), two = GdrSim(1), patient = GdrSim(2);
            if (patient == null || !(one.Occupation is Medical) || !(two.Occupation is Medical)) return "SKIP: not made";
            if (sGdrPosture == null || sGdrDoctors == null || sGdrRunning == null || sGdrQueue == null || sGdrHead == null) return "SKIP: a field of the game was not found";
            if ((bool)sGdrRunning.GetValue(null)) return "SKIP: a real emergency is going on";
            object p1 = sGdrPosture.GetValue(one), p2 = sGdrPosture.GetValue(two);
            try
            {
                GdrJoin(one.SimDescription, true);
                GdrJoin(two.SimDescription, true);
                GdrEmpty(one);
                string line = "both can be played " + (one.IsSelectable && two.IsSelectable) + ", all there " + (one.LotCurrent == sGdrLot && two.LotCurrent == sGdrLot && patient.LotCurrent == sGdrLot) + ", first one is doing " + (one.CurrentInteraction == null ? "nothing" : one.CurrentInteraction.GetType().Name);
                List<Sim> free = GdrEmergency(one);
                sGdrPosture.SetValue(two, new InRabbitHolePosture(two, null));
                List<Sim> half = GdrEmergency(one);
                sGdrPosture.SetValue(one, new InRabbitHolePosture(one, null));
                List<Sim> inside = GdrEmergency(one);
                bool a = free != null && free.Contains(one) && free.Contains(two), b = half != null && half.Contains(one), blamed = half != null && half.Contains(two);
                line += "; both outside: emergency " + (free != null) + ", both listed " + a + "; second one inside: emergency " + (half != null) + ", first listed " + b + ", second listed " + blamed + "; first one inside: emergency " + (inside != null) + ";";
                bool sound = a && b && !(bool)sGdrRunning.GetValue(null);
                return line + GdrVerdict(sound && blamed && inside != null, sound && !blamed && inside == null);
            }
            finally
            {
                sGdrPosture.SetValue(one, p1);
                sGdrPosture.SetValue(two, p2);
                GdrJoin(one.SimDescription, false);
                GdrJoin(two.SimDescription, false);
            }
        }

        // ---- alienrepair ----

        // One repair of the stereo; what the game told about it.
        static string GdrMend(Sim s, GameObject thing, bool alien)
        {
            int repaired = 0, strange = 0;
            List<InteractionInstance> orders = GdrOrders(s);
            object head = sGdrHead.GetValue(s.InteractionQueue);
            InteractionInstance order = null;
            EventListener a = EventTracker.AddListener(EventTypeId.kRepairedObject, delegate(Event e) { if (e.TargetObject == thing) repaired++; return ListenerAction.Keep; }, s);
            EventListener b = EventTracker.AddListener(EventTypeId.kAlienRepaired, delegate(Event e) { if (e.TargetObject == thing) strange++; return ListenerAction.Keep; }, s);
            try
            {
                thing.Repairable.BreakObject(null, false);
                bool broken = thing.Repairable.Broken;
                if (alien)
                {
                    InteractionDefinition def = (InteractionDefinition)sGdrAlien.GetField("Singleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
                    order = def.CreateInstance(thing, s, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    orders.Insert(0, order);
                    sGdrHead.SetValue(s.InteractionQueue, true);
                }
                bool current = (s.CurrentInteraction != null && s.CurrentInteraction.GetType() == sGdrAlien) == alien;
                thing.Repairable.ForceRepaired(s);
                return "broken " + broken + ", right order " + current + ", whole again " + !thing.Repairable.Broken + ", repairs told " + repaired + ", alien repairs told " + strange;
            }
            finally
            {
                if (order != null) orders.Remove(order);
                sGdrHead.SetValue(s.InteractionQueue, head);
                EventTracker.RemoveListener(a);
                EventTracker.RemoveListener(b);
            }
        }

        static string GdrAlienStep(string what)
        {
            if (what == "make")
            {
                string no = GdrFamilyProblem();
                if (no != null) return "SKIP: " + no;
                if (!GameUtils.IsInstalled(ProductVersion.EP8)) return "SKIP: Seasons is not installed";
                return "ready " + (GdrBorn(GdrPerson("Mender", CASAgeGenderFlags.YoungAdult), Household.ActiveHousehold.LotHome.EntryPoint()) != null);
            }
            if (what != "force") return "unknown step";
            Sim s = GdrSim(0);
            if (s == null) return "SKIP: not made";
            if (sGdrAlien == null || sGdrQueue == null || sGdrHead == null) return "SKIP: a part of the game was not found";
            GameObject stereo = GlobalFunctions.CreateObjectOutOfWorld("StereoCheapContemporary") as GameObject;
            try
            {
                if (stereo == null || stereo.Repairable == null) return "SKIP: no stereo that can break";
                string plain = GdrMend(s, stereo, false), alien = GdrMend(s, stereo, true), fine = "broken True, right order True, whole again True, ";
                string line = "ordinary repair: " + plain + "; alien repair: " + alien + ";";
                bool sound = plain == fine + "repairs told 1, alien repairs told 0";
                return line + GdrVerdict(sound && alien == fine + "repairs told 0, alien repairs told 1", sound && alien == fine + "repairs told 1, alien repairs told 1");
            }
            finally { if (stereo != null) stereo.Destroy(); }
        }

        // ---- tripgraduate ----

        // A Sim at home and the copy from the trip, merged as GameStates.ImportTravellingHousehold does, then three midnights of the game. times: how often EA puts the Sim on the list of graduates.
        static string GdrTrip(CASAgeGenderFlags age, int days, GraduationType had, bool noSchools, bool school, out int times, out int day, out GraduationType end, out bool kept)
        {
            SimDescription home = null, trip = null;
            times = 0; day = -1; end = had; kept = false;
            try
            {
                home = Genetics.MakeSim(age, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                trip = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
                sGdrFamily.Add(home);
                sGdrFamily.Add(trip);
                if (home.AgingState == null || home.CareerManager == null) return "no aging or career data";
                home.UserDaysInCurrentAge = days;
                home.GraduationType = had;
                trip.UserDaysInCurrentAge = 1;
                trip.GraduationType = GraduationType.NoSchool;  // a midnight in a world without a school
                home.Fixup();
                School high = null;
                if (school)  // her own copy, as EA makes one for a pupil
                {
                    Occupation any = CareerManager.GetStaticOccupation(OccupationNames.SchoolHigh);
                    high = any == null ? null : any.Clone() as School;
                    if (high == null) return "no high school career";
                    high.OwnerDescription = home;
                    home.CareerManager.School = high;
                }
                home.MergeTravelInformation(trip);
                kept = high != null && home.CareerManager.GraduatedSchool == high;
                home.CareerManager.School = null;
                home.CareerManager.GraduatedSchool = null;
                day = home.UserDaysInCurrentAge;
                GdrDayFn midnight = (GdrDayFn)Bind(typeof(GdrDayFn), AgingManager.Singleton, typeof(AgingManager).GetMethod("CommonDayPassedUpdates", kInstAll));
                for (int i = 0; i < 3; i++)
                {
                    List<AgingState> list = new List<AgingState>();
                    bool silent = true;
                    midnight(home.AgingState, list, ref silent, noSchools);  // bind-ok
                    if (list.Contains(home.AgingState)) times++;
                    sGdrGraduating.SetValue(home.AgingState, false);  // the ceremony itself is not asked for
                }
                end = home.GraduationType;
                return home.YoungAdult ? null : "not a young adult after the merge";
            }
            finally
            {
                if (trip != null) { if (trip.Household != null) trip.Household.RemoveSimKeepHousehold(trip); trip.DisposeTravelImportedSimDesc(); }
                if (home != null) { if (home.Household != null) home.Household.RemoveSimKeepHousehold(home); home.Dispose(); }
            }
        }

        static string GdrGradStep(string what)
        {
            if (what == "make")
            {
                if (!GameUtils.IsInstalled(ProductVersion.EP4)) return "SKIP: Generations is not installed";
                return "ready " + (GdrPerson("Keeper", CASAgeGenderFlags.YoungAdult) != null);  // keeps the test family alive
            }
            if (what != "force") return "unknown step";
            if (sGdrFamily == null || sGdrGraduating == null) return "SKIP: not made";
            int[] t = new int[5], d = new int[5];
            GraduationType[] g = new GraduationType[5];
            bool[] k = new bool[5];
            string[] bad = new string[5];
            bad[0] = GdrTrip(CASAgeGenderFlags.Teen, 9, GraduationType.None, false, true, out t[0], out d[0], out g[0], out k[0]);
            bad[1] = GdrTrip(CASAgeGenderFlags.Teen, int.MaxValue, GraduationType.None, false, false, out t[1], out d[1], out g[1], out k[1]);
            bad[2] = GdrTrip(CASAgeGenderFlags.Teen, 9, GraduationType.Graduate, false, false, out t[2], out d[2], out g[2], out k[2]);
            bad[3] = GdrTrip(CASAgeGenderFlags.Teen, 9, GraduationType.None, true, false, out t[3], out d[3], out g[3], out k[3]);
            bad[4] = GdrTrip(CASAgeGenderFlags.YoungAdult, 9, GraduationType.None, false, false, out t[4], out d[4], out g[4], out k[4]);
            foreach (string b in bad) if (b != null) return "SKIP: " + b;
            string line = "teen of 9 days: days after the trip " + d[0] + ", graduates " + t[0] + " time(s), school kept " + k[0] + "; teen from Create-a-Sim: graduates " + t[1] + "; already graduated: graduates " + t[2] + "; town without a school: graduates " + t[3]
                + ", ends with " + g[3] + "; young adult before the trip: days " + d[4] + ", graduates " + t[4] + ";";
            bool sound = t[2] == 0 && t[3] == 0 && d[4] == 9 && t[4] == 0;
            return line + GdrVerdict(sound && d[0] == 9 && t[0] == 0 && t[1] == 0 && !k[0], sound && d[0] == 0 && t[0] == 1 && t[1] == 1 && k[0] && g[3] == GraduationType.NoSchool);
        }

        // ---- frightbladder ----

        static string GdrScare(Sim s, out bool bladder, out bool wets)
        {
            wets = false;
            bladder = !GdrNoBladder(s);
            s.BuffManager.AddElement(BuffNames.Terrified, Origin.None);
            BuffTerrified.BuffInstanceTerrified fear = s.BuffManager.GetElement(BuffNames.Terrified) as BuffTerrified.BuffInstanceTerrified;
            if (fear == null) return s.FirstName + " is not terrified";
            GdrEmpty(s);
            fear.RandomReactions();
            List<InteractionInstance> orders = GdrOrders(s);
            foreach (InteractionInstance i in orders) if (i is Sim.BladderFailure) wets = true;
            GdrEmpty(s);
            s.BuffManager.RemoveElement(BuffNames.Terrified);
            return null;
        }

        static string GdrFrightStep(string what)
        {
            if (what == "make")
            {
                string no = GdrFamilyProblem();
                if (no != null) return "SKIP: " + no;
                string[] names = { "Plain", "Mummy", "Plant" };
                for (int i = 0; i < 3; i++) if (GdrBorn(GdrPerson(names[i], CASAgeGenderFlags.YoungAdult), Household.ActiveHousehold.LotHome.EntryPoint()) == null) return "ready False: no body for " + names[i];
                bool m = sGdrMade[1].OccultManager.AddOccultType(OccultTypes.Mummy, false, false, false), p = sGdrMade[2].OccultManager.AddOccultType(OccultTypes.PlantSim, false, false, false);
                return "ready " + (m && p) + ", mummy " + m + ", PlantSim " + p;
            }
            if (what != "force") return "unknown step";
            if (GdrSim(2) == null) return "SKIP: not made";
            if (sGdrOff == null || sGdrQueue == null || sGdrHead == null) return "SKIP: a field of the game was not found";
            float chance = BuffTerrified.kChanceToPeeHimself;
            bool[] bladder = new bool[3], wets = new bool[3];
            try
            {
                BuffTerrified.kChanceToPeeHimself = 100f;
                for (int i = 0; i < 3; i++)
                {
                    string bad = GdrScare(GdrSim(i), out bladder[i], out wets[i]);
                    if (bad != null) return "SKIP: " + bad;
                }
            }
            finally { BuffTerrified.kChanceToPeeHimself = chance; }
            string line = "plain Sim: bladder " + bladder[0] + ", wets herself " + wets[0] + "; mummy: bladder " + bladder[1] + ", wets herself " + wets[1] + "; PlantSim: bladder " + bladder[2] + ", wets herself " + wets[2] + ";";
            bool sound = bladder[0] && wets[0] && !bladder[1] && !bladder[2];
            return line + GdrVerdict(sound && wets[1] && wets[2], sound && !wets[1] && !wets[2]);
        }

        public static object GuestSecondHomeCheck(string what) { return GdrCheck("guestsecondhome", what, kGdrGuest, GdrGuestStep); }
        public static object DoctorInsideCheck(string what) { return GdrCheck("doctorinside", what, kGdrDoctor, GdrDoctorStep); }
        public static object AlienRepairCheck(string what) { return GdrCheck("alienrepair", what, kGdrAlien, GdrAlienStep); }
        public static object TripGraduateCheck(string what) { return GdrCheck("tripgraduate", what, kGdrGrad, GdrGradStep); }
        public static object FrightBladderCheck(string what) { return GdrCheck("frightbladder", what, kGdrFright, GdrFrightStep); }
    }
}
