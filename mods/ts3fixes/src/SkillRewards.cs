using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Rewards of four skill challenges that do not do what their text says (docs/12331). All ON by default, always patched, the
    // switches are read per call. No tuning value is changed for good. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   alchemistmind  [117261-117263] Alchemists Anonymous: a harmful elixir thrown at a Sim costs no friendship (EA's shipped number doubles
    //                  the loss; 0 is EA's code default and what the text says). The two Jars of Discord stay EA's: the loss is their effect.
    //   hazmattraps    [117264-117266] Hazmat Sim: EA's 0.8 is applied to the chance to fail (EA multiplies a time that is still 0)
    //   gooddreamstart [117267-117269] Digital Dreamer: a dream never starts below EA's limit for a good dream (EA lowers it by the mood afterwards)
    //   botplumber     [117270-117272] Plumber: what a Plumbot repairs never breaks again (EA throws the answer away)
    //
    // No hook sleeps, so no save holds one of our frames.
    public static partial class Fixes
    {
        const int kSkrMind = 117261, kSkrTraps = 117264, kSkrDream = 117267, kSkrPlumber = 117270;
        const BindingFlags kSkrwAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSkrGood = typeof(BedDreamPod).GetField("kMinScoreForGoodDreamOutcome", kSkrwAll);
        static readonly Type sSkrDisarm = typeof(TombTrap).GetNestedType("Disarm", kSkrwAll);
        static readonly FieldInfo sSkrFail0 = sSkrDisarm == null ? null : sSkrDisarm.GetField("kChanceToFailDisarmingForHandinessLevel0", kSkrwAll),
            sSkrFail10 = sSkrDisarm == null ? null : sSkrDisarm.GetField("kChanceToFailDisarmingForHandinessLevel10", kSkrwAll);
        // disarmskill (docs/2062, #1139) keeps EA's two chances here and writes its own number from them into the tunables, after our hook.
        // Null in a build without it.
        static readonly FieldInfo sSkrKept0 = typeof(Fixes).GetField("sTb15Orig0", kSkrwAll), sSkrKept10 = typeof(Fixes).GetField("sTb15Orig10", kSkrwAll),
            sSkrKeeps = typeof(Fixes).GetField("sTb15HaveOrig", kSkrwAll);
        static bool sSkrLowered;                 // the chances are lowered right now; numbers only, valid across loads
        static float sSkrBase0, sSkrBase10;      // EA's two chances

        static void ApplySkillRewards()
        {
            Patch(typeof(AlchemyRecipe), "get_BenefitValue", Type.EmptyTypes, typeof(SkrMindHook), "BenefitHook", "BenefitOrig");
            if (sSkrFail0 == null || sSkrFail10 == null) AppliedLog().Add("hazmattraps: not found: TombTrap.Disarm's two chances");
            else Patch(typeof(TombStatTracking), "get_IsHazmatSim", Type.EmptyTypes, typeof(SkrTrapHook), "HazmatHook", "HazmatOrig");
            if (sSkrGood == null) AppliedLog().Add("gooddreamstart: not found: BedDreamPod.kMinScoreForGoodDreamOutcome");
            else Patch(typeof(BedDreamPod), "BeginDream", new Type[] { typeof(DreamIdentification), typeof(Sim) }, typeof(SkrDreamHook), "BeginHook", "BeginOrig");
            Patch(typeof(Handiness), "ObjectRepaired", new Type[] { typeof(GameObject), typeof(RepairableComponent.RepairableType) }, typeof(SkrPlumberHook), "RepairedHook", "RepairedOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the loss of friendship dropped? Harmful, thrown by a Sim with the reward, and not an elixir made to destroy a friendship.
        internal static bool SkrForgiven(int benefit, bool reward, string recipe) { return benefit < 0 && reward && (recipe == null || recipe.IndexOf("JarOfDiscord", StringComparison.Ordinal) < 0); }

        // The score a dream starts with.
        internal static float SkrStart(float score, float good, bool reward) { return reward && score < good ? good : score; }

        // The Sim whose task runs now, or null (the journal and other windows).
        static Sim SkrActor()
        {
            return Simulator.CurrentTask.IsValid ? GameObject.GetObject(Simulator.CurrentTask) as Sim : null;
        }

        // ---- alchemistmind ---------------------------------------------------------------------------------------------------

        // EA reads BenefitValue in two places: the thrower's own order (the change of friendship) and the recipe list of the
        // alchemy station (only below 0 or not). With 0 the thrower's order leaves the friendship alone.
        static bool SkrThrows(AlchemyRecipe recipe, int benefit)
        {
            Sim s = SkrActor();
            if (s == null || s.SkillManager == null) return false;
            InteractionInstance i = s.CurrentInteraction;
            AlchemyPotion.ThrowAtSim t = i as AlchemyPotion.ThrowAtSim;
            if (t != null ? !t.Thrower || t.Target == null || t.Target.TheAlchemyRecipe != recipe : !(i is AlchemyPotion.ThrowRandomDew)) return false;
            SpellcraftSkill k = s.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill;
            return k != null && SkrForgiven(benefit, k.IsAlchemistsAnonymous(), recipe.Key);
        }

        public class SkrMindHook
        {
            public int BenefitHook()
            {
                int v = BenefitOrig();
                if (v >= 0) return v;
                try
                {
                    if (!SkrThrows((AlchemyRecipe)(object)this, v)) return v;
                    if (!ShortcutOn("alchemistmind")) { PatchCounters()[kSkrMind]++; return v; }
                    PatchCounters()[kSkrMind + 1]++;
                    return 0;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrMind + 2]++; }
                return v;
            }
            public int BenefitOrig() { return 0; }
        }

        // ---- hazmattraps -----------------------------------------------------------------------------------------------------

        // TombTrap.Disarm.Run asks IsHazmatSim and reads its two chances right after, without a pause. So they are lowered here and
        // put back by a task that runs as soon as this Sim's task pauses. Another Sim's order asks here first too, and starts from EA's numbers.
        static void SkrRestore()
        {
            if (!sSkrLowered) return;
            sSkrLowered = false;
            SkrChances(sSkrBase0, sSkrBase10);
        }

        static void SkrChances(float at0, float at10)
        {
            sSkrFail0.SetValue(null, at0);
            sSkrFail10.SetValue(null, at10);
            if (!SkrKept()) return;
            sSkrKept0.SetValue(null, at0);
            sSkrKept10.SetValue(null, at10);
        }

        static bool SkrKept() { return sSkrKept0 != null && sSkrKept10 != null && sSkrKeeps != null && (bool)sSkrKeeps.GetValue(null); }

        static void SkrTraps(TombStatTracking stats, bool hazmat)
        {
            SkrRestore();
            if (!hazmat) return;
            Sim s = SkrActor();
            if (s == null || s.CurrentInteraction == null || s.CurrentInteraction.GetType() != sSkrDisarm || s.SimDescription.TombStats != stats) return;
            if (!ShortcutOn("hazmattraps")) { PatchCounters()[kSkrTraps]++; return; }
            bool kept = SkrKept();
            sSkrBase0 = (float)(kept ? sSkrKept0 : sSkrFail0).GetValue(null);
            sSkrBase10 = (float)(kept ? sSkrKept10 : sSkrFail10).GetValue(null);
            float m = TombStatTracking.kHazmatSimSetOffTrapMultiplier;
            Simulator.AddObject(new LoopTask(SkrRestore));
            sSkrLowered = true;
            SkrChances(sSkrBase0 * m, sSkrBase10 * m);
            PatchCounters()[kSkrTraps + 1]++;
        }

        public class SkrTrapHook
        {
            public bool HazmatHook()
            {
                bool r = HazmatOrig();
                try { SkrTraps((TombStatTracking)(object)this, r); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrTraps + 2]++; }
                return r;
            }
            public bool HazmatOrig() { return false; }
        }

        // ---- gooddreamstart --------------------------------------------------------------------------------------------------

        static void SkrDream(BedDreamPod pod, Sim s)
        {
            BedDreamPod.DreamPodData bed = pod.GetPartContaining(s) as BedDreamPod.DreamPodData;
            BedDreamPod.DreamData d = bed == null ? null : bed.DreamData;
            FutureSkill k = s.SkillManager.GetElement(SkillNames.Future) as FutureSkill;
            if (d == null || k == null) return;
            float start = SkrStart(d.CurrentDreamScore, (float)sSkrGood.GetValue(null), k.DigitalDreamerCompleted);
            if (start == d.CurrentDreamScore) return;
            if (!ShortcutOn("gooddreamstart")) { PatchCounters()[kSkrDream]++; return; }
            d.CurrentDreamScore = start;
            PatchCounters()[kSkrDream + 1]++;
        }

        public class SkrDreamHook
        {
            public bool BeginHook(DreamIdentification dreamId, Sim sim)
            {
                bool r = BeginOrig(dreamId, sim);
                if (!r) return r;
                try { SkrDream((BedDreamPod)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrDream + 2]++; }
                return r;
            }
            public bool BeginOrig(DreamIdentification dreamId, Sim sim) { return false; }
        }

        // ---- botplumber ------------------------------------------------------------------------------------------------------

        // EA's answer: does this repair last for good? RepairableComponent.StopRepair stores it, the Plumbot's order does not.
        // (EA answers yes for electrical objects of an Electrician too, but that text promises something else: left alone.)
        static void SkrPlumber(Handiness k, GameObject o)
        {
            Sim s = k.SkillOwner == null ? null : k.SkillOwner.CreatedSim;
            RepairableComponent.ServoBotRepair i = s == null ? null : s.CurrentInteraction as RepairableComponent.ServoBotRepair;
            if (i == null || o == null || i.Target != o || o.Repairable == null) return;
            if (!ShortcutOn("botplumber")) { PatchCounters()[kSkrPlumber]++; return; }
            o.Repairable.ForceSetUnbreakable();
            PatchCounters()[kSkrPlumber + 1]++;
        }

        public class SkrPlumberHook
        {
            public bool RepairedHook(GameObject obj, RepairableComponent.RepairableType type)
            {
                bool r = RepairedOrig(obj, type);
                if (!r || type != RepairableComponent.RepairableType.Plumbing) return r;
                try { SkrPlumber((Handiness)(object)this, obj); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSkrPlumber + 2]++; }
                return r;
            }
            public bool RepairedOrig(GameObject obj, RepairableComponent.RepairableType type) { return false; }
        }
    }
}
