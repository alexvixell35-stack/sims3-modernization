using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.PetSystems;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Agent
{
    // Forced repro for docs/12313: petadoptteen_force, ops setup|trigger|read|undo; setup takes case = teen|nobody|grownup.
    // A family made for the test (one teen, one child; case grownup: also a young adult) gets a free furnished house, everybody is on
    // another lot (case nobody: the teen has no body). EA's service makes the social worker, the car and the visit; the worker is put on
    // the lot, and trigger starts EA's own next step for a worker who is there, so the kitten is handed over without the drive there.
    // EA charges only the family that is played: for the length of that one step the child counts as the selected Sim.
    // The drive away is left out too (SIMULATED): once EA's visit is in its last step, EA's own answer to a finished drive is called, which ends the visit.
    // The error of the off arm is the fault itself: only EA's "list is empty" out of the hand-over step counts, any other error is NOBUG.
    // read prints "petadoptteen force <case> (switch off|on): ...; verdict: BROKEN|FIXED|CONTROL|NOBUG".
    public static partial class Handlers
    {
        static void RegisterForcePetAdoptTeen() { Dispatcher.Register("petadoptteen_force", FpdtRun); }

        delegate ServiceSituation FpdtMakeVisit(Lot lot, Sim worker, int cost, ObjectGuid asker);
        delegate void FpdtDriven(Sim worker, float x);
        delegate void FpdtBook(Sim worker, Lot lot, ServiceSituation visit);
        const BindingFlags kFpdtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const int kFpdtFunds = 10000;  // our number: enough for the fee
        static int[] sFpdtBase;
        static bool sFpdtSet, sFpdtDone, sFpdtNewWorker, sFpdtFamilyHasPet, sFpdtLastStep, sFpdtEmptyDraw;
        static string sFpdtCase, sFpdtError;
        static Household sFpdtFamily;
        static Lot sFpdtLot;
        static SimDescription sFpdtTeen, sFpdtChild, sFpdtGrown, sFpdtKitten, sFpdtWorkerDesc;
        static Sim sFpdtWorker;
        static Service sFpdtService;
        static SocialWorkerPetAdoptionSituation sFpdtVisit;
        static int sFpdtCost, sFpdtFundsWas, sFpdtPaid, sFpdtNotices;

        static object FpdtRun(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FpdtUndo(); sFpdtSet = true; FpdtSetup(a.Str("case", "teen")); r["cost"] = sFpdtCost; return r; }
            if (op == "undo") { r["undone"] = sFpdtSet; FpdtUndo(); return r; }
            if (!sFpdtSet || sFpdtVisit == null) throw new McpException("petadoptteen_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 116716) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger") { sFpdtBase = (int[])c.Clone(); FpdtTrigger(); r["error"] = sFpdtError; r["paid"] = sFpdtPaid; return r; }
            if (op != "read") throw new McpException("petadoptteen_force: op setup|trigger|read|undo");
            if (!sFpdtDone) throw new McpException("petadoptteen_force: run op trigger before read");

            bool on = ModOn("petadoptteen") == true;
            int would = c[116713] - sFpdtBase[116713], fixd = c[116714] - sFpdtBase[116714], err = c[116715] - sFpdtBase[116715], nobody = c[116716] - sFpdtBase[116716];
            bool gone = sFpdtWorker == null || sFpdtWorker.HasBeenDestroyed || !sFpdtWorker.InWorld || sFpdtWorker.LotCurrent != sFpdtLot;
            bool free = !sFpdtService.IsServiceRequested(sFpdtLot) && !sFpdtService.IsAnySimAssignedToLot(sFpdtLot) && FpdtOrdered() == null;
            int paid = sFpdtFundsWas - sFpdtFamily.FamilyFunds;
            bool good = sFpdtError == null && sFpdtCost > 0 && sFpdtPaid == sFpdtCost && paid == sFpdtCost && sFpdtNotices == 1 && sFpdtFamilyHasPet && sFpdtLastStep && free;
            bool bad = sFpdtEmptyDraw && !sFpdtLastStep && sFpdtPaid == 0 && paid == 0 && sFpdtNotices == 0 && !free;
            string verdict = err > 0 ? "NOBUG"
                : sFpdtCase == "grownup" ? (good && would == 0 && fixd == 0 ? "CONTROL" : "NOBUG")
                : !on && bad && would == 1 && fixd == 0 ? "BROKEN"
                : on && good && would == 0 && fixd == 1 && nobody == (sFpdtCase == "nobody" ? 1 : 0) ? "FIXED" : "NOBUG";
            r["line"] = "petadoptteen force " + sFpdtCase + " (switch " + (on ? "on" : "off") + "): error " + (sFpdtError ?? "none") + ", fee " + sFpdtCost + ", paid at the hand-over " + sFpdtPaid
                + ", paid by now " + paid + ", notices " + sFpdtNotices + ", kitten in the family " + (sFpdtFamilyHasPet ? "yes" : "no") + ", EA's last step reached " + (sFpdtLastStep ? "yes" : "no") + ", worker gone " + (gone ? "yes" : "no") + ", next adoption possible " + (free ? "yes" : "no")
                + "; would " + would + ", fixed " + fixd + ", errors " + err + ", nobody named " + nobody + "; verdict: " + verdict;
            r["left"] = free;  // the repro waits for this before it reads the verdict of an arm with the fix
            return r;
        }

        static object FpdtOrdered() { return sFpdtService.GetType().GetProperty("PetToAdopt", kFpdtAll).GetValue(sFpdtService, null); }

        static SimDescription FpdtMake(CASAgeGenderFlags age, string first)
        {
            SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
            spec.Age = age; spec.Gender = CASAgeGenderFlags.Female; spec.GivenName = first; spec.FamilyName = "Test";
            spec.Normalize();
            SimDescription d = spec.Instantiate();
            d.FirstName = first; d.LastName = "Test";
            sFpdtFamily.Add(d);
            SpawnedSims().Add(d.SimDescriptionId);  // remove_sims gets her even when undo is not reached
            return d;
        }

        static void FpdtPlace(SimDescription d, Lot away)
        {
            Sim s = d.CreatedSim ?? d.Instantiate(away.EntryPoint());
            if (s == null) throw new McpException("setup: a test Sim got no body");
            s.InteractionQueue.CancelAllInteractions();
            s.SetPosition(away.EntryPoint());
        }

        static void FpdtSetup(string kind)
        {
            if (kind != "teen" && kind != "nobody" && kind != "grownup") throw new McpException("petadoptteen_force: case teen|nobody|grownup");
            sFpdtCase = kind;
            Type t = typeof(SocialWorkerPetAdoptionSituation).Assembly.GetType("Sims3.Gameplay.Services.SocialWorkerPetAdoption");
            sFpdtService = t.GetProperty("Instance", kFpdtAll).GetValue(null, null) as Service;
            if (sFpdtService == null) throw new McpException("setup: no pet adoption service (Pets not installed?)");
            if (FpdtOrdered() != null) throw new McpException("setup: a real pet adoption is under way");
            Lot away = null;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || !l.IsResidentialLot || l.IsApartmentLot || l.IsDormitoryLot || l.IsHouseboatLot() || l.IsPlayerHomeLot || l.IsReservedForPlayer || l.IsHomeLotOfVacationingFamily) continue;
                if (l.Household == null && sFpdtLot == null && l.HasValidStreetParking() && !l.IsFireOnLot() && l.GetObjects<GameObject>().Length >= 20) sFpdtLot = l;
                else if (l.Household != null && !l.Household.IsActive && away == null) away = l;
            }
            if (sFpdtLot == null || away == null) throw new McpException("setup: no free furnished house, or no second family's lot");
            sFpdtFamily = Household.Create();
            sFpdtFamily.SetName("Test");
            sFpdtTeen = FpdtMake(CASAgeGenderFlags.Teen, "Teen");
            sFpdtChild = FpdtMake(CASAgeGenderFlags.Child, "Child");
            if (kind == "grownup") sFpdtGrown = FpdtMake(CASAgeGenderFlags.YoungAdult, "Grown");
            sFpdtFamily.SetFamilyFunds(kFpdtFunds);
            sFpdtLot.MoveIn(sFpdtFamily);
            FpdtPlace(sFpdtChild, away);
            if (kind != "nobody") FpdtPlace(sFpdtTeen, away);
            else if (sFpdtTeen.CreatedSim != null) sFpdtTeen.CreatedSim.Destroy();
            if (sFpdtGrown != null) FpdtPlace(sFpdtGrown, away);

            sFpdtKitten = GeneticsPet.MakeRandomPet(CASAgeGenderFlags.Child, CASAgeGenderFlags.Female, CASAgeGenderFlags.Cat);
            if (sFpdtKitten == null) throw new McpException("setup: the game made no kitten");
            GeneticsPet.AssignRandomTraits(sFpdtKitten);
            t.GetProperty("PetToAdopt", kFpdtAll).SetValue(sFpdtService, sFpdtKitten, null);
            List<SimDescription> pool = (List<SimDescription>)typeof(Service).GetField("mPool", kFpdtAll).GetValue(sFpdtService);
            List<SimDescription> before = new List<SimDescription>(pool);
            sFpdtWorkerDesc = typeof(Service).GetMethod("FindSimForAssignment", kFpdtAll).Invoke(sFpdtService, new object[] { sFpdtLot }) as SimDescription;
            if (sFpdtWorkerDesc == null) throw new McpException("setup: the service has no worker");
            sFpdtNewWorker = !before.Contains(sFpdtWorkerDesc);
            sFpdtWorker = sFpdtService.CreateSim(sFpdtLot, sFpdtWorkerDesc);
            sFpdtCost = sFpdtService.Cost();
            sFpdtVisit = ((FpdtMakeVisit)Delegate.CreateDelegate(typeof(FpdtMakeVisit), sFpdtService, typeof(Service).GetMethod("CreateSituation", kFpdtAll)))(sFpdtLot, sFpdtWorker, sFpdtCost, sFpdtChild.CreatedSim.ObjectId) as SocialWorkerPetAdoptionSituation;  // bind-ok: Service.CreateSituation is not virtual; Invoke throws once a fix hooks it
            if (sFpdtVisit == null) throw new McpException("setup: EA's service made no visit");
            ((FpdtBook)Delegate.CreateDelegate(typeof(FpdtBook), sFpdtService, typeof(Service).GetMethod("AddAssignment", kFpdtAll)))(sFpdtWorker, sFpdtLot, sFpdtVisit);  // bind-ok: Service.AddAssignment is private, not virtual
            Vector3 at = SocialWorkerPetPutUpSituation.FindGoodPetPosOutside(sFpdtWorker, sFpdtLot);
            if (at == Vector3.Invalid) throw new McpException("setup: no free place outside the house for the worker");
            sFpdtWorker.SetPosition(at);
            NotificationManager n = NotificationManager.Instance;
            if (n != null) n.ClearAll();
        }

        // How often EA's "nobody at home" message is on the notification list
        static int FpdtCountNotices()
        {
            string text = SocialWorkerPetAdoptionSituation.AdoptPet.LocalizeString(true, "NoAdultOnLot");
            NotificationManager m = NotificationManager.Instance;
            if (m == null) return 0;
            Dictionary<NotificationManager.TNSCategory, List<Notification>> all = (Dictionary<NotificationManager.TNSCategory, List<Notification>>)typeof(NotificationManager).GetField("mNotifications", kFpdtAll).GetValue(m);
            FieldInfo f = typeof(StyledNotification).GetField("mFormat", kFpdtAll);
            int n = 0;
            foreach (List<Notification> l in all.Values) foreach (Notification x in l) if (x is StyledNotification && ((StyledNotification.Format)f.GetValue(x)).mText == text) n++;
            return n;
        }

        static void FpdtTrigger()
        {
            if (sFpdtDone) throw new McpException("setup: this visit already ran, run op setup again");
            if (sFpdtWorker.HasBeenDestroyed || sFpdtWorker.LotCurrent != sFpdtLot) throw new McpException("setup: the worker is not on the lot");
            if (!(sFpdtVisit.Child is SocialWorkerPetAdoptionSituation.WaitToRoute)) throw new McpException("setup: the visit is not waiting any more");
            foreach (Sim s in sFpdtFamily.Sims) if (s.LotCurrent == sFpdtLot) throw new McpException("setup: one of the family is at home");
            FieldInfo one = typeof(PlumbBob).GetField("sSingleton", kFpdtAll), sel = typeof(PlumbBob).GetField("mSelectedActor", kFpdtAll);
            object bob = one.GetValue(null), was = sel.GetValue(bob);
            int notices = FpdtCountNotices();
            sFpdtFundsWas = sFpdtFamily.FamilyFunds;
            sFpdtError = null; sFpdtDone = true; sFpdtLastStep = sFpdtEmptyDraw = false;
            try
            {
                sel.SetValue(bob, sFpdtChild.CreatedSim);
                sFpdtVisit.SetState(new SocialWorkerPetAdoptionSituation.RouteToLot(sFpdtVisit));  // what EA's waiting alarm does
            }
            catch (ArgumentException e)
            {
                sFpdtEmptyDraw = e.Message.Contains("The list is empty") && sFpdtVisit.Child is SocialWorkerPetAdoptionSituation.AdoptPet;
                sFpdtError = e.GetType().Name + " " + e.Message.Replace('\r', ' ').Replace('\n', ' ');
            }
            finally
            {
                if (sFpdtKitten.CreatedSim != null) sFpdtKitten.CreatedSim.OnBecameUnselectable();
                sel.SetValue(bob, was);
            }
            sFpdtPaid = sFpdtFundsWas - sFpdtFamily.FamilyFunds;
            sFpdtNotices = FpdtCountNotices() - notices;
            sFpdtFamilyHasPet = sFpdtKitten.Household == sFpdtFamily;
            if (sFpdtError != null && !(sFpdtVisit.Child is SocialWorkerPetAdoptionSituation.AdoptPet)) sFpdtError += " (not in the hand-over step)";
            SocialWorkerPetAdoptionSituation.Leave last = sFpdtVisit.Child as SocialWorkerPetAdoptionSituation.Leave;
            sFpdtLastStep = last != null;
            if (last != null) ((FpdtDriven)Delegate.CreateDelegate(typeof(FpdtDriven), last, typeof(SocialWorkerPetAdoptionSituation.Leave).GetMethod("OnRouteOrFail", kFpdtAll)))(sFpdtWorker, 0f);  // bind-ok: private, not virtual; what EA calls when the drive away is over
        }

        static void FpdtUndo()
        {
            if (sFpdtVisit != null && sFpdtWorker != null && !sFpdtWorker.HasBeenDestroyed && sFpdtService.IsAnySimAssignedToLot(sFpdtLot)) sFpdtVisit.Exit();  // EA's own clean-up: worker, car, order
            if (sFpdtService != null && sFpdtKitten != null && FpdtOrdered() == sFpdtKitten) sFpdtService.GetType().GetProperty("PetToAdopt", kFpdtAll).SetValue(sFpdtService, null, null);
            if (sFpdtWorker != null && !sFpdtWorker.HasBeenDestroyed) sFpdtWorker.Destroy();
            if (sFpdtNewWorker && sFpdtWorkerDesc != null)
            {
                sFpdtService.EndService(sFpdtWorkerDesc);
                if (sFpdtWorkerDesc.Household != null) sFpdtWorkerDesc.Household.Remove(sFpdtWorkerDesc);
                sFpdtWorkerDesc.Dispose(true, false, true);
            }
            if (sFpdtFamily != null)
            {
                if (sFpdtLot != null && sFpdtLot.Household == sFpdtFamily) sFpdtLot.MoveOut(sFpdtFamily);
                foreach (SimDescription d in new SimDescription[] { sFpdtKitten, sFpdtTeen, sFpdtChild, sFpdtGrown })
                {
                    if (d == null) continue;
                    SpawnedSims().Remove(d.SimDescriptionId);
                    if (d.Household != null) d.Household.Remove(d);
                    d.Dispose(true, false, true);
                }
                if (Household.sHouseholdList.Contains(sFpdtFamily)) sFpdtFamily.Dispose();
            }
            sFpdtVisit = null; sFpdtWorker = null; sFpdtService = null; sFpdtFamily = null; sFpdtLot = null; sFpdtBase = null;
            sFpdtTeen = sFpdtChild = sFpdtGrown = sFpdtKitten = sFpdtWorkerDesc = null;
            sFpdtSet = sFpdtDone = sFpdtNewWorker = sFpdtFamilyHasPet = sFpdtLastStep = sFpdtEmptyDraw = false; sFpdtError = null; sFpdtCase = null;
        }
    }
}
