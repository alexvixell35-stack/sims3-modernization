using System;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of WildflowerTrip.cs (docs/12649). Real: EA's start-up step of the wildflowers and its event tracker. Forced: the listener is taken out, as
    // the new world of a trip does, and the "trip under way" mark is set for the length of the call. No season is changed. Everything is put back.
    public static partial class Fixes
    {
        static int WftTakeOut()  // how often the listener was registered
        {
            EventListener l = sWftField.GetValue(null) as EventListener;
            int n = 0;
            while (l != null && n < 20 && EventTracker.ContainsListener(l)) { EventTracker.RemoveListener(l); n++; }
            return n;
        }
        static int WftStart(FieldInfo trip, bool under, int times)
        {
            WftTakeOut();
            object old = trip.GetValue(null);
            trip.SetValue(null, under);
            try { for (int i = 0; i < times; i++) Wildflower.PostWorldInit(); }
            finally { trip.SetValue(null, old); }
            return WftTakeOut();
        }
        static string WftForce()
        {
            FieldInfo trip = typeof(GameStates).GetField("sIsChangingWorlds", BindingFlags.Static | BindingFlags.NonPublic);
            if (trip == null || GameStates.IsTravelling) return "no trip mark; verdict: SETUP";
            object was = sWftField.GetValue(null);
            int before = WftTakeOut();
            try
            {
                int load = WftStart(trip, false, 1), home = WftStart(trip, true, 2);
                sWftField.SetValue(null, null);
                int first = WftStart(trip, true, 1);
                return "world " + GameUtils.GetCurrentWorldType() + ", listeners after a load: " + load + ", after coming home: " + home + ", without a saved one: " + first
                    + "; verdict: " + (load != 1 ? "SETUP" : home == 0 && first == 0 ? "BROKEN" : home == 1 && first == 1 ? "FIXED" : "WRONG");
            }
            finally
            {
                WftTakeOut();
                sWftField.SetValue(null, was);
                if (before > 0 && was != null) EventTracker.AddListener((EventListener)was);
            }
        }

        public static object WildflowerTripCheck(string what)
        {
            string line = "wildflowertrip " + what + " (switch " + (ShortcutOn("wildflowertrip") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kWftWould + "=" + (c[kWftWould] > 0 ? 1 : 0) + ", done " + (kWftWould + 1) + "=" + (c[kWftWould + 1] > 0 ? 1 : 0) + ", errors " + (kWftWould + 2) + "=" + c[kWftWould + 2];
                else { for (int i = 0; i < 3; i++) c[kWftWould + i] = 0; line += WftForce(); }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
