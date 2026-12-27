using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // toweloutdoors (tuning kTowelOutdoors, ON by default; docs/2160). Island Paradise beach towel, autonomous offer.
    //
    // [verified, decompiled BeachTowelPosture] The player's "Relax on Towel" (EnterBeachTowel on a terrain click) runs EA's
    // placement tests on the clicked point: a terrain hit on the lot (SharedGoHereTests: no room of a closed venue), not on a
    // slope (IsPointOnHill), routable, no pool tile, no light-blocking room. Autonomy reaches the same interaction through
    // AutonomousEnterBeachTowel, whose Test only asks for a resort (checked in) or a beach venue and fewer towels than
    // kNumBeachTowelsToDisallowAutonomy; its Run pushes EnterBeachTowel with the Sim's own position as the hit, and every
    // placement test sits inside `if (!parameters.Autonomous)`. CreateAndRouteToTowel then searches SameLot | Outdoors from
    // the Sim's feet, so a Sim standing in the lobby, a changing room, a pool or on a dune drops a towel on the first outdoor
    // spot it finds (harness logs: towels put 2.6 - 12.8 m from the Sim, in doorways and on paths).
    // Fix: the autonomous offer also asks EA's own player test (EnterBeachTowel.Definition.Test, Autonomous false, a terrain hit
    // at the Sim's position) and is refused when that test refuses the spot for a placement reason (GenericFail or
    // Gen_BadTerrainType); a refusal for any other reason (tuning, availability) keeps EA's answer. The Sim takes the towel
    // later from an open spot, where the towel lands at its feet as designed. Player orders are not touched: the player's click
    // runs EnterBeachTowel's own test as before. All Sims: no teleport, fake or save change (docs/1024).
    //
    // Counters: [28696] refused (on), [28697] would refuse with the switch off, [28698] errors, [28699] EA's true kept (the
    // spot passes EA's test). Check: TowelOutdoorsChecks.cs.
    public static partial class Fixes
    {
        const int kToRefused = 28696, kToWould = 28697, kToErrors = 28698, kToKept = 28699;
        static readonly Type sToDef = ToDef();

        static Type ToDef()
        {
            try { return typeof(BeachTowelPosture.AutonomousEnterBeachTowel).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic); }
            catch (Exception) { return null; }
        }

        static void ApplyTowelOutdoors()
        {
            if (!Instantiator.kTowelOutdoors) { AppliedLog().Add("toweloutdoors: off at load, not swapped"); return; }
            if (sToDef == null) { AppliedLog().Add("toweloutdoors: not found: BeachTowelPosture+AutonomousEnterBeachTowel+Definition"); return; }
            Patch(sToDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(ToHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): refuse EA's true? Only an autonomous true whose spot EA's player test refuses for a
        // placement reason.
        internal static bool ToRefuse(bool eaTrue, bool autonomous, bool placementRefused, bool on)
        {
            return on && eaTrue && autonomous && placementRefused;
        }

        // The codes EA's EnterBeachTowel test gives for a bad spot (SharedGoHereTests, world lot, slope: GenericFail; hit type,
        // not routable, pool, room: Gen_BadTerrainType).
        internal static bool ToPlacementCode(InteractionTestResult r)
        {
            return r == InteractionTestResult.GenericFail || r == InteractionTestResult.Gen_BadTerrainType;
        }

        // EA's own player test of Relax on Towel for a terrain click at p (the agent's force step uses it to pick its spots)
        public static InteractionTestResult ToPlayerTest(Sim a, Vector3 p)
        {
            GameObjectHit hit = new GameObjectHit(GameObjectHitType.LotTerrain);
            hit.mPoint = p;
            InteractionDefinition def = BeachTowelPosture.EnterBeachTowel.Singleton;
            InteractionInstanceParameters ps = new InteractionInstanceParameters(new InteractionObjectPair(def, Terrain.Singleton), a,
                new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true, hit);
            GreyedOutTooltipCallback cb = null;
            return def.Test(ref ps, ref cb);
        }

        public class ToHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool r = TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
                if (!r || !isAutonomous || a == null) return r;
                int[] c = PatchCounters();
                try
                {
                    if (!ToPlacementCode(ToPlayerTest(a, a.Position))) { c[kToKept]++; return r; }
                    if (!ToRefuse(r, true, true, ShortcutOn("toweloutdoors"))) { c[kToWould]++; return r; }
                    c[kToRefused]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kToErrors]++; }
                return r;
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // the original
        }
    }
}
