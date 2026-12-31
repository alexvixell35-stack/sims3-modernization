using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of WorkTripTime.cs (docs/12625). Real: a morning in town, everybody goes to work as the game and the shortcuts send them.
    // Forced: the time stored for this shift is emptied first, so each arm reads its own morning.
    public static partial class Fixes
    {
        static readonly FieldInfo fWttHours = typeof(Career).GetField("mHoursToReachWork", BindingFlags.Instance | BindingFlags.NonPublic);
        static List<float[]> WttAll()
        {
            List<float[]> all = new List<float[]>();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || !s.IsNPC || s.SimDescription == null || s.SimDescription.TeenOrBelow) continue;
                Career job = s.OccupationAsCareer;
                float[] h = job == null ? null : fWttHours.GetValue(job) as float[];
                if (h != null && h.Length > 0) all.Add(h);
            }
            return all;
        }
        // one line per trip: did the shortcut take it, what was stored, what fits the distance
        static string WttForce()
        {
            int cut = 0, small = 0, real = 0; float stored = 0f, fits = 0f, realSum = 0f; string list = "";
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || !s.IsNPC || s.SimDescription == null || s.SimDescription.TeenOrBelow) continue;
                Career job = s.OccupationAsCareer;
                float[] h = job == null ? null : fWttHours.GetValue(job) as float[];
                if (h == null || h.Length == 0 || h[0] == -1f) continue;
                float fit;
                if (sWttTrips == null || !sWttTrips.TryGetValue(s.SimDescription.SimDescriptionId, out fit)) { real++; realSum += h[0]; continue; }
                cut++; stored += h[0]; fits += fit;
                if (h[0] < fit * 0.5f) small++;
                if (list.Length < 260) list += " " + (int)(h[0] * 60f) + "/" + (int)(fit * 60f);
            }
            DiagLine("worktriptime numbers: shortcut trips " + cut + ", stored mean " + (cut > 0 ? (int)(stored / cut * 60f) : 0) + " min, fits the distance " + (cut > 0 ? (int)(fits / cut * 60f) : 0) + " min, under half " + small
                + ", other trips " + real + " stored mean " + (real > 0 ? (int)(realSum / real * 60f) : 0) + " min; stored/fits in minutes:" + list);
            return "shortcut trips to work stored: " + (cut > 0) + ", most stored under half of what fits the distance: " + (small * 2 > cut) + "; verdict: " + (cut == 0 ? "SETUP" : small * 2 > cut ? "BROKEN" : "FIXED");
        }
        public static object WorkTripTimeCheck(string what)
        {
            string line = "worktriptime " + what + " (switch " + (ShortcutOn("worktriptime") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kWttWould + "=" + (c[kWttWould] > 0 ? 1 : 0) + ", done " + (kWttWould + 1) + "=" + (c[kWttWould + 1] > 0 ? 1 : 0) + ", errors " + (kWttWould + 2) + "=" + c[kWttWould + 2];
                else if (what == "make")
                {
                    for (int i = 0; i < 3; i++) c[kWttWould + i] = 0;
                    sWttTrips = new Dictionary<ulong, float>();
                    int n = 0;
                    foreach (float[] h in WttAll()) { h[0] = -1f; n++; }
                    line += "times of this shift emptied: " + (n > 0);
                }
                else line += WttForce();
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
