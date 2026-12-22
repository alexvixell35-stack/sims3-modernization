using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oceanswimtired (tuning kOceanSwimTired, ON by default, restores EA intent; docs/2690). A tired Sim walks into the ocean
    // by itself and starts to drown; the same Sim is refused at a pool.
    //
    // [verified, decompiled GetInPool] GetInPool.Definition.Test (the pool entry autonomy offers) refuses an autonomous pick
    // when the Sim has Fatigued, Exhausted or ExhaustedPet; its ITUN also excludes Fatigued.
    // [verified, decompiled SwimAroundInOcean + extracted ITUN] SwimAroundInOcean (added to every Sim, autonomous only: its ITUN
    // has DisallowUserDirected) is the ocean's autonomous entry on a beach lot: its Definition.Test checks the beach lot and
    // the ocean distance only, and its ITUN excludes only the Hydrophobic trait. No buff check.
    // [verified, decompiled SwimmingInPool / BuffFatigued] Once in the water, SwimmingInPool.StartSwimmingUpdates sets Fatigue
    // to -100 for an Exhausted Sim; BuffFatigued.OnAddition adds Drowning while the posture is SwimmingInPool, and its timeout
    // (SetDrowningDeathTimerOnFatiguedBuff, kSwimFatiguedDeathTimeInHours) kills the Sim by drowning.
    // Fix: EA's own pool rule on the ocean entry: after EA's test passed, an autonomous SwimAroundInOcean offer for a Sim that
    // is not yet swimming and has Fatigued, Exhausted or ExhaustedPet is refused. A Sim already swimming in the ocean keeps
    // EA's answer (EA's pool SwimAround has no such check either). Player orders never reach this test as autonomous (Swim
    // Here and the pie menu are other interactions), so they are untouched. It applies to every Sim, household included: it
    // is EA's own entry rule (GetInPool refuses household Sims the same way), not a skip, fake or teleport.
    // The hook goes in only when the switch is on at load; flipped off at runtime it keeps EA's answer and counts "would".
    // Counters: [28950] refused (NPC), [28951] refused (household or selected Sim), [28952] would (switch off at runtime),
    // [28953] errors. Check: OceanSwimTiredChecks.cs.
    public static partial class Fixes
    {
        const int kOstNpc = 28950, kOstHh = 28951, kOstWould = 28952, kOstErrors = 28953;
        const string kOstNoDrown = "mermaidnodrown";  // a switch of another branch (docs/7003); off while that branch is not in

        static readonly Type sOstDef = OstDefinitionType();

        static Type OstDefinitionType()
        {
            Type t = typeof(Sim).Assembly.GetType("Sims3.Gameplay.Pools.SwimAroundInOcean");
            return t == null ? null : t.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyOceanSwimTired()
        {
            if (!ShortcutOn("oceanswimtired")) return;
            if (sOstDef == null) { AppliedLog().Add("oceanswimtired: SwimAroundInOcean+Definition not found, not patched"); return; }
            Type[] args = { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            Patch(sOstDef, "Test", args, typeof(OceanSwimTiredHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): refuse the ocean entry? EA's answer stands unless it passed, the pick is autonomous,
        // the Sim is not already swimming, it is tired (GetInPool's three buffs) and the switch is on.
        internal static bool OstRefuse(bool ea, bool autonomous, bool swimming, bool tired, bool on)
        {
            return ea && autonomous && !swimming && tired && on;
        }

        // Pure (also used by the check): is this Sim outside the rule? Only a grown mermaid who cannot drown.
        internal static bool OstMermaid(bool grownMermaid, bool noDrown) { return grownMermaid && noDrown; }

        // GetInPool.Definition.Test's buff list. Grown mermaids are left out while mermaidnodrown (docs/7003, own branch) is on: EA's
        // swimming never tires them, and with that switch they do not drown either, so there is nothing to keep them from.
        static bool OstTired(Sim a)
        {
            if (OstMermaid(a.SimDescription != null && a.SimDescription.IsMatureMermaid, ShortcutOn(kOstNoDrown))) return false;
            BuffManager bm = a.BuffManager;
            return bm != null && bm.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted, BuffNames.ExhaustedPet);
        }

        public class OceanSwimTiredHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ea = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!ea || !isAutonomous || a == null) return ea;
                int[] c = PatchCounters();
                try
                {
                    if (a.Posture is SwimmingInPool || !OstTired(a)) return ea;
                    if (!ShortcutOn("oceanswimtired")) { c[kOstWould]++; return ea; }  // flipped off after load: EA's answer
                    c[IsPlayerSim(a) ? kOstHh : kOstNpc]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kOstErrors]++; }
                return ea;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SwimAroundInOcean.Definition.Test's original body
        }
    }
}
