using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // carchirp harness check (docs/2101). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CarChirpCheck run: an owned car with no chirp sound and a valid ObjectId gets one at Release.
        //   Controls: sound already there, invalid ObjectId -> left alone (EA's code).
        //   off BROKEN = chirp never made; on FIXED = made. live: owned cars in the world and how many lack the sound.
        //   result  counters 10048-10050
        public static object CarChirpCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "carchirp: made 10048=" + c[10048] + ", number cleared 10049=" + c[10049] + ", errors 10050=" + c[10050];
            if (what == "result") return counters;
            if (what != "run") return "carchirp <run|result>";
            bool on = ShortcutOn("carchirp");
            bool make = CchMake(on, true, true);
            bool control = CchMake(on, false, true) || CchMake(on, true, false);
            int cars = 0, missing = 0;
            if (sCchSound != null)
            {
                foreach (CarOwnable car in Sims3.Gameplay.Queries.GetObjects<CarOwnable>())
                {
                    cars++;
                    if (sCchSound.GetValue(car) == null) missing++;
                }
            }
            string verdict = control ? "UNEXPECTED" : !on ? (make ? "UNEXPECTED" : "BROKEN") : (make ? "FIXED" : "UNEXPECTED");
            return "carchirp check (switch " + (on ? "on" : "off") + "): chirp made=" + make + ", controls=" + control + "; live: owned cars " + cars + ", without chirp sound " + missing + "; verdict: " + verdict + "; " + counters;
        }
    }
}
