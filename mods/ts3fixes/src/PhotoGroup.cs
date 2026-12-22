using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // The family photo (docs/11201): greeting cards and portraits at city hall, the school, the science lab and the festival booths.
    // Two switches, both ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   photogroup [99020-99022] when one Sim drops out, the photo is taken with those who are there; before the others give up, too
    //   photopets  [99023-99025] pets are not offered for a photo they cannot be in
    //
    // photosession (PhotoSession.cs, docs/508) keeps the list of expected Sims right; this fix makes the waiting Sims look at it again.
    public static partial class Fixes
    {
        const int kPgrGroup = 99020, kPgrPets = 99023;
        const int kPgrWaiting = 0, kPgrReady = 1;  // GreetingCardTakePhotoHelper.State

        const BindingFlags kPgrAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). PgrDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool PgrTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void PgrDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool PgrHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static GreetingCardTakePhotoHelper sPgrSeen;  // the session already counted (the waiting Sims ask every few ticks)
        static bool sPgrWorld;

        static void ApplyPhotoGroup()
        {
            Type t = typeof(GreetingCardTakePhotoHelper);
            if (ShortcutOn("photogroup") && PgrHave("photogroup", sPsState, "mCurrentState") && PgrHave("photogroup", sPsExpected, "mSimsExpected") && PgrHave("photogroup", sPsOwner, "mOwner"))
            {
                Patch(t, "TryToTakePhoto", Type.EmptyTypes, typeof(PgrPhotoHook), "TryHook", "TryOrig");
                Patch(t, "TakePhoto", new Type[] { typeof(Sim) }, typeof(PgrPhotoHook), "TakeHook", "TakeOrig");
                if (!sPgrWorld) { sPgrWorld = true; World.OnWorldLoadFinishedEventHandler += delegate { sPgrSeen = null; }; }
            }
            if (ShortcutOn("photopets"))
            {
                Type d = typeof(GreetingCardTakePhotoHelper.GetPhotoTakenWith).GetNestedType("Definition", kPgrAll);
                if (PgrHave("photopets", d, "GetPhotoTakenWith.Definition")) Patch(d, "IsValidSim", new Type[] { typeof(Sim), typeof(Sim) }, typeof(PgrPetHook), "ValidHook", "ValidOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is everybody there who is still coming? EA's own test, which it asks only when a Sim arrives.
        internal static bool PgrAllThere(int state, int inside, int expected) { return state == kPgrWaiting && inside > 0 && inside == expected; }

        // Does this one stay on the list? An older Sim while he has the order (only those inside when the time is up), a small one
        // while the Sim who carries him stays.
        internal static bool PgrStays(bool young, bool ordered, bool inside, bool timeUp, bool carrierStays) { return young ? carrierStays : timeUp ? inside : ordered; }

        // ---- photogroup --------------------------------------------------------------------------------------------------

        static List<SimDescription> PgrStay(GreetingCardTakePhotoHelper h, List<Sim> inside, bool timeUp)
        {
            IGameObject owner = sPsOwner.GetValue(h) as IGameObject;
            List<SimDescription> stay = new List<SimDescription>(), small = new List<SimDescription>();
            foreach (SimDescription d in PsExpected(h))
            {
                if (d == null) continue;
                if (d.ToddlerOrBelow) { small.Add(d); continue; }
                Sim s = d.CreatedSim;
                if (PgrStays(false, PsHasInteractionOn(s, owner), s != null && inside.Contains(s), timeUp, false)) stay.Add(d);
            }
            int adults = stay.Count;
            foreach (SimDescription d in small)
            {
                bool carried = false;
                for (int i = 0; i < adults && !carried; i++)
                {
                    GreetingCardTakePhotoHelper.AdultBabyPair p = h.FindAdultBabyPair(stay[i].CreatedSim);
                    carried = p != null && p.Baby != null && p.Baby.SimDescription == d;
                }
                if (PgrStays(true, false, false, timeUp, carried)) stay.Add(d);
            }
            return stay;
        }

        // Before EA's own look: who still comes? If nobody is missing any more, the photo may be taken.
        static void PgrLook(GreetingCardTakePhotoHelper h, bool timeUp)
        {
            int state = PsState(h);
            if (state != kPgrWaiting && state != kPgrReady) return;
            ITakesGreetingCardPhoto owner = sPsOwner.GetValue(h) as ITakesGreetingCardPhoto;
            List<SimDescription> expected = PsExpected(h);
            List<Sim> inside = owner == null || expected == null ? null : owner.SimsForPhoto();
            if (inside == null || inside.Count == 0) return;
            List<SimDescription> stay = PgrStay(h, inside, timeUp);
            if (stay.Count == expected.Count && !PgrAllThere(state, inside.Count, stay.Count)) return;
            if (stay.Count == 0 || inside.Count != stay.Count)
            {
                // some dropped out, others are still on their way: a shorter list, and the wait goes on
                if (stay.Count > 0 && stay.Count < expected.Count && ShortcutOn("photogroup")) PgrSet(expected, stay);
                return;
            }
            if (!ShortcutOn("photogroup"))
            {
                if (sPgrSeen != h) { sPgrSeen = h; PatchCounters()[kPgrGroup]++; }
                return;
            }
            PgrSet(expected, stay);
            sPsState.SetValue(h, Enum.ToObject(sPsState.FieldType, kPgrReady));
            PatchCounters()[kPgrGroup + 1]++;
        }

        static void PgrSet(List<SimDescription> expected, List<SimDescription> stay) { expected.Clear(); expected.AddRange(stay); }

        static void PgrTry(GreetingCardTakePhotoHelper h, bool timeUp)
        {
            try { PgrLook(h, timeUp); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPgrGroup + 2]++; }
        }

        // The time is up (EA's own limit) and the Sim still waits for somebody
        static bool PgrTimeUp(GreetingCardTakePhotoHelper h, Sim s)
        {
            if (s == null || s.HasBeenDestroyed || s.HasExitReason() || PsState(h) != kPgrWaiting || !ShortcutOn("photogroup")) return false;
            List<SimDescription> l = PsExpected(h);
            return l != null && l.Contains(s.SimDescription);
        }

        public class PgrPhotoHook
        {
            public void TryHook()
            {
                PgrTry((GreetingCardTakePhotoHelper)(object)this, false);
                TryOrig();
            }
            public void TryOrig() { }

            public bool TakeHook(Sim actor)
            {
                if (TakeOrig(actor)) return true;
                if (!PgrTimeUp((GreetingCardTakePhotoHelper)(object)this, actor)) return false;
                PgrTry((GreetingCardTakePhotoHelper)(object)this, true);  // whoever comes later finds the photo done and goes on
                return PsState((GreetingCardTakePhotoHelper)(object)this) == kPgrReady && TakeOrig(actor);
            }
            public bool TakeOrig(Sim actor) { return false; }
        }

        // ---- photopets ---------------------------------------------------------------------------------------------------

        public class PgrPetHook
        {
            public bool ValidHook(Sim actor, Sim target)
            {
                if (!ValidOrig(actor, target)) return false;
                if (target.IsHuman) return true;  // EA's tuning of the photo itself: ages B,P,C,T,Y,A,E, humans only
                if (!PgrTry("photopets", kPgrPets)) return true;
                PatchCounters()[kPgrPets + 1]++;
                return false;
            }
            public bool ValidOrig(Sim actor, Sim target) { return false; }
        }
    }
}
