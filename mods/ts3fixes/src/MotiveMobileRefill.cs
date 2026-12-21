using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // motivemobilerefill (tuning kMotiveMobileRefill, ON by default, restores EA intent; docs/2525). Restores EA's tuned refill rate for the
    // Motive Mobile van.
    //
    // [verified, decompiled CarMotiveMobile + Motive] OnCarEntered freezes each motive in kCommoditiesToUpdate with
    // Motive.DisableMotive, which is FreezeDecay(setToIdeal: true): the motive jumps to its ideal value (Tuning.Max) at once and
    // mInstanceDisabled is set. The repeating alarm then calls UpdateSimMotives, which adds kCommoditiesToUpdateDeltas[i] per
    // kTimeBetweenMotiveUpdates through Motives.ChangeValue, only while the motive is below kCommoditiesToUpdateMaxLevels[i]
    // (EA's comment: "Motives will not be updated past this value"). Motive.SetValue does nothing on a disabled motive, so the
    // alarm never changes anything: the deltas, the caps and the update period are dead, and every ride maxes the listed
    // motives (shipped tuning: +5 per sim-minute, Fun capped at 60, Energy at 70, Social at 30).
    // Fix: OnCarEntered keeps EA's freeze (decay stays off, as EA meant) but writes back the values the Sim had before it, and
    // UpdateSimMotives raises each listed motive by EA's delta up to EA's cap through the Motive.Value setter (EA's own setter;
    // it skips Insatiable motives like EA's). Exit, the alarm, the Singed removal and the unfreeze stay EA's. A ride now gives
    // what EA tuned, which is less than the instant fill players are used to.
    // It applies to every rider: this is an EA bug fix with no teleport, skip or save change.
    //
    // Counters: [13320] riders whose pre-ride motives were kept on entry, [13321] refill steps applied, [13322] errors,
    // [14090] would: switch off at runtime, a rider (or carried child) with a listed motive below its maximum entered and
    // EA's freeze-to-ideal ran (a read-only look at the same motives the on path saves, once per car entry).
    // Check: MotiveMobileRefillChecks.cs.
    public static partial class Fixes
    {
        const int kMmrKept = 13320, kMmrStep = 13321, kMmrErrors = 13322, kMmrWould = 14090;

        static readonly FieldInfo sMmrKinds = typeof(CarMotiveMobile).GetField("kCommoditiesToUpdate", kStaticAll);
        static readonly FieldInfo sMmrDeltas = typeof(CarMotiveMobile).GetField("kCommoditiesToUpdateDeltas", kStaticAll);
        static readonly FieldInfo sMmrMax = typeof(CarMotiveMobile).GetField("kCommoditiesToUpdateMaxLevels", kStaticAll);

        static void ApplyMotiveMobileRefill()
        {
            if (!ShortcutOn("motivemobilerefill")) return;
            if (sMmrKinds == null || sMmrDeltas == null || sMmrMax == null) { AppliedLog().Add("tuned: kMotiveMobileRefill on: CarMotiveMobile tunables MISSING"); return; }
            bool a = Patch(typeof(CarMotiveMobile), "OnCarEntered", null, typeof(MmrHook), "OnCarEnteredHook", "OnCarEnteredOrig");
            bool b = Patch(typeof(CarMotiveMobile), "UpdateSimMotives", null, typeof(MmrHook), "UpdateSimMotivesHook", "UpdateSimMotivesOrig");
            AppliedLog().Add("tuned: kMotiveMobileRefill on: CarMotiveMobile.OnCarEntered/UpdateSimMotives " + (a && b ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): one refill step for a motive at value v, EA's delta and cap, and the motive's own
        // maximum. NaN when EA's test (v below the cap) says no update.
        internal static float MmrStep(float v, float delta, float cap, float motiveMax)
        {
            if (!(v < cap)) return float.NaN;
            return Math.Min(Math.Min(v + delta, cap), motiveMax);
        }

        static CommodityKind[] MmrKinds() { return sMmrKinds.GetValue(null) as CommodityKind[]; }

        // The listed motives' values (NaN for a motive the Sim lacks), the Sim and a carried child in one array pair.
        static float[] MmrSave(Sim s, CommodityKind[] kinds)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null || kinds == null) return null;
            float[] v = new float[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                Motive m = s.Motives.GetMotive(kinds[i]);
                v[i] = m != null ? m.Value : float.NaN;
            }
            return v;
        }

        // Would EA's freeze-to-ideal raise a listed motive of this Sim (one below its maximum)?
        static bool MmrBelowMax(Sim s, CommodityKind[] kinds)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null || kinds == null) return false;
            foreach (CommodityKind k in kinds)
            {
                Motive m = s.Motives.GetMotive(k);
                if (m != null && m.Tuning != null && m.Value < m.Tuning.Max) return true;
            }
            return false;
        }

        static void MmrRestore(Sim s, CommodityKind[] kinds, float[] v)
        {
            if (s == null || s.HasBeenDestroyed || s.Motives == null || v == null) return;
            for (int i = 0; i < kinds.Length && i < v.Length; i++)
            {
                if (float.IsNaN(v[i])) continue;
                Motive m = s.Motives.GetMotive(kinds[i]);
                if (m != null) m.Value = v[i];
            }
        }

        public class MmrHook
        {
            public void OnCarEnteredHook(Sim s)
            {
                int[] c = PatchCounters();
                CommodityKind[] kinds = null;
                float[] own = null, kid = null;
                Sim child = null;
                try
                {
                    kinds = MmrKinds();
                    if (s != null && s.CarryingChildPosture != null) child = s.CarryingChildPosture.Child;
                    if (ShortcutOn("motivemobilerefill"))
                    {
                        own = MmrSave(s, kinds);
                        if (child != null) kid = MmrSave(child, kinds);
                    }
                    else if (MmrBelowMax(s, kinds) || MmrBelowMax(child, kinds)) c[kMmrWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMmrErrors]++; own = kid = null; }
                OnCarEnteredOrig(s);
                if (own == null && kid == null) return;
                try
                {
                    MmrRestore(s, kinds, own);
                    MmrRestore(child, kinds, kid);
                    c[kMmrKept]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMmrErrors]++; }
            }
            public void OnCarEnteredOrig(Sim s) { } // the original

            public void UpdateSimMotivesHook(Sim sim)
            {
                if (!ShortcutOn("motivemobilerefill")) { UpdateSimMotivesOrig(sim); return; }
                int[] c = PatchCounters();
                try
                {
                    CommodityKind[] kinds = MmrKinds();
                    float[] deltas = sMmrDeltas.GetValue(null) as float[], caps = sMmrMax.GetValue(null) as float[];
                    if (sim == null || sim.HasBeenDestroyed || sim.Motives == null || kinds == null || deltas == null || caps == null) return;
                    for (int i = 0; i < kinds.Length && i < deltas.Length && i < caps.Length; i++)
                    {
                        Motive m = sim.Motives.GetMotive(kinds[i]);
                        if (m == null) continue;
                        float nv = MmrStep(m.Value, deltas[i], caps[i], m.Tuning != null ? m.Tuning.Max : caps[i]);
                        if (float.IsNaN(nv) || nv == m.Value) continue;
                        m.Value = nv;
                        c[kMmrStep]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kMmrErrors]++; }
            }
            public void UpdateSimMotivesOrig(Sim sim) { } // the original
        }
    }
}
