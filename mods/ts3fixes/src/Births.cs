using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Births, and rubbish a pet did not eat (docs/12282). All ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   birthleftfollower [116093-116095] who is not at the hospital with the mother when the baby comes gets no baby in his arms and is not
    //                                     taken along on her way home; who is there but will not be taken home by EA's own test carries none
    //   pregdadback       [116096-116098] the father of an unborn child is known again when his body was made after the mother's
    //   trasheatcancel    [116099-116101] a pet stopped before it has eaten the rubbish has not eaten it and is not sick from it
    //
    // birthleftfollower works on the followers list EA hands to PregnancyComplete: the order's own list, read again for the carriers and for the
    // way home. With fewer carriers than babies EA puts all of them into one basket in the mother's arms. The installed PregnancyComplete
    // always runs, whoever's it is.
    public static partial class Fixes
    {
        const int kBrtLeft = 116093, kBrtDad = 116096, kBrtEat = 116099;
        const BindingFlags kBrtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly FieldInfo sBrtLiking = typeof(Pregnancy).GetField("kLikingToGoHomeWithMother", kBrtAll);
        static readonly Type sBrtEat = typeof(TrashPile).GetNestedType("PetEat", kBrtAll);
        delegate void BrtVoid();

        static void ApplyBirths()
        {
            if (ShortcutOn("birthleftfollower"))
            {
                if (sBrtLiking == null) AppliedLog().Add("birthleftfollower: not found: Pregnancy.kLikingToGoHomeWithMother");
                else Patch(typeof(Pregnancy), "PregnancyComplete", new Type[] { typeof(List<Sim>), typeof(List<Sim>) }, typeof(BrtDoneHook), "DoneHook", "DoneOrig");
            }
            if (ShortcutOn("pregdadback"))
            {
                if (sPregDad == null || sPregCheckDad == null) AppliedLog().Add("pregdadback: not found: Pregnancy.mDad or CheckForDad");
                else
                {
                    Patch(typeof(Pregnancy), "HourlyCallback", Type.EmptyTypes, typeof(BrtHourHook), "HourHook", "HourOrig");
                    Patch(typeof(PetPregnancy), "HourlyCallback", Type.EmptyTypes, typeof(BrtPetHourHook), "PetHourHook", "PetHourOrig");
                }
            }
            if (ShortcutOn("trasheatcancel"))
            {
                if (sBrtEat == null) AppliedLog().Add("trasheatcancel: not found: TrashPile+PetEat");
                else
                {
                    Patch(sBrtEat, "PreLoopRun", Type.EmptyTypes, typeof(BrtStartHook), "StartHook", "StartOrig");
                    Patch(sBrtEat, "PostInteractionRun", Type.EmptyTypes, typeof(BrtAteHook), "AteHook", "AteOrig");
                }
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // With the mother: on the hospital's lot (inside, at the door, still on his way in, or his order never began because the baby was
        // due when they arrived), and not on his way out: his order for this birth was called off, or has run and he is outside again.
        internal static bool BrtThere(bool onLot, bool order, bool begun, bool inside, bool calledOff) { return (onLot || order && inside) && !(order && (calledOff || begun && !inside)); }

        // EA's test for the way home (AfterExitingRabbitHole).
        internal static bool BrtTaken(bool sameHome, bool known, float liking, float gate) { return sameHome || known && liking >= gate; }

        // EA's test at the end of the loop (DoTimedLoop) turned round. finished: EA itself ended the meal early, the pet has had enough.
        internal static bool BrtStopped(float start, float now, float minutes, bool finished) { return !finished && !(now - start > minutes); }

        static void BrtError(int slot, string sw, Exception e)
        {
            int[] c = PatchCounters();
            if (c[slot]++ < 5) DiagLine(sw + ": " + e.GetType().Name + ": " + e.Message);
        }

        // ---- birthleftfollower ------------------------------------------------------------------------------------------------

        static bool BrtIsThere(Sim s, Pregnancy.HaveBabyHospital birth)
        {
            Pregnancy.GoToHospital go = s.CurrentInteraction as Pregnancy.GoToHospital;
            bool order = go != null && go.HaveBabyInst == birth;
            return BrtThere(s.LotCurrent != null && s.LotCurrent == birth.Target.LotCurrent, order, order && go.StandardEntryCalled, s.SimInRabbitHolePosture, s.HasExitReason(ExitReason.Canceled));
        }

        // after: EA has congratulated everybody who is there; now who would keep a baby he is not taken home with?
        static void BrtDrop(Sim mom, List<Sim> babies, List<Sim> followers, bool after)
        {
            try
            {
                if (mom == null || followers == null || babies == null) return;
                Pregnancy.HaveBabyHospital birth = mom.CurrentInteraction as Pregnancy.HaveBabyHospital;
                if (birth == null || birth.SimFollowers != followers || after && babies.Count < 2) return;
                int[] c = PatchCounters();
                bool on = ShortcutOn("birthleftfollower");
                for (int i = followers.Count - 1; i >= 0; i--)
                {
                    Sim s = followers[i];
                    // somebody's toddler or baby comes and goes in his arms
                    if (s == null || !s.IsHuman || !s.SimDescription.ChildOrAbove) continue;
                    if (!after) { if (BrtIsThere(s, birth)) continue; }
                    else
                    {
                        Relationship r = Relationship.Get(mom, s, false);
                        if (!s.SimDescription.TeenOrAbove || BrtTaken(s.LotHome == mom.LotHome, r != null, r == null ? 0f : r.LTR.Liking, (float)sBrtLiking.GetValue(null))) continue;
                        if (!on && !BrtIsThere(s, birth)) continue;  // counted before
                    }
                    if (!on) { c[kBrtLeft]++; continue; }
                    followers.RemoveAt(i);
                    c[kBrtLeft + 1]++;
                }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BrtError(kBrtLeft + 2, "birthleftfollower", e); }
        }

        public class BrtDoneHook : Pregnancy
        {
            public void DoneHook(List<Sim> newborns, List<Sim> followers)
            {
                BrtDrop(mMom, newborns, followers, false);
                DoneOrig(newborns, followers);
                BrtDrop(mMom, newborns, followers, true);
            }
            public void DoneOrig(List<Sim> newborns, List<Sim> followers) { }
        }

        // ---- pregdadback --------------------------------------------------------------------------------------------------------

        // The same Sim EA enters as the father in the family tree, by the same id. An id of 0 is a father EA itself has forgotten (he was not
        // in the household that moved): nobody is guessed. A father in an urn stays there.
        static void BrtFindDad(Pregnancy p, Sim mom)
        {
            try
            {
                if (p == null || p.DadDescriptionId == 0 || GameUtils.IsOnVacation() || GameUtils.IsUniversityWorld()) return;
                if (p.Dad != null && !p.Dad.HasBeenDestroyed) return;
                SimDescription d = SimDescription.Find(p.DadDescriptionId);
                if (d == null || d.Household == null || !d.IsMale || !d.YoungAdultOrAbove || d.CreatedSim == null || d.CreatedSim.HasBeenDestroyed) return;
                if (d.IsDead && !d.IsPlayableGhost) return;  // his ghost, out for the night
                int[] c = PatchCounters();
                if (!ShortcutOn("pregdadback")) { c[kBrtDad]++; return; }
                ((BrtVoid)Bind(typeof(BrtVoid), p, sPregCheckDad))();
                if (p.Dad != d.CreatedSim) return;
                c[kBrtDad + 1]++;
                // Continue's line for a father it finds, when the pregnancy shows
                if (mom != null && mom.IsHuman && mom.BuffManager.HasAnyElement(BuffNames.Pregnant, BuffNames.BabyIsComing)) ActiveTopic.AddToSim(p.Dad, "Pregnant", mom.SimDescription);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BrtError(kBrtDad + 2, "pregdadback", e); }
        }

        public class BrtHourHook : Pregnancy
        {
            public void HourHook() { BrtFindDad((Pregnancy)(object)this, mMom); HourOrig(); }
            public void HourOrig() { }
        }

        public class BrtPetHourHook : Pregnancy
        {
            public void PetHourHook() { BrtFindDad((Pregnancy)(object)this, mMom); PetHourOrig(); }
            public void PetHourOrig() { }
        }

        // ---- trasheatcancel ---------------------------------------------------------------------------------------------------

        // Pets at their rubbish: when the loop began. Gone after the meal; a pet reset in the middle leaves its entry until the next clean-out.
        static readonly Dictionary<InteractionInstance, float> sBrtMeals = new Dictionary<InteractionInstance, float>();

        public class BrtStartHook
        {
            public void StartHook()
            {
                StartOrig();
                if (sBrtMeals.Count > 64) sBrtMeals.Clear();  // then EA's rule for the meals of this moment
                sBrtMeals[(InteractionInstance)(object)this] = SimClock.ElapsedTime(TimeUnit.Minutes);  // as DoTimedLoop does next
            }
            public void StartOrig() { }
        }

        static bool BrtNotEaten(InteractionInstance meal)
        {
            try
            {
                float start;
                TrashPile.IPetBaseInteractionDefinition d = meal.InteractionDefinition as TrashPile.IPetBaseInteractionDefinition;
                if (!sBrtMeals.TryGetValue(meal, out start)) return false;  // begun before a load
                sBrtMeals.Remove(meal);
                if (d == null || !BrtStopped(start, SimClock.ElapsedTime(TimeUnit.Minutes), d.MinutesToRunInteraction, meal.InstanceActor.HasExitReason(ExitReason.Finished))) return false;
                int[] c = PatchCounters();
                if (!ShortcutOn("trasheatcancel")) { c[kBrtEat]++; return false; }
                c[kBrtEat + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { BrtError(kBrtEat + 2, "trasheatcancel", e); return false; }
        }

        public class BrtAteHook
        {
            public void AteHook() { if (!BrtNotEaten((InteractionInstance)(object)this)) AteOrig(); }
            public void AteOrig() { }
        }
    }
}
