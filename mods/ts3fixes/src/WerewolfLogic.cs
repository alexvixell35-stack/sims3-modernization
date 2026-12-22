using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Six small werewolf fixes (docs/6100), each behind its own switch. All ON by default (EA bug fixes, EA intent) except
    // gathererhunt. No tuning value changes, no player order is touched, every Sim (docs/1024). [verified, decompiled] each.
    //
    // wolfpackend (kWolfPackEnd): Terrain.WerewolfHuntTerrain.Run pushes a hunt on every pack member with no link to the
    //   leader's hunt. LeaderComplete is set only when the leader's own time runs out, and Leader.HasExitReason() is true only
    //   until the leader's next interaction, so a leader that is cancelled, fails its route, is reset or ends by the low-LOD cap
    //   leaves its followers hunting with no end (a follower's time limit is never tested). A follower that has no lot yet
    //   spins in RouteToSelectedLocation (Sleep(0)) on the leader's state alone: its own cancel does nothing, and a
    //   LeaderComplete there reads RouteLot.LotId of a null lot. Fix: the leader's Cleanup ends the followers it left hunting
    //   with EA's InteractionQueue.CancelInteraction (what a linked interaction gets), and a follower without a lot returns to
    //   its own DoLoop, which tests every exit reason. Counters [50200] would, [50201] fixed, [50202] errors.
    // topdogloser (kTopDogLoser): SocialCallback.AfterFight gives Top Dog in an else branch that never tests who won, so a
    //   werewolf beaten by a Sim that is no werewolf gets the winner's moodlet. Fix: Buff.ShouldAdd refuses Top Dog for that
    //   loser during that call. Counters [50203] would, [50204] fixed, [50205] errors.
    // dyingbite (kDyingBite): Urnstone.KillSim.Run removes every buff after SetDeathStyle; BuffOnceBittenTwiceShy.OnRemoval and
    //   BuffVampireBite.OnRemoval turn the Sim whatever ended the buff, so a bitten Sim that dies becomes a werewolf or a
    //   vampire ghost. Fix: no turn for a dying Sim (DeathStyle set and not a ghost yet, the test EA's BuffManager.AddBuff uses to
    //   refuse buffs). Counters [50206] would, [50207] fixed, [50208] errors.
    // hunterstormtest (kHunterStormTest): WeatherStone.SummonWeather.Run runs the wolf change with no Test, so a pregnant
    //   werewolf changes there and nowhere else. Fix: the summon's Test greys out with EA's own "cannot transform while
    //   pregnant" text for a pregnant werewolf in human form. Counters [50209] would, [50210] fixed, [50211] errors.
    // gathererhunt (kGathererHunt, OFF): DetermineCollectiblesFound adds GathererTraitWerewolfHuntObjectQualityModifier to a
    //   value nothing reads. Fix: it is added to the rarity band each find uses. OFF because EA's tuned value is 5 on a scale of
    //   3 or 4 bands, so every find of a Gatherer would come from the best band. Counters [50212] would, [50213] fixed, [50214] errors.
    // exwolfmotive (kExWolfMotive): Motives.SimIsAWereWolf also says yes for a maxed Lycanthropy skill, which a cure does not
    //   remove, so a cured Sim keeps the slower Bladder, Fun and Energy for life. Fix: only a Sim that is a werewolf.
    //   Counters [50215] would, [50216] fixed, [50217] errors. 50218-50219 spare.
    public static partial class Fixes
    {
        const int kWpeWould = 50200, kWpeFixed = 50201, kWpeErrors = 50202;
        const int kTdlWould = 50203, kTdlFixed = 50204, kTdlErrors = 50205;
        const int kDybWould = 50206, kDybFixed = 50207, kDybErrors = 50208;
        const int kHstWould = 50209, kHstFixed = 50210, kHstErrors = 50211;
        const int kGhtWould = 50212, kGhtFixed = 50213, kGhtErrors = 50214;
        const int kEwmWould = 50215, kEwmFixed = 50216, kEwmErrors = 50217;
        static readonly FieldInfo sWpeFollowers = typeof(Terrain.WerewolfHuntTerrain).GetField("mFollowerInteractions", kInstAll);
        static readonly FieldInfo sEwmSim = typeof(Motives).GetField("mSim", kInstAll);
        static Sim sTdlLoser;       // the beaten werewolf while AfterFight runs
        static object sWpeWaiter;   // the last follower counted without a lot (one count per wait, not per poll)

        static void ApplyWerewolfLogic()
        {
            if (ShortcutOn("wolfpackend"))
            {
                if (sWpeFollowers == null) AppliedLog().Add("wolfpackend: not found: WerewolfHuntTerrain.mFollowerInteractions");
                else
                {
                    Patch(typeof(Terrain.WerewolfHuntTerrain), "Cleanup", Type.EmptyTypes, typeof(WpeHook), "CleanupHook", "CleanupOrig");
                    Patch(typeof(Terrain.WerewolfHuntTerrain), "RouteToSelectedLocation", Type.EmptyTypes, typeof(WpeHook), "RouteHook", "RouteOrig");
                }
            }
            if (ShortcutOn("topdogloser")
                && Patch(typeof(Buff), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(TdlBuffHook), "AddHook", "AddOrig"))
                Patch(typeof(SocialCallback), "AfterFight", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) },
                    typeof(TdlFightHook), "FightHook", "FightOrig");
            if (ShortcutOn("dyingbite"))
            {
                Type[] a = new Type[] { typeof(BuffManager), typeof(BuffInstance) };
                Patch(typeof(BuffOnceBittenTwiceShy), "OnRemoval", a, typeof(DybWolfHook), "RemHook", "RemOrig");
                Patch(typeof(BuffVampireBite), "OnRemoval", a, typeof(DybVampHook), "RemHook", "RemOrig");
            }
            if (ShortcutOn("hunterstormtest"))
            {
                const BindingFlags nb = BindingFlags.Public | BindingFlags.NonPublic;
                Type sw = typeof(WeatherStone).GetNestedType("SummonWeather", nb);
                Type def = sw != null ? sw.GetNestedType("Definition", nb) : null;
                if (def == null) AppliedLog().Add("hunterstormtest: not found: WeatherStone+SummonWeather+Definition");
                else Patch(def, "Test", new Type[] { typeof(Sim), typeof(WeatherStone), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HstHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("gathererhunt"))
                Patch(typeof(Terrain.WerewolfHuntTerrain), "GetIndexFromWeights", new Type[] { typeof(int[]).MakeByRefType() }, typeof(GhtHook), "IndexHook", "IndexOrig");
            if (ShortcutOn("exwolfmotive"))
            {
                if (sEwmSim == null) AppliedLog().Add("exwolfmotive: not found: Motives.mSim");
                else Patch(typeof(Motives), "SimIsAWereWolf", Type.EmptyTypes, typeof(EwmHook), "WolfHook", "WolfOrig");
            }
        }

        // Pure (also used by the check): does AfterFight's else branch give the loser the winner's moodlet?
        internal static bool TdlWrong(bool actorWins, bool actorWolf, bool targetWolf) { return actorWins && !actorWolf && targetWolf; }

        // Pure: the rarity band of a Gatherer's find (EA's modifier, clamped to the last band).
        internal static int GhtBand(int band, int modifier, int bands) { return Math.Min(band + Math.Max(modifier, 0), bands - 1); }

        // A dying Sim: EA's own test in BuffManager.AddBuff.
        static bool DybDying(BuffManager bm)
        {
            SimDescription d = bm != null && bm.Actor != null ? bm.Actor.SimDescription : null;
            return d != null && d.DeathStyle != SimDescription.DeathType.None && !d.IsGhost
                && bm.Actor.OccultManager.CurrentOccultTypes == OccultTypes.None;  // the only case EA turns
        }

        public class WpeHook
        {
            public void CleanupHook()
            {
                int[] c = PatchCounters();
                try
                {
                    Terrain.WerewolfHuntTerrain lead = (Terrain.WerewolfHuntTerrain)(object)this;
                    List<Terrain.WerewolfHuntTerrain> fs = sWpeFollowers.GetValue(lead) as List<Terrain.WerewolfHuntTerrain>;
                    if (fs != null)
                        foreach (Terrain.WerewolfHuntTerrain f in fs)
                        {
                            Sim s = f != null && !f.LeaderComplete ? f.InstanceActor : null;
                            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                            if (!s.InteractionQueue.HasInteraction(f) && !s.InteractionQueue.IsRunning(f, true)) continue;
                            if (!ShortcutOn("wolfpackend")) { c[kWpeWould]++; continue; }
                            f.LeaderComplete = true;
                            s.InteractionQueue.CancelInteraction(f, false);  // running: CanceledByScript; still queued: removed
                            c[kWpeFixed]++;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kWpeErrors]++; }
                CleanupOrig();
            }
            public void CleanupOrig() { }

            public bool RouteHook()
            {
                Terrain.WerewolfHuntTerrain h = (Terrain.WerewolfHuntTerrain)(object)this;
                if (h.RouteLot == null && h.Leader != h.InstanceActor)
                {
                    bool on = ShortcutOn("wolfpackend");
                    if (!object.ReferenceEquals(sWpeWaiter, h)) { sWpeWaiter = h; PatchCounters()[on ? kWpeFixed : kWpeWould]++; }
                    if (on) return false;  // WolfHuntLoop goes back to DoLoop, which tests this Sim's exit reasons and asks again
                }
                return RouteOrig();
            }
            public bool RouteOrig() { return false; }
        }

        public class TdlFightHook
        {
            public static void FightHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                int[] c = PatchCounters();
                bool wrong = false;
                try
                {
                    SocialInteractionA a = i as SocialInteractionA;
                    wrong = a != null && TdlWrong(a.ActorWinsFight, actor.OccultManager.HasOccultType(OccultTypes.Werewolf), target.OccultManager.HasOccultType(OccultTypes.Werewolf));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kTdlErrors]++; }
                if (wrong && !ShortcutOn("topdogloser")) { c[kTdlWould]++; wrong = false; }
                if (!wrong) { FightOrig(actor, target, interaction, topic, i); return; }
                sTdlLoser = target;
                try { FightOrig(actor, target, interaction, topic, i); }
                finally { sTdlLoser = null; }
            }
            public static void FightOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        public class TdlBuffHook
        {
            public bool AddHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                if (sTdlLoser != null && bm != null && bm.Actor == sTdlLoser && ((Buff)(object)this).BuffGuid == BuffNames.TopDog)
                {
                    PatchCounters()[kTdlFixed]++;
                    return false;
                }
                return AddOrig(bm, axisEffected, moodValue);
            }
            public bool AddOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return true; }
        }

        // Derives from Buff so base.OnRemoval is EA's Buff.OnRemoval; at run time `this` is the BuffOnceBittenTwiceShy.
        public abstract class DybWolfHook : Buff
        {
            protected DybWolfHook() : base(null) { }
            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                int[] c = PatchCounters();
                bool skip = false;
                try
                {
                    if (DybDying(bm)) { skip = ShortcutOn("dyingbite"); c[skip ? kDybFixed : kDybWould]++; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDybErrors]++; }
                if (skip) base.OnRemoval(bm, bi);
                else RemOrig(bm, bi);
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public abstract class DybVampHook : Buff
        {
            protected DybVampHook() : base(null) { }
            public void RemHook(BuffManager bm, BuffInstance bi)
            {
                int[] c = PatchCounters();
                bool skip = false;
                try
                {
                    if (DybDying(bm))
                    {
                        skip = ShortcutOn("dyingbite");
                        c[skip ? kDybFixed : kDybWould]++;
                        BuffVampireBite.BuffInstanceBuffVampireBite v = skip ? bi as BuffVampireBite.BuffInstanceBuffVampireBite : null;
                        if (v != null && v.VampireBiteAlarm != AlarmHandle.kInvalidHandle)  // EA's own alarm removal
                        {
                            bm.Actor.RemoveAlarm(v.VampireBiteAlarm);
                            v.VampireBiteAlarm = AlarmHandle.kInvalidHandle;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kDybErrors]++; }
                if (skip) base.OnRemoval(bm, bi);
                else RemOrig(bm, bi);
            }
            public void RemOrig(BuffManager bm, BuffInstance bi) { }
        }

        public class HstHook
        {
            public bool TestHook(Sim actor, WeatherStone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!TestOrig(actor, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                int[] c = PatchCounters();
                try
                {
                    if (actor.SimDescription.IsPregnant && !actor.BuffManager.HasElement(BuffNames.Werewolf)
                        && WeatherStone.GetSummonWeatherTypeForSim(actor) == WeatherStone.SummonWeatherType.HuntersStorm)
                    {
                        if (!ShortcutOn("hunterstormtest")) { c[kHstWould]++; return true; }
                        // EA's own test also sets EA's "cannot transform while pregnant" text
                        ((OccultWerewolf.TransformationToWerewolf.Definition)OccultWerewolf.TransformationToWerewolf.Singleton).PublicTest(actor, actor, isAutonomous, ref greyedOutTooltipCallback);
                        c[kHstFixed]++;
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHstErrors]++; }
                return true;
            }
            public bool TestOrig(Sim actor, WeatherStone target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class GhtHook
        {
            public int IndexHook(ref int[] weights)
            {
                int band = IndexOrig(ref weights);
                int[] c = PatchCounters();
                try
                {
                    Sim a = ((InteractionInstance)(object)this).InstanceActor;
                    if (a == null || !a.TraitManager.HasElement(TraitNames.GathererTrait)) return band;
                    int up = GhtBand(band, TraitTuning.GathererTraitWerewolfHuntObjectQualityModifier, weights.Length);
                    if (up == band) return band;
                    if (!ShortcutOn("gathererhunt")) { c[kGhtWould]++; return band; }
                    c[kGhtFixed]++;
                    return up;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGhtErrors]++; }
                return band;
            }
            public int IndexOrig(ref int[] weights) { return 0; }
        }

        public class EwmHook
        {
            public bool WolfHook()
            {
                if (!WolfOrig()) return false;  // nearly every Sim: EA's test only
                int[] c = PatchCounters();
                try
                {
                    Sim s = sEwmSim.GetValue(this) as Sim;
                    if (s == null || s.SimDescription == null || s.SimDescription.IsWerewolf) return true;
                    if (!ShortcutOn("exwolfmotive")) { c[kEwmWould]++; return true; }
                    c[kEwmFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kEwmErrors]++; }
                return true;
            }
            public bool WolfOrig() { return false; }
        }
    }
}
