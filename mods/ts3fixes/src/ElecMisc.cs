using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Four small electronics logic fixes (docs/5503), each behind its own switch, all ON by default (EA bug fixes, EA intent):
    //
    // tvromancecry (kTvRomanceCry) [verified, decompiled]: TV.WatchTV.PostLoopTraitAndBuffSpecificStuff gives a Dramatic or
    //   Over-Emotional watcher the JoyousCrying reaction when TVChannelData.sTVChannelDictionary[Target.mLastPlayedChannel] is
    //   a romantic channel. mLastPlayedChannel only becomes the watched channel once the TV changes channel or turns off
    //   (TV.ChangePlayingChannel), so while the TV stays on the reaction follows the channel before the one watched, and the
    //   indexer throws KeyNotFoundException for a missing key. Fix: EA's own channel choice from StopSkillGainForSim (the
    //   playing channel, or the last one when none plays) and a TryGetValue; the rest of the method is EA's calls in EA's order.
    //   Counters [46640] would (the decision differs or EA would throw), [46641] fixed, [46642] errors.
    // stereorankties (kStereoRankTies) [verified]: Stereo.CompareQuality returns -1 for both (a, b) and (b, a) when cost, wired
    //   state and mCurrentLotStereoRanking are equal (every new stereo starts at int.MaxValue), so List.Sort in
    //   RankStereosInLot can give the StereoMaster role (speaker boost, the ranking-0 disturb test) to a different stereo on
    //   each re-rank. Fix: on a full tie only, order by ObjectId (a consistent total order); every other case is EA's.
    //   Counters [46643] would, [46644] fixed (tie broken), [46645] errors.
    // tvbrokenrecheck (kTvBrokenRecheck) [verified]: TV+SabotageTV, TV+UpgradeMakeUnbreakable and TV+UpgradeBoostChannels Tests
    //   reject a broken TV, but their Runs do not check Broken again after RouteToSlotAndCheckInUse (RepairTV does), so a TV
    //   that broke during the walk is sabotaged again (kTVBroke again, FightThePower again) or upgraded while broken. Fix:
    //   SimRoutingComponent.RouteToSlotAndCheckInUse(IGameObject, Slot, bool) (chained with showertogether's swap) returns
    //   false after a successful walk when the walker's current interaction is one of the three on that TV and it is broken,
    //   which is what each Run does for an in-use TV. Counters [46646] would, [46647] fixed, [46648] errors.
    // cpuwizshockcount (kCpuWizShockCount) [verified]: RepairableComponent.StartRepair rolls Handiness.ShouldElectrocute (which
    //   counts mTimesElectrocuted, the skill journal's "Times Electrocuted") and then clears the shock for isCpuWiz (only
    //   Computer.RepairComputer passes it), so a Computer Whiz's journal counts shocks that never happen. Fix: for isCpuWiz,
    //   EA's Handiness.FakeElectrocutions takes back what that call added. Counters [46649] would, [46650] fixed, [46651] errors.
    //
    // No tuning value changes; no player order is touched (tvbrokenrecheck ends an interaction whose target became invalid, as
    // EA's own in-use test after the same walk does). Applies to all Sims (EA bug fixes, docs/1024). Checks: ElecMiscChecks.cs.
    public static partial class Fixes
    {
        const int kTrcWould = 46640, kTrcFixed = 46641, kTrcErrors = 46642;
        const int kSrtWould = 46643, kSrtFixed = 46644, kSrtErrors = 46645;
        const int kTbrWould = 46646, kTbrFixed = 46647, kTbrErrors = 46648;
        const int kCwsWould = 46649, kCwsFixed = 46650, kCwsErrors = 46651;
        static readonly FieldInfo sTrcLast = typeof(TV).GetField("mLastPlayedChannel", kInstAll);
        static readonly FieldInfo sTrcPlaying = typeof(TV).GetField("mPlayingChannel", kInstAll);
        static readonly FieldInfo sSrtRank = typeof(Stereo).GetField("mCurrentLotStereoRanking", kInstAll);
        static Type[] sTbrTypes;

        static void ApplyElecMisc()
        {
            if (ShortcutOn("tvromancecry"))
            {
                string miss = SpNames("TV.mLastPlayedChannel", sTrcLast, "TV.mPlayingChannel", sTrcPlaying);
                if (miss.Length > 0) AppliedLog().Add("tvromancecry: not found: " + miss);
                else Patch(typeof(TV.WatchTV), "PostLoopTraitAndBuffSpecificStuff", Type.EmptyTypes, typeof(TrcHook), "PostHook", "PostOrig");
            }
            if (ShortcutOn("stereorankties"))
            {
                if (sSrtRank == null) AppliedLog().Add("stereorankties: not found: Stereo.mCurrentLotStereoRanking");
                else Patch(typeof(Stereo), "CompareQuality", new Type[] { typeof(Stereo), typeof(Stereo) }, typeof(SrtHook), "CompareHook", "CompareOrig");
            }
            if (ShortcutOn("tvbrokenrecheck"))
            {
                BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
                sTbrTypes = new Type[] { typeof(TV).GetNestedType("SabotageTV", nb), typeof(TV).GetNestedType("UpgradeMakeUnbreakable", nb), typeof(TV).GetNestedType("UpgradeBoostChannels", nb) };
                string miss = SpNames("TV+SabotageTV", sTbrTypes[0], "TV+UpgradeMakeUnbreakable", sTbrTypes[1], "TV+UpgradeBoostChannels", sTbrTypes[2]);
                if (miss.Length > 0) AppliedLog().Add("tvbrokenrecheck: not found (those left to EA): " + miss);
                Patch(typeof(SimRoutingComponent), "RouteToSlotAndCheckInUse", new Type[] { typeof(IGameObject), typeof(Slot), typeof(bool) }, typeof(TbrHook), "InUseHook", "InUseOrig");
            }
            if (ShortcutOn("cpuwizshockcount"))
                Patch(typeof(RepairableComponent), "StartRepair", new Type[] { typeof(InteractionInstance), typeof(bool) }, typeof(CwsHook), "StartHook", "StartOrig");
        }

        // Pure (also used by the check): EA's channel choice from StopSkillGainForSim.
        internal static string TrcChannel(string playing, string last)
        {
            return string.IsNullOrEmpty(playing) ? last : playing;
        }

        internal static bool TrcRomantic(string channel, out bool known)
        {
            TVChannelData d;
            known = channel != null && TVChannelData.sTVChannelDictionary.TryGetValue(channel, out d);
            return known && TVChannelData.sTVChannelDictionary[channel].IsRomanticChannel;
        }

        // Pure: does the tie-break apply (a full tie that EA answers -1 both ways)?
        internal static bool SrtFullTie(bool same, int costA, int costB, bool wiredA, bool wiredB, int rankA, int rankB)
        {
            return !same && costA == costB && wiredA == wiredB && rankA == rankB;
        }

        public class TrcHook
        {
            public void PostHook()
            {
                int[] c = PatchCounters();
                TV.WatchTV w = null;
                bool differs = false, rom = false, mine = false;
                try
                {
                    w = (TV.WatchTV)(object)this;
                    Sim a = w.Actor;
                    TV tv = w.Target;
                    if (a != null && tv != null && a.TraitManager.HasAnyElement(TraitNames.OverEmotional, TraitNames.Dramatic))
                    {
                        string last = sTrcLast.GetValue(tv) as string, playing = sTrcPlaying.GetValue(tv) as string;
                        bool knownLast, knownNew;
                        bool eaRom = TrcRomantic(last, out knownLast);
                        rom = TrcRomantic(TrcChannel(playing, last), out knownNew);
                        differs = !knownLast || eaRom != rom;
                    }
                    mine = ShortcutOn("tvromancecry");
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTrcErrors]++; mine = false; }
                if (!mine)
                {
                    if (differs) c[kTrcWould]++;
                    PostOrig();
                    return;
                }
                // EA's body, with EA's channel choice and no KeyNotFoundException
                Sim actor = w.Actor;
                actor.BuffManager.RemoveElement(BuffNames.StaticSignal);
                actor.BuffManager.RemoveElement(BuffNames.PristinePicture);
                if (rom) actor.PlayReaction(ReactionTypes.JoyousCrying, ReactionSpeed.AfterInteraction);
                if (actor.BuffManager.HasElement(BuffNames.AntiTV)) actor.BuffManager.UnpauseBuff(BuffNames.AntiTV);
                DataDisc.RemoveQualityMoodletsFromSim(actor);
                if (differs) c[kTrcFixed]++;
            }
            public void PostOrig() { }
        }

        public class SrtHook
        {
            public static int CompareHook(Stereo a, Stereo b)
            {
                int[] c = PatchCounters();
                try
                {
                    if (a != null && b != null && SrtFullTie(a == b, a.Cost, b.Cost, a.IsWired, b.IsWired, (int)sSrtRank.GetValue(a), (int)sSrtRank.GetValue(b)))
                    {
                        if (ShortcutOn("stereorankties"))
                        {
                            c[kSrtFixed]++;
                            return a.ObjectId.Value.CompareTo(b.ObjectId.Value);
                        }
                        c[kSrtWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kSrtErrors]++; }
                return CompareOrig(a, b);
            }
            public static int CompareOrig(Stereo a, Stereo b) { return 0; }
        }

        // `this` is the game's SimRoutingComponent.
        public class TbrHook : SimRoutingComponent
        {
            public bool InUseHook(IGameObject destObj, Slot slotName, bool ignorePetFaceCheck)
            {
                bool ok = InUseOrig(destObj, slotName, ignorePetFaceCheck);
                TV tv = destObj as TV;
                if (!ok || tv == null) return ok;
                int[] c = PatchCounters();
                try
                {
                    Sim s = OwnerSim;
                    InteractionInstance cur = s != null ? s.CurrentInteraction : null;
                    if (cur != null && cur.Target == tv && tv.Repairable != null && tv.Repairable.Broken && TbrIsOneOf(cur.GetType()))
                    {
                        if (ShortcutOn("tvbrokenrecheck")) { c[kTbrFixed]++; return false; }
                        c[kTbrWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTbrErrors]++; }
                return true;
            }
            public bool InUseOrig(IGameObject destObj, Slot slotName, bool ignorePetFaceCheck) { return false; }  // receives the original body (or showertogether's swap)
        }

        static bool TbrIsOneOf(Type t)
        {
            if (sTbrTypes == null) return false;
            foreach (Type x in sTbrTypes) if (x != null && x == t) return true;
            return false;
        }

        public class CwsHook
        {
            public bool StartHook(InteractionInstance inst, bool isCpuWiz)
            {
                if (!isCpuWiz) return StartOrig(inst, isCpuWiz);
                int[] c = PatchCounters();
                Handiness h0 = null;
                int before = 0;
                try
                {
                    Sim a = inst != null ? inst.InstanceActor : null;
                    h0 = a != null ? a.SkillManager.GetElement(SkillNames.Handiness) as Handiness : null;
                    before = h0 != null ? h0.GetNumberTimesElectrocuted() : 0;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCwsErrors]++; }
                bool r = StartOrig(inst, isCpuWiz);
                try
                {
                    Sim a = inst != null ? inst.InstanceActor : null;
                    Handiness h = a != null ? a.SkillManager.GetElement(SkillNames.Handiness) as Handiness : null;
                    int added = h != null ? h.GetNumberTimesElectrocuted() - before : 0;
                    if (added > 0)
                    {
                        if (ShortcutOn("cpuwizshockcount")) { h.FakeElectrocutions(-added); c[kCwsFixed]++; }
                        else c[kCwsWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCwsErrors]++; }
                return r;
            }
            public bool StartOrig(InteractionInstance inst, bool isCpuWiz) { return false; }
        }
    }
}
