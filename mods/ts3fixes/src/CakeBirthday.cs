using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Birthdays of babies and toddlers, and birthdays without a cake (docs/10401). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   cakecarrierawake  [91060-91062] ON: the Sim with the order carries the baby to the cake, else EA's choice among those who are awake and free
    //   birthdaykeepview  [91063-91065] off: a birthday without a cake leaves selection, camera and walls as the player has them
    public static partial class Fixes
    {
        const int kCbdAwake = 91060, kCbdView = 91063;
        const BindingFlags kCbdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). CbdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool CbdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CbdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CbdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        // cakecarrierawake has no hook of its own: it refines the pick in the hook of cakecarrier (CakeCarrier.cs), which is always in.
        static void ApplyCakeBirthday()
        {
            if (ShortcutOn("birthdaykeepview"))
            {
                Patch(typeof(PlumbBob), "DoSelectActor", new Type[] { typeof(Sim), typeof(bool) }, typeof(CbdSelectHook), "SelectHook", "SelectOrig");
                Patch(typeof(Camera), "FocusOnSim", new Type[] { typeof(Sim), typeof(float), typeof(float), typeof(float), typeof(bool), typeof(bool) }, typeof(CbdCameraHook), "FocusHook", "FocusOrig");
                Patch(typeof(LotManager), "SetWallsViewMode", new Type[] { typeof(uint) }, typeof(CbdWallsHook), "WallsHook", "WallsOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Whose birthday duty is it? 1 the Sim with the order, 2 EA's choice among those who are free, 0 EA's choice among all.
        internal static int CbdWho(bool orderedCan, bool anyFree) { return orderedCan ? 1 : anyFree ? 2 : 0; }

        // ---- cakecarrierawake --------------------------------------------------------------------------------------------

        // Human, teen or older, and EA's own test for picking this child up (friendly enough, a Plumbot with the Robo-Nanny Chip).
        static bool CbdCan(Sim s, Sim child, Cake cake)
        {
            if (!CcCarries(s) || s == child || s.HasBeenDestroyed || !s.InWorld || s.LotCurrent != cake.LotCurrent || s.InteractionQueue == null) return false;
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(PickUpChild.Singleton, child), s, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            return PickUpChild.Definition.CanPickUpBabyOrToddlerObjectInteraction(child, ref p);
        }

        // Neither asleep nor at work. Somebody hired to look after the children may do it.
        static bool CbdFree(Sim s)
        {
            return !s.IsSleeping && (s.Occupation == null || !s.Occupation.IsAtWork) && (s.Service == null || s.IsPerformingAnyServiceOfType(ServiceType.ChildCareServices)) && s.RabbitHoleCurrent == null;
        }

        // Called from CcRun. usual: whom EA (or cakecarrier) takes. null = that one is right, or the switch is off.
        static Sim CbdBetter(InteractionInstance ii, Sim child, Cake cake, Sim usual)
        {
            try
            {
                Sim ordered = ii.Autonomous ? null : ii.InstanceActor;
                bool can = CbdCan(ordered, child, cake);
                Sim free = null;
                float top = float.MinValue;
                if (!can)
                    foreach (Sim s in cake.LotCurrent.GetSims())
                    {
                        if (!CbdCan(s, child, cake) || !CbdFree(s)) continue;
                        Relationship r = Relationship.Get(s, child, false);
                        float liking = r != null ? r.LTR.Liking : 0f;
                        if (top < liking) { top = liking; free = s; }
                    }
                int who = CbdWho(can, free != null);
                Sim pick = who == 1 ? ordered : free;
                return who == 0 || pick == usual || !CbdTry("cakecarrierawake", kCbdAwake) ? null : pick;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCbdAwake + 2]++; }
            return null;
        }

        // ---- birthdaykeepview --------------------------------------------------------------------------------------------

        // Is this code running inside the Sim's own birthday without a cake? A click of the player runs in another task, so he can
        // select the Sim and look at him at any time.
        static bool CbdBirthday(Sim s)
        {
            if (s == null || Simulator.CurrentTask != s.ObjectId) return false;
            AgeUp a = s.CurrentInteraction as AgeUp;
            return a != null && !a.TriggeredByCake;
        }

        public class CbdSelectHook
        {
            public static bool SelectHook(Sim actor, bool force)
            {
                try { if (!force && actor != PlumbBob.SelectedActor && CbdBirthday(actor) && ShortcutOn("birthdaykeepview")) return false; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbdView + 2]++; }
                return SelectOrig(actor, force);
            }
            public static bool SelectOrig(Sim actor, bool force) { return false; }
        }

        public class CbdCameraHook
        {
            // counted here only: one birthday, one step
            public static void FocusHook(Sim actor, float customZoom, float customPitch, float customDuration, bool waitForLerpToComplete, bool disallowZoom)
            {
                try
                {
                    if (CbdBirthday(actor) && CbdTry("birthdaykeepview", kCbdView))
                    {
                        PatchCounters()[kCbdView + 1]++;
                        return;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbdView + 2]++; }
                FocusOrig(actor, customZoom, customPitch, customDuration, waitForLerpToComplete, disallowZoom);
            }
            public static void FocusOrig(Sim actor, float customZoom, float customPitch, float customDuration, bool waitForLerpToComplete, bool disallowZoom) { }
        }

        public class CbdWallsHook
        {
            // walls up: EA switches to cutaway walls for the show
            public static void WallsHook(uint mode)
            {
                try
                {
                    IScriptProxy p = mode == 302u && Simulator.CurrentTask.IsValid ? Simulator.GetProxy(Simulator.CurrentTask) : null;
                    if (p != null && CbdBirthday(p.Target as Sim) && ShortcutOn("birthdaykeepview")) return;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCbdView + 2]++; }
                WallsOrig(mode);
            }
            public static void WallsOrig(uint mode) { }
        }
    }
}
