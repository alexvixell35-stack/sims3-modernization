using System;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // outsidefloor (docs/12622), ON by default (EA bug fix). No tuning change, nothing new in a save.
    // [verified, decompiled] Lot.GetRandomPosition draws a place on the lot and walks a shuffled list of the floors 0 to 4. The air above a garden
    // has room 0 on every floor, the same as the garden, so a spot "outside" is on the first floor of the list: mostly in the air. Whoever wants to
    // go there gets no route. LotManager.RunStuckCheckHelper asks for such spots every night and resets a Sim after three rounds without a route.
    // Here: an outside spot above the ground without a solid floor under it (World.HasSolidFloor, EA's own test for puddles) is drawn once more, on
    // the ground. Balconies and roof terraces stay, and so do callers that name their floors without the ground.
    // The hook is the one of randposbasement (BasementSweep.cs).
    public static partial class Fixes
    {
        const int kOsfWould = 121030;  // would / drawn on the ground / errors
        static readonly sbyte[] sOsfGround = { 0 };

        static bool OsfNoFloor(Vector3 p)
        {
            if (p == Vector3.Invalid) return false;
            LotLocation at = LotLocation.Invalid;
            ulong id = World.GetLotLocation(p, ref at);
            return id != 0 && id != ulong.MaxValue && at.mLevel > 0 && World.GetRoomId(id, at, eRoomDefinition.LightBlocking) == 0 && !World.HasSolidFloor(id, at);
        }

        // true: draw again on the ground
        static bool OsfAgain(Lot lot, bool outsideValid, sbyte[] floors, Vector3 p)
        {
            if (!outsideValid || lot.IsWorldLot || (floors != null && floors.Length > 0 && Array.IndexOf(floors, (sbyte)0) < 0)) return false;
            try
            {
                if (!OsfNoFloor(p)) return false;
                PatchCounters()[kOsfWould]++;
                if (!ShortcutOn("outsidefloor")) return false;
                PatchCounters()[kOsfWould + 1]++;
                return true;
            }
            catch (Exception) { PatchCounters()[kOsfWould + 2]++; return false; }
        }

        static void ApplyOutsideFloor()
        {
            AppliedLog().Add("outsidefloor: a random spot outside a house is on the ground or on a floor, not in the air (docs/12622)");
        }
    }
}
