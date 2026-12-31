using System;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of OutsideFloor.cs (docs/12622). Real: EA's Lot.GetRandomPosition on the lots of the town. Nothing is placed or changed.
    public static partial class Fixes
    {
        static string OsfRun()
        {
            int lots = 0, ground = 0, floor = 0, air = 0, none = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || lot.IsHouseboatLot() || lots == 40) continue;
                lots++;
                for (int n = 0; n < 15; n++)
                {
                    Vector3 p = lot.GetRandomPosition(false, true);
                    if (p == Vector3.Invalid) { none++; continue; }
                    if (OsfNoFloor(p)) { air++; continue; }
                    LotLocation at = LotLocation.Invalid;
                    World.GetLotLocation(p, ref at);
                    if (at.mLevel > 0) floor++; else ground++;
                }
            }
            DiagLine("outsidefloor numbers: lots " + lots + ", spots on the ground " + ground + ", on a floor above " + floor + ", in the air " + air + ", no spot " + none);
            int all = ground + floor + air;
            return "lots enough: " + (lots >= 10 && all >= 100) + ", spots on the ground: " + (ground > 0) + ", more than one in four in the air: " + (air * 4 > all) + ", none in the air: " + (air == 0)
                + "; verdict: " + (lots < 10 || all < 100 ? "SETUP" : ground == 0 ? "WRONG" : air == 0 ? "FIXED" : "BROKEN");
        }

        public static object OutsideFloorCheck(string what)
        {
            string line = "outsidefloor " + what + " (switch " + (ShortcutOn("outsidefloor") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kOsfWould + "=" + (c[kOsfWould] > 0 ? 1 : 0) + ", done " + (kOsfWould + 1) + "=" + (c[kOsfWould + 1] > 0 ? 1 : 0) + ", errors " + (kOsfWould + 2) + "=" + c[kOsfWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kOsfWould + i] = 0;
                    line += OsfRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
