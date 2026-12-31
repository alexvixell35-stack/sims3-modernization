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
        static string WttForce()
        {
            int stored = 0, none = 0; float sum = 0f;
            List<float[]> all = WttAll();
            foreach (float[] h in all) if (h[0] != -1f) { stored++; if (h[0] < 0.05f) none++; else sum += h[0]; }
            DiagLine("worktriptime numbers: townies with a job " + all.Count + ", trips stored " + stored + ", of them under 3 minutes " + none + ", mean of the others " + (stored > none ? sum / (stored - none) : 0f) + " h, clock " + Sims3.Gameplay.Utilities.SimClock.CurrentTime());
            return "trips to work stored: " + (stored > 0) + ", stored as no time at all: " + (none > 0) + "; verdict: " + (stored == 0 ? "SETUP" : none > 0 ? "BROKEN" : "FIXED");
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
