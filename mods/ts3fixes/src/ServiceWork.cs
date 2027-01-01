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
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.UI;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // Butler, babysitter, maid, repairman, mail, paper, pizza and the services list (docs/9401). Seven switches, all ON by
    // default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   svcbirthdayjob    [81030-81032] a worker whose birthday is near finishes his job first; the butler has his birthday in the house
    //   sitterbutler      [81033-81035] no babysitter comes by herself while the butler or Bonehilda looks after the children
    //   servicereorder    [81036-81038] a maid or paper cancelled by mistake can be ordered again at once
    //   deliveryretry     [81039-81041] a worker who never got to the house is sent once more on the same day
    //   servicesenter     [81042-81044] Enter in the services list respects the greyed-out button
    //   mailreachnote     [81045-81047] "cannot reach the mailbox" is shown to the player
    //   maidchecklazy     [81048-81050] the maid is not checked against the whole house while she is cleaning something
    public static partial class Fixes
    {
        const int kSwkBirth = 81030, kSwkSitter = 81033, kSwkAgain = 81036, kSwkRetry = 81039, kSwkEnter = 81042, kSwkMail = 81045, kSwkMaid = 81048;
        const BindingFlags kSwkAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SwkDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SwkTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SwkDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SwkHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSwkDays = typeof(Service).GetField("kNumDaysBeforeBirthdayToRemoveSim", kSwkAll), sSwkServed = typeof(Service).GetField("mWhenLastAssignedToLot", kSwkAll),
            sSwkAccept = typeof(ServicesController).GetField("mAcceptButton", kSwkAll), sSwkIdle = typeof(MaidSituation.Cleaning).GetField("mChecksWithNothingLeft", kSwkAll);
        static readonly Dictionary<string, int> sSwkRetried = new Dictionary<string, int>();  // service and lot -> day of the second try
        static int sSwkSelf;         // > 0 while EA decides by itself about a babysitter
        static bool sSwkKept;        // she was not called

        // The same save has the same lots when it is loaded again, and an earlier save the same day: a note would refuse the second try there.
        static bool sSwkQuitIn;  // for the check
        static void SwkWorldQuit(object sender, EventArgs e) { sSwkRetried.Clear(); }

        static void ApplyServiceWork()
        {
            if (ShortcutOn("svcbirthdayjob") && SwkHave("svcbirthdayjob", sSwkDays, "Service.kNumDaysBeforeBirthdayToRemoveSim"))
            {
                Patch(typeof(Service), "ShouldSimBeRemovedFromService", new Type[] { typeof(SimDescription) }, typeof(SwkBirthHook), "RemoveHook", "RemoveOrig");
                Patch(typeof(AgeUp), "Execute", new Type[] { typeof(SimDescription), typeof(bool), typeof(bool), typeof(VoidEventHandler) }, typeof(SwkAgeHook), "AgeHook", "AgeOrig");
            }
            if (ShortcutOn("sitterbutler"))
            {
                Patch(typeof(Service), "MakeServiceRequest", new Type[] { typeof(Lot), typeof(bool), typeof(ObjectGuid), typeof(bool), typeof(int) }, typeof(SwkAskHook), "AskHook", "AskOrig");
                Patch(typeof(Lot), "CheckIfLotNeedsBabysitter", Type.EmptyTypes, typeof(SwkLotHook), "NeedHook", "NeedOrig");
                Patch(typeof(Urnstone), "CheckForAbandonedChildren", new Type[] { typeof(SimDescription), typeof(Household), typeof(bool) }, typeof(SwkDeathHook), "LeftHook", "LeftOrig");
                Patch(typeof(GrimReaperSituation), "ScheduleSocialWorkerOrSitterIfNecessary", new Type[] { typeof(Lot), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, typeof(SwkReaperHook), "LeftHook", "LeftOrig");
                Patch(typeof(SocialWorkerAdoptionSituation.InstantiateNewKid), "OnRouteWithBabyBasket", new Type[] { typeof(Sim), typeof(float) }, typeof(SwkBasketHook), "BasketHook", "BasketOrig");
            }
            if (ShortcutOn("servicereorder"))
            {
                Patch(typeof(ServicesModel), "GetServiceInfo", new Type[] { typeof(Service) }, typeof(SwkAgainHook), "InfoHook", "InfoOrig");
                Patch(typeof(ServicesModel), "MakeServiceRequest", new Type[] { typeof(ServiceInfo) }, typeof(SwkAgainHook), "AskHook", "AskOrig");
            }
            if (ShortcutOn("deliveryretry") && SwkHave("deliveryretry", sSwkServed, "Service.mWhenLastAssignedToLot"))
            {
                Patch(typeof(Situation), "Exit", Type.EmptyTypes, typeof(SwkExitHook), "ExitHook", "ExitOrig");
                Patch(typeof(Service), "OnAssignmentFinished", new Type[] { typeof(Situation) }, typeof(SwkRetryHook), "DoneHook", "DoneOrig");
                World.OnWorldQuitEventHandler -= SwkWorldQuit;
                World.OnWorldQuitEventHandler += SwkWorldQuit;
                sSwkQuitIn = true;
            }
            if (ShortcutOn("servicesenter") && SwkHave("servicesenter", sSwkAccept, "ServicesController.mAcceptButton"))
                Patch(typeof(ServicesController), "OnTriggerControl", new Type[] { typeof(uint) }, typeof(SwkEnterHook), "EnterHook", "EnterOrig");
            if (ShortcutOn("mailreachnote"))
            {
                Patch(typeof(Mailbox.PutMail), "Run", Type.EmptyTypes, typeof(SwkMailHook), "RunHook", "RunOrig");
                Patch(typeof(Sim), "RouteToObjectRadius", new Type[] { typeof(IGameObject), typeof(float) }, typeof(SwkNearHook), "NearHook", "NearOrig");
            }
            if (ShortcutOn("maidchecklazy") && SwkHave("maidchecklazy", sSwkIdle, "MaidSituation.Cleaning.mChecksWithNothingLeft"))
                Patch(typeof(MaidSituation.Cleaning), "ShouldMaidContinueCleaning", Type.EmptyTypes, typeof(SwkMaidHook), "GoOnHook", "GoOnOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // A worker EA would take off the job because of his birthday. 0 = as EA does, 1 = he goes on, 2 = he is paid and leaves.
        // days: until the birthday (below 0 = over it); early: EA's own margin; living: the butler; next: he may stay at the next age.
        internal static int SwkStay(float days, int early, bool living, bool next)
        {
            if (living) return days > 0f || next ? 1 : 2;
            return days > -early ? 1 : 0;  // nobody works for days; a job that never ends is cleaned up as before
        }

        // Did this job end before the work began?
        internal static bool SwkNeverCame(string state) { return state.StartsWith("RouteToLot") || state.StartsWith("WalkToLot"); }

        // ---- svcbirthdayjob --------------------------------------------------------------------------------------------------

        static bool SwkAgeOk(Service v, CASAgeGenderFlags age) { return (age & ServiceNPCSpecifications.GetAppropriateAges(v.ServiceType.ToString())) != 0; }

        static bool SwkGoesOn(Service v, SimDescription d)
        {
            Sim s = d.CreatedSim;
            if (s == null || s.HasBeenDestroyed || !v.IsServiceAssigned(d) || d.DeathStyle != SimDescription.DeathType.None || d.Household == null || !d.Household.IsServiceNpcHousehold || !SwkAgeOk(v, d.AgeAfterInstantiation)) return false;
            int early = (int)sSwkDays.GetValue(null);
            float days = AgingManager.NumDaysBeforeAging(d);
            if (days > early) return false;  // another reason
            ButlerSituation b = v.IsPaidWeekly ? ServiceSituation.FindServiceSituationInvolving(s) as ButlerSituation : null;
            int stay = SwkStay(days, early, b != null, b != null && SwkAgeOk(v, AgingState.GetNextOlderAge(d.Age, d.Species)));
            if (stay == 0) return false;
            if (stay == 1 || s.IsSleeping) { if (!SwkTry("svcbirthdayjob", kSwkBirth)) return false; SwkDone(v.IsServiceAssigned(d), kSwkBirth); return true; }
            if (!ServiceSituation.IsSimOnJob(s)) return days > -early - 1;  // on his way out
            if (!SwkTry("svcbirthdayjob", kSwkBirth)) return false;
            Lot lot = b.Lot;
            b.SetToJobDone();  // EA's message, the days since the last pay, and he walks out
            if (lot != null && lot.Household != null)
            {
                v.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid, false, 0);  // EA's way to open a request while a worker is still there
                if (!v.IsServiceRequested(lot)) v.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid);
            }
            SwkDone(lot == null || lot.Household == null || v.IsServiceRequested(lot), kSwkBirth);
            return true;
        }

        public class SwkBirthHook
        {
            public bool RemoveHook(SimDescription sim)
            {
                bool r = RemoveOrig(sim);
                if (!r || sim == null) return r;
                try { return !SwkGoesOn((Service)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkBirth + 2]++; }
                return r;
            }
            public bool RemoveOrig(SimDescription sim) { return false; }
        }

        public class SwkAgeHook
        {
            // EA ages a worker without a home only while he is not in the world. The butler always is: he has his birthday as a guest with a cake has.
            public static void AgeHook(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion)
            {
                try
                {
                    Sim s = allowNpcToAgeViaInteraction || simDescription == null ? null : simDescription.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed && s.IsNPC && s.LotHome == null && s.Service is Butler && ServiceSituation.FindServiceSituationInvolving(s) is ButlerSituation && ServiceSituation.IsSimOnJob(s)
                        && SwkAgeOk(s.Service, AgingState.GetNextOlderAge(simDescription.Age, simDescription.Species)) && SwkTry("svcbirthdayjob", kSwkBirth))
                    {
                        allowNpcToAgeViaInteraction = true;
                        SwkDone(true, kSwkBirth);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkBirth + 2]++; }
                AgeOrig(simDescription, triggeredByCake, allowNpcToAgeViaInteraction, callbackOnCompletion);
            }
            public static void AgeOrig(SimDescription simDescription, bool triggeredByCake, bool allowNpcToAgeViaInteraction, VoidEventHandler callbackOnCompletion) { }
        }

        // ---- sitterbutler ----------------------------------------------------------------------------------------------------

        // EA's own count of who looks after children (CaregiverRoutingMonitor): the butler, also one who is on his way, and Bonehilda.
        static bool SwkCarer(Lot lot)
        {
            Butler b = Butler.Instance;
            if (b != null && (b.NumSimsAssignedToLot(lot) > 0 || b.IsServiceRequested(lot))) return true;
            foreach (Sim s in lot.GetSims()) if (s != null && s.SimDescription != null && s.SimDescription.IsBonehilda) return true;
            return false;
        }

        public class SwkAskHook
        {
            public void AskHook(Lot lot, bool active, ObjectGuid simRequestingService, bool bImmediate, int numSimsToRequest)
            {
                try
                {
                    // only the four places where EA decides by itself; a call by the player never comes through here with the mark
                    if (sSwkSelf > 0 && active && lot != null && (object)this is Babysitter && !((Service)(object)this).IsServiceRequested(lot) && SwkCarer(lot) && SwkTry("sitterbutler", kSwkSitter))
                    {
                        sSwkKept = true;
                        SwkDone(true, kSwkSitter);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkSitter + 2]++; }
                AskOrig(lot, active, simRequestingService, bImmediate, numSimsToRequest);
            }
            public void AskOrig(Lot lot, bool active, ObjectGuid simRequestingService, bool bImmediate, int numSimsToRequest) { }
        }

        public class SwkLotHook
        {
            public bool NeedHook()
            {
                sSwkSelf++;
                sSwkKept = false;
                try { return NeedOrig() && !sSwkKept; }  // edit town tells the player that a sitter was called
                finally { sSwkSelf--; }
            }
            public bool NeedOrig() { return false; }
        }

        public class SwkDeathHook
        {
            public static void LeftHook(SimDescription simWhoDied, Household household, bool requestSocialWorkerIfNeeded)
            {
                sSwkSelf++;
                try { LeftOrig(simWhoDied, household, requestSocialWorkerIfNeeded); }
                finally { sSwkSelf--; }
            }
            public static void LeftOrig(SimDescription simWhoDied, Household household, bool requestSocialWorkerIfNeeded) { }
        }

        public class SwkReaperHook
        {
            public static void LeftHook(Lot lot, bool teenOrUpInHousehold, bool childInHousehold, bool teenOrUpAtHome, bool childAtHome, bool petInHousehold)
            {
                sSwkSelf++;
                try { LeftOrig(lot, teenOrUpInHousehold, childInHousehold, teenOrUpAtHome, childAtHome, petInHousehold); }
                finally { sSwkSelf--; }
            }
            public static void LeftOrig(Lot lot, bool teenOrUpInHousehold, bool childInHousehold, bool teenOrUpAtHome, bool childAtHome, bool petInHousehold) { }
        }

        public class SwkBasketHook
        {
            public void BasketHook(Sim actor, float x)
            {
                sSwkSelf++;
                try { BasketOrig(actor, x); }
                finally { sSwkSelf--; }
            }
            public void BasketOrig(Sim actor, float x) { }
        }

        // ---- servicereorder --------------------------------------------------------------------------------------------------

        static Service SwkOf(int type)
        {
            foreach (Service s in Services.AllServices) if (s != null && (int)s.ServiceType == type) return s;
            return null;
        }

        public class SwkAgainHook
        {
            public ServiceInfo InfoHook(Service service)
            {
                ServiceInfo r = InfoOrig(service);
                try
                {
                    // cancelled, but today's worker is still there: EA shows it as ordered, and choosing it only says "cancelled" once more
                    if (r != null && r.mActive && service.IsRecurrent() && !service.IsServiceRequested(((ServicesModel)(object)this).Lot) && SwkTry("servicereorder", kSwkAgain)) r.mActive = false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkAgain + 2]++; }
                return r;
            }
            public ServiceInfo InfoOrig(Service service) { return null; }

            public bool AskHook(ServiceInfo serviceInfo)
            {
                Lot lot = ((ServicesModel)(object)this).Lot;
                bool r = AskOrig(serviceInfo);
                try
                {
                    Service s = serviceInfo == null || !serviceInfo.mActive || lot == null ? null : SwkOf(serviceInfo.mServiceType);
                    if (s == null || !s.IsRecurrent() || s.IsServiceRequested(lot) || !s.IsAnySimAssignedToLot(lot) || !ShortcutOn("servicereorder")) return r;
                    s.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid, false, 0);  // EA's way to open the request again while a worker is there
                    SwkDone(s.IsServiceRequested(lot), kSwkAgain);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkAgain + 2]++; }
                return r;
            }
            public bool AskOrig(ServiceInfo serviceInfo) { return false; }
        }

        // ---- deliveryretry ---------------------------------------------------------------------------------------------------

        // The day counts as served from the moment the worker is sent, and a one-time call is closed then.
        static bool SwkRetries(ServiceType t) { return t == ServiceType.Maid || t == ServiceType.MailCarrier || t == ServiceType.NewspaperDelivery || t == ServiceType.PizzaDelivery || t == ServiceType.Repairman; }

        // The job that ends on the way there. EA drops the state of a job before it tells the service, so it is read here.
        static Situation sSwkOnTheWay;

        public class SwkExitHook
        {
            public void ExitHook()
            {
                Situation root = (Situation)(object)this;
                try
                {
                    Situation leaf = root.GetLeaf();
                    while (root.GenericParent != null) root = root.GenericParent;
                    if (root is ServiceSituation && SwkNeverCame(leaf.GetType().Name)) sSwkOnTheWay = root;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkRetry + 2]++; }
                try { ExitOrig(); }
                finally { if (sSwkOnTheWay == root) sSwkOnTheWay = null; }
            }
            public void ExitOrig() { }
        }

        public class SwkRetryHook
        {
            public void DoneHook(Situation assignment)
            {
                Service v = (Service)(object)this;
                ServiceSituation job = null;
                Lot lot = null;
                try
                {
                    job = SwkRetries(v.ServiceType) && GameStates.IsLiveState ? assignment as ServiceSituation : null;
                    if (job != null && !job.IsSocializing && job == sSwkOnTheWay) lot = job.Lot;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkRetry + 2]++; }
                DoneOrig(assignment);
                try
                {
                    if (lot == null || lot.Household == null || v.NumSimsAssignedToLot(lot) > 0) return;
                    string key = v.ServiceType + " " + lot.LotId;
                    int today = SimClock.ElapsedCalendarDays(), last;
                    if (sSwkRetried.TryGetValue(key, out last) && last == today || !SwkTry("deliveryretry", kSwkRetry)) return;
                    sSwkRetried[key] = today;
                    if (v.IsRecurrent()) ((Dictionary<ulong, int>)sSwkServed.GetValue(v)).Remove(lot.LotId);  // EA's hours and tests decide again
                    else v.MakeServiceRequest(lot, true, ObjectGuid.InvalidObjectGuid);
                    SwkDone(v.IsRecurrent() ? v.WhenLastAssignedToLot(lot) != today : v.IsServiceRequested(lot), kSwkRetry);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkRetry + 2]++; }
            }
            public void DoneOrig(Situation assignment) { }
        }

        // ---- servicesenter ---------------------------------------------------------------------------------------------------

        public class SwkEnterHook
        {
            public void EnterHook(uint controlID)
            {
                try
                {
                    ServicesController c = (ServicesController)(object)this;
                    Button ok = controlID == c.CancelID ? null : sSwkAccept.GetValue(c) as Button;
                    if (ok != null && !ok.Enabled && SwkTry("servicesenter", kSwkEnter))
                    {
                        SwkDone(true, kSwkEnter);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkEnter + 2]++; }
                EnterOrig(controlID);
            }
            public void EnterOrig(uint controlID) { }
        }

        // ---- mailreachnote ---------------------------------------------------------------------------------------------------

        // Did the walk itself fail? EA's Run says "no" just the same when somebody uses the mailbox or the carrier is called away. In use is asked
        // too: a Sim who stands there can make the plan of the walk fail. (EA has put the carrier himself on the list by then.)
        static bool SwkNoWay(Sim a, Mailbox m)
        {
            return a.HasExitReason(ExitReason.RouteFailed) && !a.HasExitReason(ExitReason.ObjectInUse | ExitReason.CancelExternal | ExitReason.SuspensionRequested) && m.UseCount <= (m.IsActorUsingMe(a) ? 1 : 0);
        }

        // Carriers who found no way to the slot. EA then walks a carrier who is not near up to 5 m, and the start of that walk takes the exit reason
        // RouteFailed away (ScriptAdaptor.Init): it has to be read before. Ids, no Sims; not a handler on the Sim, which would get into a save.
        static readonly List<ulong> sSwkLost = new List<ulong>();
        static string sSwkMailSeen = "";  // for the check

        static void SwkBeforeNear(Sim a, Mailbox m)
        {
            try
            {
                if (a.SimDescription != null && a.CurrentInteraction is Mailbox.PutMail && SwkNoWay(a, m) && !sSwkLost.Contains(a.SimDescription.SimDescriptionId)) sSwkLost.Add(a.SimDescription.SimDescriptionId);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSwkMail + 2]++; }
        }

        static bool SwkNeverThere(Sim a, Mailbox m)
        {
            bool before = sSwkLost.Remove(a.SimDescription.SimDescriptionId), after = SwkNoWay(a, m);
            sSwkMailSeen = a.SimDescription.SimDescriptionId + ": no way noted before the walk up to 5 m " + before + ", still told by the exit reasons at the end " + after;
            return before || after;
        }

        public class SwkNearHook
        {
            public bool NearHook(IGameObject destObj, float radius)
            {
                if (destObj is Mailbox) SwkBeforeNear((Sim)(object)this, (Mailbox)destObj);
                return NearOrig(destObj, radius);
            }
            public bool NearOrig(IGameObject destObj, float radius) { return false; }
        }

        static void SwkMailStart(Mailbox.PutMail p)
        {
            if (p.Actor != null && p.Actor.SimDescription != null) sSwkLost.Remove(p.Actor.SimDescription.SimDescriptionId);  // left by a run that was reset
        }

        public class SwkMailHook
        {
            public bool RunHook()
            {
                SwkMailStart((Mailbox.PutMail)(object)this);
                bool r = RunOrig();
                if (r) return r;
                try
                {
                    Mailbox.PutMail p = (Mailbox.PutMail)(object)this;
                    Sim a = p.Actor;
                    Mailbox m = p.Target;
                    // EA shows the text only when the mail carrier is one of the player's Sims, which never happens
                    if (a != null && !a.HasBeenDestroyed && !a.IsSelectable && m != null && !m.HasBeenDestroyed && SwkNeverThere(a, m) && Household.ActiveHousehold != null && m.LotCurrent == Household.ActiveHousehold.LotHome
                        && SwkTry("mailreachnote", kSwkMail))
                        SwkDone(StyledNotification.Show(new StyledNotification.Format(Mailbox.LocalizeString("CantReachMailbox"), StyledNotification.NotificationStyle.kGameMessageNegative)) != null, kSwkMail);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkMail + 2]++; }
                return r;
            }
            public bool RunOrig() { return false; }
        }

        // ---- maidchecklazy ---------------------------------------------------------------------------------------------------

        public class SwkMaidHook
        {
            public bool GoOnHook()
            {
                try
                {
                    MaidSituation.Cleaning c = (MaidSituation.Cleaning)(object)this;
                    Sim w = c.Parent.Worker;
                    InteractionInstance i = w.InteractionQueue == null ? null : w.InteractionQueue.GetHeadInteraction();
                    if (i != null && i.SatisfiesCommodity(CommodityKind.BeMaid) && !SwkBones(c.Lot) && SwkTry("maidchecklazy", kSwkMaid))
                    {
                        sSwkIdle.SetValue(c, 0);  // what every one of EA's four "go on" answers does
                        SwkDone(true, kSwkMaid);
                        return true;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSwkMaid + 2]++; }
                return GoOnOrig();
            }
            public bool GoOnOrig() { return false; }
        }

        // With Bonehilda about EA's own order of tests decides (she scares the maid away).
        static bool SwkBones(Lot lot)
        {
            foreach (Sim s in lot.GetSims()) if (s != null && s.SimDescription != null && s.SimDescription.IsBonehilda) return true;
            return false;
        }
    }
}
