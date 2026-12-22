using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // cakecarrier (tuning kCakeCarrier, default off; docs/2091). EA bug [verified, decompiled]: Cake+HaveBirthdayFor.Run gives a
    // baby's or toddler's birthday to the Sim on the cake's lot with the highest liking toward the child among those whose
    // SimDescription.TeenOrAbove is true. TeenOrAbove tests age flags only, so adult and elder dogs, cats and horses qualify.
    // The pet gets PickBabyOrToddlerForBirthday, cannot carry the child, and the birthday silently does nothing (the
    // "celebrating" notice was already shown). A retry picks the same pet.
    // Fix: when EA's pick would not be a human, the same choice (highest liking, EA's relationship lookup) is made among the
    // human teen-or-above Sims on the lot, the Sim who clicked as the last resort, and EA's carry interaction, topic and notice
    // follow as in EA's body. Babies and toddlers of every household (EA bug fix). EA's pick is a human: EA's body, untouched.
    // cakecarrierawake (docs/10401, CakeBirthday.cs) refines the pick in the same method.
    // Counters [9973] carriers replaced, [9974] would replace (off), [9975] no human carrier (EA's body ran), [9976] errors.
    public static partial class Fixes
    {
        static void ApplyCakeCarrier()
        {
            Patch(typeof(Cake).GetNestedType("HaveBirthdayFor", BindingFlags.NonPublic | BindingFlags.Public), "Run", new Type[0], typeof(CcRunHook), "RunHook", "RunOrig");
        }

        static bool CcCarries(Sim s) { return s != null && s.SimDescription != null && CakeCarrierCore.CanCarry(s.SimDescription.IsHuman, s.SimDescription.TeenOrAbove); }

        // EA's choice: highest liking toward the child among teen-or-above Sims on the cake's lot, first one on a tie.
        // humanOnly: the same choice among Sims who can carry.
        static Sim CcPick(Sim child, Cake cake, bool humanOnly, bool create)
        {
            Sim best = null;
            float top = float.MinValue;
            if (cake.LotCurrent == null) return null;
            foreach (Sim s in cake.LotCurrent.GetSims())
            {
                if (s == child || s.SimDescription == null || !s.SimDescription.TeenOrAbove) continue;
                if (humanOnly && !CcCarries(s)) continue;
                Relationship r = Relationship.Get(s, child, create);
                float liking = r != null ? r.LTR.Liking : 0f;
                if (top < liking) { top = liking; best = s; }
            }
            return best;
        }

        // true: the birthday was started here (EA's body skipped); false: EA's body runs.
        static bool CcRun(InteractionInstance ii)
        {
            try
            {
                Cake cake = ii != null ? ii.Target as Cake : null;
                List<object> sel = ii != null ? ii.SelectedObjects : null;
                Sim child = sel != null && sel.Count == 1 ? sel[0] as Sim : null;
                if (cake == null || child == null || child.SimDescription == null) return false;
                bool small = child.SimDescription.ToddlerOrBelow;
                Sim eaPick = small ? CcPick(child, cake, false, false) : null;
                Sim carrier = null;
                if (small && eaPick != null && !CcCarries(eaPick))
                {
                    carrier = CcPick(child, cake, true, false);
                    Sim actor = ii.InstanceActor as Sim;
                    if (carrier == null && actor != child && CcCarries(actor)) carrier = actor;
                }
                int v = CakeCarrierCore.Decide(ShortcutOn("cakecarrier"), small, eaPick == null || CcCarries(eaPick), carrier != null);
                if (v == CakeCarrierCore.kWould) { PatchCounters()[9974]++; return false; }
                if (v == CakeCarrierCore.kNoHuman) { PatchCounters()[9975]++; return false; }
                bool replaced = v == CakeCarrierCore.kHuman;
                // cakecarrierawake (docs/10401, CakeBirthday.cs): the Sim with the order, else somebody who is awake and free
                Sim usual = replaced ? carrier : small ? eaPick : null, better = usual == null ? null : CbdBetter(ii, child, cake, usual);
                if (better != null) carrier = better;
                else if (!replaced) return false;
                // EA's body for a baby or toddler, with the human carrier (EA creates the relationship it reads).
                ActiveTopic.AddToSim(child, "Birthday");
                Relationship.Get(carrier, child, true);
                Cake.PickBabyOrToddlerForBirthday pick = Cake.PickBabyOrToddlerForBirthday.Singleton.CreateInstance(child, carrier, new InteractionPriority(InteractionPriorityLevel.High), false, true) as Cake.PickBabyOrToddlerForBirthday;
                if (pick == null) { PatchCounters()[9976]++; return false; }
                pick.TargetCake = cake;
                carrier.InteractionQueue.AddNext(pick);
                StyledNotification.Format format = new StyledNotification.Format(Localization.LocalizeString("Gameplay/Objects/CookingObjects/Cake:CelebratingBday", child), ObjectGuid.InvalidObjectGuid, child.ObjectId, StyledNotification.NotificationStyle.kGameMessagePositive);
                StyledNotification.Show(format);
                if (replaced) PatchCounters()[9973]++;
                if (better != null) PatchCounters()[kCbdAwake + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[9976]++; return false; }
        }

        // Agent check (repro cakecarrier-check): hook in place, switch and counters. The live case needs a household pet whose
        // liking toward a baby or toddler beats every human's on the lot (docs/2091 §3).
        public static string CakeCarrierCheck(string what)
        {
            int[] c = PatchCounters();
            return "cakecarrier " + what + ": hooks=" + EpSwapCount(typeof(CcRunHook)) + "/1 switch=" + (ShortcutOn("cakecarrier") ? 1 : 0)
                + " replaced=" + c[9973] + " would=" + c[9974] + " nohuman=" + c[9975] + " errors=" + c[9976];
        }

        // Swapped onto Cake+HaveBirthdayFor.Run: `this` is EA's interaction.
        public class CcRunHook
        {
            public bool RunHook() { if (CcRun((InteractionInstance)(object)this)) return true; return RunOrig(); }
            public bool RunOrig() { return false; } // receives Cake+HaveBirthdayFor.Run
        }
    }
}
