using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of SocialNeedy.cs (docs/12799). A woman and three cats of the check's own live on an empty lot of the town; nobody of the town is touched.
    // Every step runs in a task of its own and the repro asks again. Fires on the home lot are put out at the start and the end.
    //   socialneedy:   a visit made for the check has the three cats on its list (Social -95, -70, 20); the game's own TriggerCollection takes them.
    //   socialwarnall: two cats fall to -95 one after the other; the game's own SetSocialWorkerTrigger warns. The family counts as played for that moment (nothing sleeps).
    public static partial class Fixes
    {
        delegate string NdyWork(bool on);
        delegate void NdyTakeFn(Sim actor);
        delegate void NdyTellFn(DaycareWorkdaySituation daycareSituation);

        static readonly List<SimDescription> sNdyMade = new List<SimDescription>();
        static Household sNdyHome;
        static Lot sNdyLot;
        static string sNdySaid = "", sNdyAsked = "";
        static bool sNdyBusy;

        public static object SocialneedyCheck(string what) { return NdyAsk("socialneedy", kNdyTake, what, what == "force" ? NdyTakeForce : what == "clean" ? (NdyWork)NdyClean : null); }
        public static object SocialwarnallCheck(string what) { return NdyAsk("socialwarnall", kNdyWarn, what, what == "force" ? NdyWarnForce : what == "clean" ? (NdyWork)NdyClean : null); }

        static object NdyAsk(string sw, int slot, string what, NdyWork work)
        {
            bool on = ShortcutOn(sw);
            string head = sw + " " + what + " (switch " + (on ? "on" : "off") + "): ", key = sw + what + on;
            if (what == "result")
            {
                int[] c = PatchCounters();
                string sum = head + "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                DiagLine(sum);
                return sum;
            }
            if (sNdyBusy) return head + "running";
            if (sNdySaid.Length > 0 && sNdyAsked == key) return head + sNdySaid;
            if (work == null) return head + "force, clean or result";
            sNdyBusy = true;
            Simulator.AddObject(new LoopTask(delegate { NdyRun(work, key, head, on); }));
            return head + "running";
        }

        static void NdyRun(NdyWork work, string key, string head, bool on)
        {
            string r = "stopped";
            try { r = NdyFires() + work(on) + NdyFires(); }
            catch (ResetException) { throw; }
            catch (Exception e) { r = "failed: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Replace("\r", "").Replace("\n", " < "); }
            finally { sNdySaid = r; sNdyAsked = key; sNdyBusy = false; }
            DiagLine(head + r);
        }

        static string NdyFires()
        {
            string said = "";
            foreach (Lot lot in new Lot[] { Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome, sNdyLot })
            {
                if (lot == null || !lot.IsFireOnLot()) continue;
                int n = 0;
                foreach (Fire f in new List<Fire>(lot.GetObjects<Fire>())) { n++; f.ExtinguishFireNow(true); }
                for (int i = 0; i < 300 && lot.IsFireOnLot(); i++) Simulator.Sleep(0u);
                said += "; fires put out " + n + ", still burning " + lot.IsFireOnLot() + "; ";
            }
            return said;
        }

        // ---- the family ----

        // null when it stands, else why not. Sleeps.
        static string NdyFamily()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return "Pets is not installed";
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsResidentialLot && l.Household == null && l.EffectiveHousehold == null && DaycareWorkdaySituation.GetDaycareWorkdaySituationForLot(l) == null) { sNdyLot = l; break; }
            if (sNdyLot == null) return "no empty lot to live on in this town";
            for (int i = 0; i < 4; i++)
            {
                SimDescription d = i == 0 ? Genetics.MakeSim(CASAgeGenderFlags.YoungAdult, CASAgeGenderFlags.Female, GameUtils.GetCurrentWorld(), uint.MaxValue)
                    : GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Adult, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
                if (d == null) return "no Sim was made";
                d.FirstName = "Nia" + i; d.LastName = "Ndytest";
                sNdyMade.Add(d);
            }
            sNdyHome = Household.Create();
            foreach (SimDescription d in sNdyMade) sNdyHome.Add(d);
            sNdyLot.MoveIn(sNdyHome);
            foreach (SimDescription d in sNdyMade) if (d.Instantiate(sNdyLot.EntryPoint()) == null) return "a Sim did not come into the world";
            for (int i = 0; i < 60; i++) Simulator.Sleep(0u);
            if (sNdyLot.EffectiveHousehold != sNdyHome || sNdyHome.LotHome != sNdyLot) return "the family does not live on the lot";
            foreach (SimDescription d in sNdyMade)
            {
                Sim s = d.CreatedSim;
                if (s == null || s.HasBeenDestroyed || !s.Motives.HasMotive(CommodityKind.Social) || !s.Motives.HasMotive(CommodityKind.Hunger)) return "a Sim has no needs yet";
            }
            return null;
        }

        static void NdyNeeds(int cat, float social)
        {
            Sim s = sNdyMade[cat].CreatedSim;
            s.Motives.SetValue(CommodityKind.Hunger, 50f);
            s.Motives.SetValue(CommodityKind.Social, social);
        }

        static string NdyClean(bool on)
        {
            string bad = "";
            int n = 0;
            List<SimDescription> left = new List<SimDescription>();
            if (sNdyLot != null && sNdyHome != null && sNdyLot.Household == sNdyHome) sNdyLot.MoveOut(sNdyHome);
            foreach (SimDescription d in sNdyMade)
                try
                {
                    if (!d.IsValidDescription) continue;
                    if (d.CreatedSim != null && !d.CreatedSim.HasBeenDestroyed) d.CreatedSim.Destroy();
                    if (d.Household != null) { if (d.Household == sNdyHome) d.Household.Remove(d); else d.Household.RemoveTemporary(d); }
                    d.Dispose(true, false, false);
                    n++;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { bad += " " + e.GetType().Name; left.Add(d); }
            sNdyMade.Clear();
            sNdyMade.AddRange(left);  // the next clean tries them again
            if (sNdyHome != null) sNdyWarnings.Remove(sNdyHome.HouseholdId);
            if (left.Count == 0) { sNdyHome = null; sNdyLot = null; }
            return "cleaned " + n + " Sims" + (bad == "" ? ", failed 0" : ", failed:" + bad);
        }

        static string NdyPlay(bool on, int slot, NdyWork play)
        {
            string old = NdyClean(on);
            if (sNdyMade.Count > 0) return "verdict: SETUP, Sims of an earlier check are still here; " + old;
            for (int i = 0; i < 3; i++) PatchCounters()[slot + i] = 0;
            string r;
            try { string no = NdyFamily(); r = no != null ? "verdict: SETUP, " + no : play(on); }
            finally { sNdyCleaned = NdyClean(on); }
            return r + "; " + sNdyCleaned;
        }
        static string sNdyCleaned = "";

        // ---- socialneedy ----

        static string NdyTakeForce(bool on) { return NdyPlay(on, kNdyTake, NdyTakePlay); }

        // A visit that is only a list, as the game's Init and WaitToRoute leave it: every pet on it, their aging stopped. EA's DeathTransitionStarted takes
        // a Sim off the aging list; simler90's core only cancels its alarms and leaves it on the list (run multi-29i). There the check takes it off with the
        // game's own RemoveSimDescription, so that "those who stay age again" is asked with either game. sNdyOwnStop: how many the game took off by itself.
        static int sNdyOwnStop;
        static SocialWorkerChildAbuseSituation NdyVisit(List<Sim> cats)
        {
            SocialWorkerChildAbuseSituation v = (SocialWorkerChildAbuseSituation)Activator.CreateInstance(sFedVisit, true);
            LoadSaveManager.ObjectGroupsPostLoad -= v.PostLoad;
            Situation.sAllSituations.Remove(v);
            FieldInfo lot = null;
            for (Type t = sFedVisit; t != null && lot == null; t = t.BaseType) lot = t.GetField("mLot", kFedAll);
            lot.SetValue(v, sNdyLot);
            ((List<Sim>)sFedPets.GetValue(v)).AddRange(cats);
            ((List<Sim>)sFedCollect.GetValue(v)).AddRange(cats);
            sFedTakePets.SetValue(v, true);
            sNdyOwnStop = 0;
            foreach (Sim s in cats)
            {
                if (s.SimDescription.AgingState == null) continue;
                s.SimDescription.AgingState.DeathTransitionStarted();
                if (NdyAges(s.SimDescription)) AgingManager.Singleton.RemoveSimDescription(s.SimDescription);
                else sNdyOwnStop++;
            }
            return v;
        }

        static bool NdyAges(SimDescription d)
        {
            IList all = typeof(AgingManager).GetField("AgingStates", kFedAll).GetValue(AgingManager.Singleton) as IList;
            return all != null && d.AgingState != null && all.Contains(d.AgingState);
        }

        // The game's own taking from a distance. The cats it takes go into a cat pool of the check's own, so no animal of the town has to make room. Sleeps.
        static void NdyTake(SocialWorkerChildAbuseSituation v)
        {
            Dictionary<PetPoolType, PetPool> pools = typeof(PetPoolManager).GetField("sPetPoolManager", kFedAll).GetValue(null) as Dictionary<PetPoolType, PetPool>;
            PetPool real;
            pools.TryGetValue(PetPoolType.AdoptCat, out real);
            SocialWorkerChildAbuseSituation.RouteToLot way = new SocialWorkerChildAbuseSituation.RouteToLot(v);
            Situation.sAllSituations.Remove(way);
            try
            {
                pools[PetPoolType.AdoptCat] = new PetPool(PetPoolType.AdoptCat);
                ((NdyTakeFn)Bind(typeof(NdyTakeFn), way, typeof(SocialWorkerChildAbuseSituation.RouteToLot).GetMethod("TriggerCollection", kFedAll)))(sNdyMade[0].CreatedSim);
            }
            finally { if (real != null) pools[PetPoolType.AdoptCat] = real; else pools.Remove(PetPoolType.AdoptCat); }
        }

        // The game's own message for a family she cannot reach. The selected Sim, who is on another lot, stands in for the worker.
        static string NdyFarMessage(List<Sim> cats)
        {
            Sim away = Sim.ActiveActor;
            if (away == null || away.LotCurrent == sNdyLot) return "no Sim on another lot";
            SocialWorkerChildAbuseSituation v = NdyVisit(cats);
            typeof(ServiceSituation).GetField("Worker", kFedAll).SetValue(v, away);
            SocialWorkerChildAbuseSituation.RouteToLot way = new SocialWorkerChildAbuseSituation.RouteToLot(v);
            Situation.sAllSituations.Remove(way);
            List<object> before = NdyMessages();
            ((NdyTellFn)Bind(typeof(NdyTellFn), way, typeof(SocialWorkerChildAbuseSituation.RouteToLot).GetMethod("DisplayScoldTNS", kFedAll)))(null);
            int told = NdyNew(before), left = ((List<Sim>)sFedCollect.GetValue(v)).Count;
            bool mark = (bool)sFedTakePets.GetValue(v);
            return (told == 0 && left == 0 && !mark ? "right" : "wrong") + ", messages " + told + ", left on the list " + left + ", mark to take " + mark;
        }

        static string NdyTakePlay(bool on)
        {
            List<Sim> cats = new List<Sim>();
            for (int i = 1; i < 4; i++) { AgingManager.Singleton.AddSimDescription(sNdyMade[i]); cats.Add(sNdyMade[i].CreatedSim); }
            NdyNeeds(1, -95f); NdyNeeds(2, -70f); NdyNeeds(3, 20f);
            bool low = cats[0].IsPetBelowSocialWorkerThresholds(), low2 = cats[1].IsPetBelowSocialWorkerThresholds() || cats[2].IsPetBelowSocialWorkerThresholds();
            bool aged = NdyAges(sNdyMade[1]) && NdyAges(sNdyMade[2]) && NdyAges(sNdyMade[3]);
            SocialWorkerChildAbuseSituation v = NdyVisit(cats);
            bool stopped = !NdyAges(sNdyMade[1]) && !NdyAges(sNdyMade[2]) && !NdyAges(sNdyMade[3]);
            int own = sNdyOwnStop;
            NdyTake(v);
            bool one = sNdyMade[1].Household == sNdyHome, two = sNdyMade[2].Household == sNdyHome, three = sNdyMade[3].Household == sNdyHome;
            bool aging = two && three && NdyAges(sNdyMade[2]) && NdyAges(sNdyMade[3]);
            string s = "three cats, below the limit: first " + low + ", others " + low2 + ", aging " + aged + ", stopped for the visit " + stopped + " (by the game alone " + own + " of 3); after the taking still at home: first " + one + ", second " + two + ", third " + three
                + ", those who stay age again " + aging;
            string rest = "not asked";
            bool good = true;
            if (on && two && three)
            {
                // The door, nobody below the limit any more: the list is empty, the mark is off, and with the woman there she is scolded, without her the worker leaves at once.
                cats.RemoveAt(0);
                v = NdyVisit(cats);
                bool here = FedGrownHere(sNdyLot), leave = NdyLook(v);
                int left = ((List<Sim>)sFedCollect.GetValue(v)).Count;
                bool mark = (bool)sFedTakePets.GetValue(v), again = NdyAges(sNdyMade[2]) && NdyAges(sNdyMade[3]);
                good = left == 0 && !mark && leave == !here && again;
                rest = "left on the list " + left + ", mark to take " + mark + ", a grown Sim there " + here + ", leaves at once " + leave + ", aging " + again;
                string told = NdyFarMessage(cats);
                good = good && told.StartsWith("right", StringComparison.Ordinal);
                rest += "; she cannot reach the lot, nobody below the limit: " + told;
            }
            s += "; at the door with nobody below the limit: " + rest;
            if (!low || low2 || !aged || !stopped) return "verdict: SETUP, " + s;
            if (!one && !two && !three) return "verdict: BROKEN, " + s;
            return (!one && two && three && aging && good ? on ? "verdict: FIXED, " : "verdict: NOBUG, " : "verdict: UNCLEAR, ") + s;
        }

        // ---- socialwarnall ----

        static string NdyWarnForce(bool on) { return NdyPlay(on, kNdyWarn, NdyWarnPlay); }

        static List<object> NdyMessages()
        {
            List<object> all = new List<object>();
            IDictionary d = typeof(Sims3.UI.NotificationManager).GetField("mNotifications", kFedAll).GetValue(Sims3.UI.NotificationManager.Instance) as IDictionary;
            if (d != null) foreach (object l in d.Values) foreach (object n in (IList)l) all.Add(n);
            return all;
        }

        static int NdyNew(List<object> before)
        {
            int n = 0;
            foreach (object m in NdyMessages()) if (!before.Contains(m)) n++;
            return n;
        }

        // No sleep in here.
        static string NdyWarnPlay(bool on)
        {
            if (Sims3.UI.NotificationManager.Instance == null) return "verdict: SETUP, no messages in this game yet";
            Service svc = NdyService();
            if (svc == null) return "verdict: SETUP, no social worker in this town";
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFedAll);
            object was = sel.GetValue(PlumbBob.Singleton);
            Household h = sNdyHome;
            Sim a = sNdyMade[1].CreatedSim, b = sNdyMade[2].CreatedSim, c = sNdyMade[3].CreatedSim;
            NdyNeeds(1, 20f); NdyNeeds(2, 20f); NdyNeeds(3, 20f);
            int first, second, more;
            bool watch, sameAlarm;
            List<object> before = NdyMessages();
            try
            {
                sel.SetValue(PlumbBob.Singleton, sNdyMade[0].CreatedSim);
                h.ResetSocialWorkerTrigger();
                NdyNeeds(1, -95f);
                h.SetSocialWorkerTrigger(a, CommodityKind.Social);  // does nothing when the need has warned already
                watch = (bool)sFedWatch.GetValue(h);
                object alarm = sFedAlarm.GetValue(h);
                first = NdyNew(before);
                NdyNeeds(2, -95f);
                h.SetSocialWorkerTrigger(b, CommodityKind.Social);
                second = NdyNew(before);
                h.SetSocialWorkerTrigger(a, CommodityKind.Social);  // named already
                h.SetSocialWorkerTrigger(b, CommodityKind.Social);
                h.SetSocialWorkerTrigger(c, CommodityKind.Social);  // is all right
                more = NdyNew(before);
                sameAlarm = alarm.Equals(sFedAlarm.GetValue(h)) && (bool)sFedWatch.GetValue(h);
            }
            finally
            {
                svc.ClearServiceForLot(h.LotHome);
                h.ResetSocialWorkerTrigger();
                sel.SetValue(PlumbBob.Singleton, was);
            }
            string s = "messages after the first cat falls below the limit " + first + ", after the second " + second + ", after three more calls " + more + ", a warning runs " + watch + ", still the same alarm " + sameAlarm;
            if (!watch || first != 1) return "verdict: SETUP, " + s;
            if (second == 1 && more == 1 && sameAlarm) return (on ? "verdict: UNCLEAR, " : "verdict: BROKEN, ") + s;
            return (second == 2 && more == 2 && sameAlarm ? on ? "verdict: FIXED, " : "verdict: NOBUG, " : "verdict: UNCLEAR, ") + s;
        }
    }
}
