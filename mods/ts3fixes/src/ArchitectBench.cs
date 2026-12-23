using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.HobbiesSkills.Inventing;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // Architect jobs, the workbench and the time machine (docs/8803). Six switches, all ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   renonoclient      [75090-75092] a birthday in a home without parents no longer ends all architect jobs
    //   renojobs          [75093-75095] nurseries and rooms for new housemates are offered to architects
    //   renoreserve       [75096-75098] things in the family inventory are free again after a renovation
    //   benchmodel        [75099-75101] an unfinished invention can be continued after the workbench was moved
    //   widgetwish        [75102-75104] a masterful widget counts for the wish for an improved one
    //   timeexit          [75105-75107] a child of the time machine steps out with one sound, not two
    public static partial class Fixes
    {
        const int kAbnClient = 75090, kAbnJobs = 75093, kAbnReserve = 75096, kAbnBench = 75099, kAbnWidget = 75102, kAbnExit = 75105;
        const BindingFlags kAbnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). AbnDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool AbnTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void AbnDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool AbnHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        delegate void AbnGeoFn(bool isFrankensim);

        static readonly Type sAbnSpec = typeof(InteriorDesigner).GetNestedType("RenovationCreationSpec", BindingFlags.Public | BindingFlags.NonPublic), sAbnEars = typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", BindingFlags.Public | BindingFlags.NonPublic),
            sAbnFranken = typeof(InventionWorkbench).GetNestedType("MakeFrankensim", BindingFlags.Public | BindingFlags.NonPublic), sAbnExit = typeof(TimeMachine).GetNestedType("ExitTimeMachine", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sAbnPrimary = sAbnSpec == null ? null : sAbnSpec.GetField("PrimaryClient", kAbnAll), sAbnSecondary = sAbnSpec == null ? null : sAbnSpec.GetField("SecondaryClient", kAbnAll),
            sAbnPending = typeof(InteriorDesigner).GetField("sPendingJobData", kAbnAll), sAbnReserved = typeof(InteriorDesigner.Renovation).GetField("mReservedItems", kAbnAll), sAbnWorker = typeof(InteriorDesigner.Renovation).GetField("mSim", kAbnAll);
        static readonly FieldInfo sAbnDone = typeof(InventionWorkbench).GetField("mInventionProgress", kAbnAll), sAbnModel = typeof(InventionWorkbench).GetField("mDummyModel", kAbnAll), sAbnIsSim = typeof(InventionWorkbench).GetField("mIsMakingFrankensim", kAbnAll);
        static readonly MethodInfo sAbnGeo = typeof(InventionWorkbench).GetMethod("SwapToRandomDummyGeoState", kAbnAll);
        static readonly FieldInfo sAbnQuality = typeof(Widget).GetField("mAwesomeness", kAbnAll);

        // From Apply, not ApplyTuned: at app startup EA builds its delegates for the wishes, and Patch refuses a method that is
        // compiled by then (seen in game). The hook is always in and reads its switch per call.
        static void ApplyArchitectWish()
        {
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "BuildImprovedWidgetFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) }, typeof(AbnWidgetHook), "WishHook", "WishOrig");
        }

        static void ApplyArchitectBench()
        {
            bool spec = AbnHave("renonoclient", sAbnSpec, "InteriorDesigner+RenovationCreationSpec") && AbnHave("renonoclient", sAbnEars, "InteriorDesigner+InteriorDesignerEventListener") && AbnHave("renonoclient", sAbnPrimary, "RenovationCreationSpec.PrimaryClient")
                && AbnHave("renonoclient", sAbnSecondary, "RenovationCreationSpec.SecondaryClient") && AbnHave("renonoclient", sAbnPending, "InteriorDesigner.sPendingJobData");
            if (ShortcutOn("renonoclient") && spec)
            {
                Patch(typeof(InteriorDesigner), "SelectParentAsClient", new Type[] { sAbnSpec, typeof(SimDescription) }, typeof(AbnClientHook), "ParentHook", "ParentOrig");
                Patch(typeof(InteriorDesigner), "ValidateLotAndFillInJobCreationSpec", new Type[] { sAbnSpec, typeof(bool) }, typeof(AbnClientHook), "ValidHook", "ValidOrig");
                Patch(typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", kAbnAll), "PrunePendingJobData", Type.EmptyTypes, typeof(AbnClientHook), "PruneHook", "PruneOrig");
            }
            if (ShortcutOn("renojobs") && spec)
                Patch(typeof(InteriorDesigner).GetNestedType("InteriorDesignerEventListener", kAbnAll), "ProcessEvent", new Type[] { typeof(Event) }, typeof(AbnJobsHook), "EventHook", "EventOrig");
            if (ShortcutOn("renoreserve") && AbnHave("renoreserve", sAbnReserved, "Renovation.mReservedItems") && AbnHave("renoreserve", sAbnWorker, "Renovation.mSim"))
            {
                Patch(typeof(InteriorDesigner.Renovation), "OnExitBuildBuy", Type.EmptyTypes, typeof(AbnReserveHook), "ExitHook", "ExitOrig");
                World.OnWorldLoadFinishedEventHandler += delegate
                {
                    try { if (AlarmManager.Global != null) AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, AbnLoadPass, "Ts3Fixes.architectbench", AlarmType.NeverPersisted, null); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kAbnReserve + 2]++; }
                };
            }
            if (ShortcutOn("benchmodel") && AbnHave("benchmodel", sAbnDone, "InventionWorkbench.mInventionProgress") && AbnHave("benchmodel", sAbnModel, "InventionWorkbench.mDummyModel") && AbnHave("benchmodel", sAbnIsSim, "InventionWorkbench.mIsMakingFrankensim")
                && AbnHave("benchmodel", sAbnGeo, "InventionWorkbench.SwapToRandomDummyGeoState") && AbnHave("benchmodel", sAbnFranken, "InventionWorkbench+MakeFrankensim"))
            {
                Patch(typeof(InventionWorkbench.MakeInvention), "Run", Type.EmptyTypes, typeof(AbnMakeHook), "RunHook", "RunOrig");
                Patch(typeof(InventionWorkbench).GetNestedType("MakeFrankensim", kAbnAll), "Run", Type.EmptyTypes, typeof(AbnFrankenHook), "RunHook", "RunOrig");
                Patch(typeof(InventionWorkbench), "ForceFinishInventionByGnome", Type.EmptyTypes, typeof(AbnGnomeHook), "GnomeHook", "GnomeOrig");
            }
            if (ShortcutOn("widgetwish")) AbnHave("widgetwish", sAbnQuality, "Widget.mAwesomeness");  // the hook: ApplyArchitectWish
            if (ShortcutOn("timeexit") && AbnHave("timeexit", sAbnExit, "TimeMachine+ExitTimeMachine"))
                Patch(typeof(TimeMachine).GetNestedType("ExitTimeMachine", kAbnAll), "OnExitAnimationEvent", new Type[] { typeof(StateMachineClient), typeof(IEvent) }, typeof(AbnExitHook), "SoundHook", "SoundOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The job EA names for the same event and then overwrites with this one; Invalid: none.
        internal static JobId AbnLostJob(JobId kept)
        {
            if (kept == JobId.ToddlerRoomAddition) return JobId.ToddlerRoomRedesign;
            if (kept == JobId.ChildBedroomRemodel) return JobId.ChildRoomAddition;
            if (kept == JobId.NewRoommateRedesign) return JobId.NewRoommateAddition;
            return JobId.Invalid;
        }

        internal static bool AbnNeedsModel(float progress, bool model) { return progress > 0f && !model; }

        // ---- renonoclient --------------------------------------------------------------------------------------------------

        public class AbnClientHook
        {
            // EA leaves the client empty when the child has no parents, or their Sims are gone.
            public static void ParentHook(object data, SimDescription desc)
            {
                ParentOrig(data, desc);
                try
                {
                    if (sAbnPrimary.GetValue(data) != null || desc == null || desc.Household == null) return;
                    foreach (SimDescription d in desc.Household.SimDescriptions)
                    {
                        if (!d.YoungAdultOrAbove) continue;  // EA's own choice for jobs without a special client
                        if (!AbnTry("renonoclient", kAbnClient)) return;
                        sAbnPrimary.SetValue(data, d);
                        sAbnSecondary.SetValue(data, desc);
                        AbnDone(sAbnPrimary.GetValue(data) == d, kAbnClient);
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnClient + 2]++; }
            }
            public static void ParentOrig(object data, SimDescription desc) { }

            // A job without a client who is in town cannot be done: EA then tries another job or lot.
            public bool ValidHook(object data, bool ignoreCooldown)
            {
                bool r = ValidOrig(data, ignoreCooldown);
                try
                {
                    SimDescription c = r ? (SimDescription)sAbnPrimary.GetValue(data) : null;
                    if (r && (c == null || c.CreatedSim == null) && AbnTry("renonoclient", kAbnClient)) { AbnDone(true, kAbnClient); return false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnClient + 2]++; }
                return r;
            }
            public bool ValidOrig(object data, bool ignoreCooldown) { return false; }

            // One entry without a client ends this method, and with it the choice of every job of every day.
            public static void PruneHook()
            {
                try
                {
                    IList list = (IList)sAbnPending.GetValue(null);
                    for (int n = list.Count - 1; n >= 0; n--)
                        if (sAbnPrimary.GetValue(list[n]) == null && AbnTry("renonoclient", kAbnClient)) { int had = list.Count; list.RemoveAt(n); AbnDone(list.Count == had - 1, kAbnClient); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnClient + 2]++; }
                PruneOrig();
            }
            public static void PruneOrig() { }
        }

        // ---- renojobs ------------------------------------------------------------------------------------------------------

        static bool AbnListed(IList list, JobId id, ulong lot)
        {
            foreach (object o in list) { JobCreationSpec s = (JobCreationSpec)o; if (s.mJobId == id && s.mLot != null && s.mLot.LotId == lot) return true; }
            return false;
        }

        public class AbnJobsHook
        {
            public ListenerAction EventHook(Event e)
            {
                object last = null;
                try { IList b = (IList)sAbnPending.GetValue(null); last = b.Count == 0 ? null : b[b.Count - 1]; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnJobs + 2]++; }
                ListenerAction r = EventOrig(e);
                try
                {
                    IList list = (IList)sAbnPending.GetValue(null);
                    object now = list.Count == 0 ? null : list[list.Count - 1];
                    if (now == null || now == last) return r;
                    JobCreationSpec made = (JobCreationSpec)now;
                    JobId lost = AbnLostJob(made.mJobId);
                    if (lost == JobId.Invalid || made.mLot == null || Occupation.GetJobStaticData(OccupationNames.InteriorDesigner, lost) == null) return r;  // EA's data does not have it
                    if (!AbnListed(list, lost, made.mLot.LotId) && AbnTry("renojobs", kAbnJobs))
                    {
                        object spec = sAbnSpec.GetConstructor(kAbnAll, null, new Type[] { typeof(JobId), typeof(ulong) }, null).Invoke(new object[] { lost, made.mLot.LotId });
                        sAbnPrimary.SetValue(spec, sAbnPrimary.GetValue(now));
                        sAbnSecondary.SetValue(spec, sAbnSecondary.GetValue(now));
                        list.Add(spec);  // EA's tickets choose between them
                        AbnDone(AbnListed(list, lost, made.mLot.LotId), kAbnJobs);
                    }
                    if (ShortcutOn("renojobs") && Occupation.GetJobStaticData(OccupationNames.InteriorDesigner, made.mJobId) == null) list.Remove(now);  // a job without data is never chosen
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnJobs + 2]++; }
                return r;
            }
            public ListenerAction EventOrig(Event e) { return ListenerAction.Keep; }
        }

        // ---- renoreserve ---------------------------------------------------------------------------------------------------

        static void AbnRelease(InteriorDesigner.Renovation job)
        {
            List<GameObject> held = (List<GameObject>)sAbnReserved.GetValue(job);
            Sim s = (Sim)sAbnWorker.GetValue(job);
            if (held == null || held.Count == 0 || s == null || s.Household == null || s.Household.SharedFamilyInventory == null || !AbnTry("renoreserve", kAbnReserve)) return;
            Inventory inv = s.Household.SharedFamilyInventory.Inventory;
            foreach (GameObject o in held) if (o != null && !o.HasBeenDestroyed) inv.SetNotInUse(o);
            held.Clear();
            AbnDone(held.Count == 0, kAbnReserve);
        }

        public static void AbnLoadPass()
        {
            try
            {
                if (InteriorDesigner.ActiveRenovation != null || Household.ActiveHousehold == null) return;
                foreach (Sim s in Household.ActiveHousehold.Sims)
                {
                    InteriorDesigner d = s.Occupation as InteriorDesigner;
                    if (d == null || d.Jobs == null) continue;
                    foreach (Job j in d.Jobs) { InteriorDesigner.Renovation r = j as InteriorDesigner.Renovation; if (r != null) AbnRelease(r); }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAbnReserve + 2]++; }
        }

        public class AbnReserveHook
        {
            public void ExitHook()
            {
                // before EA hands the Sim's own things back: it does not take things that are in use
                try { AbnRelease((InteriorDesigner.Renovation)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnReserve + 2]++; }
                ExitOrig();
            }
            public void ExitOrig() { }
        }

        // ---- benchmodel ----------------------------------------------------------------------------------------------------

        // The piece on the workbench is not kept when the bench is moved; without it nothing can go on.
        static void AbnModel(InventionWorkbench b)
        {
            try
            {
                if (b == null || !AbnNeedsModel((float)sAbnDone.GetValue(b), sAbnModel.GetValue(b) != null) || !AbnTry("benchmodel", kAbnBench)) return;
                bool sim = (bool)sAbnIsSim.GetValue(b);
                GameObject o = GlobalFunctions.CreateObject(sim ? "frankensimInvention" : "genericInvention", ProductVersion.EP2, Vector3.OutOfWorld, 0, Vector3.UnitZ, null, null) as GameObject;  // as EA's animation event
                if (o != null)
                {
                    sAbnModel.SetValue(b, o);
                    o.ParentToSlot(b, Slot.ContainmentSlot_0);
                    ((AbnGeoFn)Bind(typeof(AbnGeoFn), b, sAbnGeo))(sim);
                }
                AbnDone(sAbnModel.GetValue(b) != null, kAbnBench);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAbnBench + 2]++; }
        }

        public class AbnMakeHook
        {
            public bool RunHook() { AbnModel(((InteractionInstance)(object)this).Target as InventionWorkbench); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class AbnFrankenHook
        {
            public bool RunHook() { AbnModel(((InteractionInstance)(object)this).Target as InventionWorkbench); return RunOrig(); }
            public bool RunOrig() { return false; }
        }

        public class AbnGnomeHook
        {
            public void GnomeHook() { AbnModel((InventionWorkbench)(object)this); GnomeOrig(); }
            public void GnomeOrig() { }
        }

        // ---- widgetwish ----------------------------------------------------------------------------------------------------

        public class AbnWidgetHook
        {
            public static FeedbackResult WishHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult r = WishOrig(e, node);
                try
                {
                    CreatedInventionEvent c = e as CreatedInventionEvent;
                    Widget w = c == null || r == null || r.Result || sAbnQuality == null ? null : c.TargetObject as Widget;
                    if (w == null || (Widget.Awesomeness)sAbnQuality.GetValue(w) != Widget.Awesomeness.Masterful || !AbnTry("widgetwish", kAbnWidget)) return r;
                    AbnDone(true, kAbnWidget);
                    return new FeedbackResult(true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAbnWidget + 2]++; }
                return r;
            }
            public static FeedbackResult WishOrig(Event e, ActiveDreamNode node) { return null; }
        }

        // ---- timeexit ------------------------------------------------------------------------------------------------------

        public class AbnExitHook
        {
            public void SoundHook(StateMachineClient smc, IEvent evt)
            {
                if (evt != null && evt.EventId == 103u && AbnTry("timeexit", kAbnExit))
                {
                    // the moment the Sim shows; EA has a method for it, but gave this event to the one with the sound
                    ((InteractionInstance)(object)this).InstanceActor.SetHiddenFlags(HiddenFlags.Nothing);
                    AbnDone(true, kAbnExit);
                    return;
                }
                SoundOrig(smc, evt);
            }
            public void SoundOrig(StateMachineClient smc, IEvent evt) { }
        }
    }
}
