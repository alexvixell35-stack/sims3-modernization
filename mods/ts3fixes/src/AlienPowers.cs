using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Alien brain power, abduction chance and night visits (docs/7301). Four switches, all ON by default. No tuning value changes.
    // [verified, decompiled] each.
    //   shockwavelot      [62020-62022] the Mental Meltdown blast. EA's tuning text says "within this distance, on the same lot"; the code tests
    //     the distance only, so it breaks the neighbours' things and gives Sims next door Brain Fry. Other lots are now left out.
    //   meltdownrearm     [62023-62025] the meltdown's timer runs once. When the queue refuses the blast, or a queued blast is cancelled, the
    //     alien stays at the bottom with the moodlet and no timer. The timer is set again; the moodlet's own end removes it.
    //   rockcreditactive  [62026-62028] every space rock found by anyone raises the player household's abduction chance (EA: +15% each on a
    //     base of 1%). Only the household's own finds count, as EA's telescope code does it.
    //   alienvisithour    [62029-62031] the hour of the nightly visit is drawn once per game session. It is drawn again after each night.
    // 62032-62039 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kAlpWave = 62020, kAlpMelt = 62023, kAlpRock = 62026, kAlpHour = 62029;
        const BindingFlags kAlpAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        delegate void AlpResetFn(BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous i, Sim s);
        static readonly FieldInfo sAlpDist = typeof(AlienUtils.AlienShockwave).GetField("kShockwaveDistance", kAlpAll), sAlpGain = typeof(AlienUtils.AlienShockwave).GetField("kABPGainOther", kAlpAll),
            sAlpBreak = typeof(AlienUtils.AlienShockwave).GetField("kBreakObjectChance", kAlpAll);
        static readonly MethodInfo sAlpReset = typeof(BuffABPMentallyRavenous).GetMethod("ResetMentallyRavenousAlarm", kAlpAll);
        static readonly FieldInfo sAlpAlarm = typeof(AlienUtils).GetField("sAlienVisitationAlarm", kAlpAll), sAlpLatest = typeof(AlienUtils).GetField("kAlienHouseholdLatestVisitHour", kAlpAll);

        static bool AlpAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: hours from now to the drawn hour of the coming night, never the one that is running.
        internal static float AlpNextVisit(float hourNow, int drawn) { return 24f - hourNow + drawn; }

        // Pure: does a find count for the player household?
        internal static bool AlpCounts(bool hasHousehold, bool active) { return hasHousehold && active; }

        static void ApplyAlienPowers()
        {
            if (ShortcutOn("shockwavelot"))
            {
                if (sAlpDist == null || sAlpGain == null || sAlpBreak == null) AppliedLog().Add("shockwavelot: AlienShockwave tuning fields not found");
                else Patch(typeof(AlienUtils.AlienShockwave), "ApplyShockwave", Type.EmptyTypes, typeof(AlpWaveHook), "WaveHook", "WaveOrig");
            }
            if (ShortcutOn("meltdownrearm"))
            {
                if (sAlpReset == null) AppliedLog().Add("meltdownrearm: not found: BuffABPMentallyRavenous.ResetMentallyRavenousAlarm");
                else Patch(typeof(BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous), "MentallyRavenousAlarmCallback", Type.EmptyTypes, typeof(AlpMeltHook), "MeltHook", "MeltOrig");
            }
            if (ShortcutOn("rockcreditactive"))
                Patch(typeof(RockGemMetalBase), "RegisterCollected", new Type[] { typeof(Sim), typeof(bool) }, typeof(AlpRockHook), "RockHook", "RockOrig");
            if (ShortcutOn("alienvisithour"))
            {
                if (sAlpAlarm == null || sAlpLatest == null) AppliedLog().Add("alienvisithour: AlienUtils visit alarm fields not found");
                else Patch(typeof(AlienUtils), "AlienVisitationCallBack", Type.EmptyTypes, typeof(AlpHourHook), "HourHook", "HourOrig");
            }
        }

        // ---- shockwavelot ----
        // The switch of a fix on another branch: false while that fix is not in the build.
        static bool AlpOther(string sw) { return ShortcutOn(sw); }

        static bool AlpHit(GameObject o, Sim alien)
        {
            Sim s = o as Sim;
            if (s != null) return s != alien && s.IsHuman && s.SimDescription.ChildOrAbove;
            // unbreakablemore (docs/6903) marks the alien in a hook of the same method, which our own loop can pass by: asked here, the order
            // of the two hooks does not matter. Without that fix in the build the switch is not known, and this is EA's rule.
            if (o.Upgradable != null && o.Upgradable.Unbreakable && AlpOther("unbreakablemore")) return false;
            return o.Repairable != null && !o.Repairable.Broken && o.Repairable.CanBreak();
        }

        // The blast's effect on one object or Sim, with EA's tuning and EA's calls.
        static void AlpBlast(GameObject o)
        {
            Sim s = o as Sim;
            if (s == null)
            {
                if (RandomUtil.RandomChance01((float)sAlpBreak.GetValue(null))) o.Repairable.BreakObject();
                return;
            }
            if (s.SimDescription.IsAlien) s.Motives.SetValue(CommodityKind.AlienBrainPower, s.Motives.GetValue(CommodityKind.AlienBrainPower) + (int)sAlpGain.GetValue(null));
            else
            {
                s.BuffManager.AddElement(BuffNames.BrainFry, Origin.FromAlienBrainShockwave);
                s.BuffManager.RemoveElement(BuffNames.MindStatic);
                s.PlayReaction(RandomUtil.GetRandomObjectFromList(AlienUtils.AlienShockwave.kHumanReactions), ReactionSpeed.NowOrLater);
            }
            if (VisitSituation.IsVisiting(s)) Sim.MakeSimGoHome(s, false);
        }

        public class AlpWaveHook
        {
            public void WaveHook()
            {
                Sim alien = ((AlienUtils.AlienShockwave)(object)this).Actor;
                GameObject[] near = Sims3.Gameplay.Queries.GetObjects<GameObject>(alien.Position, (float)(int)sAlpDist.GetValue(null));
                bool other = false;
                foreach (GameObject o in near) if (o.LotCurrent != alien.LotCurrent && AlpHit(o, alien)) { other = true; break; }
                if (!other || !AlpAct("shockwavelot", kAlpWave)) { WaveOrig(); return; }
                foreach (GameObject o in near) if (o.LotCurrent == alien.LotCurrent && AlpHit(o, alien)) AlpBlast(o);
            }
            public void WaveOrig() { }
        }

        // ---- meltdownrearm ----
        public class AlpMeltHook
        {
            public void MeltHook()
            {
                BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous i = (BuffABPMentallyRavenous.BuffInstanceABPMentallyRavenous)(object)this;
                AlarmHandle was = i.MentallyRavenousAlarm;
                MeltOrig();
                try
                {
                    // Another handle: EA has set it again (at work), or the moodlet is gone.
                    if (i.MentallyRavenousAlarm != was || i.OwningSim == null || i.OwningSim.HasBeenDestroyed || !AlpAct("meltdownrearm", kAlpMelt)) return;
                    ((AlpResetFn)Bind(typeof(AlpResetFn), null, sAlpReset))(i, i.OwningSim);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kAlpMelt + 2]++; }
            }
            public void MeltOrig() { }
        }

        // ---- rockcreditactive ----
        public class AlpRockHook
        {
            public void RockHook(Sim s, bool playCollectionBehavior)
            {
                AlienUtils.AlienAbductionHelper h = AlienUtils.sAlienAbductionHelper;
                int was = h != null ? h.SpaceRocksFound : 0;
                RockOrig(s, playCollectionBehavior);
                if (h != null && h.SpaceRocksFound > was && !AlpCounts(s.Household != null, s.Household != null && s.Household.IsActive) && AlpAct("rockcreditactive", kAlpRock)) h.SpaceRocksFound = was;
            }
            public void RockOrig(Sim s, bool playCollectionBehavior) { }
        }

        // ---- alienvisithour ----
        // After a night's callback, or from the forced repro.
        public static void AlpAfterNight()
        {
            try
            {
                // EA's timer repeats every 24 hours and is queued for tomorrow before its callback runs; only its time moves.
                AlarmHandle h = (AlarmHandle)sAlpAlarm.GetValue(null);
                if (h == AlarmHandle.kInvalidHandle || !AlpAct("alienvisithour", kAlpHour)) return;
                AlarmManager.Global.SetNewAlarmTime(h, AlpNextVisit(SimClock.HoursPassedOfDay, RandomUtil.GetInt(0, (int)sAlpLatest.GetValue(null))), TimeUnit.Hours);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kAlpHour + 2]++; }
        }

        public class AlpHourHook
        {
            public static void HourHook()
            {
                HourOrig();
                AlpAfterNight();
            }
            public static void HourOrig() { }
        }
    }
}
