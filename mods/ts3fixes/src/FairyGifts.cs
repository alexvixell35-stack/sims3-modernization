using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Fairy gifts, tricks and treats that end the wrong way (docs/6503), all ON by default. No tuning value changes. [verified,
    // decompiled] each.
    //
    // innerbeautyabort (kInnerBeautyAbort): SocialCallback.PreInnerBeauty gives the target Inner Beauty (-20 mood) paused, with
    //   WaitToApplyUniform set, when the social starts. Only OnBestowInnerBeauty after the social applies it, which also starts its
    //   timer. SocialInteractionA skips that when the social ends before any animation, and a reset during OnBestowInnerBeauty's wait
    //   does too: the moodlet then never runs out. Fix: the gift's Cleanup releases the wait, so EA's own outfit-ready callback (or
    //   EA's ApplyTransformedOutfitSwap, when the outfit is ready) gives the moodlet the end a finished gift has (its tuned 1440
    //   minutes). Counters [54050] would, [54051] fixed, [54052] errors.
    // skivviestest (kSkivviesTest): FairySocialPlayTrick.Definition.Test lets Skivvies through on a Sim whose clothes cannot change
    //   (mummy, simbot, plumbot, imaginary friend). SwitchOutfitHelper.Init then does nothing, but the trick still counts and can
    //   embarrass the target for clothes it never wore. BestowFairyGift.Test refuses those Sims. Fix: the same test for Skivvies.
    //   Counters [54053] would, [54054] fixed, [54055] errors.
    // pollenpunch (kPollenPunch): FairyHouse.Drink.Run keeps the result of its timed loop only for EndCommodityUpdates. A drink
    //   cancelled at once still has the full chance of Fairy Nectar Buzz and sends the "drank it" event wishes wait for. Fix: our
    //   body, EA's steps, with the moodlet and the event only for a drink that ran to its end (Finished or a stage).
    //   Counters [54056] would, [54057] fixed, [54058] errors. 54059-54069 spare.
    public static partial class Fixes
    {
        const int kIbaWould = 54050, kIbaFixed = 54051, kIbaErrors = 54052;
        const int kSkvWould = 54053, kSkvFixed = 54054, kSkvErrors = 54055;
        const int kPpnWould = 54056, kPpnFixed = 54057, kPpnErrors = 54058;
        static readonly FieldInfo sIbaBegun = typeof(SocialInteractionA).GetField("mSocialStarted", kInstAll);  // set just before EA's PreInnerBeauty, never cleared
        static readonly FieldInfo sSkvTrick = typeof(OccultFairy.FairySocialPlayTrick.Definition).GetField("mFairyTrickType", kInstAll);
        static readonly MethodInfo sPpnLoop = typeof(FairyHouse.Drink).GetMethod("DrinkLoop", kInstAll);
        static readonly FieldInfo sPpnSound = typeof(FairyHouse.Drink).GetField("mSoundHandle", kInstAll);
        static readonly FieldInfo sPpnChance = typeof(FairyHouse.Drink).GetField("kChanceToGetFairyNectarBuzz", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        static void ApplyFairyGifts()
        {
            if (ShortcutOn("innerbeautyabort"))
            {
                if (sIbaBegun == null) AppliedLog().Add("innerbeautyabort: not found: SocialInteractionA.mSocialStarted");
                else Patch(typeof(SocialInteractionA), "Cleanup", Type.EmptyTypes, typeof(IbaHook), "CleanupHook", "CleanupOrig");
            }
            if (ShortcutOn("skivviestest"))
            {
                if (sSkvTrick == null) AppliedLog().Add("skivviestest: not found: FairySocialPlayTrick.Definition.mFairyTrickType");
                else Patch(typeof(OccultFairy.FairySocialPlayTrick.Definition), "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                    typeof(SkvHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("pollenpunch"))
            {
                if (sPpnLoop == null || sPpnSound == null || sPpnChance == null) AppliedLog().Add("pollenpunch: not found: FairyHouse.Drink members");
                else Patch(typeof(FairyHouse.Drink), "Run", Type.EmptyTypes, typeof(PpnHook), "RunHook", "RunOrig");
            }
        }

        // Pure (also used by the check): is this the moodlet of a gift that ended before it was applied?
        internal static bool IbaOpen(bool gift, bool hasBuff, bool applied) { return gift && hasBuff && !applied; }

        // Pure: must Skivvies be refused?
        internal static bool SkvRefuse(bool skivvies, bool clothesLocked) { return skivvies && clothesLocked; }

        public class IbaHook
        {
            public void CleanupHook()
            {
                CleanupOrig();
                int[] c = PatchCounters();
                try
                {
                    SocialInteractionA s = (SocialInteractionA)(object)this;
                    Sim t = s.Target;
                    if (!(bool)sIbaBegun.GetValue(s)) return;  // waited or was on its way: a moodlet there is another gift's
                    if (t == null || t.HasBeenDestroyed || t.BuffManager == null) return;
                    InnerBeauty.BuffInstanceInnerBeauty b = t.BuffManager.GetElement(BuffNames.InnerBeauty) as InnerBeauty.BuffInstanceInnerBeauty;
                    if (b == null) return;  // nearly every social
                    SocialInteractionA.Definition d = s.InteractionDefinition as SocialInteractionA.Definition;
                    if (!IbaOpen(d != null && d.ActionKey == "Fairy Bestow Inner Beauty", true, b.EffectsApplied)) return;
                    if (!ShortcutOn("innerbeautyabort")) { c[kIbaWould]++; return; }
                    b.WaitToApplyUniform = false;  // an outfit still being built is applied by EA's callback
                    if (b.OutfitIsReady) Simulator.AddObject(new Sims3.Gameplay.OneShotFunctionTask(b.ApplyTransformedOutfitSwap));  // it plays an animation: not in a Cleanup
                    c[kIbaFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kIbaErrors]++; }
            }
            public void CleanupOrig() { }
        }

        public class SkvHook
        {
            public bool TestHook(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(actor, target, autonomous, ref greyedOutTooltipCallback)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (!SkvRefuse((OccultFairy.FairySocialPlayTrick.FairyTrickType)sSkvTrick.GetValue(this) == OccultFairy.FairySocialPlayTrick.FairyTrickType.Skivvies,
                        target.OccultManager != null && target.OccultManager.DisallowClothesChange())) return true;
                    bool on = ShortcutOn("skivviestest");
                    c[on ? kSkvFixed : kSkvWould]++;
                    return !on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSkvErrors]++; return true; }
            }
            public bool TestOrig(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PpnHook
        {
            public bool RunHook()
            {
                FairyHouse.Drink i = (FairyHouse.Drink)(object)this;
                Sim a = i.InstanceActor;
                int[] c = PatchCounters();
                if (!ShortcutOn("pollenpunch"))
                {
                    bool inHouse = a.Posture is IFairyHousePosture, r = RunOrig();
                    if (inHouse && !r) c[kPpnWould]++;
                    return r;
                }
                if (!(a.Posture is IFairyHousePosture)) return false;
                FairyHouse house = (FairyHouse)i.Target;
                i.StandardEntry(false);
                i.BeginCommodityUpdates();
                ObjectSound sound = new ObjectSound(house.ObjectId, "fairyhouse_drink_nectar");
                sPpnSound.SetValue(i, sound);  // EA's Cleanup stops it
                house.SetGainOnSoundObject(sound);
                sound.StartLoop();
                bool done = i.DoLoop(ExitReason.Default, (InteractionInstance.InsideLoopFunction)Bind(typeof(InteractionInstance.InsideLoopFunction), i, sPpnLoop), null);
                if (done && RandomUtil.RandomChance((float)sPpnChance.GetValue(null))) a.BuffManager.AddElement(BuffNames.FairyNectarBuzz, Origin.FromFairyNectar);
                i.EndCommodityUpdates(done);
                if (done) EventTracker.SendEvent(EventTypeId.kDrinkFairyNectar, a);
                else c[kPpnFixed]++;
                a.BuffManager.RemoveElement(BuffNames.TooSpicy);  // a sip is enough
                if (a.BuffManager.HasElement(BuffNames.Spicy) && a.Motives.GetValue(CommodityKind.Hunger) == a.Motives.GetMax(CommodityKind.Hunger)) a.BuffManager.RemoveElement(BuffNames.Spicy);
                i.StandardExit(false, false);
                return done;
            }
            public bool RunOrig() { return false; }
        }
    }
}
