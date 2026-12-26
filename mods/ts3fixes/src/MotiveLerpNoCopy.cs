using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/3900, switch motivelerpnocopy (tuning kMotiveLerpNoCopy, default ON; performance, exact).
    // [verified, decompiled Motives.UpdateMotiveLerp, SimUpdate.Simulate] SimUpdate.Simulate calls the active Sim's
    // Motives.UpdateMotiveLerp in its Sleep(0) loop, so it runs every frame. Each call copies the motive table into a new
    // List<Motive> (new list + array) and then only calls Motive.UpdateMotiveLerp on the needs EA shows in the UI.
    // Motive.UpdateMotiveLerp writes the motive's own mUIValue and nothing else (no table change, no yield), so the copy
    // guards nothing. The hook walks the live table (Motives.AllMotives, EA's own view of it) with the same commodity
    // filter and the same order: no allocation per frame, the same UI values.
    // Counters: [37000] calls given to EA's method (runtime switch off: would), [37001] calls walked without the copy
    // (fixed), [37002] errors (EA's method ran instead), [37003] motives lerped by the hook. 37004-37007 spare.
    // Check: MotiveLerpCheck (this file).
    public static partial class Fixes
    {
        const int kMlnWould = 37000, kMlnFixed = 37001, kMlnErrors = 37002, kMlnLerped = 37003;
        static readonly int kSwMln = SwSlot("motivelerpnocopy");

        static void ApplyMotiveLerpNoCopy()
        {
            if (!ShortcutOn("motivelerpnocopy")) return;
            Patch(typeof(Motives), "UpdateMotiveLerp", new Type[] { typeof(float) }, typeof(MlnHook), "LerpHook", "LerpOrig");
        }

        // Pure: the needs EA's Motives.UpdateMotiveLerp lerps (its switch, in EA's order of cases).
        internal static bool MlnLerped(CommodityKind k)
        {
            switch (k)
            {
                case CommodityKind.Bladder:
                case CommodityKind.Hunger:
                case CommodityKind.Energy:
                case CommodityKind.Hygiene:
                case CommodityKind.Fun:
                case CommodityKind.Social:
                case CommodityKind.MagicFatigue:
                case CommodityKind.VampireThirst:
                case CommodityKind.AlienBrainPower:
                case CommodityKind.MermaidDermalHydration:
                case CommodityKind.AuraPower:
                    return true;
            }
            return false;
        }

        // The walk: the number of needs lerped, -1 when the table has another shape. The enumerator lives only in here and is gone
        // before EA's method can run from the hook (a sleeping frame with an enumerator cannot be saved).
        static int MlnWalk(Motives ms, float simMinutesPassed)
        {
            Dictionary<int, Motive>.ValueCollection all = ms.AllMotives as Dictionary<int, Motive>.ValueCollection;
            if (all == null) return -1;
            int n = 0;
            foreach (Motive m in all)
            {
                if (m != null && MlnLerped(m.Commodity)) { m.UpdateMotiveLerp(simMinutesPassed); n++; }
            }
            return n;
        }

        public class MlnHook
        {
            public void LerpHook(float simMinutesPassed)
            {
                int[] c = PatchCounters();
                if (!SwOn(kSwMln)) { c[kMlnWould]++; LerpOrig(simMinutesPassed); return; }
                int n = MlnWalk((Motives)(object)this, simMinutesPassed);
                if (n < 0) { c[kMlnErrors]++; LerpOrig(simMinutesPassed); return; }
                c[kMlnFixed]++;
                c[kMlnLerped] += n;
            }
            public void LerpOrig(float simMinutesPassed) { } // receives Motives.UpdateMotiveLerp's body
        }

        // MotiveLerpCheck (repro motivelerpnocopy-force, docs/3900):
        //   run     the commodity rule against EA's list (11 lerped needs; Fun yes, Temperature no) and the hook state
        //   force   the active Sim's Motives.UpdateMotiveLerp, n = 400 calls of 1 sim-minute each, timed; then every lerped
        //           need's UI value must sit at its value or within one lerp step of the start toward it (sane). Line
        //           "motivelerp force (switch on|off): calls <n>, us <t>, would +<a>, fixed +<b>, errors +<e>, needs <k>,
        //           sane <true|false>; verdict: BROKEN|FIXED|NOBUG". BROKEN (off) = every call ran EA's copy (would rose);
        //           FIXED (on) = every call walked the live table (fixed rose by n), sane in both arms.
        //   result  one line "motivelerp result (switch on|off): would 37000=, fixed 37001=, errors 37002=, lerped 37003="
        //           (also to ts3native.log)
        public static object MotiveLerpCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("motivelerpnocopy");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            string counts = "would 37000=" + c[kMlnWould] + ", fixed 37001=" + c[kMlnFixed] + ", errors 37002=" + c[kMlnErrors] + ", lerped 37003=" + c[kMlnLerped];
            if (what == "result") { string line = "motivelerp result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what == "run")
            {
                bool rows = MlnLerped(CommodityKind.Fun) && MlnLerped(CommodityKind.AuraPower) && MlnLerped(CommodityKind.Bladder)
                    && !MlnLerped(CommodityKind.Temperature) && !MlnLerped(CommodityKind.None);
                return "motivelerp check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counts;
            }
            if (what != "force") return "motivelerp <run|force|result>";
            Sim sim = Sim.ActiveActor;
            if (sim == null || sim.Motives == null) return "motivelerp force " + sw + ": no active Sim; verdict: NOBUG";
            const int n = 400;
            int w0 = c[kMlnWould], f0 = c[kMlnFixed], e0 = c[kMlnErrors];
            List<Motive> needs = new List<Motive>();
            List<float> gap0 = new List<float>();
            foreach (Motive m in sim.Motives.AllMotives) if (m != null && MlnLerped(m.Commodity)) { needs.Add(m); gap0.Add(Math.Abs(m.UIValue - m.Value)); }
            StopWatch t = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            t.Start();
            for (int i = 0; i < n; i++) sim.Motives.UpdateMotiveLerp(1f);
            t.Stop();
            bool sane = true;
            for (int i = 0; i < needs.Count; i++) if (Math.Abs(needs[i].UIValue - needs[i].Value) > gap0[i] + 0.001f) sane = false;
            int dw = c[kMlnWould] - w0, df = c[kMlnFixed] - f0, de = c[kMlnErrors] - e0;
            string v = de > 0 || !sane ? "NOBUG" : !on && dw == n && df == 0 ? "BROKEN" : on && df == n && dw == 0 ? "FIXED" : "NOBUG";
            return "motivelerp force " + sw + ": calls " + n + ", us " + t.GetElapsedTimeFloat().ToString("F0") + ", would +" + dw + ", fixed +" + df
                + ", errors +" + de + ", needs " + needs.Count + ", sane " + sane + "; verdict: " + v;
        }
    }
}
