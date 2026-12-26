using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // lockeymemo (tuning kLocKeyMemo, ON by default, performance; docs/4407).
    //
    // [verified, decompiled InteractionDefinitionUtilities.GetInteractionLocalizationKey] for a tuned pair, every call builds
    // a key with a StringBuilder from the tuning's FullObjectName (Substring, Replace) and ShortInteractionName (or a name
    // guessed from the definition type) and asks the native StringTable.HasLocalizedString, once for the target type and once
    // more for each base type up to the first non-Sims3 type. It runs for every pie item name (twice per item:
    // PieMenu.InitInteractionMenuItems and CreateInteractionMenuItem both call GetInteractionName), for every HUD queue
    // entry name and for the OnMenuItemSelect telemetry. The answer depends only on the target type, the tuning (its two
    // name fields are readonly), the definition type when the short name is empty, and the string tables, which are fixed
    // once the game has loaded.
    // Fix: the answer is kept per (target type, tuning, definition type) and returned on a repeat; a call that throws in EA
    // (bad tuning) is not kept and throws as before. Untuned pairs (empty key) run EA's method. At most 4096 keys; the table
    // is emptied when full. The hook goes in only when the switch is on at load.
    //
    // Counters: [40070] key from the memo, [40071] unused (the key is not per Sim), [40072] errors (also probe mismatches),
    // [40073] would (switch off: a repeat of a key already worked out).
    public static partial class Fixes
    {
        const int kLkmFixed = 40070, kLkmFixedHh = 40071, kLkmErrors = 40072, kLkmWould = 40073;
        const int kLkmMax = 4096;

        sealed class LkmKey
        {
            readonly Type mTarget, mDef; readonly InteractionTuning mTuning; readonly int mHash;
            public LkmKey(Type target, InteractionTuning tuning, Type def)
            {
                mTarget = target; mTuning = tuning; mDef = def;
                mHash = (target != null ? target.GetHashCode() : 0) ^ (tuning.GetHashCode() * 31) ^ (def != null ? def.GetHashCode() * 17 : 0);
            }
            public override int GetHashCode() { return mHash; }
            public override bool Equals(object o)
            {
                LkmKey k = o as LkmKey;
                return k != null && k.mTarget == mTarget && k.mTuning == mTuning && k.mDef == mDef;
            }
        }
        static readonly Dictionary<LkmKey, string> sLkmMemo = new Dictionary<LkmKey, string>();
        static bool sLkmBypass;  // the probe's fresh EA answer

        // The key object lives only in these two helpers, which have returned before EA's method runs: a hook frame asleep at a
        // save may not hold an object of ours.
        static bool LkmFind(Type target, InteractionTuning tuning, Type def, out string kept) { return sLkmMemo.TryGetValue(new LkmKey(target, tuning, def), out kept); }
        static void LkmKeep(Type target, InteractionTuning tuning, Type def, string r)
        {
            if (sLkmMemo.Count >= kLkmMax) sLkmMemo.Clear();
            sLkmMemo[new LkmKey(target, tuning, def)] = r;
        }

        static void ApplyLocKeyMemo()
        {
            if (!ShortcutOn("lockeymemo")) return;
            Patch(typeof(InteractionDefinitionUtilities), "GetInteractionLocalizationKey", new Type[] { typeof(Type), typeof(InteractionObjectPair) }, typeof(LkmHook), "KeyHook", "KeyOrig");
        }

        // Pure (also used by the check): is this call keyable? Only a tuned pair (EA returns string.Empty otherwise).
        internal static bool LkmKeyable(bool hasPair, bool tuned) { return hasPair && tuned; }

        public static class LkmHook
        {
            public static string KeyHook(Type targetType, InteractionObjectPair iop)
            {
                InteractionTuning tuning = iop != null ? iop.Tuning : null;
                if (sLkmBypass || !LkmKeyable(iop != null, tuning != null) || iop.InteractionDefinition == null) return KeyOrig(targetType, iop);
                string shortName = tuning.ShortInteractionName;
                Type def = string.IsNullOrEmpty(shortName) ? iop.InteractionDefinition.GetType() : null;
                string kept;
                if (LkmFind(targetType, tuning, def, out kept))
                {
                    if (ShortcutOn("lockeymemo")) { PatchCounters()[kLkmFixed]++; return kept; }
                    PatchCounters()[kLkmWould]++;
                    return KeyOrig(targetType, iop);
                }
                string r = KeyOrig(targetType, iop);  // throws as EA does; nothing kept then
                LkmKeep(targetType, tuning, def, r);
                return r;
            }
            public static string KeyOrig(Type targetType, InteractionObjectPair iop) { return null; } // the original
        }

        // The repro's trigger: for each tuned pair EA's GetAllInteractionsForActor returns on target, asks
        // GetInteractionLocalizationKey twice with the target's type (as the pie menu's two name calls do), then once more
        // with the memo bypassed (EA's fresh answer); a different answer counts as a mismatch (error).
        // Returns "pairs P, tuned T, mismatches M".
        public static string LocKeyMemoProbe(Sim actor, IGameObject target)
        {
            List<InteractionObjectPair> pairs = target.GetAllInteractionsForActor(actor);
            int tuned = 0, mismatches = 0;
            Type tt = target.GetType();
            foreach (InteractionObjectPair p in pairs)
            {
                if (p == null || p.Tuning == null) continue;
                tuned++;
                string a, b, fresh;
                try
                {
                    a = InteractionDefinitionUtilities.GetInteractionLocalizationKey(tt, p);
                    b = InteractionDefinitionUtilities.GetInteractionLocalizationKey(tt, p);
                    sLkmBypass = true;
                    try { fresh = InteractionDefinitionUtilities.GetInteractionLocalizationKey(tt, p); }
                    finally { sLkmBypass = false; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { continue; }  // EA throws on this tuning, with or without the memo
                if (a != fresh || b != fresh) mismatches++;
            }
            if (mismatches > 0) PatchCounters()[kLkmErrors] += mismatches;
            return "pairs " + pairs.Count + ", tuned " + tuned + ", mismatches " + mismatches;
        }

        // LocKeyMemoCheck run|result (docs/4407). Read-only.
        public static object LocKeyMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lockeymemo");
            string line = "lockeymemo result (switch " + (on ? "on" : "off") + "): would 40073=" + c[kLkmWould] + ", fixed 40070=" + c[kLkmFixed]
                + ", fixed hh 40071=" + c[kLkmFixedHh] + ", errors 40072=" + c[kLkmErrors];
            if (what == "result") { DiagLine(line); return line; }
            if (what != "run") return "lockeymemo <run|result>";
            bool rows = LkmKeyable(true, true) && !LkmKeyable(true, false) && !LkmKeyable(false, true);
            return "lockeymemo check: rows=" + rows + ", keys " + sLkmMemo.Count + "/" + kLkmMax + "; " + line;
        }
    }
}
