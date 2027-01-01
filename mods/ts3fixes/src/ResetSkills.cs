using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/2311 resetskills: an NRaas Sim reset (Overwatch each night for Sims stuck in an elevator, MasterController by hand) makes the list of skill speeds new from the
    //   traits alone. What the Logic skill gave to the other skills is gone for good, and a moodlet such as Pumped, which the reset gives back, later takes away a share
    //   that is no longer there: the Sim learns slower than before, for good. Here the speeds from before the reset come back.
    public static partial class Fixes
    {
        static readonly FieldInfo sRskField = typeof(SkillManager).GetField("mSkillModifiers", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        static bool sRskTried;

        static void ApplyResetSkills()
        {
            if (sRskField != null) World.OnWorldLoadFinishedEventHandler += delegate { try { RskPatchMods(); } catch (Exception e) { DiagLine("resetskills: " + e.GetType().Name + " " + e.Message); } };   // the mods load after our start
        }

        static void RskPatchMods()
        {
            if (sRskTried) return;
            sRskTried = true;
            Type ow = RskReset("NRaasOverwatch"), mc = RskReset("NRaasMasterController");
            if (ow != null) Patch(ow, "Perform", new Type[] { typeof(Sim), typeof(bool) }, typeof(RskOverwatchHook), "PerformHook", "PerformOrig");
            if (mc != null) Patch(mc, "Perform", new Type[] { typeof(Sim), typeof(bool) }, typeof(RskMasterHook), "PerformHook", "PerformOrig");
        }

        static Type RskReset(string mod)
        {
            Assembly a = GameAssembly(mod);
            return a == null ? null : a.GetType("NRaas.CommonSpace.Tasks.ResetSimTask");
        }

        class RskBefore
        {
            public Dictionary<SkillNames, float> Speeds;
            public List<BuffInstance> Moodlets = new List<BuffInstance>();
        }

        // null: leave it to the reset. Below -1 or above 2 is what Overwatch itself takes for broken.
        static RskBefore RskTake(Sim sim)
        {
            if (!ShortcutOn("resetskills") || sim == null || sim.SimDescription == null || sim.SkillManager == null || sim.BuffManager == null) return null;
            Dictionary<SkillNames, float> now = sRskField.GetValue(sim.SkillManager) as Dictionary<SkillNames, float>;
            if (now == null) return null;
            foreach (float v in now.Values) if (v < -1f || v > 2f) return null;
            RskBefore b = new RskBefore();
            b.Speeds = new Dictionary<SkillNames, float>(now);
            foreach (BuffInstance bi in sim.BuffManager.List) if (RskChangesSpeed(bi.mBuff)) b.Moodlets.Add(bi);
            return b;
        }

        static bool RskChangesSpeed(Buff b)
        {
            return b is BuffSkillMultiplier || b is BuffPumped || b is BuffZen || b is BuffFitAtmosphere || b is BuffFairyAuraEffect || b is BuffHiveMind || b is BuffAnimalFamiliar || b is BuffBrainDead
                || b is BuffGeniusIQ || b is BuffCheeryCherry || b is BuffHerbBuzzberry || b is BuffHerbChamomile || b is BuffOrganicMidnightMudBuzz || b is BuffEmbracingTheFuture || b is BoundlessCreativeEnergy;
        }

        static void RskGiveBack(RskBefore b, Sim sim)
        {
            if (b == null || sim == null || sim.SkillManager == null || sim.BuffManager == null) return;
            foreach (BuffInstance old in b.Moodlets)
            {
                BuffInstance bi = sim.BuffManager.GetElement(old.Guid);
                if (bi == null) return;   // it did not come back, and its share stands in the old speeds
                BuffSkillMultiplier.BuffInstanceSkillMultiplier was = old as BuffSkillMultiplier.BuffInstanceSkillMultiplier, now = bi as BuffSkillMultiplier.BuffInstanceSkillMultiplier;
                if (was == null || now == null || now.mSkill != SkillNames.None) continue;
                now.SetTargetSim(sim.SimDescription);   // the reset makes a skill potion's moodlet without its skill
                now.mSkill = was.mSkill;
                now.mSkillMultiplier = was.mSkillMultiplier;
            }
            Dictionary<SkillNames, float> speeds = sRskField.GetValue(sim.SkillManager) as Dictionary<SkillNames, float>;
            if (speeds == null) return;
            foreach (KeyValuePair<SkillNames, float> kv in b.Speeds)
            {
                float v;
                speeds.TryGetValue(kv.Key, out v);
                if (kv.Value > v || b.Moodlets.Count > 0) speeds[kv.Key] = kv.Value;   // lower without a moodlet: an old loss, which the reset repairs
            }
        }

        public class RskOverwatchHook
        {
            public static Sim PerformHook(Sim sim, bool fadeOut)
            {
                RskBefore b = RskTake(sim);
                Sim r = PerformOrig(sim, fadeOut);
                RskGiveBack(b, r);
                return r;
            }

            public static Sim PerformOrig(Sim sim, bool fadeOut) { return null; }   // receives the mod's body
        }

        public class RskMasterHook
        {
            public static Sim PerformHook(Sim sim, bool fadeOut)
            {
                RskBefore b = RskTake(sim);
                Sim r = PerformOrig(sim, fadeOut);
                RskGiveBack(b, r);
                return r;
            }

            public static Sim PerformOrig(Sim sim, bool fadeOut) { return null; }   // receives the mod's body
        }
    }
}
