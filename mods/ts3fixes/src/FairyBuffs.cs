using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Fairy gifts and moodlet alarms (docs/6401). Six switches, all ON (EA bug fixes), every Sim (docs/1024). No tuning value
    // changes, no player order is touched. [verified, decompiled] each.
    //
    // innerbeautyonceapply (kInnerBeautyOnceApply): Inner Beauty given again while it is active keeps the old instance
    //   (Buff.OnReAddition) and OnBestowInnerBeauty applies its effects a second time: Charisma +2 again and a second "point and
    //   laugh" broadcaster over the first one's field. Removal takes back one of each. Fix: a second ApplyEffects only lifts the
    //   pause; EA's re-addition has refreshed the time. Counters [53020] would, [53021] fixed, [53022] errors.
    // innerbeautyrepair (kInnerBeautyRepair): takes such leaks out of a loaded save. Every leaked +2 left its own broadcaster in the
    //   lot's saved list, whose callback belongs to an Inner Beauty instance that no longer uses it. Only a boost with that proof is
    //   taken back; a high modifier alone is never touched. Counters [53023] would, [53024] fixed, [53025] errors.
    // felicityloadalarm (kFelicityLoadAlarm): Flight of Felicity's mood check is a NeverPersisted alarm that nothing adds again after
    //   a load, so the moodlet no longer ends when the mood drops. Fix: added again at world load, as BuffSeasickness.OnLoadFixup
    //   does. Counters [53026] would, [53027] fixed, [53028] errors.
    // buffloadalarm (kBuffLoadAlarm): the same for Soaked (puddles), Soaked on pets (shaking dry) and Terrified (fear reactions).
    //   Counters [53029] would, [53030] fixed, [53031] errors.
    // moonbuffsunrise (kMoonBuffSunrise): the moonlight moodlets come while SimClock.IsNightTime (the world's sunrise) but go at a
    //   fixed 5:00. Fix: the alarm uses World.GetSunriseTime, as OccultVampire's does, and is set again every morning because
    //   Seasons moves the sunrise. Counters [53032] would, [53033] fixed (setups with a sunrise other than 5:00), [53034] errors.
    // giftreceiver (kGiftReceiver): asking a fairy for a gift tests the fairy, not the Sim who gets it, so a mummy, simbot, plumbot
    //   or pregnant Sim can roll a gift that Buff.ShouldAdd then refuses and gets nothing. Fix: a refused gift gets weight 0 for this
    //   roll; when nothing else is left EA's roll stays. Counters [53035] would, [53036] fixed, [53037] errors.
    // 53038-53049 spare.
    public static partial class Fixes
    {
        const int kIboWould = 53020, kIboFixed = 53021, kIboErrors = 53022;
        const int kIbrWould = 53023, kIbrFixed = 53024, kIbrErrors = 53025;
        const int kFlaWould = 53026, kFlaFixed = 53027, kFlaErrors = 53028;
        const int kBlaWould = 53029, kBlaFixed = 53030, kBlaErrors = 53031;
        const int kMbsWould = 53032, kMbsFixed = 53033, kMbsErrors = 53034;
        const int kGrcWould = 53035, kGrcFixed = 53036, kGrcErrors = 53037;
        static readonly BuffNames[] kGrcRequest = { BuffNames.FlightOfFelicity, BuffNames.GoldenToad, BuffNames.InnerBeauty };  // the order of kRequestGiftWeights
        static readonly BuffNames[] kGrcDemand = { BuffNames.InnerBeauty, BuffNames.GoldenToad };                              // the order of kDemandGiftWeights
        static readonly FieldInfo sIbGain = typeof(InnerBeauty).GetField("kCharismaSkillGain", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        static readonly FieldInfo sIbEnded = typeof(ReactionBroadcaster).GetField("bReadyToDispose", kInstAll);
        static readonly FieldInfo sLotSaved = typeof(Lot).GetField("mSavedData", kInstAll);
        static readonly FieldInfo sLotReactions = sLotSaved == null ? null : sLotSaved.FieldType.GetField("mReactions", kInstAll);
        static readonly FieldInfo sMbsAlarm = typeof(OccultFairy).GetField("mDayTimeAlarm", kInstAll), sMbsSim = typeof(OccultFairy).GetField("mOwningSim", kInstAll);
        const float kMbsSlack = 1f / 60f;  // hours: one sim-minute, the alarm's own grain

        static void ApplyFairyBuffs()
        {
            if (ShortcutOn("innerbeautyonceapply"))
                Patch(typeof(InnerBeauty.BuffInstanceInnerBeauty), "ApplyEffects", new Type[] { typeof(Sim), typeof(BuffInstance) }, typeof(IboHook), "ApplyHook", "ApplyOrig");
            if (ShortcutOn("moonbuffsunrise"))
            {
                if (sMbsAlarm == null || sMbsSim == null) AppliedLog().Add("moonbuffsunrise: not found: OccultFairy.mDayTimeAlarm or mOwningSim");
                else Patch(typeof(OccultFairy), "SetupSimHandlers", Type.EmptyTypes, typeof(MbsHook), "SetupHook", "SetupOrig");
            }
            if (ShortcutOn("giftreceiver"))
            {
                Type[] args = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
                Patch(typeof(SocialCallback), "OnAskForFairyGiftSuccess", args, typeof(GrcHook), "AskHook", "AskOrig");
                Patch(typeof(SocialCallback), "OnAskForFairyGiftDemandFailure", args, typeof(GrcHook), "DemandHook", "DemandOrig");
            }
            if (sIbGain == null || sIbEnded == null || sLotReactions == null) AppliedLog().Add("innerbeautyrepair: not found: InnerBeauty.kCharismaSkillGain, ReactionBroadcaster.bReadyToDispose or Lot.mSavedData.mReactions");
            World.OnWorldLoadFinishedEventHandler -= FairyBuffsWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += FairyBuffsWorldLoaded;
        }

        static void FairyBuffsWorldLoaded(object sender, EventArgs e) { FairyBuffsLoadPass(); }

        // Under the loading screen, once per world load (also called by the forced repros).
        public static void FairyBuffsLoadPass()
        {
            int[] c = PatchCounters();
            try { IbrPass(c); }
            catch (Exception) { c[kIbrErrors]++; }
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                try { FlaRearm(s, c); }
                catch (Exception) { c[kFlaErrors]++; }
                try { BlaRearm(s, c); }
                catch (Exception) { c[kBlaErrors]++; }
            }
        }

        // ---- innerbeautyonceapply ----
        public class IboHook
        {
            public void ApplyHook(Sim actor, BuffInstance bi)
            {
                InnerBeauty.BuffInstanceInnerBeauty b = bi as InnerBeauty.BuffInstanceInnerBeauty;
                if (b != null && b.EffectsApplied)
                {
                    int[] c = PatchCounters();
                    if (ShortcutOn("innerbeautyonceapply"))
                    {
                        actor.BuffManager.UnpauseBuff(b.BuffGuid);  // PreInnerBeauty paused it for the social
                        c[kIboFixed]++;
                        return;
                    }
                    c[kIboWould]++;
                }
                ApplyOrig(actor, bi);
            }
            public void ApplyOrig(Sim actor, BuffInstance bi) { }
        }

        // ---- innerbeautyrepair ----
        // Every running broadcaster of an Inner Beauty instance, by the Sim it surrounds. One that the Sim's moodlet does not hold is
        // a leak, and ApplyEffects made exactly one Charisma boost with it.
        static void IbrPass(int[] c)
        {
            if (sIbGain == null || sIbEnded == null || sLotReactions == null) return;
            Dictionary<Sim, List<ReactionBroadcaster>> found = null;
            foreach (Lot lot in LotManager.AllLots)
            {
                List<ReactionBroadcaster> all = sLotReactions.GetValue(sLotSaved.GetValue(lot)) as List<ReactionBroadcaster>;
                if (all == null) continue;
                foreach (ReactionBroadcaster r in all)
                {
                    if (r == null || r.OnEnterCallback == null || !(r.OnEnterCallback.Target is InnerBeauty.BuffInstanceInnerBeauty) || (bool)sIbEnded.GetValue(r)) continue;
                    Sim s = r.BroadcastingObject as Sim;
                    if (s == null || s.HasBeenDestroyed || s.BuffManager == null || s.SkillManager == null) continue;
                    List<ReactionBroadcaster> of;
                    if (found == null) found = new Dictionary<Sim, List<ReactionBroadcaster>>();
                    if (!found.TryGetValue(s, out of)) found[s] = of = new List<ReactionBroadcaster>();
                    if (!of.Contains(r)) of.Add(r);
                }
            }
            if (found == null) return;
            float gain = (float)sIbGain.GetValue(null);
            foreach (KeyValuePair<Sim, List<ReactionBroadcaster>> p in found)
            {
                InnerBeauty.BuffInstanceInnerBeauty live = p.Key.BuffManager.GetElement(BuffNames.InnerBeauty) as InnerBeauty.BuffInstanceInnerBeauty;
                if (live != null && live.EffectsApplied && !p.Value.Remove(live.mPointAndLaugh)) continue;  // the moodlet's own one is not among them: no proof
                foreach (ReactionBroadcaster r in p.Value)
                {
                    if (!IbrProven(p.Key.SkillManager.GetSkillGainModifier(SkillNames.Charisma), gain)) break;
                    if (!ShortcutOn("innerbeautyrepair")) { c[kIbrWould]++; continue; }
                    r.Dispose();
                    p.Key.SkillManager.SubtractFromSkillGainModifier(SkillNames.Charisma, gain);
                    c[kIbrFixed]++;
                }
            }
        }

        // Pure (also used by the check): the boost is still in the modifier, so taking it back cannot make a penalty.
        internal static bool IbrProven(float modifier, float gain) { return gain > 0f && modifier >= gain - 0.001f; }

        // ---- felicityloadalarm, buffloadalarm ----
        // A handle that was saved without its alarm. AlarmManager saves its counter, so an old number is never given out again.
        static bool AlarmLost(Sim s, AlarmHandle h) { return s.GetTimeLeft(h, TimeUnit.Minutes) <= 0f; }

        static void FlaRearm(Sim s, int[] c)
        {
            FlightOfFelicity.BuffInstanceFlightOfFelicity b = s.BuffManager.GetElement(BuffNames.FlightOfFelicity) as FlightOfFelicity.BuffInstanceFlightOfFelicity;
            if (b == null || !b.EffectsApplied || !AlarmLost(s, b.mMoodAlarm)) return;
            if (!ShortcutOn("felicityloadalarm")) { c[kFlaWould]++; return; }
            b.RemoveMoodAlarm();  // forgets the old number, else AddMoodAlarm does nothing
            b.AddMoodAlarm();
            c[kFlaFixed]++;
        }

        static void BlaRearm(Sim s, int[] c)
        {
            bool on = ShortcutOn("buffloadalarm");
            BuffSoaked.BuffInstanceSoaked wet = s.BuffManager.GetElement(BuffNames.Soaked) as BuffSoaked.BuffInstanceSoaked;
            if (wet != null && wet.BuffOrigin != Origin.FromRain && AlarmLost(s, wet.PuddleAlarmHandle))  // rain makes no puddles, as in OnAddition
            {
                if (!on) c[kBlaWould]++;
                else
                {
                    wet.AlarmOwner = s;
                    wet.PuddleAlarmHandle = s.AddAlarmRepeating(BuffSoaked.kPuddleFrequencyInMinutes, TimeUnit.Minutes, wet.PuddleAlarmCallback, "SoakedPuddleAlarm", AlarmType.NeverPersisted);
                    c[kBlaFixed]++;
                }
            }
            BuffSoakedPet.BuffInstanceSoakedPet pet = s.BuffManager.GetElement(BuffNames.SoakedPet) as BuffSoakedPet.BuffInstanceSoakedPet;
            if (pet != null && AlarmLost(s, pet.ShakeWaterAlarmHandle))
            {
                if (!on) c[kBlaWould]++;
                else
                {
                    pet.AlarmOwner = s;
                    pet.ShakeWaterAlarmHandle = s.AddAlarmRepeating(RandomUtil.GetFloat(BuffSoakedPet.kShakeFrequency[0], BuffSoakedPet.kShakeFrequency[1]), TimeUnit.Minutes,
                        pet.ShakeAlarmCallback, "SoakedPuddleAlarm", AlarmType.NeverPersisted);
                    c[kBlaFixed]++;
                }
            }
            BuffTerrified.BuffInstanceTerrified fear = s.BuffManager.GetElement(BuffNames.Terrified) as BuffTerrified.BuffInstanceTerrified;
            if (fear != null && !s.SimDescription.IsPet && AlarmLost(s, fear.mTerrifiedAlarm))
            {
                if (!on) c[kBlaWould]++;
                else
                {
                    fear.mTerrifiedSim = s;
                    fear.mTerrifiedAlarm = s.AddAlarmRepeating(20f, TimeUnit.Minutes, fear.RandomReactions, "Terrified Buff Alarm Callback", AlarmType.NeverPersisted);  // 20: EA's own repeat, a constant in OnAddition
                    c[kBlaFixed]++;
                }
            }
        }

        // ---- moonbuffsunrise ----
        public class MbsHook
        {
            public void SetupHook()
            {
                SetupOrig();
                int[] c = PatchCounters();
                try
                {
                    OccultFairy me = (OccultFairy)(object)this;
                    if (sMbsSim.GetValue(me) == null) return;
                    bool off5 = Math.Abs(World.GetSunriseTime() - 5f) > kMbsSlack;
                    if (!ShortcutOn("moonbuffsunrise")) { if (off5) c[kMbsWould]++; return; }
                    new MbsMorning(me).Arm();
                    if (off5) c[kMbsFixed]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMbsErrors]++; }
            }
            public void SetupOrig() { }
        }

        // The alarm of one fairy. Seasons moves the sunrise a little every day, so each morning sets the next one again.
        sealed class MbsMorning
        {
            readonly OccultFairy mFairy;
            public MbsMorning(OccultFairy fairy) { mFairy = fairy; }

            public void Arm()
            {
                Sim s = (Sim)sMbsSim.GetValue(mFairy);
                s.RemoveAlarm((AlarmHandle)sMbsAlarm.GetValue(mFairy));  // EA's OnRemoval removes the handle in this field
                sMbsAlarm.SetValue(mFairy, s.AddAlarmDay(World.GetSunriseTime(), DaysOfTheWeek.All, Fire, "Daytime remove moonlight buffs", AlarmType.NeverPersisted));
            }

            void Fire()
            {
                try
                {
                    bool early = MbsEarly(SimClock.CurrentTime().Hour, World.GetSunriseTime());
                    Arm();
                    if (!early) mFairy.RemoveMoonlightBuffs();
                }
                catch (Exception) { PatchCounters()[kMbsErrors]++; }
            }
        }

        // Pure (also used by the check): the sunrise has moved later than this alarm; it comes again today.
        internal static bool MbsEarly(float hour, float sunrise) { return sunrise - hour > kMbsSlack; }

        // ---- giftreceiver ----
        // The weights without the gifts this Sim's moodlets would refuse; null when nothing changes or no gift would be left.
        static float[] GrcWeights(Sim receiver, float[] weights, BuffNames[] gifts)
        {
            if (receiver == null || receiver.BuffManager == null || weights == null || weights.Length != gifts.Length) return null;
            float[] w = (float[])weights.Clone();
            bool refused = false, left = false;
            for (int i = 0; i < w.Length; i++)
            {
                BuffInstance b;
                if (w[i] > 0f && BuffManager.BuffDictionary.TryGetValue((ulong)gifts[i], out b) && !b.mBuff.ShouldAdd(receiver.BuffManager, MoodAxis.None, int.MaxValue)) { w[i] = 0f; refused = true; }
                left |= w[i] > 0f;
            }
            return refused && left ? w : null;
        }

        static float[] GrcBefore(Sim receiver, float[] weights, BuffNames[] gifts)
        {
            int[] c = PatchCounters();
            try
            {
                float[] w = GrcWeights(receiver, weights, gifts);
                if (w == null) return null;
                if (!ShortcutOn("giftreceiver")) { c[kGrcWould]++; return null; }
                c[kGrcFixed]++;
                return w;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGrcErrors]++; return null; }
        }

        // EA reads the static weights once per ask, so the ask sees another array and the static one goes back after it. The added
        // moodlet may yield: a second ask in that time runs EA's code on what is there, so two swaps never cross.
        static bool sGrcBusy;

        public static class GrcHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float[] real = OccultFairy.kRequestGiftWeights, w = sGrcBusy ? null : GrcBefore(actor, real, kGrcRequest);
                if (w == null) { AskOrig(actor, target, interaction, topic, i); return; }
                sGrcBusy = true;
                OccultFairy.kRequestGiftWeights = w;
                try { AskOrig(actor, target, interaction, topic, i); }
                finally { OccultFairy.kRequestGiftWeights = real; sGrcBusy = false; }
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }

            public static void DemandHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                float[] real = OccultFairy.kDemandGiftWeights, w = sGrcBusy ? null : GrcBefore(actor, real, kGrcDemand);
                if (w == null) { DemandOrig(actor, target, interaction, topic, i); return; }
                sGrcBusy = true;
                OccultFairy.kDemandGiftWeights = w;
                try { DemandOrig(actor, target, interaction, topic, i); }
                finally { OccultFairy.kDemandGiftWeights = real; sGrcBusy = false; }
            }
            public static void DemandOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }
    }
}
