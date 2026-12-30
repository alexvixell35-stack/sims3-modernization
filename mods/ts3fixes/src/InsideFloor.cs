using System;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // A random spot inside a house (docs/12608), one switch, on. [verified, decompiled; ground floor only: measured, docs/728]
    //   insidefloor: Lot.GetRandomPosition for "inside only" draws a floor from 0 to 4, then compares the room there with the rooms of the four
    //   points around it at ground height. On any other floor these differ, so every spot above the ground is thrown away.
    // The hook is the one of randposbasement (BasementSweep.cs), which asks IfPick first. Houses with apartments keep EA's way.
    // Counters: insidefloor [120933] would / [120934] spots above or below the ground / [120935] errors.
    public static partial class Fixes
    {
        const int kInsfWould = 120933;

        // True: the spot is ours (Invalid when 20 draws found none, as EA's).
        static bool IfPick(Lot lot, TerrainType types, Corners corners, sbyte[] floors, out Vector3 spot)
        {
            spot = Vector3.Invalid;
            try
            {
                if (lot.IsWorldLot || lot.HasVirtualResidentialSlots) return false;
                if (!ShortcutOn("insidefloor")) { PatchCounters()[kInsfWould]++; return false; }
                List<sbyte> levels = new List<sbyte>(floors != null && floors.Length > 0 ? floors : RpbLevels(lot) ?? sIfLevels);
                RandomUtil.RandomizeListOfObjects(levels);
                Vector3 x = corners[1] - corners[0], z = corners[3] - corners[0];
                for (int n = 0; n < 20; n++)  // EA's number
                {
                    Vector3 p = corners[0] + z * RandomUtil.GetFloat(1f) + x * RandomUtil.GetFloat(1f);
                    foreach (sbyte level in levels)
                    {
                        int room = IfRoom(lot, p, level);
                        if (room <= 0) continue;
                        Vector3 q = p;
                        if (level != 0) q.y = World.GetLevelHeight(p.x, p.z, level);
                        if ((World.GetTerrainType(p) & types) == 0) continue;  // asked at the ground, as EA does
                        if (IfRoom(lot, p + new Vector3(0.5f, 0f, 0f), level) != room || IfRoom(lot, p - new Vector3(0.5f, 0f, 0f), level) != room
                            || IfRoom(lot, p + new Vector3(0f, 0f, 0.5f), level) != room || IfRoom(lot, p - new Vector3(0f, 0f, 0.5f), level) != room) continue;
                        if (level != 0) PatchCounters()[kInsfWould + 1]++;
                        spot = q;
                        return true;
                    }
                }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kInsfWould + 2]++; }
            return false;
        }

        static readonly sbyte[] sIfLevels = { 0, 1, 2, 3, 4 };

        // the room at this place on that floor of the lot; 0 outdoors, -1 none
        static int IfRoom(Lot lot, Vector3 p, sbyte level)
        {
            LotLocation at = LotLocation.Invalid;
            if (World.GetLotLocation(p, ref at) != lot.LotId) return -1;
            at.mLevel = level;
            return World.GetRoomId(lot.LotId, at, eRoomDefinition.LightBlocking);
        }
    }
}
