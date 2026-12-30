using System;
using System.Collections.Generic;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of InsideFloor.cs (docs/12608). Real: EA's Lot.GetRandomPosition on the houses of the town. Nothing is placed or changed.
    public static partial class Fixes
    {
        public static object InsideFloorCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("insidefloor");
            string line = "insidefloor " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                if (what == "result") line += "would " + kInsfWould + "=" + (c[kInsfWould] > 0 ? 1 : 0) + ", done " + (kInsfWould + 1) + "=" + (c[kInsfWould + 1] > 0 ? 1 : 0) + ", errors " + (kInsfWould + 2) + "=" + c[kInsfWould + 2];
                else line += IfForce(on);
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message + " " + (ex.StackTrace ?? "").Replace("\n", " ").Trim(); }
            DiagLine(line);
            return line;
        }

        // 12 draws in each house; a house with rooms on a floor above the ground should now and then get a spot there
        static string IfForce(bool on)
        {
            int houses = 0, tall = 0, never = 0, ground = 0, above = 0, none = 0, wrong = 0, noFloor = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || !lot.IsResidentialLot || lot.HasVirtualResidentialSlots || lot.Household == null) continue;
                houses++;
                if (World.LotGetDisplayLevelInfo(lot.LotId).mMax > 0) tall++;
                int got = 0;
                for (int n = 0; n < 12; n++)
                {
                    Vector3 p = lot.GetRandomPosition(true, false);
                    if (p == Vector3.Invalid) { none++; continue; }
                    got++;
                    LotLocation at = LotLocation.Invalid;
                    ulong id = World.GetLotLocation(p, ref at);
                    if (id != lot.LotId || World.GetRoomId(id, at, eRoomDefinition.LightBlocking) <= 0) wrong++;
                    if (at.mLevel == 0) ground++; else above++;
                    if (Math.Abs(World.GetLevelHeight(p.x, p.z, at.mLevel) - p.y) > 1f && at.mLevel != 0) noFloor++;
                }
                if (got == 0) never++;
            }
            bool good = above > 0 && wrong == 0 && noFloor == 0;
            return "12 spots in each of " + houses + " houses, " + tall + " with more floors: ground " + ground + ", above " + above + ", none " + none + ", houses without any " + never + ", not in a room " + wrong + ", height off " + noFloor
                + "; verdict: " + (good && on ? "FIXED" : above == 0 && !on ? "BROKEN" : "WRONG");
        }
    }
}
