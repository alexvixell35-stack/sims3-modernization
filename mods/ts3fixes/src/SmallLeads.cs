using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Moving;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // Four small bugs (docs/12283). All ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   petbathaway    [116123-116125] "Bathe" on a pet asks for a tub where the pet is, and the order looks for it there
    //   npcmoveinbusy  [116126-116128] a "yes" to "Can I move in?" during another move is not booked as a no
    //   couponorphan   [116129-116131] the coupon of a clipping that did not start is deleted; the newspaper still has it
    //   harplasers     [116132-116134] the laser harp's lasers go off after a serenade that did not come about
    public static partial class Fixes
    {
        const int kSmlBath = 116123, kSmlMove = 116126, kSmlCoupon = 116129, kSmlHarp = 116132;
        const BindingFlags kSmlAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate void SmlVoidFn();

        static readonly FieldInfo sSmlSocialSim = typeof(SocialComponent).GetField("mSim", kSmlAll);
        static readonly Type sSmlSerenade = typeof(BandInstrument).GetNestedType("Serenade", kSmlAll);
        static readonly FieldInfo sSmlInstrument = sSmlSerenade == null ? null : sSmlSerenade.GetField("InstrumentToUse", kSmlAll);
        static readonly FieldInfo sSmlJig = sSmlSerenade == null ? null : sSmlSerenade.GetField("mJig", kSmlAll);
        static readonly FieldInfo sSmlLasers = typeof(LaserHarp).GetField("mLaserVFX", kSmlAll);
        static readonly MethodInfo sSmlStopLasers = typeof(LaserHarp).GetMethod("StopLasers", kSmlAll, null, Type.EmptyTypes, null);

        static bool SmlTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void ApplySmallLeads()
        {
            if (ShortcutOn("petbathaway"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(typeof(Sim.PushBathOnSmallPet), "HasTubInLot", new Type[] { typeof(Sim) }, typeof(SmlTubHook), "TubHook", "TubOrig");
                Patch(typeof(Sim.PushBathOnSmallPet.Definition), "Test", test, typeof(SmlSmallPetHook), "TestHook", "TestOrig");
                Patch(typeof(Sim.PushBathOnLargeDog.Definition), "Test", test, typeof(SmlLargeDogHook), "TestHook", "TestOrig");
                Patch(typeof(Sim.PushBathOnSmallPet), "Run", Type.EmptyTypes, typeof(SmlSmallPetHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("npcmoveinbusy"))
            {
                if (sSmlSocialSim == null) AppliedLog().Add("npcmoveinbusy: not found: SocialComponent.mSim");
                else
                {
                    Patch(typeof(AcceptCancelDialog), "Show", new Type[] { typeof(string), typeof(bool), typeof(bool), typeof(Vector2), typeof(bool) }, typeof(SmlAskHook), "ShowHook", "ShowOrig");
                    Patch(typeof(SocialComponent), "OnMoveInRequestRejected", Type.EmptyTypes, typeof(SmlAskHook), "RejectedHook", "RejectedOrig");
                }
            }
            if (ShortcutOn("couponorphan"))
            {
                Patch(typeof(Coupon), "Create", Type.EmptyTypes, typeof(SmlCouponHook), "CreateHook", "CreateOrig");
                Patch(typeof(ClipCoupon), "Run", Type.EmptyTypes, typeof(SmlCouponHook), "RunHook", "RunOrig");
            }
            if (ShortcutOn("harplasers"))
            {
                if (sSmlInstrument == null || sSmlJig == null || sSmlLasers == null || sSmlStopLasers == null) AppliedLog().Add("harplasers: not found: BandInstrument+Serenade or LaserHarp members");
                else Patch(sSmlSerenade, "Cleanup", Type.EmptyTypes, typeof(SmlHarpHook), "CleanupHook", "CleanupOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Was this "no" booked for a "yes"? The last question asked was this one, the answer was yes, and a move was under way at the answer.
        internal static bool SmlYesLost(string answered, string prompt) { return answered != null && answered == prompt; }

        // Is this coupon left over? The start failed: the newspaper still has its coupon, and the made one was given to nobody.
        internal static bool SmlLeftOver(bool paperHasCoupon, bool inInventory) { return paperHasCoupon && !inInventory; }

        // Are these lasers left on? This serenade had got as far as its place (jig), the lasers are on, and nobody else is at the harp.
        internal static bool SmlLasersLeft(bool started, bool lasersOn, bool othersAtIt) { return started && lasersOn && !othersAtIt; }

        // ---- petbathaway --------------------------------------------------------------------------------------------------------
        // EA's two tests ask for a tub at the Sim's home. The search that follows looks where the Sim (small pet) or the dog (large dog) is.
        // The tests leave their pet here for the time of their own call; other callers of HasTubInLot get EA's answer.

        // A Sim at a tub fetches a small pet from another lot or the street (EA's Run), so for small pets the Sim's own lot counts too.

        static Sim sSmlPet, sSmlFetcher;

        static bool SmlTubAt(Lot lot)
        {
            if (lot == null || lot.IsWorldLot) return false;
            float score = 1f;
            foreach (IBathtub t in lot.GetObjects<IBathtub>())
                if (!t.Charred && SocialCallback.VerifyBathtubForPet(t, ref score)) return true;
            return false;
        }

        public class SmlTubHook
        {
            public static bool TubHook(Sim actor)
            {
                bool ea = TubOrig(actor);
                Sim pet = sSmlPet;
                if (pet == null) return ea;
                try
                {
                    bool there = SmlTubAt(pet.LotCurrent) || (sSmlFetcher != null && SmlTubAt(sSmlFetcher.LotCurrent));
                    if (there == ea || !SmlTry("petbathaway", kSmlBath)) return ea;
                    PatchCounters()[kSmlBath + 1]++;
                    return there;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmlBath + 2]++; }
                return ea;
            }
            public static bool TubOrig(Sim actor) { return false; }
        }

        public class SmlSmallPetHook
        {
            public bool TestHook(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSmlPet = target;
                sSmlFetcher = actor;
                try { return TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sSmlPet = null; sSmlFetcher = null; }
            }
            public bool TestOrig(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }

            // The pet is on another lot than the Sim: the tub is looked for at the pet, as EA does it for large dogs.
            public bool RunHook()
            {
                IBathtub tub = null;
                Sim.PushBathOnSmallPet me = (object)this as Sim.PushBathOnSmallPet;
                try
                {
                    if (me != null && me.Actor.LotCurrent != me.Target.LotCurrent && me.Target.LotCurrent != null && SmlTry("petbathaway", kSmlBath))
                        tub = GlobalFunctions.GetClosestObject<IBathtub>(me.Target, true, true, null, SocialCallback.VerifyBathtubForPet);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmlBath + 2]++; }
                if (tub == null) return RunOrig();
                PatchCounters()[kSmlBath + 1]++;
                tub.PushBathInteraction(me.Actor, me.Target, me);
                return true;
            }
            public bool RunOrig() { return false; }
        }

        public class SmlLargeDogHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                sSmlPet = target;
                try { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sSmlPet = null; }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- npcmoveinbusy ------------------------------------------------------------------------------------------------------
        // EA does not let a Sim ask while a move is under way; the move has to start while he walks over. NPCAskToMoveIn.Run then opens no
        // window after a "yes" and books a refusal, because the households still differ.

        static string sSmlYes;  // the question that was last answered with yes during a move, else null

        public class SmlAskHook
        {
            public static bool ShowHook(string promptText, bool trueButtonEnabled, bool falseButtonEnabled, Vector2 position, bool forceShowDialog)
            {
                bool yes = ShowOrig(promptText, trueButtonEnabled, falseButtonEnabled, position, forceShowDialog);
                sSmlYes = yes && MovingSituation.MovingInProgress ? promptText : null;
                return yes;
            }
            public static bool ShowOrig(string promptText, bool trueButtonEnabled, bool falseButtonEnabled, Vector2 position, bool forceShowDialog) { return false; }

            public void RejectedHook()
            {
                try
                {
                    Sim asker = sSmlYes == null ? null : sSmlSocialSim.GetValue(this) as Sim;
                    NPCAskToMoveIn ask = asker == null ? null : asker.CurrentInteraction as NPCAskToMoveIn;
                    if (ask != null && SmlYesLost(sSmlYes, Localization.LocalizeString("Gameplay/Moving:MoveInPrompt", ask.Target, ask.Actor)))
                    {
                        sSmlYes = null;
                        if (SmlTry("npcmoveinbusy", kSmlMove))
                        {
                            PatchCounters()[kSmlMove + 1]++;
                            ask.Target.ShowTNSIfSelectable(Localization.LocalizeString(ask.Target.IsFemale, "Gameplay/Moving:CannotMoveNow"), StyledNotification.NotificationStyle.kGameMessageNegative, asker.ObjectId);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmlMove + 2]++; }
                RejectedOrig();
            }
            public void RejectedOrig() { }
        }

        // ---- couponorphan -------------------------------------------------------------------------------------------------------
        // ClipCoupon.Run makes the coupon first, then takes up the newspaper. Coupon.Create is Run's first call and nothing waits before it,
        // so the coupon made next belongs to the Run that has just begun.

        static ClipCoupon sSmlClipper;
        static readonly Dictionary<ClipCoupon, Coupon> sSmlMade = new Dictionary<ClipCoupon, Coupon>();

        public class SmlCouponHook
        {
            public static Coupon CreateHook()
            {
                ClipCoupon who = sSmlClipper;
                sSmlClipper = null;
                Coupon c = CreateOrig();
                if (who != null && c != null) sSmlMade[who] = c;
                return c;
            }
            public static Coupon CreateOrig() { return null; }

            public bool RunHook()
            {
                ClipCoupon me = (object)this as ClipCoupon;
                sSmlClipper = me;
                try { return RunOrig(); }
                finally { SmlDropCoupon(me); }
            }
            public bool RunOrig() { return false; }
        }

        static void SmlDropCoupon(ClipCoupon me)
        {
            try
            {
                sSmlClipper = null;
                Coupon c;
                if (me == null || !sSmlMade.TryGetValue(me, out c)) return;
                sSmlMade.Remove(me);
                if (c.HasBeenDestroyed || !SmlLeftOver(me.Target.HasCoupon, c.InInventory) || !SmlTry("couponorphan", kSmlCoupon)) return;
                c.Destroy();
                PatchCounters()[kSmlCoupon + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmlCoupon + 2]++; }
        }

        // ---- harplasers ---------------------------------------------------------------------------------------------------------
        // The lasers go on with the serenade's animation and off in DonePlaying. Three ends of Serenade.Run between them never get there.

        public class SmlHarpHook
        {
            public void CleanupHook()
            {
                LaserHarp harp = null;
                bool started = false;
                Sim actor = null;
                try
                {
                    harp = sSmlInstrument.GetValue(this) as LaserHarp;
                    if (harp != null)
                    {
                        started = sSmlJig.GetValue(this) != null;  // EA's clean-up takes the jig away
                        InteractionInstance me = (object)this as InteractionInstance;
                        actor = me.InstanceActor as Sim;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { harp = null; PatchCounters()[kSmlHarp + 2]++; }
                CleanupOrig();
                if (harp == null) return;
                try
                {
                    if (harp.HasBeenDestroyed) return;
                    if (!SmlLasersLeft(started, SmlLasersOn(harp), SmlOthersAt(harp, actor)) || !SmlTry("harplasers", kSmlHarp)) return;
                    ((SmlVoidFn)Bind(typeof(SmlVoidFn), harp, sSmlStopLasers))();
                    PatchCounters()[kSmlHarp + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSmlHarp + 2]++; }
            }
            public void CleanupOrig() { }
        }

        static bool SmlLasersOn(LaserHarp harp)
        {
            VisualEffect[] fx = (VisualEffect[])sSmlLasers.GetValue(harp);
            if (fx != null) foreach (VisualEffect f in fx) if (f != null) return true;
            return false;
        }

        static bool SmlOthersAt(LaserHarp harp, Sim actor)
        {
            foreach (Sim s in harp.ActorsUsingMe) if (s != null && s != actor) return true;
            return false;
        }
    }
}
