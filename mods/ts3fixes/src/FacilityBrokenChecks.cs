using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of FacilityBroken.cs (docs/12626). Real: a lot of the town with two toilets, a townie, the planner's own score factor.
    // Forced: the townie stands at one toilet for the question, and that toilet is marked broken; both are put back in the same step.
    public static partial class Fixes
    {
        static string FbrForce()
        {
            FieldInfo broken = typeof(RepairableComponent).GetField("mBroken", BindingFlags.Instance | BindingFlags.NonPublic);
            int lots = 0, asked = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot.IsWorldLot || lot == Household.ActiveHouseholdLot) continue;
                GameObject[] all = FpObjects(lot, FacilityPlanCore.kToilet);
                if (all == null || all.Length < 2) continue;
                lots++;
                foreach (Sim s in LotManager.Actors)
                {
                    if (s == null || !s.IsNPC || !LswHuman(s) || s.Posture != s.Standing || s.Motives == null) continue;
                    foreach (GameObject near in all)
                        foreach (GameObject far in all)
                        {
                            if (near == far || near.Repairable == null || near.Repairable.Broken || (far.Repairable != null && far.Repairable.Broken)) continue;
                            if (++asked > 4000) return "no fitting pair of toilets; verdict: SETUP";
                            Vector3 was = s.Position;
                            float whole, hurt;
                            s.SetPosition(near.Position);
                            try
                            {
                                sFpPick.Clear(); whole = FpPick(far, s, 1f);
                                if (whole >= 1f) continue;  // the far one must be clearly worse while the near one works
                                broken.SetValue(near.Repairable, true);
                                sFpPick.Clear(); hurt = FpPick(far, s, 1f);
                            }
                            finally { broken.SetValue(near.Repairable, false); s.SetPosition(was); sFpPick.Clear(); }
                            // a third working toilet close by keeps the far one low for a good reason: look on
                            bool third = false;
                            foreach (GameObject o in all) if (o != near && o != far && (o.Position - near.Position).Length() < (far.Position - near.Position).Length()) third = true;
                            if (third) continue;
                            DiagLine("facilitybroken numbers: lots " + lots + ", asked " + asked + ", toilets " + all.Length + ", distance " + (int)(far.Position - near.Position).Length() + " m, factor whole " + whole + ", factor broken " + hurt);
                            return "near toilet works, far one scored low: True, near toilet broken, far one still scored low: " + (hurt < 1f) + "; verdict: " + (hurt < 1f ? "BROKEN" : "FIXED");
                        }
                }
            }
            return "no fitting pair of toilets; verdict: SETUP";
        }

        public static object FacilityBrokenCheck(string what)
        {
            string line = "facilitybroken " + what + " (switch " + (ShortcutOn("facilitybroken") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kFbrWould + "=" + (c[kFbrWould] > 0 ? 1 : 0) + ", done " + (kFbrWould + 1) + "=" + (c[kFbrWould + 1] > 0 ? 1 : 0) + ", errors " + (kFbrWould + 2) + "=" + c[kFbrWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kFbrWould + i] = 0;
                    line += FbrForce();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
