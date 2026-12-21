using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rakepick / rakepickhh (tunings kRakePick / kRakePickHh; rakepick ON by default: restores EA's intended behavior; rakepickhh off; docs/2503). EA bug fix.
    //
    // [verified, decompiled LeafPile.AutonomousRake / LeafPile.Rake] AutonomousRake (Seasons; advertised to maids, butlers,
    // babysitters, cleaner bots and Neat Sims) has a Test and a Run that look at different tiles. Test passes when ANY leaf
    // tile on a.LotCurrent passes EA's CanLocationBeRakedBySim (routable; for service Sims not a public apartment tile).
    // Run takes one tile: Rake.GetClosestLeafPuddle(lot at the Sim's position, the Sim's tile), which only accepts tiles in
    // the Sim's own room and level and skips CanLocationBeRakedBySim; then it pushes Rake (autonomous), whose tests refuse a
    // world-lot point, an unroutable point, a pool tile and Sims with the traits in kTraitsNotAllowedAutonomousRake. A Sim
    // indoors (no leaves in its room) or upstairs gets no tile; others get a tile Rake refuses. Run returns false with
    // nothing done, and autonomy picks it again (autshadow: 56 picks per 1000, rising).
    // Fix: the autonomous Test also needs Run's own tile to be one the pushed Rake can use: EA's GetClosestLeafPuddle from
    // the Sim's position, EA's CanLocationBeRakedBySim on it, not a pool, not the world lot, and the Sim without one of
    // EA's refused traits. EA's Test runs after that unchanged. A player order (not autonomous) is not touched. NPCs with
    // rakepick; household and selected Sims also need rakepickhh.
    //
    // Counters: [13210] refused (NPC), [13211] refused (household or selected), [13212] errors (EA's answer kept); would
    // (the same case, EA's answer kept because the switch is off): [14040] NPC (rakepick off), [14041] household or selected
    // (rakepick or rakepickhh off).
    // Check: RakePickChecks.cs.
    public static partial class Fixes
    {
        const int kRkpNpc = 13210, kRkpHh = 13211, kRkpErrors = 13212, kRkpWouldNpc = 14040, kRkpWouldHh = 14041;
        delegate bool RkpCanRakeFn(Sim actor, Lot targetLot, LotLocation location);
        static readonly Type sRkpDef = typeof(LeafPile.AutonomousRake).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly RkpCanRakeFn sRkpCanRake = RkpCanRakeMethod();
        static readonly FieldInfo sRkpTraits = typeof(LeafPile).GetField("kTraitsNotAllowedAutonomousRake", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static RkpCanRakeFn RkpCanRakeMethod()
        {
            MethodInfo m = typeof(LeafPile.AutonomousRake).GetMethod("CanLocationBeRakedBySim", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return m == null ? null : (RkpCanRakeFn)Delegate.CreateDelegate(typeof(RkpCanRakeFn), m);
        }

        static void ApplyRakePick()
        {
            if (!ShortcutOn("rakepick") && !ShortcutOn("rakepickhh")) return;
            if (sRkpDef == null || sRkpCanRake == null) { AppliedLog().Add("rakepick: not found: LeafPile+AutonomousRake+Definition or CanLocationBeRakedBySim"); return; }
            Patch(sRkpDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(RkpHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): refuse the autonomous test? Only when on, autonomous, and Run's tile is not usable.
        internal static bool RkpRefuse(bool autonomous, bool runTileUsable, bool on)
        {
            return on && autonomous && !runTileUsable;
        }

        // Pure: is Run's tile one the pushed Rake can use? 0 = yes, 1 = no tile (other room or level), 2 = world lot,
        // 3 = pool, 4 = EA's CanLocationBeRakedBySim says no (unroutable or a service Sim's public apartment tile), 5 = a trait
        // EA refuses for an autonomous rake.
        internal static int RkpWhy(bool tile, bool worldLot, bool pool, bool canRake, bool refusedTrait)
        {
            if (refusedTrait) return 5;
            if (!tile) return 1;
            if (worldLot) return 2;
            if (pool) return 3;
            return canRake ? 0 : 4;
        }

        // Run's own pick, then the tests the pushed Rake makes on it.
        internal static int RkpRunTile(Sim a)
        {
            TraitNames[] bad = sRkpTraits != null ? sRkpTraits.GetValue(null) as TraitNames[] : null;
            bool trait = bad != null && a.TraitManager != null && a.TraitManager.HasAnyElement(bad);
            LotLocation loc = LotLocation.Invalid;
            ulong lotId = World.GetLotLocationAtFloor(a.Position, ref loc);
            LotLocation tile = trait ? LotLocation.Invalid : LeafPile.Rake.GetClosestLeafPuddle(lotId, loc);
            if (trait || tile == LotLocation.Invalid) return RkpWhy(!trait && tile != LotLocation.Invalid, false, false, false, trait);
            Vector3 p = Vector3.Invalid;
            World.GetWorldPosition(lotId, tile, ref p);
            Lot atPoint = LotManager.GetLotAtPoint(p), lot = LotManager.GetLot(lotId);
            bool world = (atPoint != null && atPoint.IsWorldLot) || lot == null;
            bool pool = !world && World.HasPool(lotId, tile);
            bool can = !world && !pool && sRkpCanRake(a, lot, tile);
            return RkpWhy(true, world, pool, can, false);
        }

        public class RkpHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (isAutonomous && a != null)
                {
                    int[] c = PatchCounters();
                    try
                    {
                        bool player = IsPlayerSim(a);
                        bool on = ShortcutOn("rakepick") && (!player || ShortcutOn("rakepickhh"));
                        // Read-only detection, the same work on and off (the hook is installed only when a switch was on at
                        // load; AutonomousRake is advertised only to maids, butlers, babysitters, cleaner bots and Neat Sims,
                        // in Seasons with leaves on the lot). Switch off (or a household Sim without rakepickhh): count "would".
                        if (RkpRefuse(true, RkpRunTile(a) == 0, true))
                        {
                            if (!on) { c[player ? kRkpWouldHh : kRkpWouldNpc]++; return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback); }
                            c[player ? kRkpHh : kRkpNpc]++;
                            return false;
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kRkpErrors]++; }
                }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // the original
        }
    }
}
