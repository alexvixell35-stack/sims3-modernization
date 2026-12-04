namespace Ts3Fixes
{
    // FO-15, world-lot and lot-less objects (docs/358 §17). No EA types: compiled into tools/selftest/farobj.
    // The census rules of FarWorldLot.cs: owner kind of a timer on AlarmManager.Global, the late rule and the fire rate.
    public static class FarWorldLotCore
    {
        public const int None = 0, Sim = 1, Lotless = 2, OnLot = 3, Other = 4, kKinds = 5;
        public static readonly string[] KindNames = { "none", "sim", "lotless", "onlot", "other" };

        // owner: 0 null, 1 a Sim, 2 another live GameObject, 3 anything else (or a destroyed object);
        // lot: the object's LotCurrent, 0 none, 1 the world lot, 2 a real lot. Only a real lot is "on a lot" (docs/346 §3.3).
        public static int KindOf(int owner, int lot)
        {
            if (owner == 0) return None;
            if (owner == 1) return Sim;
            if (owner != 2) return Other;
            return lot == 2 ? OnLot : Lotless;
        }

        // The global manager is simulated on every world-lot tick (X9), so a timer found more than tol past its due was frozen.
        public static bool Late(long due, long now, long tol) { return now - due > tol; }

        // Whole fires per sim day of one timer: a repeating one fires day / repeat times, a one-shot is not a rate (0).
        public static long PerDay(long repeatTicks, long dayTicks) { return repeatTicks <= 0 ? 0 : dayTicks / repeatTicks; }
    }
}
