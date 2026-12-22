using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Hacking by a private investigator, and a firefighter wish (docs/9104). Two switches, both ON by default. No tuning value
    // changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   hackhours         [78150-78152] a Computer Whiz who is an investigator hacks in EA's hours, like every Computer Whiz
    //   wishperfect       [78153-78155] the wish to handle an emergency perfectly needs the best grade
    public static partial class Fixes
    {
        const int kHwpHack = 78150, kHwpWish = 78153;
        const BindingFlags kHwpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HwpDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HwpTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HwpDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HwpHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sHwpHackDef = typeof(Computer.Hack).GetNestedType("Definition", kHwpAll);
        static readonly FieldInfo sHwpKind = sHwpHackDef == null ? null : sHwpHackDef.GetField("currentHackType", kHwpAll), sHwpFree = typeof(Computer.Hack).GetField("mHackingForAdventure", kHwpAll);
        static readonly MethodInfo sHwpGrade = typeof(FireFightingJob).GetMethod("CurrentGrade", kHwpAll, null, Type.EmptyTypes, null);
        static bool sHwpEnding;    // a firefighter job is being finished right now
        static bool sHwpPerfect;   // with EA's best grade

        static void ApplyHackWish()
        {
            if (ShortcutOn("hackhours") && HwpHave("hackhours", sHwpKind, "Computer+Hack+Definition.currentHackType") && HwpHave("hackhours", sHwpFree, "Computer+Hack.mHackingForAdventure"))
                Patch(typeof(Computer.Hack), "ConfigureInteraction", Type.EmptyTypes, typeof(HwpHackHook), "SetupHook", "SetupOrig");
            if (ShortcutOn("wishperfect") && HwpHave("wishperfect", sHwpGrade, "FireFightingJob.CurrentGrade"))
            {
                Patch(typeof(FireFightingJob), "OnCompletion", Type.EmptyTypes, typeof(HwpJobHook), "DoneHook", "DoneOrig");
                Patch(typeof(ActiveDreamNode), "RunFeedbackFunction", new Type[] { typeof(Event) }, typeof(HwpWishHook), "FeedHook", "FeedOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this the hacking of the Computer Whiz trait (EA's kind 0), in the hours for it?
        internal static bool HwpWhizHack(int kind, bool whiz, bool inHours) { return kind == 0 && whiz && inHours; }

        // Must the wish wait for a better job?
        internal static bool HwpWaits(bool thisWish, bool ending, bool perfect) { return thisWish && ending && !perfect; }

        // ---- hackhours -------------------------------------------------------------------------------------------------------

        public class HwpHackHook
        {
            public void SetupHook()
            {
                SetupOrig();
                try
                {
                    Computer.Hack h = (Computer.Hack)(object)this;
                    Sim a = h.Actor;
                    if (h.InteractionDefinition == null || h.InteractionDefinition.GetType() != sHwpHackDef || !(bool)sHwpFree.GetValue(h)) return;
                    Computer.Tuning t = h.Target.ComputerTuning;
                    // EA asks for the career first and forgets which of the two actions it is
                    if (!HwpWhizHack(Convert.ToInt32(sHwpKind.GetValue(h.InteractionDefinition)), a.TraitManager.HasElement(TraitNames.ComputerWhiz), SimClock.IsTimeBetweenTimes(SimClock.HoursPassedOfDay, t.HackStartHour, t.HackEndHour)) || !HwpTry("hackhours", kHwpHack)) return;
                    sHwpFree.SetValue(h, false);
                    h.Stages = new List<Stage>(new Stage[] { new TimeOfDayStage(h.GetInteractionName(), t.HackEndHour, t.HackTotalHoursAvailable) });  // EA's own, a few lines further down
                    HwpDone(!(bool)sHwpFree.GetValue(h), kHwpHack);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwpHack + 2]++; }
            }
            public void SetupOrig() { }
        }

        // ---- wishperfect -----------------------------------------------------------------------------------------------------

        public class HwpJobHook
        {
            public void DoneHook()
            {
                bool was = sHwpEnding, best = sHwpPerfect;
                try { sHwpPerfect = ((HwpGradeFn)Bind(typeof(HwpGradeFn), this, sHwpGrade))() == FireFightingJob.Grade.GradeA; sHwpEnding = true; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwpWish + 2]++; }
                try { DoneOrig(); }
                finally { sHwpEnding = was; sHwpPerfect = best; }
            }
            public void DoneOrig() { }
        }
        delegate FireFightingJob.Grade HwpGradeFn();

        public class HwpWishHook
        {
            public ListenerAction FeedHook(Event e)
            {
                try
                {
                    // the wish has the picture of a perfect meal, but the data gives it no test at all
                    if (e != null && e.Id == EventTypeId.kFirefighterHandleEmergencies
                        && HwpWaits(((ActiveDreamNode)(object)this).PrimitiveId == (uint)DreamNames.firefighter___handle_an_emergency_perfectly, sHwpEnding, sHwpPerfect) && HwpTry("wishperfect", kHwpWish))
                    {
                        PatchCounters()[kHwpWish + 1]++;
                        return ListenerAction.Keep;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHwpWish + 2]++; }
                return FeedOrig(e);
            }
            public ListenerAction FeedOrig(Event e) { return ListenerAction.Keep; }
        }
    }
}
