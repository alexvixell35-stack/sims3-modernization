namespace Ts3Fixes
{
    // Harness checks of CrossPack.cs (docs/12227). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OccultbabypoolCheck(string what) { return XpkCheck("occultbabypool", what, kXpkBaby); }
        public static object Joblotep5Check(string what) { return XpkCheck("joblotep5", what, kXpkJob); }
        public static object PrefbikegroupCheck(string what) { return XpkCheck("prefbikegroup", what, kXpkBike); }
        public static object SwimwearplacesCheck(string what) { return XpkCheck("swimwearplaces", what, kXpkSwim); }

        // would / fixed / errors are three slots in a row
        static object XpkCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = XpkNoBaby(Sims3.UI.Hud.OccultTypes.None) && XpkNoBaby(Sims3.UI.Hud.OccultTypes.Ghost) && XpkNoBaby(Sims3.UI.Hud.OccultTypes.Robot) && XpkNoBaby(Sims3.UI.Hud.OccultTypes.TimeTraveler) && !XpkNoBaby(Sims3.UI.Hud.OccultTypes.PlantSim) && !XpkNoBaby(Sims3.UI.Hud.OccultTypes.Mermaid) && XpkJobLot(Sims3.SimIFace.CommercialLotSubType.kEP5_FireStation) && XpkJobLot(Sims3.SimIFace.CommercialLotSubType.kEP5_Salon) && !XpkJobLot(Sims3.SimIFace.CommercialLotSubType.kEP5_Junkyard) && XpkWrongRide(false, true, true, false) && !XpkWrongRide(true, true, true, false) && !XpkWrongRide(false, false, true, false) && !XpkWrongRide(false, true, true, true) && XpkSwimFine(true, false, false) && XpkSwimFine(false, false, true) && !XpkSwimFine(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
