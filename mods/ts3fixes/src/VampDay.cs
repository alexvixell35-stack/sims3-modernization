using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Vampires live at night, stay out of the sun and stop for thirst (docs/10801). Four switches, all ON by default. No tuning value
    // changes. [verified, decompiled; values from the shipped tuning]. Counters are would / fixed / errors.
    //
    //   vampbedtime      [95030-95032] a grown vampire without fixed hours gets up at sunset: townies
    //   vampbedtimehh    [95033-95035] the same for the player's household, only for what a Sim does by free will
    //   vampgoinsidehh   [95036-95038] an idle vampire of the household who heats up in the sun goes inside, with free will on
    //   vampthirststop   [95039-95041] thirst ends what a vampire chose himself, at EA's limit for hunger
    //
    // Player orders are never refused, changed or ended, and nothing here happens with free will off.
    public static partial class Fixes
    {
        const int kVdyBed = 95030, kVdyBedHh = 95033, kVdySun = 95036, kVdyThirst = 95039;
        const BindingFlags kVdyAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). VdyDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool VdyTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void VdyDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool VdyHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly Type sVdyInside = typeof(Sim).GetNestedType("GoInside", kVdyAll);
        static readonly FieldInfo sVdyInsideDef = sVdyInside == null ? null : sVdyInside.GetField("FixTemperatureSingleton", kVdyAll), sVdyNeatHunger = typeof(Motives).GetField("kStressExitTraitResistantHunger", kVdyAll),
            sVdyMotivesSim = typeof(Motives).GetField("mSim", kVdyAll);
        static Sim sVdyTest;  // forced repro: this NPC counts as a Sim of the player

        public static void VdyPretend(Sim s) { sVdyTest = s; }

        static void ApplyVampDay()
        {
            if (ShortcutOn("vampbedtime") || ShortcutOn("vampbedtimehh"))
            {
                Patch(typeof(Sim), "get_HoursUntilWakeupTime", Type.EmptyTypes, typeof(VdyWakeHook), "HoursHook", "HoursOrig");  // for vampbedtime
                Patch(typeof(Sim), "get_WakeupTime", Type.EmptyTypes, typeof(VdyWakeHook), "TimeHook", "TimeOrig");  // for vampbedtime
            }
            if (ShortcutOn("vampgoinsidehh") && VdyHave("vampgoinsidehh", sVdyInsideDef, "Sim+GoInside.FixTemperatureSingleton"))
                Patch(typeof(BuffHeatingUp), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(VdySunHook), "HeatHook", "HeatOrig");
            if (ShortcutOn("vampthirststop") && VdyHave("vampthirststop", sUrnHunger, "Motives.kStressExitHunger") && VdyHave("vampthirststop", sVdyNeatHunger, "Motives.kStressExitTraitResistantHunger") && VdyHave("vampthirststop", sVdyMotivesSim, "Motives.mSim"))
            {
                Patch(typeof(Motives), "StressExitCheck", Type.EmptyTypes, typeof(VdyThirstHook), "StressHook", "StressOrig");
                Patch(typeof(Motives), "FunExitCheck", new Type[] { typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(VdyThirstHook), "FunHook", "FunOrig");
                Patch(typeof(Autonomy), "CheckAvailability", new Type[] { typeof(bool), typeof(Availability), typeof(InteractionObjectPair) }, typeof(VdyChoiceHook), "ChoiceHook", "ChoiceOrig");
            }
        }

        static bool VdyPlayed(Sim s) { return s.IsSelectable || s == sVdyTest; }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Has the clock of this Sim's day to follow the sun? hours: a job or school that says when he has to get up.
        internal static bool VdyNight(bool grownVampire, bool onDuty, bool hours) { return grownVampire && !onDuty && !hours; }

        // A Sim of the player: only when he is left to himself.
        internal static bool VdyFree(bool freeWill, bool order) { return freeWill && !order; }

        // ---- vampbedtime -------------------------------------------------------------------------------------------------

        // Does he get up at sunset? The counter is raised once per question.
        static bool VdySunset(Sim s, bool count)
        {
            SimDescription d = s.SimDescription;
            if (d == null || !d.IsVampire || !d.YoungAdultOrAbove) return false;  // nearly everybody
            Occupation o = s.GetNextWakeupCareer();
            if (!VdyNight(true, d.AssignedRole != null || s.Service != null, o != null && !(o is SkillBasedCareer))) return false;
            bool played = VdyPlayed(s);
            if (played)
            {
                InteractionInstance i = s.CurrentInteraction;
                if (!VdyFree(AutonomyRestrictions.IsAnyAutonomyEnabled(s), i != null && !i.Autonomous)) return false;
            }
            string sw = played ? "vampbedtimehh" : "vampbedtime";
            if (!count) return ShortcutOn(sw);
            return VdyTry(sw, played ? kVdyBedHh : kVdyBed);
        }

        public class VdyWakeHook
        {
            // EA's default is 6:00, so bed time is 22:00: a vampire went to bed when his night began, and by day no venue lets him in.
            public float HoursHook()
            {
                float h = HoursOrig();
                try
                {
                    Sim s = (Sim)(object)this;
                    if (!VdySunset(s, true)) return h;
                    h = SimClock.HoursUntil(World.GetSunsetTime());
                    VdyDone(true, VdyPlayed(s) ? kVdyBedHh : kVdyBed);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdyBed + 2]++; }
                return h;
            }
            public float HoursOrig() { return 0f; }

            public float TimeHook()
            {
                try { if (VdySunset((Sim)(object)this, false)) return World.GetSunsetTime(); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdyBed + 2]++; }
                return TimeOrig();
            }
            public float TimeOrig() { return 0f; }
        }

        // ---- vampgoinsidehh ----------------------------------------------------------------------------------------------

        static readonly List<string> sVdyWhy = new List<string>();

        // Why nobody was sent inside: one line for each reason, at most 20.
        static void VdyWhy(string why)
        {
            if (sVdyWhy.Count >= 20 || sVdyWhy.Contains(why)) return;
            sVdyWhy.Add(why);
            DiagLine("vampgoinsidehh: not sent inside: " + why);
        }

        // EA queues the little idle animations of a Sim who does nothing as actions of priority Zero: he is still idle.
        static bool VdyBusy(Sim s)
        {
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && i.GetPriority().Level != InteractionPriorityLevel.Zero) return true;
            return false;
        }

        // EA tells the player and leaves him in the sun; after 3 hours he collapses. Asked when it begins and every 10 minutes while it lasts.
        static void VdyShade(Sim s)
        {
            if (s.HasBeenDestroyed || s.InteractionQueue == null || !s.BuffManager.HasElement(BuffNames.HeatingUp) && s != sVdyTest || !VdyPlayed(s)) return;
            if (VdyBusy(s)) VdyWhy("he is busy with " + s.InteractionQueue.GetHeadInteraction().GetType().FullName);
            else if (!AutonomyRestrictions.IsLocalAutonomyEnabled(s)) VdyWhy("free will is off for him");
            else
            {
                InteractionInstance i = ((InteractionDefinition)sVdyInsideDef.GetValue(null)).CreateInstance(s, s, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                if (i.Test())  // EA's own: he is outside, not protected, and there is a front door
                {
                    if (!VdyTry("vampgoinsidehh", kVdySun)) return;
                    VdyDone(s.InteractionQueue.Add(i), kVdySun);
                }
                else VdyWhy("EA's test says no (outside " + s.IsOutside + ", front door " + (s.LotCurrent != null && s.LotCurrent.FindFrontDoor() != null) + ")");
            }
            if (s == sVdyTest) return;
            AlarmManager.Global.AddAlarm(10f, TimeUnit.Minutes, delegate
            {
                try { VdyShade(s); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdySun + 2]++; }
            }, "Ts3Fixes.shade", AlarmType.NeverPersisted, s);
        }

        public class VdySunHook
        {
            public void HeatHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                HeatOrig(bm, bi, travelReaddition);
                try
                {
                    Sim s = bm.Actor;
                    if (!VdyPlayed(s)) return;  // townies: vampgoinside (docs/6603)
                    if (s == sVdyTest) VdyShade(s);
                    else
                        // the moodlet is in the list only after this call
                        AlarmManager.Global.AddAlarm(1f, TimeUnit.Minutes, delegate
                        {
                            try { VdyShade(s); }
                            catch (ResetException) { throw; }
                            catch (Exception) { PatchCounters()[kVdySun + 2]++; }
                        }, "Ts3Fixes.shade", AlarmType.NeverPersisted, s);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdySun + 2]++; }
            }
            public void HeatOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { }
        }

        // ---- vampthirststop ----------------------------------------------------------------------------------------------

        // EA has this for hunger, a horse's thirst, brain power, battery and upkeep, and forgot thirst: a vampire painted until he died.
        // Only for what he chose himself; an order of the player goes on, and EA's thirst moodlets tell the player as before.
        static bool VdyStops(Sim s, InteractionInstance i)
        {
            if (i == null || !i.Autonomous || !UrgentThirst(s) || i.IsInteractionProvidingSatiableMotive(CommodityKind.VampireThirst)) return false;
            // EA's own exception: a Neat Sim who cleans holds out longer
            return !(s.HasTrait(TraitNames.Neat) && i.InteractionDefinition is CleanableComponent.ICleaningInteractionDefinition) || s.Motives.GetValue(CommodityKind.VampireThirst) <= (float)sVdyNeatHunger.GetValue(null);
        }

        static bool VdyThirst(object motives, InteractionInstance i)
        {
            try
            {
                if (!((Motives)motives).HasMotive(CommodityKind.VampireThirst)) return false;  // nearly everybody
                Sim s = (Sim)sVdyMotivesSim.GetValue(motives);
                if (!VdyStops(s, i ?? s.CurrentInteraction) || !VdyTry("vampthirststop", kVdyThirst)) return false;
                VdyDone(true, kVdyThirst);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVdyThirst + 2]++; }
            return false;
        }

        public class VdyThirstHook
        {
            public bool StressHook() { return StressOrig() || VdyThirst(this, null); }
            public bool StressOrig() { return false; }
            public bool FunHook(InteractionInstance interaction, bool funMaxed, bool autonomous) { return FunOrig(interaction, funMaxed, autonomous) || autonomous && VdyThirst(this, interaction); }
            public bool FunOrig(InteractionInstance interaction, bool funMaxed, bool autonomous) { return false; }
        }

        // He does not choose such a thing again while the thirst lasts, else he would start and stop all the time.
        public class VdyChoiceHook
        {
            public InteractionTestResult ChoiceHook(bool autonomous, Availability availability, InteractionObjectPair iop)
            {
                InteractionTestResult r = ChoiceOrig(autonomous, availability, iop);
                if (!autonomous || r != InteractionTestResult.Pass) return r;
                try
                {
                    Sim s = ((Autonomy)(object)this).Actor;
                    if (!s.Motives.HasMotive(CommodityKind.VampireThirst) || !UrgentThirst(s)) return r;
                    Tradeoff t = iop.Tradeoff;
                    if (t == null || !t.StressExit || t.SatisfiesCommodity(CommodityKind.VampireThirst) || s.HasTrait(TraitNames.Neat) && iop.InteractionDefinition is CleanableComponent.ICleaningInteractionDefinition) return r;
                    if (!VdyTry("vampthirststop", kVdyThirst)) return r;
                    VdyDone(true, kVdyThirst);
                    return InteractionTestResult.Tuning_TooStressed;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kVdyThirst + 2]++; }
                return r;
            }
            public InteractionTestResult ChoiceOrig(bool autonomous, Availability availability, InteractionObjectPair iop) { return InteractionTestResult.Pass; }
        }
    }
}
