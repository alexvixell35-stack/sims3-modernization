using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // wishtreeguard (tuning kWishTreeGuard, ON by default: crash guard, no change with clean data; docs/2905).
    //
    // [verified, decompiled DreamsAndPromisesManager.ParseDreamTreeByKey / ParseNodeInstance / DreamTree] A wish tree node whose
    // primitive is not in sNodePrimitves (a pack not installed, a primitive dropped by a patch, a third-party tree) parses to null
    // and is not added; when that node is the tree's root, SetRoot is never called, so DreamTree.Root (a TryGetValue on
    // mRootNodeId 0) is null. The tree is still in sDreamTrees (added before its nodes), and StartupTree.CreateRecursively accepts a
    // null root. DreamTree.ActivateTreeForSim then calls Root.CreateNode(...) and throws a NullReferenceException. Its callers loop
    // over every tree for one Sim (DreamsAndPromisesManager.SetupForNewSim, and the post-load fixup that re-activates changed
    // trees), so one rootless tree stops the wish setup of every later tree for that Sim. Shipped data with all packs is clean
    // (0 rootless trees of 492), so this is latent for full installs and real for partial installs and tree mods.
    // Fix: before EA's ActivateTreeForSim, a tree with no root activates nothing (an empty list, as EA returns for a tree that does
    // not apply to the Sim). With a root EA's body runs untouched. All Sims (a crash guard; nothing is faked or saved).
    //
    // Not built (docs/2905 §3): the parse-time guards (duplicate node / equivalent / validity ids, a duplicate tree id on hot install,
    // the checked byte cast of NextDreamSelectionProbability, SetupMajorDreams' root). They run in ParseDreamsAndPromises, which the
    // game calls from native code at app start; whether ApplyTuned's swap goes in before that cannot be shown offline, and Patch
    // refuses an already compiled target.
    //
    // Counters: [30520] rootless trees skipped (on), [30521] would (off: EA's body ran and threw), [30522] errors. 30523-30529 spare.
    // Check: WishTreeGuardCheck.
    public static partial class Fixes
    {
        const int kWtgFix = 30520, kWtgWould = 30521, kWtgErr = 30522;

        static void ApplyWishTreeGuard()
        {
            if (!ShortcutOn("wishtreeguard")) return;
            Patch(typeof(DreamTree), "ActivateTreeForSim", new Type[] { typeof(Sim) }, typeof(WtgHook), "ActivateHook", "ActivateOrig");
        }

        // Pure (also used by the check): skip EA's body when the tree has no root and the switch is on.
        internal static bool WtgSkip(bool hasRoot, bool on)
        {
            return !hasRoot && on;
        }

        public class WtgHook
        {
            public List<ActiveNodeBase> ActivateHook(Sim s)
            {
                bool hasRoot = true;
                try { hasRoot = ((DreamTree)(object)this).Root != null; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWtgErr]++; }
                if (!hasRoot)
                {
                    if (WtgSkip(false, ShortcutOn("wishtreeguard"))) { PatchCounters()[kWtgFix]++; return new List<ActiveNodeBase>(); }
                    PatchCounters()[kWtgWould]++;
                }
                return ActivateOrig(s);
            }
            public List<ActiveNodeBase> ActivateOrig(Sim s) { return null; }  // receives DreamTree.ActivateTreeForSim
        }

        // WishTreeGuardCheck
        //   "result"  one line "wishtreeguard result (switch on|off): would 30521=, fixed 30520=, errors 30522=" (also to ts3native.log)
        //   "run"     decision rows and a census of the parsed trees: "wishtreeguard check: rows=True|False; N trees, M without a root"
        public static object WishTreeGuardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("wishtreeguard");
            string counters = "would 30521=" + c[kWtgWould] + ", fixed 30520=" + c[kWtgFix] + ", errors 30522=" + c[kWtgErr];
            if (what == "result")
            {
                string line = "wishtreeguard result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wishtreeguard <run|result>";
            bool rows = WtgSkip(false, true) && !WtgSkip(false, false) && !WtgSkip(true, true) && !WtgSkip(true, false);
            int trees = 0, rootless = 0;
            System.Reflection.FieldInfo f = typeof(DreamsAndPromisesManager).GetField("sDreamTrees", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Dictionary<ulong, DreamTree> all = f != null ? f.GetValue(null) as Dictionary<ulong, DreamTree> : null;
            if (all != null)
                foreach (DreamTree t in all.Values) { trees++; if (t != null && t.Root == null) rootless++; }
            return "wishtreeguard check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + trees + " trees, " + rootless + " without a root; " + counters;
        }
    }
}
