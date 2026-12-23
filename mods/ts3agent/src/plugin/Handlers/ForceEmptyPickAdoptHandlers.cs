using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro for docs/929 par. 4, site 3: emptypickadopt_force, ops setup|trigger|read|undo.
    // A family made for the test (one young adult, who asked for the adoption) gets a free furnished house and is on another lot. EA's
    // service makes the social worker, the car and the visit; the worker is put on the lot. trigger enters EA's hand-over step while the
    // family is not the played one (so EA opens no window), takes the queued drive away out again, writes the answer a player would have
    // given in the window (a girl, child) and calls EA's own step for "the window was answered". EA charges and informs only the family
    // that is played: for the length of that one call the young adult counts as the selected Sim.
    // read prints "emptypickend adoption force (switch off|on, hh off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    // Not shown: what the game does with the worker after the error (here the test step catches it).
    public static partial class Handlers
    {
        static void RegisterForceEmptyPickAdopt() { Dispatcher.Register("emptypickadopt_force", FepaRun); }

        delegate ServiceSituation FepaMakeVisit(Lot lot, Sim worker, int cost, ObjectGuid asker);
        delegate void FepaBook(Sim worker, Lot lot, ServiceSituation visit);
        delegate SimDescription FepaFind(Lot lot);
        delegate void FepaClear();
        const BindingFlags kFepaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFepaFunds = 10000;  // our number: enough for the fee
        static int[] sFepaBase;
        static bool sFepaSet, sFepaDone, sFepaNewWorker;
        static string sFepaError;
        static Household sFepaFamily;
        static Lot sFepaLot;
        static SimDescription sFepaGrown, sFepaWorkerDesc;
        static Sim sFepaWorker;
        static Service sFepaService;
        static SocialWorkerAdoptionSituation sFepaVisit;
        static int sFepaCost, sFepaFundsWas, sFepaPaid, sFepaNotices, sFepaThings;

        static object FepaRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup")
            {
                FepaUndo();
                sFepaSet = true;
                try { FepaSetup(); }
                catch (Exception) { FepaUndo(); throw; }
                r["cost"] = sFepaCost;
                return r;
            }
            if (op == "undo") { r["undone"] = sFepaSet; FepaUndo(); return r; }
            if (!sFepaSet || sFepaVisit == null) throw new McpException("emptypickadopt_force: run op setup first");
            int[] c = FlfCounters("emptypickadopt_force");
            if (op == "trigger") { sFepaBase = (int[])c.Clone(); FepaTrigger(); r["error"] = sFepaError; r["paid"] = sFepaPaid; return r; }
            if (op != "read") throw new McpException("emptypickadopt_force: op setup|trigger|read|undo");
            if (!sFepaDone) throw new McpException("emptypickadopt_force: run op trigger before read");

            bool on = ModOn("emptypickend") == true, hh = ModOn("emptypickendhh") == true;
            int left = c[7621] - sFepaBase[7621], taken = c[7626] - sFepaBase[7626], err = c[7622] - sFepaBase[7622];
            bool gone = sFepaWorker == null || sFepaWorker.HasBeenDestroyed || !sFepaWorker.InWorld || sFepaWorker.LotCurrent != sFepaLot;
            bool free = !sFepaService.IsServiceRequested(sFepaLot) && !sFepaService.IsAnySimAssignedToLot(sFepaLot);
            bool open = !sFepaVisit.SituationExited;
            int paid = sFepaFundsWas - sFepaFamily.FamilyFunds, stolen = sFepaThings - FepaThings();
            bool child = sFepaFamily.AllSimDescriptions.Count != 1;
            bool noLoss = sFepaPaid == 0 && paid == 0 && !child && stolen <= 0 && sFepaCost > 0;
            bool bad = sFepaError == "ArgumentException The list is empty." && noLoss && sFepaNotices == 0 && open && !free;
            bool good = sFepaError == null && noLoss && sFepaNotices == 1 && !open && gone && free;
            string verdict = err != 0 ? "NOBUG"
                : !on && bad && left == 1 && taken == 0 ? "BROKEN"
                : on && hh && good && left == 0 && taken == 1 ? "FIXED" : "NOBUG";
            string line = "emptypickend adoption force (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): error " + (sFepaError ?? "none")
                + ", fee " + sFepaCost + ", paid " + paid + ", notices " + sFepaNotices + ", child in the family " + (child ? "yes" : "no")
                + ", worker gone " + (gone ? "yes" : "no") + ", visit " + (open ? "open" : "ended") + ", next adoption possible " + (free ? "yes" : "no")
                + ", things missing on the lot " + stolen + "; left " + left + ", taken " + taken + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            r["line"] = line;
            r["left"] = gone && free && !open;  // the repro waits for this in the arm on
            return r;
        }

        static void FepaSetup()
        {
            sFepaService = typeof(SocialWorkerAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerAdoption").GetProperty("Instance", kFepaAll).GetValue(null, null) as Service;
            if (sFepaService == null) throw new McpException("setup: no adoption service in this world");
            Lot away = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.IsApartmentLot || l.IsDormitoryLot || l.IsHouseboatLot() || l.IsPlayerHomeLot || l.IsReservedForPlayer || l.IsHomeLotOfVacationingFamily) continue;
                if (l.Household == null && sFepaLot == null && l.HasValidStreetParking() && !l.IsFireOnLot() && l.GetObjects<GameObject>().Length >= 20) sFepaLot = l;
                else if (l.Household != null && !l.Household.IsActive && away == null) away = l;
            }
            if (sFepaLot == null || away == null) throw new McpException("setup: no free furnished house, or no second family's lot");
            sFepaFamily = Household.Create();
            sFepaFamily.SetName("Test");
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = CASAgeGenderFlags.YoungAdult; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = "Grown"; spec.FamilyName = "Test";
            spec.Normalize();
            sFepaGrown = spec.Instantiate();
            sFepaFamily.Add(sFepaGrown);
            SpawnedSims().Add(sFepaGrown.SimDescriptionId);  // remove_sims gets her even when undo is not reached
            sFepaFamily.SetFamilyFunds(kFepaFunds);
            sFepaLot.MoveIn(sFepaFamily);
            Sim s = sFepaGrown.CreatedSim ?? sFepaGrown.Instantiate(away.EntryPoint());
            if (s == null) throw new McpException("setup: the test Sim got no body");
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(away.EntryPoint());

            List<SimDescription> before = new List<SimDescription>((List<SimDescription>)typeof(Service).GetField("mPool", kFepaAll).GetValue(sFepaService));
            sFepaWorkerDesc = ((FepaFind)Delegate.CreateDelegate(typeof(FepaFind), sFepaService, "FindSimForAssignment"))(sFepaLot);  // bind-ok: looked up from the service's own class, so an override is found
            if (sFepaWorkerDesc == null) throw new McpException("setup: the service has no worker");
            sFepaNewWorker = !before.Contains(sFepaWorkerDesc);
            sFepaWorker = sFepaService.CreateSim(sFepaLot, sFepaWorkerDesc);
            if (sFepaWorker == null) throw new McpException("setup: the worker got no body");
            sFepaWorker.SetPosition(away.EntryPoint());  // a worker who is on the lot already would start the visit at once
            sFepaCost = sFepaService.Cost();
            sFepaVisit = ((FepaMakeVisit)Delegate.CreateDelegate(typeof(FepaMakeVisit), sFepaService, typeof(Service).GetMethod("CreateSituation", kFepaAll)))(sFepaLot, sFepaWorker, sFepaCost, s.ObjectId) as SocialWorkerAdoptionSituation;  // bind-ok: not virtual; Invoke throws once a fix hooks it
            if (sFepaVisit == null) throw new McpException("setup: EA's service made no visit");
            ((FepaBook)Delegate.CreateDelegate(typeof(FepaBook), sFepaService, typeof(Service).GetMethod("AddAssignment", kFepaAll)))(sFepaWorker, sFepaLot, sFepaVisit);  // bind-ok: private, not virtual
            if (!(sFepaVisit.Child is SocialWorkerAdoptionSituation.WaitToRoute)) throw new McpException("setup: the visit is not waiting");
            Vector3 at = SocialWorkerPetPutUpSituation.FindGoodPetPosOutside(sFepaWorker, sFepaLot);
            if (at == Vector3.Invalid) throw new McpException("setup: no free place outside the house for the worker");
            sFepaWorker.SetPosition(at);
            NotificationManager n = NotificationManager.Instance;
            if (n != null) n.ClearAll();
        }

        // Everything on the lot but Sims and cars (those come and go)
        static int FepaThings()
        {
            int n = 0;
            foreach (GameObject o in sFepaLot.GetObjects<GameObject>()) if (!(o is Sim) && !(o is Sims3.Gameplay.Objects.Vehicles.Vehicle)) n++;
            return n;
        }

        // How often EA's "nobody at home" message is on the notification list
        static int FepaCountNotices()
        {
            string text = Localization.LocalizeString("Gameplay/Services/SocialWorkerAdoptionSituation/RouteToLot:NoAdultOnLot");
            NotificationManager m = NotificationManager.Instance;
            if (m == null) return 0;
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFepaAll).GetValue(m);
            FieldInfo f = typeof(StyledNotification).GetField("mFormat", kFepaAll);
            int n = 0;
            foreach (List<Notification> l in all.Values) foreach (Notification x in l) if (x is StyledNotification && ((StyledNotification.Format)f.GetValue(x)).mText == text) n++;
            return n;
        }

        static void FepaTrigger()
        {
            if (sFepaDone) throw new McpException("setup: this visit already ran, run op setup again");
            if (sFepaWorker.HasBeenDestroyed || sFepaWorker.LotCurrent != sFepaLot) throw new McpException("setup: the worker is not on the lot");
            if (!(sFepaVisit.Child is SocialWorkerAdoptionSituation.WaitToRoute)) throw new McpException("setup: the visit is not waiting any more");
            if (sFepaGrown.CreatedSim == null || sFepaGrown.CreatedSim.LotCurrent == sFepaLot) throw new McpException("setup: the family is at home or has no body");
            if (sFepaFamily.IsActive) throw new McpException("setup: the test family is played, EA would open its window");
            FieldInfo result = typeof(SocialWorkerAdoptionSituation).GetField("mAdoptResult", kFepaAll), name = typeof(SocialWorkerAdoptionSituation).GetField("mAdoptedKidsFirstName", kFepaAll);
            MethodInfo answered = typeof(SocialWorkerAdoptionSituation.InstantiateNewKid).GetMethod("OnAdoptionDialogCompletion", kFepaAll, null, new Type[] { typeof(Sim), typeof(float) }, null);
            if (result == null || name == null || answered == null) throw new McpException("setup: adoption members not found");

            SocialWorkerAdoptionSituation.InstantiateNewKid step = new SocialWorkerAdoptionSituation.InstantiateNewKid(sFepaVisit);
            sFepaVisit.SetState(step);  // the family is not played: EA queues her drive away, no window
            ((FepaClear)Delegate.CreateDelegate(typeof(FepaClear), step, "ClearSituationSpecificInteractions"))();  // its callbacks go first, so taking it out ends nothing, bind-ok: looked up from the step's own class
            sFepaWorker.InteractionQueue.CancelAllInteractions();
            foreach (InteractionInstance i in sFepaWorker.InteractionQueue.InteractionList)
                if (i is DriveAwayInServiceCar) throw new McpException("setup: the drive away could not be taken out of the worker's queue");
            if (sFepaVisit.Child != step) throw new McpException("setup: the visit is not in the hand-over step");
            result.SetValue(sFepaVisit, new AdoptReturnStructure(true, CASAgeGenderFlags.Child));
            name.SetValue(sFepaVisit, "Kid");

            object bob = typeof(PlumbBob).GetField("sSingleton", kFepaAll).GetValue(null);
            FieldInfo sel = typeof(PlumbBob).GetField("mSelectedActor", kFepaAll);
            object was = sel.GetValue(bob);
            Callback go = (Callback)Delegate.CreateDelegate(typeof(Callback), step, answered);  // bind-ok: private, not virtual; Invoke on the swapped body throws
            int notices = FepaCountNotices();
            sFepaFundsWas = sFepaFamily.FamilyFunds;
            sFepaThings = FepaThings();
            sFepaError = null; sFepaDone = true;
            try
            {
                sel.SetValue(bob, sFepaGrown.CreatedSim);
                go(sFepaWorker, 0f);
            }
            catch (Exception e) { sFepaError = e.GetType().Name + " " + e.Message.Replace('\r', ' ').Replace('\n', ' '); }
            finally { sel.SetValue(bob, was); }
            sFepaPaid = sFepaFundsWas - sFepaFamily.FamilyFunds;
            sFepaNotices = FepaCountNotices() - notices;
        }

        static void FepaUndo()
        {
            if (sFepaVisit != null && !sFepaVisit.SituationExited) sFepaVisit.Exit();  // EA's own clean-up: worker, car, order
            if (sFepaWorker != null && !sFepaWorker.HasBeenDestroyed) sFepaWorker.Destroy();
            if (sFepaNewWorker && sFepaWorkerDesc != null)
            {
                sFepaService.EndService(sFepaWorkerDesc);
                if (sFepaWorkerDesc.Household != null) sFepaWorkerDesc.Household.Remove(sFepaWorkerDesc);
                sFepaWorkerDesc.Dispose(true, false, true);
            }
            if (sFepaFamily != null)
            {
                if (sFepaLot != null && sFepaLot.Household == sFepaFamily) sFepaLot.MoveOut(sFepaFamily);
                foreach (SimDescription d in new List<SimDescription>(sFepaFamily.AllSimDescriptions))  // with a child an older ending may have added
                {
                    SpawnedSims().Remove(d.SimDescriptionId);
                    sFepaFamily.Remove(d);
                    d.Dispose(true, false, true);
                }
                if (Household.sHouseholdList.Contains(sFepaFamily)) sFepaFamily.Dispose();
            }
            sFepaVisit = null; sFepaWorker = null; sFepaService = null; sFepaFamily = null; sFepaLot = null; sFepaBase = null;
            sFepaGrown = sFepaWorkerDesc = null;
            sFepaSet = sFepaDone = sFepaNewWorker = false; sFepaError = null;
        }
    }
}
