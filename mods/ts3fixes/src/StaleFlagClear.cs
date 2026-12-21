using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // staleflagclear / staleflagclearhh (tunings kStaleFlagClear / kStaleFlagClearHousehold, off by default; docs/2326). EA bug
    // fixes in the store toddler walker and the sprinkler.
    //
    // [verified, decompiled] Both interactions set a saved "busy" flag on the object before they route, clear it on every
    // early return and at the normal end, and have no Cleanup that clears it; the object's reset clears it, but during the
    // route the Sim is not on the object's use list, so a Sim reset or an exception there keeps the flag:
    //   WalkerClassic+TakeOut.Run sets mToddlerBeingPickedUp (7 returns clear it). Kept, the walker refuses Take Out, the
    //     toddler's Learn To Walk / Play, and dragging; a queued BeingPickedUp (not cancellable) spins on the flag forever.
    //   Sprinkler+UpgradeMakeAutoWater.Run and Sprinkler+Tinker.Run set IsBeingUpgraded (each return clears it). Kept, the
    //     sprinkler refuses Turn On, upgrades and play.
    // Fix: when the Run that set the flag (it was clear when Run started) ends by any path with the flag still set, EA's
    // release runs (flag = false). The flag is saved object data and the Sim may be a household Sim: household, selected and
    // unknown-scope Sims need staleflagclearhh.
    //
    // Counters: [12645] walker flags cleared (non-household), [12646] walker (household), [12647] sprinkler flags cleared
    // (non-household), [12648] sprinkler (household), [12649] household left to EA (staleflagclearhh off), [12650] errors,
    // [16320] would-fix: the same stale flag seen with both switches off (left to EA; repro-1221).
    // Check: StaleFlagClearChecks.cs.
    public static partial class Fixes
    {
        const int kSfcWalker = 12645, kSfcWalkerHh = 12646, kSfcSpr = 12647, kSfcSprHh = 12648, kSfcHhLeft = 12649, kSfcErrors = 12650, kSfcWould = 16320;
        const BindingFlags kSfcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSfcWalker = typeof(WalkerClassic).GetField("mToddlerBeingPickedUp", kSfcAll);
        static readonly FieldInfo sSfcSpr = typeof(Sprinkler).GetField("IsBeingUpgraded", kSfcAll);

        static void ApplyStaleFlagClear()
        {
            if (sSfcWalker == null) AppliedLog().Add("staleflagclear: WalkerClassic.mToddlerBeingPickedUp not found, walker not patched");
            else Patch(typeof(WalkerClassic).GetNestedType("TakeOut", kSfcAll), "Run", typeof(SfcWalkerHook), "RunHook", "RunOrig");
            if (sSfcSpr == null) { AppliedLog().Add("staleflagclear: Sprinkler.IsBeingUpgraded not found, sprinkler not patched"); return; }
            Patch(typeof(Sprinkler.UpgradeMakeAutoWater), "Run", typeof(SfcSprUpgradeHook), "RunHook", "RunOrig");
            Patch(typeof(Sprinkler.Tinker), "Run", typeof(SfcSprTinkerHook), "RunHook", "RunOrig");
        }

        // The hooks always read the flag at Run start and judge it at Run end (read-only with both switches off: would-fix only).
        // ---- decision (also used by the check): 0 = leave, 1 = clear the flag, 2 = household left to EA ----
        internal static int SfcDecide(bool on, bool onHh, bool household, bool clearAtStart, bool setAtEnd)
        {
            if (!clearAtStart || !setAtEnd) return 0;  // not this Run's flag, or EA released it
            if (household) return onHh ? 1 : (on ? 2 : 0);
            return on ? 1 : 0;
        }

        static bool SfcFlag(InteractionInstance ii, FieldInfo f)
        {
            try
            {
                object t = ii.Target;
                return t != null && (bool)f.GetValue(t);
            }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }  // unknown: treated as set at start, so the flag is left to EA
        }

        static void SfcAfter(InteractionInstance ii, FieldInfo f, bool clearAtStart, int freed, int freedHh)
        {
            int[] c = PatchCounters();
            try
            {
                Sim a = ii.InstanceActor as Sim;
                GameObject t = ii.Target as GameObject;
                if (a == null || t == null || t.HasBeenDestroyed) return;
                bool hh = IsPlayerSim(a), on = ShortcutOn("staleflagclear"), onHh = ShortcutOn("staleflagclearhh"), setAtEnd = (bool)f.GetValue(t);
                if (!on && !onHh) { if (clearAtStart && setAtEnd) c[kSfcWould]++; return; }  // would-fix: counted only, EA keeps the flag
                int d = SfcDecide(on, onHh, hh, clearAtStart, setAtEnd);
                if (d == 2) { c[kSfcHhLeft]++; return; }
                if (d != 1) return;
                f.SetValue(t, false);  // EA's release on the interaction's other exits
                c[hh ? freedHh : freed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kSfcErrors]++; }
        }

        public class SfcWalkerHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                bool clear = !SfcFlag(ii, sSfcWalker);
                try { return RunOrig(); }
                finally { SfcAfter(ii, sSfcWalker, clear, kSfcWalker, kSfcWalkerHh); }
            }
            public bool RunOrig() { return false; } // receives WalkerClassic+TakeOut.Run's original body
        }

        public class SfcSprUpgradeHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                bool clear = !SfcFlag(ii, sSfcSpr);
                try { return RunOrig(); }
                finally { SfcAfter(ii, sSfcSpr, clear, kSfcSpr, kSfcSprHh); }
            }
            public bool RunOrig() { return false; } // receives Sprinkler+UpgradeMakeAutoWater.Run's original body
        }

        public class SfcSprTinkerHook
        {
            public bool RunHook()
            {
                InteractionInstance ii = (InteractionInstance)(object)this;
                bool clear = !SfcFlag(ii, sSfcSpr);
                try { return RunOrig(); }
                finally { SfcAfter(ii, sSfcSpr, clear, kSfcSpr, kSfcSprHh); }
            }
            public bool RunOrig() { return false; } // receives Sprinkler+Tinker.Run's original body
        }
    }
}
