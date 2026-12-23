using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;
using ChildSleep = Sims3.Gameplay.ActorSystems.Children.Sleep;

namespace Ts3Fixes
{
    // docs/12357. Read per call; the hooks always go in. [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   cuddletimestuck  [118201-118203] ON: a sleep broken off by a reset starts the clock of the Cuddle Time moodlet again; saved leftovers once after a load
    //   daycarestormhome [118204-118206] ON: who storms off from the day care with a toddler goes home by EA's own MakeAdultSimGoHome step
    public static partial class Fixes
    {
        const int kLcdCuddle = 118201, kLcdStorm = 118204;
        static readonly FieldInfo sLcdAdult = typeof(DaycareToddlerTransportSituation).GetField("mAdultSimDescId", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        // The case is there: count it. True: the switch is on, do it.
        static bool LcdCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void LcdError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyLessonCuddle()
        {
            Patch(typeof(ChildSleep), "Cleanup", Type.EmptyTypes, typeof(LcdSleepHook), "Hook", "Orig");
            Patch(typeof(BedSleep), "Cleanup", Type.EmptyTypes, typeof(LcdBedHook), "Hook", "Orig");
            Patch(typeof(BedDreamPod.DreamPodSleep), "Cleanup", Type.EmptyTypes, typeof(LcdPodHook), "Hook", "Orig");
            if (sLcdAdult == null) AppliedLog().Add("daycarestormhome: mAdultSimDescId not found, not patched");
            else Patch(typeof(DaycareToddlerDropoffSituation), "OnStormOff", Type.EmptyTypes, typeof(LcdStormHook), "Hook", "Orig");
            World.OnWorldLoadFinishedEventHandler += delegate { LcdHeal(); };
        }

        // ---- cuddletimestuck

        // The three orders that add Cuddle Time with a stopped clock.
        static bool LcdSleepOrder(InteractionInstance i) { return i is ChildSleep || i is BedSleep || i is BedDreamPod.DreamPodSleep; }

        // Another sleep than `ended` is running or queued: its own end starts the clock.
        static bool LcdSleepsOn(Sim s, InteractionInstance ended)
        {
            if (s.IsSleeping) return true;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != ended && LcdSleepOrder(i)) return true;
            return false;
        }

        // EA's normal end has already started the clock when it gets here; then there is nothing to do.
        static int LcdUnpause(Sim s, InteractionInstance ended)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null || s.InteractionQueue == null) return 0;
                BuffInstance b = s.BuffManager.GetElement(BuffNames.CuddleTime);
                if (b == null || !b.mTimeoutPaused || LcdSleepsOn(s, ended) || !LcdCase("cuddletimestuck", kLcdCuddle)) return 0;
                s.BuffManager.UnpauseBuff(BuffNames.CuddleTime);
                return 1;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { LcdError("cuddletimestuck", kLcdCuddle, e); return 0; }
        }

        // Once after a load, and from the repro. Nothing is taken away: the moodlet runs out by EA's own clock.
        static int LcdHeal()
        {
            int n = 0;
            try { foreach (Sim s in new List<Sim>(LotManager.Actors)) n += LcdUnpause(s, null); }
            catch (ResetException) { throw; }
            catch (Exception e) { LcdError("cuddletimestuck", kLcdCuddle, e); }
            if (n > 0) DiagLine("cuddletimestuck: clocks started after the load: " + n);
            return n;
        }

        public class LcdSleepHook  // `this` is the crib or floor sleep
        {
            protected void Hook()
            {
                Orig();
                InteractionInstance i = (InteractionInstance)(object)this;
                LcdUnpause(i.InstanceActor, i);
            }
            protected void Orig() { }  // receives Sleep.Cleanup's original body
        }

        public class LcdBedHook  // `this` is the BedSleep
        {
            protected void Hook()
            {
                Orig();
                InteractionInstance i = (InteractionInstance)(object)this;
                LcdUnpause(i.InstanceActor, i);
            }
            protected void Orig() { }  // receives BedSleep.Cleanup's original body
        }

        public class LcdPodHook  // `this` is the DreamPodSleep
        {
            protected void Hook()
            {
                Orig();
                InteractionInstance i = (InteractionInstance)(object)this;
                LcdUnpause(i.InstanceActor, i);
            }
            protected void Orig() { }  // receives DreamPodSleep.Cleanup's original body
        }

        // ---- daycarestormhome

        public class LcdStormHook  // `this` is the DaycareToddlerDropoffSituation
        {
            protected void Hook()
            {
                DaycareToddlerDropoffSituation d = (DaycareToddlerDropoffSituation)(object)this;
                Sim adult = null;
                List<InteractionInstance> before = null;
                try
                {
                    SimDescription who = SimDescription.Find((ulong)sLcdAdult.GetValue(d));
                    adult = who == null ? null : who.CreatedSim;
                    if (adult != null) before = new List<InteractionInstance>(adult.InteractionQueue.InteractionList);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LcdError("daycarestormhome", kLcdStorm, e); }
                Orig();  // notice, missed appointment, and a way home the situation knows nothing of
                try
                {
                    if (before == null || adult.HasBeenDestroyed || d.SituationExited || d.Child is DaycareToddlerTransportSituation.MakeAdultSimGoHome) return;
                    if (!LcdCase("daycarestormhome", kLcdStorm)) return;
                    foreach (InteractionInstance i in new List<InteractionInstance>(adult.InteractionQueue.InteractionList))
                    {
                        if (before.Contains(i)) continue;
                        i.InteractionObjectPair.ClearCallbacks();  // else taking it back counts as a failed way home
                        adult.InteractionQueue.CancelInteraction(i, false);
                    }
                    d.SetState(new DaycareToddlerTransportSituation.MakeAdultSimGoHome(d));
                }
                catch (ResetException) { throw; }
                catch (Exception e) { LcdError("daycarestormhome", kLcdStorm, e); }
            }
            protected void Orig() { }  // receives DaycareToddlerDropoffSituation.OnStormOff's original body
        }

        // ---- harness check

        // LessonCuddleCheck run: every hook is in. result: one counter line per switch (also to ts3native.log). heal: the pass after a load, now.
        public static object LessonCuddleCheck(string what)
        {
            if (what == "heal") return "lessoncuddle heal: clocks started " + LcdHeal();
            if (what == "result") return LcdLine("cuddletimestuck", kLcdCuddle) + "\n" + LcdLine("daycarestormhome", kLcdStorm);
            if (what != "run") return "lessoncuddle <run|result|heal>";
            string gone = "";
            foreach (Type t in new Type[] { typeof(LcdSleepHook), typeof(LcdBedHook), typeof(LcdPodHook), typeof(LcdStormHook) })
                if (EpSwapCount(t) == 0) gone += " " + t.Name;
            return "lessoncuddle check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string LcdLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
