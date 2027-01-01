using System;
using System.IO;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CustomContent;

namespace Ts3Fixes
{
    // Harness check of LifeFruitTrip.cs (docs/12649). Real: EA's export, stream writer and reader, import and merge, with a townsperson without a job (elder if
    // there is one). Forced: the extra days, and that the import happens in the same world. The copy leaves the aging list again, the days are put back.
    public static partial class Fixes
    {
        static SimDescription LftdmmPick()
        {
            SimDescription any = null;
            foreach (SimDescription d in Household.EverySimDescription())
            {
                if (d == null || d.AgingState == null || !d.AgingEnabled || !d.IsHuman || d.Occupation != null || d.IsPregnant || d.Household == null || d.Household == Household.ActiveHousehold) continue;
                if (d.Elder) return d;
                if (any == null) any = d;
            }
            return any;
        }

        // Out with `days`, in again as a copy.
        static SimDescription LftdmmCopy(SimDescription d, float days)
        {
            sLftdmmDays.SetValue(d.AgingState, days);
            ResKeyTable keys = new ResKeyTable();
            ObjectIdTable ids = new ObjectIdTable();
            MemoryStream s = new MemoryStream();
            PropertyStreamWriter w = new PropertyStreamWriter();
            w.Open(new BinaryWriter(s));
            d.ExportContent(keys, ids, w);
            w.Close();
            s.Position = 0;
            PropertyStreamReader r = new PropertyStreamReader();
            if (!r.Open(new BinaryReader(s))) return null;
            SimDescription copy = new SimDescription();
            try { copy.ImportContent(keys, ids, r); }
            catch (Exception) { copy.AgingEnabled = false; throw; }
            r.Close();
            return copy;
        }

        static string LftdmmForce()
        {
            SimDescription d = LftdmmPick();
            if (d == null) return "no townsperson without a job; verdict: SETUP";
            float old = LftdmmDays(d);
            SimDescription with = null, without = null;
            try
            {
                with = LftdmmCopy(d, 5f);
                without = LftdmmCopy(d, 0f);
                if (with == null || without == null || with.AgingState == null || without.AgingState == null) return "no copy; verdict: SETUP";
                bool same = with.SimDescriptionId == d.SimDescriptionId && with.Age == d.Age && with.AgingYearsSinceLastAgeTransition == d.AgingYearsSinceLastAgeTransition;
                float there = LftdmmDays(with), none = LftdmmDays(without);
                sLftdmmDays.SetValue(d.AgingState, 5f);
                d.AgingState.MergeTravelInformation(with);
                float home = LftdmmDays(d);
                sLftdmmDays.SetValue(d.AgingState, 5f);
                d.AgingState.MergeTravelInformation(without);
                float nokey = LftdmmDays(d);
                sLftdmmDays.SetValue(d.AgingState, 0f);
                d.AgingState.MergeTravelInformation(without);
                float zero = LftdmmDays(d);
                return "elder: " + d.Elder + ", rest of the copy right: " + same + ", 5 days out: " + there + " there, " + home + " home; no key: " + nokey + " home; Sim without days: " + none + " there, " + zero
                    + " home; verdict: " + (!same || none != 0f || zero != 0f ? "WRONG" : there == 0f && home == 0f && nokey == 0f ? "BROKEN" : there == 5f && home == 5f && nokey == 5f ? "FIXED" : "WRONG");
            }
            finally
            {
                sLftdmmDays.SetValue(d.AgingState, old);
                if (with != null) with.AgingEnabled = false;  // out of the aging list
                if (without != null) without.AgingEnabled = false;
            }
        }

        public static object LifeFruitTripCheck(string what)
        {
            string line = "lifefruittrip " + what + " (switch " + (ShortcutOn("lifefruittrip") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kLftdmmWould + "=" + (c[kLftdmmWould] > 0 ? 1 : 0) + ", done " + (kLftdmmWould + 1) + "=" + (c[kLftdmmWould + 1] > 0 ? 1 : 0) + ", errors " + (kLftdmmWould + 2) + "=" + c[kLftdmmWould + 2];
                else { for (int i = 0; i < 5; i++) c[kLftdmmWould + i] = 0; line += LftdmmForce(); }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
