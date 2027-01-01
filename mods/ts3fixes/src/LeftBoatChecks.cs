using System;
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
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness checks of docs/12695. Real: EA's HouseholdContents, Business prank and Apologize test, and our own pass of bathroomwait. Forced: the flag that
    // says the family is moving, the boat's place, the job and the quarrel of two test Sims, the free will setting, toilets in use. Each is one command and
    // puts everything back; no world is left. Test game only, never saved.
    public static partial class Fixes
    {
        delegate void LbcPrank(Business b);
        delegate string LbcForce(Sim me);

        static object LbcCheck(string sw, string what, int slot, LbcForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = LbcWho();
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null) line += "no grown Sim of the family on the home lot; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 3; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + "; verdict: SETUP"; }
            DiagLine(line);
            return line;
        }

        // The selected Sim, or a grown one of the family when a child is selected or the selected Sim is out.
        static Sim LbcWho()
        {
            Sim a = Sim.ActiveActor;
            if (a == null || a.Household == null || a.LotHome == null) return null;
            if (LbcFits(a)) return a;
            foreach (Sim s in a.Household.Sims) if (LbcFits(s)) return s;
            return null;
        }

        static bool LbcFits(Sim s)
        {
            return s != null && !s.HasBeenDestroyed && s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.LotCurrent == s.LotHome && s.InteractionQueue != null && s.Inventory != null;
        }

        // ---- moveboat ----

        // EA's export of the family, as far as the pockets. Says whether the boat is in this Sim's pocket afterwards.
        static bool LbcExport(Household h, Sim me, BoatOwnable b, bool moving)
        {
            bool was = GameStates.IsMovingWorlds;
            HouseholdContents made = null;
            try
            {
                GameStates.IsMovingWorlds = moving;
                made = new HouseholdContents(h);
            }
            finally { GameStates.IsMovingWorlds = was; }
            foreach (ulong id in made.Inventories) if (id != 0) DownloadContent.DeleteInventory(id);
            return me.Inventory.Contains(b);
        }

        static string LbcBoat(Sim me)
        {
            Lot away = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l != me.LotHome && l.IsCommunityLot) { away = l; break; }
            Sim other = null;
            foreach (Sim s in me.Household.Sims) if (s != null && s != me) { other = s; break; }
            if (away == null || other == null) return "another lot " + (away != null) + ", a second Sim " + (other != null) + "; verdict: SETUP";
            BoatOwnable b = GlobalFunctions.CreateObjectOutOfWorld("BoatSpeedBoat", ProductVersion.EP10) as BoatOwnable;
            if (b == null) return "no speedboat (Island Paradise needed); verdict: SETUP";
            Boat had = me.GetReservedBoat();
            try
            {
                b.SetOwnerLot(me.LotHome);
                b.LotHome = me.LotHome;
                b.SetPosition(away.Position);
                b.AddToWorld();
                me.SetReservedBoat(b);
                bool ready = b.InWorld && !b.InInventory && b.LotCurrent != me.LotHome && !b.HasAnyOccupants() && me.Inventory.CanAdd(b) && me.GetReservedBoat() == b
                    && me.Household == Household.ActiveHousehold;
                string line = "boat out in the world " + b.InWorld + ", at home " + (b.LotCurrent == me.LotHome) + ", fits the pocket " + me.Inventory.CanAdd(b) + ", reserved " + (me.GetReservedBoat() == b) + ", empty " + !b.HasAnyOccupants();
                if (!ready) return line + "; verdict: SETUP";
                bool trip = LbcExport(me.Household, me, b, false);
                b.Driver = other;
                bool full = LbcExport(me.Household, me, b, true);
                b.Driver = null;
                bool stays = !trip && !full && !b.HasBeenDestroyed && b.InWorld && me.GetReservedBoat() == b;
                bool move = LbcExport(me.Household, me, b, true);
                bool free = me.GetReservedBoat() == null;
                return line + "; in the pocket: no move " + trip + ", somebody sits in it " + full + ", move " + move + "; still reserved " + !free + "; verdict: "
                    + (!stays || b.HasBeenDestroyed ? "WRONG" : !move ? "BROKEN" : free ? "FIXED" : "WRONG");
            }
            finally
            {
                b.Driver = null;
                me.SetReservedBoat(had);
                if (!b.HasBeenDestroyed) b.Destroy();
            }
        }

        public static object MoveBoatCheck(string what) { return LbcCheck("moveboat", what, kLbf, LbcBoat); }

        // ---- prankside ----

        static Sim LbcNpc(Vector3 pos)
        {
            SimDescription d = Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue);
            if (d == null) return null;
            d.FirstName = "Test";
            d.LastName = "Prank";
            Household.NpcHousehold.Add(d);
            return d.Instantiate(pos);
        }

        static void LbcAway(Sim s)
        {
            if (s == null) return;
            SimDescription d = s.SimDescription;
            s.Destroy();
            d.Dispose();
        }

        static bool LbcSorry(Sim a, Sim b)
        {
            GreyedOutTooltipCallback why = null;
            return SocialTest.TestApologize(a, b, null, false, ref why);
        }

        static string LbcPranks(Sim me)
        {
            Business job = CareerManager.GetStaticCareer(OccupationNames.Business) as Business;  // EA's pattern of the career, its prank fields are put back
            FieldInfo mJob = typeof(CareerManager).GetField("mJob", kInstAll), show = typeof(Career.Event).GetField("DisplayType", kInstAll);
            FieldInfo amount = typeof(Business).GetField("kSTCValueOnPranks", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo perform = typeof(Business.PlayPrankOnCoworker).GetMethod("PerformPrank", kInstAll);
            if (job == null || mJob == null || show == null || perform == null || amount == null || EventTracker.Instance == null)
                return "business career " + (job != null) + ", job field " + (mJob != null) + ", display field " + (show != null) + ", prank method " + (perform != null) + ", prank strength " + (amount != null) + ", events " + (EventTracker.Instance != null) + "; verdict: SETUP";
            SimDescription wasDoer = job.SimConspiringPrank, wasVictim = job.SimAffectedByPrank, wasLast = job.LastPrankedSim;
            bool wasSet = job.IsPrankSet, wasGood = job.WasLastPrankSuccessful;
            Sim doer = null, victim = null, told = null;  // told: who insulted whom, as the game's event says it; gossip is made from it
            EventListener ear = null;
            try
            {
                doer = LbcNpc(me.Position);
                victim = LbcNpc(me.Position);
                if (doer == null || victim == null) return "test Sims made False; verdict: SETUP";
                mJob.SetValue(doer.SimDescription.CareerManager, job);
                object ev = Activator.CreateInstance(typeof(Business.PlayPrankOnCoworker), true);
                show.SetValue(ev, Enum.Parse(show.FieldType, "None"));  // no window in this call
                LbcPrank play = (LbcPrank)Bind(typeof(LbcPrank), ev, perform);
                Relationship r = Relationship.Get(doer, victim, true);
                r.LTR.UpdateLiking(-40f);
                job.SimConspiringPrank = doer.SimDescription;
                job.SimAffectedByPrank = victim.SimDescription;
                ear = EventTracker.AddListener(EventTypeId.kInsulting, delegate(Event e)
                {
                    if ((e.Actor == doer && e.TargetObject == victim) || (e.Actor == victim && e.TargetObject == doer)) told = e.Actor as Sim;
                    return ListenerAction.Keep;
                });
                int tries = 0;
                bool insult = false;
                while (!insult && tries < 60)
                {
                    tries++;
                    r.STC.Set(doer.SimDescription, victim.SimDescription, CommodityTypes.Steamed, 150f);  // a quarrel without a side
                    if (!r.STC.InNegativeContext) return "a quarrel before the prank False; verdict: SETUP";
                    job.LastPrankedSim = null;
                    job.IsPrankSet = true;
                    told = null;
                    play(job);
                    if (job.WasLastPrankSuccessful) return "the prank went wrong False, liking " + r.LTR.Liking.ToString("0") + "; verdict: SETUP";
                    insult = r.STC.CurrentCommodity == CommodityTypes.Insulting;  // the one result that also makes gossip
                }
                if (!insult) return "60 pranks without an insult; verdict: SETUP";
                bool isDoer = r.STC.PerceivedSim == doer.SimDescription, isVictim = r.STC.PerceivedSim == victim.SimDescription;
                bool a = LbcSorry(doer, victim), b = LbcSorry(victim, doer);
                DiagLine("prankside: after " + tries + " pranks " + r.STC.CurrentCommodity + " " + r.STC.CurrentCommodityValue.ToString("0"));
                return "the prank went wrong True; seems rude: prankster " + isDoer + ", victim " + isVictim + "; told as the one who insulted: prankster " + (told == doer) + ", victim " + (told == victim) + "; can apologize: prankster " + a + ", victim " + b
                    + "; strength as the game gives " + (r.STC.CurrentCommodityValue == (int)amount.GetValue(null)) + "; verdict: "
                    + (isVictim && told == victim && b && !a ? "BROKEN" : isDoer && told == doer && a && !b ? "FIXED" : "WRONG");
            }
            finally
            {
                if (ear != null) EventTracker.RemoveListener(ear);
                job.SimConspiringPrank = wasDoer;
                job.SimAffectedByPrank = wasVictim;
                job.LastPrankedSim = wasLast;
                job.IsPrankSet = wasSet;
                job.WasLastPrankSuccessful = wasGood;
                if (doer != null) mJob.SetValue(doer.SimDescription.CareerManager, null);  // before she goes: the job is not hers
                LbcAway(doer);
                LbcAway(victim);
            }
        }

        public static object PrankSideCheck(string what) { return LbcCheck("prankside", what, kPks, LbcPranks); }

        // ---- bathroomwait and free will ----

        // Our orders for this Sim since "before": taken away again.
        static bool LbcOrders(Sim me, List<InteractionInstance> before)
        {
            bool any = false;
            foreach (InteractionInstance i in new List<InteractionInstance>(me.InteractionQueue.InteractionList))
                if (i != null && !before.Contains(i) && (i.Target is Toilet || i.Target is IShowerable)) { any = true; me.InteractionQueue.CancelInteraction(i, false); }
            return any;
        }

        // Every toilet and shower in use, one pass, all free again, one more pass. Waits and order of this Sim.
        static string LbcPass(Sim me, Sim user, List<GameObject> baths, out bool sent)
        {
            Dictionary<ulong, BwWait> wait = new Dictionary<ulong, BwWait>();
            Dictionary<ulong, BwClaim> claim = new Dictionary<ulong, BwClaim>();
            List<InteractionInstance> before = new List<InteractionInstance>(me.InteractionQueue.InteractionList);
            sBwOff.Clear();
            foreach (GameObject o in baths) o.AddToUseList(user);
            try { BwPass(me.Household, wait, claim); }
            finally { foreach (GameObject o in baths) o.RemoveFromUseList(user); }
            bool waits = wait.ContainsKey(me.ObjectId.Value);
            BwPass(me.Household, wait, claim);
            sent = LbcOrders(me, before);
            return "waits " + waits + " sent " + sent;
        }

        // The same for the shower in place of an accident: toilets in use, showers free.
        static bool LbcShower(Sim me, Sim user, List<GameObject> baths)
        {
            List<InteractionInstance> before = new List<InteractionInstance>(me.InteractionQueue.InteractionList);
            foreach (GameObject o in baths) if (o is Toilet) o.AddToUseList(user);
            try { ShpPush(me, false); }
            finally { foreach (GameObject o in baths) if (o is Toilet) o.RemoveFromUseList(user); }
            bool sent = LbcOrders(me, before);
            ShpRun r;
            if (sShp.TryGetValue(me.ObjectId.Value, out r)) ShpDrop(r);
            return sent;
        }

        // The setting under test is about the selected Sim, and that may be a child or somebody away: a grown one at home is selected for this call.
        static string LbcWill(Sim me)
        {
            Sim chosen = Sim.ActiveActor;
            if (me == chosen) return LbcWillOf(me);
            PlumbBob.ForceSelectActor(me);
            try { return Sim.ActiveActor == me ? LbcWillOf(me) : "a grown Sim at home selected False; verdict: SETUP"; }
            finally { PlumbBob.ForceSelectActor(chosen); }
        }

        static string LbcWillOf(Sim me)
        {
            Lot home = me.LotHome;
            Sim user = null;
            foreach (Sim s in me.Household.Sims) if (s != null && s != me) { user = s; break; }
            List<GameObject> baths = new List<GameObject>();
            int toilets = 0, showers = 0;
            foreach (Toilet t in home.GetObjects<Toilet>()) if (t != null && !t.InUse) { baths.Add(t); toilets++; }
            foreach (GameObject o in FpObjects(home, FacilityPlanCore.kShower)) if (o != null && !o.InUse && !baths.Contains(o)) { baths.Add(o); showers++; }
            string line = "toilets " + (toilets > 0) + ", showers " + (showers > 0) + ", a second Sim " + (user != null), skip = BwSkip(me, home);
            if (toilets == 0 || showers == 0 || user == null || skip != null) return line + ", kept by " + (skip ?? "nothing") + "; verdict: SETUP";
            AutonomyLevel level = AutonomyRestrictions.GetLevel();
            bool selected = AutonomyRestrictions.sDisableAutonomyForSelectedSim;
            int held = 0;  // the test game switches the family's autonomy off by another count
            Dictionary<Sim, float> bladder = new Dictionary<Sim, float>();
            try
            {
                while (me.Autonomy.AutonomyDisabled && held < 20) { me.Autonomy.DecrementAutonomyDisabled(); held++; }
                foreach (Sim s in me.Household.AllActors)
                    if (s != null && s.Motives != null && s.Motives.HasMotive(CommodityKind.Bladder)) { bladder[s] = s.Motives.GetValue(CommodityKind.Bladder); s.Motives.SetValue(CommodityKind.Bladder, s == me ? -50f : 90f); }
                bool a, b, c;
                AutonomyRestrictions.sDisableAutonomyForSelectedSim = false;
                AutonomyRestrictions.SetLevel(AutonomyLevel.One);
                string one = LbcPass(me, user, baths, out a);
                bool wet = LbcShower(me, user, baths);
                AutonomyRestrictions.SetLevel(AutonomyLevel.Three);
                AutonomyRestrictions.sDisableAutonomyForSelectedSim = true;
                string two = LbcPass(me, user, baths, out b);
                AutonomyRestrictions.sDisableAutonomyForSelectedSim = false;
                bool dry = LbcShower(me, user, baths);
                string three = LbcPass(me, user, baths, out c);
                int[] n = PatchCounters();  // read here: the real loop can count again as soon as this call is over
                return line + "; free will lowest: " + one + ", shower " + wet + "; off for the selected Sim: " + two + "; on: " + three + ", shower " + dry
                    + "; always 0 " + (kFwoDone - 1) + "=" + n[kFwoDone - 1] + ", not sent " + kFwoDone + "=" + n[kFwoDone] + ", errors " + kFwoErrors + "=" + n[kFwoErrors] + "; verdict: "
                    + (!c || !dry ? "SETUP" : a || b || wet ? "BROKEN" : "FIXED");
            }
            finally
            {
                AutonomyRestrictions.sDisableAutonomyForSelectedSim = selected;
                AutonomyRestrictions.SetLevel(level);
                for (; held > 0; held--) me.Autonomy.IncrementAutonomyDisabled();
                foreach (KeyValuePair<Sim, float> k in bladder) k.Key.Motives.SetValue(CommodityKind.Bladder, k.Value);
                sBwOff.Clear();
            }
        }

        public static object BathroomWaitCheck(string what) { return LbcCheck("bathroomwait", what, kFwoDone - 1, LbcWill); }
    }
}
