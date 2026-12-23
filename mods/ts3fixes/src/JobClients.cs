using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // The clients of stylists and architects, and registering as self-employed (docs/9202). Nine switches, all ON by default. No
    // tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   stylistoffer      [79120-79122] a makeover offer is announced once its client is free, and goes at the end of the shift
    //   stylistnoparent   [79123-79125] a noted makeover without a client no longer ends all stylist jobs
    //   stylistsolicit    [79126-79128] a stylist can ask only those for a job for whom the game can make one
    //   makeoveragain     [79129-79131] the client of an accepted makeover comes again the next day
    //   clienthold        [79132-79134] the client of a makeover is asked to wait again within a minute, not five
    //   renotraits        [79135-79137] the traits you learned about the second client are in the renovation panel
    //   renodark          [79138-79140] the client says so when new rooms without a lamp cost points
    //   renoreview        [79141-79143] a client who is called away still gives the review of the renovation
    //   selfemployedwish  [79144-79146] the wish and memory of self-employment come only when the Sim really took it up
    public static partial class Fixes
    {
        const int kJclOffer = 79120, kJclParent = 79123, kJclAsk = 79126, kJclAgain = 79129, kJclHold = 79132, kJclTraits = 79135, kJclDark = 79138, kJclReview = 79141, kJclSelf = 79144;
        const BindingFlags kJclAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). JclDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool JclTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void JclDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool JclHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void JclVoidFn();
        delegate bool JclTraitFn(TraitNames t);

        static readonly FieldInfo sJclSpec = typeof(Job).GetField("Specification", kJclAll), sJclTag = typeof(Job).GetField("bMapTagEnabled", kJclAll), sJclFirst = typeof(Job).GetField("bMapTagFirstEnabled", kJclAll),
            sJclNoted = typeof(Stylist).GetField("sPendingJobData", kJclAll), sJclMeet = typeof(Stylist.Makeover).GetField("mMakeoverSituation", kJclAll), sJclGoJob = typeof(GoToOccupationJobLocation).GetField("mJob", kJclAll),
            sJclSecond = typeof(InteriorDesigner.Renovation).GetField("mSecondaryClient", kJclAll), sJclRooms = typeof(InteriorDesigner.Renovation).GetField("mInitialEnvironmentScores", kJclAll);
        static readonly Type sJclListener = typeof(Stylist).GetNestedType("StylistEventListener", BindingFlags.Public | BindingFlags.NonPublic), sJclWait = typeof(Stylist.MakeoverSituation).GetNestedType("WaitAround", BindingFlags.Public | BindingFlags.NonPublic),
            sJclVisit = typeof(InteriorDesigner).GetNestedType("EvaluateRenovation", BindingFlags.Public | BindingFlags.NonPublic), sJclRoom = typeof(InteriorDesigner.Renovation).GetNestedType("RoomScore", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly MethodInfo sJclShow = typeof(Job).GetMethod("ShowJobAvailableTns", kJclAll, null, Type.EmptyTypes, null), sJclPush = sJclWait == null ? null : sJclWait.GetMethod("PushWaitIfNecessary", kJclAll, null, Type.EmptyTypes, null),
            sJclModifier = typeof(InteriorDesigner.Renovation).GetMethod("TraitHasModifier", kJclAll, null, new Type[] { typeof(TraitNames) }, null), sJclScores = typeof(InteriorDesigner.Renovation).GetMethod("CalculateRoomEnvironmentScores", kJclAll);
        static bool sJclWorld;

        static void ApplyJobClients()
        {
            bool tag = JclHave("stylistoffer", sJclSpec, "Job.Specification") && JclHave("stylistoffer", sJclTag, "Job.bMapTagEnabled") && JclHave("stylistoffer", sJclFirst, "Job.bMapTagFirstEnabled") && JclHave("stylistoffer", sJclShow, "Job.ShowJobAvailableTns");
            if (ShortcutOn("stylistoffer") && tag)
            {
                Patch(typeof(Job), "FinishDayAtWork", Type.EmptyTypes, typeof(JclOfferHook), "FinishHook", "FinishOrig");
                Patch(typeof(Job), "StartDayAtWork", Type.EmptyTypes, typeof(JclOfferHook), "StartHook", "StartOrig");
                Patch(typeof(Job), "MakeMapTagForRandomJobVisible", Type.EmptyTypes, typeof(JclOfferHook), "NewHook", "NewOrig");
                if (!sJclWorld)
                {
                    sJclWorld = true;
                    World.OnWorldLoadFinishedEventHandler += delegate { try { JclWatchStart(); } catch (Exception) { PatchCounters()[kJclOffer + 2]++; } };
                    World.OnWorldQuitEventHandler += delegate { sJclWatch = AlarmHandle.kInvalidHandle; };
                }
            }
            if (ShortcutOn("stylistnoparent") && JclHave("stylistnoparent", sJclListener, "Stylist+StylistEventListener") && JclHave("stylistnoparent", sJclNoted, "Stylist.sPendingJobData"))
                Patch(typeof(Stylist).GetNestedType("StylistEventListener", kJclAll), "PrunePendingJobData", Type.EmptyTypes, typeof(JclPruneHook), "PruneHook", "PruneOrig");
            if (ShortcutOn("stylistsolicit"))
                Patch(typeof(Stylist), "CanCreateRandomJobForCustomer", new Type[] { typeof(Sim) }, typeof(JclAskHook), "AskHook", "AskOrig");
            if (ShortcutOn("makeoveragain") && JclHave("makeoveragain", sJclMeet, "Makeover.mMakeoverSituation") && JclHave("makeoveragain", sJclGoJob, "GoToOccupationJobLocation.mJob") && JclHave("makeoveragain", sJclSpec, "Job.Specification"))
                Patch(typeof(GoToOccupationJobLocation), "Run", Type.EmptyTypes, typeof(JclAgainHook), "GoHook", "GoOrig");
            if (ShortcutOn("clienthold") && JclHave("clienthold", sJclWait, "MakeoverSituation+WaitAround") && JclHave("clienthold", sJclPush, "WaitAround.PushWaitIfNecessary"))
                Patch(typeof(Stylist.MakeoverSituation).GetNestedType("WaitAround", kJclAll), "Init", new Type[] { typeof(Stylist.MakeoverSituation) }, typeof(JclHoldHook), "InitHook", "InitOrig");
            if (ShortcutOn("renotraits") && JclHave("renotraits", sJclSecond, "Renovation.mSecondaryClient") && JclHave("renotraits", sJclModifier, "Renovation.TraitHasModifier"))
                Patch(typeof(InteriorDesigner.Renovation), "GetKnownTraits", Type.EmptyTypes, typeof(JclTraitHook), "TraitHook", "TraitOrig");
            if (ShortcutOn("renodark") && JclHave("renodark", sJclRooms, "Renovation.mInitialEnvironmentScores") && JclHave("renodark", sJclRoom, "Renovation+RoomScore") && JclHave("renodark", sJclScores, "Renovation.CalculateRoomEnvironmentScores"))
                Patch(typeof(InteriorDesigner.Renovation), "GenerateReportTns", Type.EmptyTypes, typeof(JclDarkHook), "ReportHook", "ReportOrig");
            if (ShortcutOn("renoreview") && JclHave("renoreview", sJclVisit, "InteriorDesigner+EvaluateRenovation") && JclHave("renoreview", sJclAlong, "DeliverInteraction.inst"))
            {
                ApplyPlayerClick();
                Patch(typeof(InteriorDesigner).GetNestedType("EvaluateRenovation", kJclAll), "PreExit", Type.EmptyTypes, typeof(JclReviewHook), "ExitHook", "ExitOrig");
            }
            if (ShortcutOn("selfemployedwish"))
                Patch(typeof(CityHall.RegisterAsSelfEmployed), "InRabbitHole", Type.EmptyTypes, typeof(JclSelfHook), "InHook", "InOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The walk of the client was broken off: does the review still count? Not when the player ended it, or walked away.
        internal static bool JclReviewCounts(bool brokenOff, bool byPlayer, bool architectThere) { return brokenOff && !byPlayer && architectThere; }

        // The game can make a job only for somebody with a home in town that is not the stylist's own.
        internal static bool JclHasHome(bool stylistHome, bool clientHome, bool residential, bool same) { return stylistHome && clientHome && residential && !same; }

        // ---- shared ----------------------------------------------------------------------------------------------------------

        static Lot JclLot(Job job) { return ((JobCreationSpec)sJclSpec.GetValue(job)).mLot; }
        static bool JclVisible(Job job) { Lot lot = JclLot(job); return lot != null && job.Occupation != null && job.Occupation.FindJobForLot(lot, true) == job; }

        // ---- stylistoffer ----------------------------------------------------------------------------------------------------

        static AlarmHandle sJclWatch = AlarmHandle.kInvalidHandle;

        static bool JclWaiting(Job job) { return job is Stylist.Makeover && (bool)sJclTag.GetValue(job) && !(bool)sJclFirst.GetValue(job); }

        static void JclWatchStart()
        {
            if (sJclWatch == AlarmHandle.kInvalidHandle && AlarmManager.Global != null) sJclWatch = AlarmManager.Global.AddAlarmRepeating(15f, TimeUnit.Minutes, JclWatch, 15f, TimeUnit.Minutes, "Ts3Fixes.stylistoffer", AlarmType.NeverPersisted, null);
        }

        // An offer whose client was at school, in a towel or pregnant at the start of the shift: EA stores "on the map" and never
        // comes back to the message.
        public static void JclWatch()
        {
            try
            {
                int left = 0;
                if (Household.ActiveHousehold != null) foreach (Sim s in Household.ActiveHousehold.Sims)
                {
                    Stylist o = s.Occupation as Stylist;
                    if (o == null || o.JobCount == 0) continue;
                    foreach (Job job in new List<Job>(o.Jobs))
                    {
                        if (!JclWaiting(job)) continue;
                        left++;
                        if (!JclVisible(job) || !JclTry("stylistoffer", kJclOffer)) continue;
                        sJclFirst.SetValue(job, true);
                        if (s.MapTagManager != null) s.MapTagManager.RefreshActiveCareerMapTags();
                        s.CareerManager.UpdateJobTrackerUI();
                        ((JclVoidFn)Bind(typeof(JclVoidFn), job, sJclShow))();
                        JclDone(true, kJclOffer);
                    }
                }
                if (left == 0 && sJclWatch != AlarmHandle.kInvalidHandle) { AlarmManager.Global.RemoveAlarm(sJclWatch); sJclWatch = AlarmHandle.kInvalidHandle; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kJclOffer + 2]++; }
        }

        public class JclOfferHook
        {
            public void StartHook() { StartOrig(); After(this); }
            public void StartOrig() { }
            public void NewHook() { NewOrig(); After(this); }
            public void NewOrig() { }

            static void After(object me)
            {
                try { if (JclWaiting((Job)me)) JclWatchStart(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclOffer + 2]++; }
            }

            public void FinishHook()
            {
                FinishOrig();
                try
                {
                    Job job = (Job)(object)this;
                    // with a client who cannot come right now, EA takes the tag for hidden already and leaves it on
                    if (!(job is Stylist.Makeover) || !(bool)sJclTag.GetValue(job) || JclVisible(job)) return;
                    Sim s = job.Occupation == null ? null : job.Occupation.OwnerSim;
                    if (s != null && job.Occupation.CurrentJob == job && s.LotCurrent == JclLot(job)) return;  // at work on it (jobshiftend, docs/9200)
                    if (JclTry("stylistoffer", kJclOffer)) { sJclTag.SetValue(job, false); JclDone(true, kJclOffer); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclOffer + 2]++; }
            }
            public void FinishOrig() { }
        }

        // ---- stylistnoparent --------------------------------------------------------------------------------------------------

        public class JclPruneHook
        {
            public static void PruneHook()
            {
                try
                {
                    IList list = (IList)sJclNoted.GetValue(null);
                    for (int n = list == null ? -1 : list.Count - 1; n >= 0; n--)
                    {
                        if (list[n] != null && list[n].GetType().GetField("Client", kJclAll).GetValue(list[n]) != null) continue;
                        if (!JclTry("stylistnoparent", kJclParent)) break;
                        list.RemoveAt(n);
                        JclDone(true, kJclParent);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclParent + 2]++; }
                PruneOrig();
            }
            public static void PruneOrig() { }
        }

        // ---- stylistsolicit --------------------------------------------------------------------------------------------------

        public class JclAskHook
        {
            public bool AskHook(Sim client)
            {
                if (!AskOrig(client)) return false;
                Sim s = ((Occupation)(object)this).OwnerSim;
                // the tests of the base class, and of the step that makes the job after the client has said yes
                if (s == null || JclHasHome(s.LotHome != null, client.LotHome != null, client.LotHome != null && client.LotHome.IsResidentialLot, s.LotHome == client.LotHome) || !JclTry("stylistsolicit", kJclAsk)) return true;
                JclDone(true, kJclAsk);
                return false;
            }
            public bool AskOrig(Sim client) { return false; }
        }

        // ---- makeoveragain ---------------------------------------------------------------------------------------------------

        public class JclAgainHook
        {
            public bool GoHook()
            {
                bool r = GoOrig();
                try
                {
                    Stylist.Makeover m = r ? sJclGoJob.GetValue(this) as Stylist.Makeover : null;
                    if (m == null || !m.HasBeenSetup || m.MakeoverTarget == null || m.MakeoverTarget.HasBeenDestroyed) return r;
                    Situation meet = sJclMeet.GetValue(m) as Situation;
                    if (meet != null && !meet.SituationExited || !Stylist.Makeover.IsValidMakeoverTargetForJob(m.MakeoverTarget, m.Occupation.OwnerSim, m.Id, JclLot(m)) || !JclTry("makeoveragain", kJclAgain)) return r;
                    meet = Stylist.MakeoverSituation.CreateMakeoverSituation(m);  // as at the first trip
                    sJclMeet.SetValue(m, meet);
                    JclDone(!meet.SituationExited, kJclAgain);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclAgain + 2]++; }
                return r;
            }
            public bool GoOrig() { return false; }
        }

        // ---- clienthold ------------------------------------------------------------------------------------------------------

        public class JclHoldHook
        {
            public void InitHook(Stylist.MakeoverSituation parent)
            {
                InitOrig(parent);
                try
                {
                    if (!JclTry("clienthold", kJclHold)) return;
                    Situation wait = (Situation)(object)this;
                    JclVoidFn push = (JclVoidFn)Bind(typeof(JclVoidFn), wait, sJclPush);
                    AlarmHandle h = AlarmHandle.kInvalidHandle;
                    h = AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate
                    {
                        try
                        {
                            if (wait.SituationExited || !ShortcutOn("clienthold")) { AlarmManager.Global.RemoveAlarm(h); return; }
                            push();  // EA's own test and wait; it runs every five minutes otherwise
                        }
                        catch (ResetException) { throw; }
                        catch (Exception) { PatchCounters()[kJclHold + 2]++; }
                    }, 1f, TimeUnit.Minutes, "Ts3Fixes.clienthold", AlarmType.NeverPersisted, null);
                    JclDone(h != AlarmHandle.kInvalidHandle, kJclHold);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclHold + 2]++; }
            }
            public void InitOrig(Stylist.MakeoverSituation parent) { }
        }

        // ---- renotraits ------------------------------------------------------------------------------------------------------

        public class JclTraitHook
        {
            public List<ITraitEntryInfo> TraitHook()
            {
                List<ITraitEntryInfo> list = TraitOrig();
                try
                {
                    InteriorDesigner.Renovation job = (InteriorDesigner.Renovation)(object)this;
                    Sim second = (Sim)sJclSecond.GetValue(job), worker = job.Worker;
                    if (second == null || worker == null || second == worker) return list;
                    JclTraitFn counts = (JclTraitFn)Bind(typeof(JclTraitFn), null, sJclModifier);
                    Relationship r = worker.GetRelationship(second, true);
                    List<ITraitEntryInfo> wrong = new List<ITraitEntryInfo>(), right = new List<ITraitEntryInfo>();
                    foreach (Trait t in second.TraitManager.List)
                    {
                        if (!t.IsVisible || !counts(t.Guid)) continue;
                        // EA asks what the client knows about the architect
                        bool ea = r.KnownTraitsContains(second.SimDescription, (ulong)t.Guid), known = r.KnownTraitsContains(worker.SimDescription, (ulong)t.Guid);
                        if (ea && !known) wrong.Add(t);
                        if (known && !ea) right.Add(t);
                    }
                    if (wrong.Count + right.Count == 0 || !JclTry("renotraits", kJclTraits)) return list;
                    foreach (ITraitEntryInfo t in wrong) list.RemoveAt(list.LastIndexOf(t));  // the second client's traits are the last ones
                    list.AddRange(right);
                    JclDone(true, kJclTraits);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclTraits + 2]++; }
                return list;
            }
            public List<ITraitEntryInfo> TraitOrig() { return null; }
        }

        // ---- renodark --------------------------------------------------------------------------------------------------------

        // Rooms without a lamp, counted as EA's score does.
        static int JclDark(IList rooms)
        {
            PropertyInfo valid = sJclRoom.GetProperty("IsValid", kJclAll);
            FieldInfo lit = sJclRoom.GetField("IsLit", kJclAll);
            int n = 0;
            foreach (object r in rooms) if ((bool)valid.GetValue(r, null) && !(bool)lit.GetValue(r)) n++;
            return n;
        }

        public class JclDarkHook
        {
            public string ReportHook()
            {
                string text = ReportOrig();
                try
                {
                    InteriorDesigner.Renovation job = (InteriorDesigner.Renovation)(object)this;
                    IList now = (IList)Activator.CreateInstance(sJclRooms.FieldType);
                    sJclScores.Invoke(job, new object[] { job.Client, now });  // private, with a private type in its list
                    int dark = JclDark(now) - JclDark((IList)sJclRooms.GetValue(job));
                    if (dark <= 0 || InteriorDesigner.Renovation.kMetricEnvironmentScoreUnlitRoomPenalty <= 0f || !JclTry("renodark", kJclDark)) return text;
                    // before the last words of the client
                    int at = -1;
                    foreach (InteriorDesigner.Renovation.ReportTone tone in Enum.GetValues(typeof(InteriorDesigner.Renovation.ReportTone))) at = Math.Max(at, text.IndexOf(InteriorDesigner.LocalizeReportString(job.Client, "Postscript" + tone)));
                    string line = (dark == 1 ? "One of the rooms has no lamp." : dark + " of the rooms have no lamp.") + " How am I supposed to see anything in there?\n\n";
                    text = at > 0 ? text.Insert(at, line) : text + "\n" + line;
                    JclDone(true, kJclDark);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclDark + 2]++; }
                return text;
            }
            public string ReportOrig() { return null; }
        }

        // ---- renoreview ------------------------------------------------------------------------------------------------------

        static readonly FieldInfo sJclAlong = typeof(Sims3.Gameplay.Opportunities.DeliverInteraction).GetField("inst", kJclAll);  // the architect's order to go along

        // Did the player break the visit off? Not by the exit reason: EA's own CancelAllInteractions leaves UserCanceled too (PlayerClick.cs).
        static bool JclByPlayer(InteractionInstance visit, Sim client, Sim worker)
        {
            InteractionInstance watch = sJclAlong.GetValue(visit) as InteractionInstance;
            if (PlcByPlayer(visit) || PlcByPlayer(watch) || PlcByPlayer(worker.CurrentInteraction)) return true;
            if (AutonomyRestrictions.IsMetaAutonomyEnabled(worker)) return false;
            // The architect goes along by EA's own order, so the player ends that too when he switches free will off. In doubt it was him.
            return client.HasExitReason(ExitReason.UserCanceled) || worker.HasExitReason(ExitReason.UserCanceled) || watch != null && watch.Cancelled && (watch.CancelledReason & ExitReason.UserCanceled) != 0;
        }

        public class JclReviewHook
        {
            public void ExitHook()
            {
                bool count = false, retry = false;
                Sim client = null, worker = null;
                try
                {
                    Interaction<Sim, Sim> visit = (Interaction<Sim, Sim>)(object)this;
                    client = visit.Actor;
                    worker = visit.Target;
                    bool off = client.HasExitReason(), player = JclByPlayer(visit, client, worker);
                    if (off && JclTry("renoreview", kJclReview))
                    {
                        count = JclReviewCounts(off, player, worker.LotCurrent == client.LotCurrent);
                        retry = !count;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclReview + 2]++; }
                if (count) client.ClearExitReasons();  // the score was made before the walk; EA's own report and pay follow
                ExitOrig();
                try
                {
                    if (count) JclDone(true, kJclReview);
                    if (!retry) return;
                    worker.ShowTNSIfSelectable(client.FirstName + " could not finish looking at the renovation. Turn it in again to get the review.", StyledNotification.NotificationStyle.kGameMessageNegative, client.ObjectId, worker.ObjectId);
                    JclDone(true, kJclReview);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kJclReview + 2]++; }
            }
            public void ExitOrig() { }
        }

        // ---- selfemployedwish ------------------------------------------------------------------------------------------------

        public class JclSelfHook
        {
            public bool InHook()
            {
                CityHall.RegisterAsSelfEmployed i = (CityHall.RegisterAsSelfEmployed)(object)this;
                Sim s = i.Actor;
                if (!ShortcutOn("selfemployedwish"))
                {
                    EventListener ear = null;
                    bool told = false;
                    ear = EventTracker.AddListener(EventTypeId.kBecomeSelfEmployed, delegate(Event e) { told |= e.Actor == s; return ListenerAction.Keep; }, s);
                    try
                    {
                        bool r = InOrig();
                        if (told && !r) PatchCounters()[kJclSelf]++;
                        return r;
                    }
                    finally { EventTracker.RemoveListener(ear); }
                }
                // EA's own steps, but the event comes after the career is taken: "leave the old job?" can still be answered with no
                if (!UIUtils.IsOkayToStartModalDialog() || !ActiveCareer.CanAddActiveCareer(s.SimDescription, i.CareerToSet)) return false;
                SkillBasedCareerStaticData data = Occupation.GetOccupationStaticData(i.CareerToSet) as SkillBasedCareerStaticData;
                string duties = string.Empty;
                foreach (string key in CareerManager.GetStaticOccupation(i.CareerToSet).ResponsibilitiesLocalizationKeys) duties = duties + Localization.LocalizeString(s.IsFemale, key) + "\n";
                OpportunityDialog.MaptagObjectInfo tag = default(OpportunityDialog.MaptagObjectInfo);
                tag.mLotId = 0uL;
                tag.mMapTag = null;
                tag.mObjectGuid = ObjectGuid.InvalidObjectGuid;
                tag.mHouseholdLotId = ulong.MaxValue;
                if (!OpportunityDialog.Show(ThumbnailKey.kInvalidThumbnailKey, s.ObjectId, ObjectGuid.InvalidObjectGuid, s.Name, OpportunityDialog.OpportunityType.SkillBasedCareer, Occupation.GetLocalizedCareerName(i.CareerToSet, s.SimDescription),
                    Localization.LocalizeString(s.IsFemale, data.CareerDescriptionLocalizationKey), string.Empty, duties, tag, true, OpportunityDialog.DescriptionBackgroundType.NotSet, s.IsFemale, false)) return false;
                bool taken = s.AcquireOccupation(new AcquireOccupationParameters(i.CareerToSet, true, true));
                if (taken) EventTracker.SendEvent(EventTypeId.kBecomeSelfEmployed, s);
                else PatchCounters()[kJclSelf + 1]++;
                return taken;
            }
            public bool InOrig() { return false; }
        }
    }
}
